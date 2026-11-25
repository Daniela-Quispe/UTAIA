using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record AuthSettings(byte[] Key, bool Demo, bool SecureCookies, int AccessMinutes, string AdminPassword, string DemoPassword);
public sealed record AccountDto(int Id, string Email, string Name, string Role, bool Active, JsonElementPreferences? Settings = null);
public sealed record JsonElementPreferences(string? Density);
public sealed record LoginInput(string? Email, string? Password);
public sealed record UserInput(string? Email, string? Name, string? Password, string? Role, bool? Active);
public sealed record CourseAssignment(int CourseId);
public sealed record PasswordInput(string? Current, string? New);

public sealed class Sessions(IdentityDb db, AuthSettings settings, IPasswordHasher<Account> hasher)
{
    public const string SessionCookie = "utaia_access";
    public const string RefreshCookie = "utaia_refresh";
    public const string Issuer = "UTAIA";
    public const string Audience = "UTAIA-web";
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    public static string Secret() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public bool Verify(Account user, string candidate) => hasher.VerifyHashedPassword(user, user.PasswordHash, candidate) != PasswordVerificationResult.Failed;
    public string Protect(Account user, string password) => hasher.HashPassword(user, password);
    public static AccountDto Public(Account u) => new(u.Id, u.Email, u.Name, u.Role, u.Active, Json.Read<JsonElementPreferences>(u.Preferences));
    public static string Email(string? email)
    {
        var value = ApiText.Required(email, 254, "El correo").ToLowerInvariant();
        if (!MailAddress.TryCreate(value, out var parsed) || parsed.Address != value)
            throw new ApiError(400, "Escribe un correo válido.");
        return value;
    }
    public static string Password(string? password)
    {
        if (password is null || password.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(password))
            throw new ApiError(400, "La contraseña debe tener entre 12 y 128 caracteres.");
        return password;
    }
    public static string Role(string? value) => value is Roles.Admin or Roles.Teacher ? value
        : throw new ApiError(400, "Selecciona un rol válido.");
    public async Task<IResult> Start(HttpContext ctx, Account account, CancellationToken ct)
    {
        var refresh = Secret();
        var session = new Session { AccountId = account.Id, RefreshHash = Hash(refresh), Expires = DateTime.UtcNow.AddDays(7) };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);
        return Cookies(ctx, account, session, refresh);
    }
    public async Task<IResult> Refresh(HttpContext ctx, CancellationToken ct)
    {
        var token = ctx.Request.Cookies[RefreshCookie];
        if (token is null || token.Length != 64) throw new ApiError(401, "La sesión ha vencido.");
        var previous = Hash(token);
        var session = await db.Sessions.AsNoTracking().SingleOrDefaultAsync(x => x.RefreshHash == previous &&
            !x.Revoked && x.Expires > DateTime.UtcNow, ct) ?? throw new ApiError(401, "La sesión ha vencido.");
        var account = await db.Accounts.FindAsync([session.AccountId], ct);
        if (account is not { Active: true }) throw new ApiError(401, "La sesión ha vencido.");
        var refresh = Secret();
        var rotated = Hash(refresh);
        var changed = await db.Sessions.Where(x => x.Id == session.Id && x.RefreshHash == previous && !x.Revoked)
            .ExecuteUpdateAsync(x => x.SetProperty(z => z.RefreshHash, rotated), ct);
        if (changed != 1) throw new ApiError(401, "La sesión ya fue renovada.");
        return Cookies(ctx, account, session, refresh);
    }
    public async Task Logout(HttpContext ctx, CancellationToken ct)
    {
        var token = ctx.Request.Cookies[RefreshCookie];
        var allowedId = Guid.TryParse(ctx.User.FindFirstValue("sid"), out var sid) ? sid : Guid.Empty;
        var hash = token?.Length == 64 ? Hash(token) : "";
        await db.Sessions.Where(x => x.Id == allowedId || (hash != "" && x.RefreshHash == hash))
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Revoked, true), ct);
        ctx.Response.Cookies.Delete(SessionCookie, Options("/"));
        ctx.Response.Cookies.Delete(RefreshCookie, Options("/api/auth"));
    }
    private IResult Cookies(HttpContext ctx, Account user, Session session, string refresh)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(settings.AccessMinutes);
        var token = new JwtSecurityToken(Issuer, Audience,
            [new("sub", user.Id.ToString()), new("role", user.Role), new("sid", session.Id.ToString()),
             new("jti", Guid.NewGuid().ToString()), new("iat", new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)],
            now, expires, new(new SymmetricSecurityKey(settings.Key), SecurityAlgorithms.HmacSha256));
        var accessOptions = Options("/");
        accessOptions.Expires = expires;
        var refreshOptions = Options("/api/auth");
        refreshOptions.Expires = DateTime.SpecifyKind(session.Expires, DateTimeKind.Utc);
        ctx.Response.Cookies.Append(SessionCookie, new JwtSecurityTokenHandler().WriteToken(token), accessOptions);
        ctx.Response.Cookies.Append(RefreshCookie, refresh, refreshOptions);
        return Results.Ok(new { user = Public(user), expires });
    }
    private CookieOptions Options(string path) => new()
    {
        HttpOnly = true, Secure = settings.SecureCookies, SameSite = SameSiteMode.Strict, Path = path, IsEssential = true
    };
}
public static class AuthEndpoints
{
    private static readonly Account Dummy = new() { Email = "unlisted@invalid.example" };
    private static readonly string DummyHash = new PasswordHasher<Account>().HashPassword(Dummy, Sessions.Secret());
    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Identidad");
        auth.MapPost("/login", async (HttpContext ctx, LoginInput input, IdentityDb db, Sessions sessions, AuditTrail audit, CancellationToken ct) =>
        {
            var email = input.Email?.Trim().ToLowerInvariant() ?? "";
            var candidate = input.Password ?? "";
            var exists = email.Length <= 254 && candidate.Length <= 128;
            var user = exists ? await db.Accounts.SingleOrDefaultAsync(x => x.Email == email, ct) : null;
            var subject = user ?? new Account { PasswordHash = DummyHash };
            var valid = exists && sessions.Verify(subject, candidate);
            if (user is not { Active: true } || !valid)
            {
                await audit.Record(user?.Id, null, "Inicio de sesión", "Denegado", "Credenciales incorrectas.", ct: ct);
                throw new ApiError(401, "Credenciales incorrectas.");
            }
            await audit.Record(user.Id, null, "Inicio de sesión", "Correcto", "Sesión iniciada.", ct: ct);
            return await sessions.Start(ctx, user, ct);
        }).RequireRateLimiting("login");
        auth.MapPost("/refresh", (HttpContext ctx, Sessions sessions, CancellationToken ct) => sessions.Refresh(ctx, ct))
            .RequireRateLimiting("refresh");
        auth.MapPost("/logout", async (HttpContext ctx, Sessions sessions, AuditTrail audit, CancellationToken ct) =>
        {
            await sessions.Logout(ctx, ct);
            var id = Access.UserId(ctx.User);
            if (id > 0) await audit.Record(id, null, "Cierre de sesión", "Correcto", "Sesión revocada.", ct: ct);
            return Results.NoContent();
        });
        auth.MapPost("/demo", async (HttpContext ctx, IdentityDb db, AuthSettings settings, Sessions sessions, CancellationToken ct) =>
        {
            if (!settings.Demo) throw new ApiError(404, "Ruta no disponible.");
            var user = await db.Accounts.SingleAsync(x => x.Email == "docente@utaia.demo", ct);
            if (!user.Active) throw new ApiError(401, "La cuenta de demostración está deshabilitada.");
            return await sessions.Start(ctx, user, ct);
        }).RequireRateLimiting("login");
        auth.MapGet("/me", async (ClaimsPrincipal user, IdentityDb db, CancellationToken ct) =>
            Sessions.Public((await db.Accounts.FindAsync([Access.UserId(user)], ct))!)).RequireAuthorization();
        auth.MapPut("/preferencias", async (ClaimsPrincipal user, JsonElementPreferences prefs, IdentityDb db, CancellationToken ct) =>
        {
            var account = (await db.Accounts.FindAsync([Access.UserId(user)], ct))!;
            if (prefs.Density is not ("normal" or "compacta")) throw new ApiError(400, "Selecciona una densidad válida.");
            account.Preferences = Json.Write(prefs);
            await db.SaveChangesAsync(ct);
            return Sessions.Public(account);
        }).RequireAuthorization();
        auth.MapPut("/contrasena", async (HttpContext ctx, PasswordInput input, IdentityDb db, Sessions sessions, CancellationToken ct) =>
        {
            var account = (await db.Accounts.FindAsync([Access.UserId(ctx.User)], ct))!;
            if (input.Current is null || input.Current.Length > 128 || !sessions.Verify(account, input.Current))
                throw new ApiError(400, "La contraseña actual es incorrecta.");
            account.PasswordHash = sessions.Protect(account, Sessions.Password(input.New));
            await db.SaveChangesAsync(ct);
            await db.Sessions.Where(x => x.AccountId == account.Id).ExecuteUpdateAsync(
                x => x.SetProperty(z => z.Revoked, true), ct);
            await sessions.Logout(ctx, ct);
            return Results.NoContent();
        }).RequireAuthorization().RequireRateLimiting("login");
    }

    public static void MapUsers(this RouteGroupBuilder api)
    {
        var admin = api.MapGroup("/usuarios").WithTags("Usuarios").RequireAuthorization(Roles.Admin);
        admin.MapGet("", async (string? q, int? page, int? size, IdentityDb db, CancellationToken ct) =>
        {
            var filter = ApiText.Optional(q, 120, "La búsqueda").ToLowerInvariant();
            var (p, n) = ApiText.Paging(page, size);
            var query = db.Accounts.AsNoTracking().Where(x => x.Email.Contains(filter) || x.Name.ToLower().Contains(filter));
            var total = await query.CountAsync(ct);
            var users = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((p - 1) * n).Take(n).ToListAsync(ct);
            return new { items = users.Select(Sessions.Public), total, page = p, size = n };
        });
        admin.MapPost("", async (UserInput body, IdentityDb db, Sessions sessions, AuditTrail audit, ClaimsPrincipal actor, CancellationToken ct) =>
        {
            var account = new Account { Email = Sessions.Email(body.Email), Name = ApiText.Required(body.Name,120,"El nombre"),
                Role = Sessions.Role(body.Role), Active = body.Active ?? true };
            account.PasswordHash = sessions.Protect(account, Sessions.Password(body.Password));
            if (await db.Accounts.AnyAsync(x => x.Email == account.Email, ct))
                throw new ApiError(409, "Ya existe un usuario con ese correo.");
            db.Accounts.Add(account);
            await db.SaveChangesAsync(ct);
            await audit.Record(Access.UserId(actor), null, "Usuarios", "Correcto", $"Usuario creado #{account.Id}.", ct: ct);
            return Results.Created($"/api/usuarios/{account.Id}", Sessions.Public(account));
        });
        admin.MapPut("/{id:int}", async (int id, UserInput body, ClaimsPrincipal actor, IdentityDb db, Sessions sessions, AuditTrail audit, CancellationToken ct) =>
        {
            var account = await db.Accounts.FindAsync([id], ct) ?? throw new ApiError(404, "Usuario no disponible.");
            var role = body.Role is null ? account.Role : Sessions.Role(body.Role);
            var active = body.Active ?? account.Active;
            if (id == Access.UserId(actor) && (role != Roles.Admin || !active))
                throw new ApiError(400, "Tu cuenta debe conservar el acceso administrativo.");
            var revoke = account.Role != role || active != account.Active || !string.IsNullOrEmpty(body.Password);
            account.Active = active;
            account.Role = role;
            if (body.Name is not null) account.Name = ApiText.Required(body.Name, 120, "El nombre");
            if (!string.IsNullOrEmpty(body.Password)) account.PasswordHash = sessions.Protect(account, Sessions.Password(body.Password));
            await db.SaveChangesAsync(ct);
            if (revoke) await db.Sessions.Where(x => x.AccountId == id).ExecuteUpdateAsync(x => x.SetProperty(z => z.Revoked, true), ct);
            await audit.Record(Access.UserId(actor), null, "Usuarios", "Correcto", $"Usuario actualizado #{id}.", ct: ct);
            return Sessions.Public(account);
        });
        admin.MapGet("/{id:int}/asignaciones", async (int id, AcademicDb db, CancellationToken ct) =>
            await db.Assignments.Where(x => x.AccountId == id).Select(x => x.CourseId).ToArrayAsync(ct));
        admin.MapPut("/{id:int}/asignaciones/{courseId:int}", async (int id, int courseId, ClaimsPrincipal actor, IdentityDb identity, AcademicDb db, AuditTrail audit, CancellationToken ct) =>
        {
            var person = await identity.Accounts.FindAsync([id], ct);
            if (person is not { Role: Roles.Teacher, Active: true }) throw new ApiError(400, "Selecciona un docente activo.");
            if (!await db.Courses.AnyAsync(x => x.Id == courseId, ct)) throw new ApiError(404, "Curso no disponible.");
            if (!await db.Assignments.AnyAsync(x => x.CourseId == courseId && x.AccountId == id, ct))
            {
                db.Assignments.Add(new() { CourseId = courseId, AccountId = id });
                await db.SaveChangesAsync(ct);
                await audit.Record(Access.UserId(actor), courseId, "Permisos", "Correcto", $"Asignación a usuario #{id}.", ct: ct);
            }
            return Results.NoContent();
        });
        admin.MapDelete("/{id:int}/asignaciones/{courseId:int}", async (int id, int courseId, ClaimsPrincipal actor, AcademicDb db, AuditTrail audit, CancellationToken ct) =>
        {
            await db.Assignments.Where(x => x.CourseId == courseId && x.AccountId == id).ExecuteDeleteAsync(ct);
            await audit.Record(Access.UserId(actor), courseId, "Permisos", "Correcto", $"Retiro a usuario #{id}.", ct: ct);
            return Results.NoContent();
        });
    }
}
