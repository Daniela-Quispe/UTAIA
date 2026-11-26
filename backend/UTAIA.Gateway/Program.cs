using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

var builder = WebApplication.CreateBuilder(args);
var settings = builder.Configuration;
var key = settings["UTAIA_JWT_KEY"];
if (key is null || key.Length < 40)
    throw new InvalidOperationException("Configura UTAIA_JWT_KEY igual que en la API interna.");
var mainAddress = settings["UTAIA_GATEWAY_API"] ?? "http://127.0.0.1:5187";
var clusters = new List<ClusterConfig>();
foreach (var service in new[] { "identity", "academic", "moodle", "alerts", "reports", "audit" })
{
    var address = settings[$"UTAIA_GATEWAY_{service.ToUpperInvariant()}"] ?? mainAddress;
    if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
        (!uri.IsLoopback && uri.Host != "api" && uri.Host != service) ||
        uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" || uri.AbsolutePath != "/")
        throw new InvalidOperationException($"El destino de {service} debe ser un servicio interno autorizado.");
    clusters.Add(new ClusterConfig
    {
        ClusterId = service,
        HttpRequest = service=="academic"?new ForwarderRequestConfig {ActivityTimeout=TimeSpan.FromSeconds(500)}:null,
        Destinations = new Dictionary<string, DestinationConfig> { [service] = new() { Address = uri.AbsoluteUri } }
    });
}

builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new()
    {
        ValidateIssuer = true, ValidIssuer = "UTAIA", ValidateAudience = true, ValidAudience = "UTAIA-web",
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero, ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),
        RoleClaimType = "role", ValidAlgorithms = [SecurityAlgorithms.HmacSha256]
    };
    o.Events = new()
    {
        OnMessageReceived = c =>
        {
            if (!c.Request.Headers.ContainsKey("Authorization")) c.Token = c.Request.Cookies["utaia_access"];
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization(o =>
{
    o.AddPolicy("docente", policy => policy.RequireAuthenticatedUser());
    o.AddPolicy("admin", policy => policy.RequireRole("Administrador"));
});

List<RouteConfig> routes =
[
    Route("health", "/api/health", "identity", "Anonymous"),
    Route("openapi", "/api/openapi/{**remainder}", "identity", "Anonymous"),
    Route("swagger", "/api/docs/{**remainder}", "identity", "Anonymous"),
    Route("login", "/api/auth/login", "identity", "Anonymous"),
    Route("refresh", "/api/auth/refresh", "identity", "Anonymous"),
    Route("logout", "/api/auth/logout", "identity", "Anonymous"),
    Route("demo", "/api/auth/demo", "identity", "Anonymous"),
    Route("auth", "/api/auth/{**remainder}", "identity", "docente"),
    Route("usuarios", "/api/usuarios/{**remainder}", "identity", "admin"),
    Route("moodle", "/api/moodle/{**remainder}", "moodle", "admin"),
    Route("course-sync", "/api/cursos/{courseId:int}/sincronizar", "moodle", "docente"),
    Route("course-sync-status", "/api/cursos/{courseId:int}/sincronizaciones/{**remainder}", "moodle", "docente"),
    Route("photo", "/api/cursos/{courseId:int}/estudiantes/{studentId:int}/foto", "moodle", "docente"),
    Route("auditoria", "/api/auditoria/{**remainder}", "audit", "admin"),
    Route("correo-administracion", "/api/correo/{**remainder}", "academic", "admin"),
    Route("curso-alertas", "/api/cursos/{courseId:int}/alertas/{**remainder}", "alerts", "docente"),
    Route("alerta", "/api/alertas/{**remainder}", "alerts", "docente"),
    Route("curso-informes", "/api/cursos/{courseId:int}/informes/{**remainder}", "reports", "docente"),
    Route("informe", "/api/informes/{**remainder}", "reports", "docente"),
    Route("academico", "/api/{**remainder}", "academic", "docente")
];
builder.Services.AddReverseProxy().LoadFromMemory(routes, clusters);

var app = builder.Build();
app.UseStatusCodePages(async c =>
{
    var ctx = c.HttpContext;
    if (!ctx.Request.Path.StartsWithSegments("/api")) return;
    var status = ctx.Response.StatusCode;
    await Results.Problem(statusCode: status, detail: status switch
    {
        401 => "Inicia sesión para continuar.", 403 => "Tu rol no tiene permiso para esta operación.",
        502 or 503 => "El servicio solicitado no está disponible.", _ => "No se pudo completar la solicitud."
    }).ExecuteAsync(ctx);
});
app.UseAuthentication();
app.UseAuthorization();
app.MapReverseProxy();
app.MapGet("/gateway/health", () => new { status = "listo", app = "UTAIA Gateway" });
if (Directory.Exists(settings["UTAIA_STATIC"]))
{
    using var ui = new PhysicalFileProvider(Path.GetFullPath(settings["UTAIA_STATIC"]!));
    var files = new StaticFileOptions { FileProvider = ui };
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = ui });
    app.UseStaticFiles(files);
    app.MapFallbackToFile("index.html", files);
    await app.RunAsync();
}
else await app.RunAsync();

static RouteConfig Route(string id, string template, string service, string security) => new()
{
    RouteId=id, ClusterId=service, Match=new RouteMatch { Path=template }, AuthorizationPolicy=security
};
