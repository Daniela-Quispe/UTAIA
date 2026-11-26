using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Utaia.Application;
using Utaia.Domain;

namespace Utaia.Infrastructure;

public sealed class MoodleFailure(string message, bool transient = false) : Exception(message)
{
    public bool Transient { get; } = transient;
}

public sealed class MoodleClient(HttpClient http, IConfiguration cfg, IDataProtectionProvider protection)
{
    public static readonly string[] Required = ["core_webservice_get_site_info", "core_course_get_courses", "core_enrol_get_enrolled_users"];
    public static readonly string[] Academic = ["core_course_get_categories", "core_course_get_contents",
        "gradereport_user_get_grade_items", "core_grades_get_grade_tree", "core_completion_get_activities_completion_status",
        "mod_assign_get_assignments", "mod_assign_get_submissions", "mod_quiz_get_quizzes_by_courses",
        "core_grading_get_definitions"];
    private readonly IDataProtector secrets = protection.CreateProtector("UTAIA.MoodleToken.v1");

    public string Protect(string token) => secrets.Protect(token);
    public string ValidateUrl(string? url)
    {
        if (!Uri.TryCreate(url?.Trim().TrimEnd('/'), UriKind.Absolute, out var uri) || uri.AbsoluteUri.Length > 260 ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" || uri.Scheme is not ("https" or "http"))
            throw new ApiError(400, "Escribe la URL base de Moodle, sin credenciales ni parámetros.");
        var permitted = (cfg["UTAIA_MOODLE_ALLOWED"] ?? "http://127.0.0.1:8080").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var normalized = uri.AbsoluteUri.TrimEnd('/');
        if (!permitted.Any(value => string.Equals(value.TrimEnd('/'), normalized, StringComparison.OrdinalIgnoreCase)))
            throw new ApiError(400, "La instancia Moodle debe figurar en la configuración autorizada del servidor.");
        if (uri.Scheme != "https" && !uri.IsLoopback && cfg["UTAIA_MOODLE_INTERNAL_HTTP"] != "1")
            throw new ApiError(400, "Usa HTTPS para conectarte a Moodle.");
        return normalized;
    }
    public async Task<JsonElement> Call(MoodSettings config, string function, CancellationToken ct, params (string Key, object Value)[] args)
    {
        var url = ValidateUrl(config.Url);
        string token;
        try { token = secrets.Unprotect(config.ProtectedToken); }
        catch (System.Security.Cryptography.CryptographicException) { throw new MoodleFailure("El token guardado no está disponible. Vuelve a registrarlo."); }

        var fields = new Dictionary<string, string>
        {
            ["wstoken"] = token, ["wsfunction"] = function, ["moodlewsrestformat"] = "json"
        };
        foreach (var (key, value) in args)
            fields.Add(key, Convert.ToString(value, CultureInfo.InvariantCulture)!);

        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var form = new FormUrlEncodedContent(fields);
                using var request = new HttpRequestMessage(HttpMethod.Post, $"{url}/webservice/rest/server.php") { Content = form };
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                    throw new MoodleFailure("Moodle rechazó el token o los permisos del servicio.");
                if (!response.IsSuccessStatusCode)
                    throw new MoodleFailure("Moodle no pudo atender el servicio REST.", (int)response.StatusCode >= 500 || (int)response.StatusCode == 429);
                var bytes = await Bounded(response.Content, 16_000_000, timeout.Token);
                JsonElement json;
                try { json = JsonSerializer.Deserialize<JsonElement>(bytes); }
                catch (JsonException) { throw new MoodleFailure("La respuesta del servicio REST de Moodle no es válida."); }
                if (function == "core_grades_get_grade_tree" && json.ValueKind == JsonValueKind.String)
                {
                    try { json = JsonSerializer.Deserialize<JsonElement>(json.GetString()!); }
                    catch (JsonException) { throw new MoodleFailure("El árbol de calificaciones de Moodle no es válido."); }
                }
                if (json.Prop("exception").ValueKind == JsonValueKind.String || json.Prop("errorcode").ValueKind == JsonValueKind.String)
                {
                    var code = json.Text("errorcode");
                    var message = code is "invalidtoken" or "accessexception" or "webservice_access_exception"
                        ? "Moodle rechazó el token o los permisos del servicio." : "Moodle rechazó la operación solicitada.";
                    throw new MoodleFailure(message);
                }
                if (json.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                    throw new MoodleFailure("La respuesta del servicio REST de Moodle no es válida.");
                return json;
            }
            catch (Exception ex) when ((ex is HttpRequestException or IOException or MoodleFailure { Transient: true } ||
                ex is OperationCanceledException && !ct.IsCancellationRequested) && attempt == 0)
            {
                await Task.Delay(300, ct);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new MoodleFailure("Se agotó el tiempo de espera de Moodle."); }
            catch (Exception ex) when (ex is HttpRequestException or IOException) { throw new MoodleFailure("No se pudo alcanzar la URL de Moodle."); }
        }
    }

    public static string PhotoPath(string origin, string candidate)
    {
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var pic) || !Uri.TryCreate(origin, UriKind.Absolute, out var site) ||
            !string.Equals(site.GetLeftPart(UriPartial.Authority), pic.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
            return "";
        var prefix = site.AbsolutePath.TrimEnd('/');
        var path = pic.AbsolutePath;
        var suffix = path.StartsWith(prefix + "/", StringComparison.Ordinal) ? path[prefix.Length..] : "";
        var isProfile = suffix.Contains("/user/icon/", StringComparison.Ordinal) || suffix.Contains("/user/profile/", StringComparison.Ordinal);
        if (!isProfile || suffix.Length > 500 || suffix.Contains('%') || suffix.Contains('\\')) return "";
        if (suffix.StartsWith("/pluginfile.php/", StringComparison.Ordinal) ||
            suffix.StartsWith("/webservice/pluginfile.php/", StringComparison.Ordinal)) return path;
        if (suffix.StartsWith("/tokenpluginfile.php/", StringComparison.Ordinal))
        {
            var remainder = suffix["/tokenpluginfile.php/".Length..];
            var slash = remainder.IndexOf('/');
            return slash < 0 ? "" : prefix + "/webservice/pluginfile.php" + remainder[slash..];
        }
        return "";
    }
    public async Task<(byte[] Bytes, string Type)?> Photo(MoodSettings config, string path, CancellationToken ct)
    {
        var source = new Uri(ValidateUrl(config.Url));
        if (PhotoPath(config.Url, source.GetLeftPart(UriPartial.Authority) + path) != path) return null;
        try
        {
            var secret = Uri.EscapeDataString(secrets.Unprotect(config.ProtectedToken));
            var link = source.GetLeftPart(UriPartial.Authority) + path;
            if (path.Contains("/webservice/pluginfile.php/", StringComparison.Ordinal)) link += "?token=" + secret;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await http.GetAsync(link, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var mime = response.Content.Headers.ContentType?.MediaType;
            if (!response.IsSuccessStatusCode || mime is not ("image/png" or "image/jpeg" or "image/webp" or "image/gif")) return null;
            return (await Bounded(response.Content, 1_500_000, timeout.Token), mime);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or MoodleFailure or OperationCanceledException or System.Security.Cryptography.CryptographicException)
        { return null; }
    }

    private static async Task<byte[]> Bounded(HttpContent content, int max, CancellationToken ct)
    {
        if (content.Headers.ContentLength > max) throw new MoodleFailure("La respuesta de Moodle supera el límite permitido.");
        await using var stream = await content.ReadAsStreamAsync(ct);
        using var result = new MemoryStream();
        var buffer = new byte[32768];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (result.Length + read > max) throw new MoodleFailure("La respuesta de Moodle supera el límite permitido.");
            result.Write(buffer, 0, read);
        }
        return result.ToArray();
    }
}

public static class MoodleJson
{
    public static JsonElement Prop(this JsonElement j, string name) =>
        j.ValueKind == JsonValueKind.Object && j.TryGetProperty(name, out var value) ? value : default;
    public static string Text(this JsonElement j, string name) => j.Prop(name).ValueKind switch
    {
        JsonValueKind.String => j.Prop(name).GetString() ?? "",
        JsonValueKind.Number => j.Prop(name).GetRawText(),
        _ => ""
    };
    public static JsonElement[] Array(this JsonElement j, string? name = null)
    {
        var array = name == null ? j : j.Prop(name);
        return array.ValueKind == JsonValueKind.Array ? array.EnumerateArray().ToArray() : [];
    }
    public static int Int(this JsonElement j, string name) =>
        int.TryParse(j.Text(name), CultureInfo.InvariantCulture, out var i) ? i : 0;
    public static decimal? Decimal(this JsonElement j, string name) =>
        decimal.TryParse(j.Text(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    public static bool Is(this JsonElement j, string name) => j.Prop(name).ValueKind == JsonValueKind.True || j.Int(name) == 1;
    public static DateTime? Date(this JsonElement j, string name) => long.TryParse(j.Text(name), out var time) && time is > 0 and < 253402300799
        ? DateTimeOffset.FromUnixTimeSeconds(time).UtcDateTime : null;
    public static string Clean(string text, int max)
    {
        var stripped = WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>", " ")).Trim();
        return stripped.Length <= max ? stripped : stripped[..max];
    }
}
