using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Utaia.Api;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var env = builder.Configuration;
var local = env["UTAIA_MODE"] == "demo";
var role = env["UTAIA_SERVICE"] ?? "all";
if (role is not ("all" or "identity" or "academic" or "moodle" or "alerts" or "reports" or "audit"))
    throw new InvalidOperationException("UTAIA_SERVICE no identifica un módulo válido.");
bool Serves(string service) => role == "all" || role == service;
var secureCookies = env["UTAIA_REQUIRE_HTTPS"] == "1" || !local;
var runtime = Path.GetFullPath(env["UTAIA_DATA_DIR"] ?? Path.Combine(builder.Environment.ContentRootPath, ".runtime"));
Directory.CreateDirectory(runtime);
var key = env["UTAIA_JWT_KEY"];
if (string.IsNullOrWhiteSpace(key) || key.Length < 40)
    throw new InvalidOperationException("UTAIA_JWT_KEY debe contener al menos 40 caracteres aleatorios.");
var settings = new AuthSettings(System.Text.Encoding.UTF8.GetBytes(key), local, secureCookies,
    int.TryParse(env["UTAIA_ACCESS_MINUTES"], out var accessMinutes) ? Math.Clamp(accessMinutes, 1, 30) : 15,
    env["UTAIA_ADMIN_PASSWORD"] ?? "", env["UTAIA_DEMO_PASSWORD"] ?? "");
builder.Logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
builder.Logging.AddFilter("System.Net.Http.HttpClient.MoodleClient", LogLevel.Warning);
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64 * 1024);
builder.Services.AddSingleton(settings);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddDataProtection().SetApplicationName("UTAIA").PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(runtime, "keys")));
builder.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.Configure<PasswordHasherOptions>(o => o.IterationCount = 210_000);
AddDb<IdentityDb>("Identity");
AddDb<AcademicDb>("Academic");
AddDb<MoodleDb>("Moodle");
AddDb<AlertsDb>("Alerts");
AddDb<ReportsDb>("Reports");
AddDb<AuditDb>("Audit");
builder.Services.AddScoped<Access>();
builder.Services.AddScoped<Sessions>();
builder.Services.AddScoped<AuditTrail>();
builder.Services.AddScoped<Analytics>();
builder.Services.AddScoped<AlertEngine>();
builder.Services.AddScoped<MoodleImport>();
builder.Services.AddScoped<ReportGenerator>();
builder.Services.AddScoped<AgentBridge>();
builder.Services.AddScoped<StudyPrivacy>();
builder.Services.AddScoped<StudyPlanner>();
builder.Services.AddScoped<StudyDelivery>();
builder.Services.AddSingleton<GmailSettings>();
builder.Services.AddSingleton<IGmailSmtp,GmailSmtp>();
builder.Services.AddHttpClient<MoodleClient>().ConfigurePrimaryHttpMessageHandler(() =>
    new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(5) });
builder.Services.AddHttpClient("assistant", c => c.Timeout = Timeout.InfiniteTimeSpan)
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false });
if (Serves("moodle") && env["UTAIA_SYNC_WORKER"] != "0") builder.Services.AddHostedService<SyncWorker>();
builder.Services.AddAuthorization(o => o.AddPolicy(Roles.Admin, p => p.RequireRole(Roles.Admin)));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = Sessions.Issuer, ValidateAudience = true, ValidAudience = Sessions.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero, ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(settings.Key), RoleClaimType = "role", NameClaimType = "sub",
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
    };
    o.Events = new JwtBearerEvents
    {
        OnMessageReceived = ctx =>
        {
            if (!ctx.Request.Headers.ContainsKey("Authorization"))
                ctx.Token = ctx.Request.Cookies[Sessions.SessionCookie];
            return Task.CompletedTask;
        },
        OnTokenValidated = async ctx =>
        {
            var principal = ctx.Principal!;
            if (!Guid.TryParse(principal.FindFirstValue("sid"), out var sessionId)) { ctx.Fail("Sesión inválida."); return; }
            var accountId = Access.UserId(principal);
            var db = ctx.HttpContext.RequestServices.GetRequiredService<IdentityDb>();
            var ct = ctx.HttpContext.RequestAborted;
            var hasSession = await db.Sessions.AnyAsync(x => x.Id == sessionId && x.AccountId == accountId && !x.Revoked && x.Expires > DateTime.UtcNow, ct);
            var role = principal.FindFirstValue("role");
            if (!hasSession || !await db.Accounts.AnyAsync(x => x.Id == accountId && x.Active && x.Role == role, ct))
                ctx.Fail("Sesión no disponible.");
        }
    };
});
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.OnRejected = async (r, ct) => await r.HttpContext.Response.WriteAsJsonAsync(
        new { status = 429, detail = "Demasiadas solicitudes. Intenta nuevamente en unos segundos." }, ct);
    o.AddPolicy("login", h => RateLimitPartition.GetFixedWindowLimiter(h.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("refresh", h => RateLimitPartition.GetFixedWindowLimiter(h.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 36, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("assistant", h => RateLimitPartition.GetFixedWindowLimiter(Access.UserId(h.User),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 18, Window = TimeSpan.FromMinutes(1) }));
});
var app = builder.Build();
if (env["UTAIA_SCHEMA_DIR"] is { Length: > 0 } schemaDirectory)
{
    await Bootstrap.WriteSchema(app.Services, schemaDirectory);
    return;
}
if (Serves("identity")) await Bootstrap.Initialize(app.Services, settings);
if (Serves("moodle") && env["UTAIA_SYNC_WORKER"] != "0") await Bootstrap.RecoverMoodleRuns(app.Services);

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    bool apiRequest = ctx.Request.Path.StartsWithSegments("/api");
    if (apiRequest) ctx.Response.Headers.CacheControl = "no-store";
    if (!local && env["UTAIA_TRUST_REVERSE_PROXY"] != "1" && !ctx.Request.IsHttps)
    {
        await Results.Problem(statusCode: 400, detail: "Esta instalación requiere HTTPS.").ExecuteAsync(ctx);
        return;
    }
    if (apiRequest && ctx.Request.Method is not ("GET" or "HEAD" or "OPTIONS"))
    {
        var origin = ctx.Request.Headers.Origin.ToString();
        var allowed = (env["UTAIA_WEB_ORIGINS"] ?? "http://127.0.0.1:5173;http://127.0.0.1:5187;http://localhost:5173")
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (ctx.Request.Headers["Sec-Fetch-Site"] == "cross-site" ||
            (origin != "" && !allowed.Contains(origin, StringComparer.OrdinalIgnoreCase) &&
             origin != $"{ctx.Request.Scheme}://{ctx.Request.Host}"))
        {
            await Results.Problem(statusCode: 403, detail: "Origen de la solicitud no autorizado.").ExecuteAsync(ctx);
            return;
        }
    }
    try { await next(ctx); }
    catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested) { }
    catch (ApiError ex) when (!ctx.Response.HasStarted)
    {
        await Results.Problem(statusCode: ex.Status, detail: ex.Message).ExecuteAsync(ctx);
    }
    catch (DbUpdateException ex) when (!ctx.Response.HasStarted)
    {
        app.Logger.LogWarning("No se pudo guardar el cambio solicitado ({Type})", ex.GetType().Name);
        await Results.Problem(statusCode: 409, detail: "No se pudo guardar el cambio. Actualiza la pantalla e intenta de nuevo.").ExecuteAsync(ctx);
    }
    catch (Exception ex) when (!ctx.Response.HasStarted)
    {
        app.Logger.LogError("Fallo al procesar {Method} en {Endpoint} ({Type}): {Error}", ctx.Request.Method,
            ctx.GetEndpoint()?.DisplayName, ex.GetType().Name, local ? ex.Message : "Consulta el identificador de la solicitud");
        await Results.Problem(statusCode: 500, detail: "No se pudo procesar la solicitud.").ExecuteAsync(ctx);
    }
});
app.UseStatusCodePages(async status =>
{
    var ctx = status.HttpContext;
    if (!ctx.Request.Path.StartsWithSegments("/api")) return;
    var code = ctx.Response.StatusCode;
    if (code == 403)
    {
        await ctx.RequestServices.GetRequiredService<AuditTrail>().Record(Access.UserId(ctx.User), null, "Acceso", "Denegado",
            "Operación fuera del alcance del rol.", ct: ctx.RequestAborted);
    }
    var message = code switch
    {
        400 => "Revisa los datos enviados.", 401 => "Inicia sesión para continuar.", 403 => "Tu rol no tiene permiso para esta operación.",
        404 => "No se encontró el recurso.", _ => "La solicitud no pudo completarse."
    };
    await Results.Problem(statusCode: code, detail: message).ExecuteAsync(ctx);
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapGet("/health", () => new { status = "listo", app = "UTAIA", demo = local, service = role }).WithTags("Sistema");
if (local || env["UTAIA_OPENAPI"] == "1")
{
    var definition = app.MapOpenApi("/api/openapi/{documentName}.json");
    if (!local) definition.RequireAuthorization(Roles.Admin);
}
if (local)
    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = "api/docs";
        options.SwaggerEndpoint("/api/openapi/v1.json", $"UTAIA · {role}");
    });
if (Serves("identity")) { api.MapAuth(); api.MapUsers(); }
if (Serves("academic")) { api.MapAcademic(); api.MapEvaluation(); api.MapAcademicAssistant(); api.MapAssistant(); api.MapStudyPlans(); api.MapNotifications(); }
if (Serves("moodle")) { api.MapMoodle(); api.MapMoodlePhoto(); }
api.MapWorkflows(Serves("alerts"), Serves("academic"), Serves("reports"), Serves("audit"));
app.MapFallback("/api/{**path}", () => Results.Problem(statusCode:404,detail:"Ruta de API no disponible."));

if (Directory.Exists(env["UTAIA_STATIC"]))
{
    var view = new PhysicalFileProvider(Path.GetFullPath(env["UTAIA_STATIC"]!));
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = view });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = view });
    app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = view });
}
await app.RunAsync();

void AddDb<T>(string name) where T : DbContext => builder.Services.AddDbContext<T>(o =>
{
    var conn = env.GetConnectionString(name);
    if (string.IsNullOrWhiteSpace(conn) && env["UTAIA_SQL_CONNECTION"] is { Length: > 0 } shared)
    {
        var prefix = env["UTAIA_SQL_DATABASE_PREFIX"] ?? "UTAIA";
        if (prefix.Length is < 1 or > 90 || !prefix.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new InvalidOperationException("UTAIA_SQL_DATABASE_PREFIX solo admite letras ASCII, números y guion bajo.");
        var connection = new SqlConnectionStringBuilder(shared) { InitialCatalog = $"{prefix}_{name}" };
        if (connection.AttachDBFilename.Length > 0)
            throw new InvalidOperationException("Configura un archivo distinto por catálogo mediante ConnectionStrings__ si usas AttachDBFilename.");
        conn = connection.ConnectionString;
    }
    if (!string.IsNullOrWhiteSpace(conn)) o.UseSqlServer(conn);
    else if (local || env["UTAIA_LOCAL_DB"] == "1") o.UseSqlite($"Data Source={Path.Combine(runtime,name.ToLowerInvariant() + ".db")};Foreign Keys=True;Default Timeout=12");
    else throw new InvalidOperationException($"Falta ConnectionStrings__{name} para SQL Server.");
});
