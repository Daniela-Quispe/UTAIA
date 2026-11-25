using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed class ApiError(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}
public sealed class Access(AcademicDb academic, AuditTrail audit)
{
    public IQueryable<Course> Courses(ClaimsPrincipal user) => user.IsInRole(Roles.Admin)
        ? academic.Courses : academic.Courses.Where(x => academic.Assignments.Any(a => a.CourseId == x.Id && a.AccountId == UserId(user)));
    public static int UserId(ClaimsPrincipal user) => int.TryParse(user.FindFirstValue("sub"), out var id) ? id : 0;
    public async Task<Course> Course(ClaimsPrincipal user, int id, CancellationToken ct)
    {
        int account = UserId(user);
        if (!user.IsInRole(Roles.Admin) && !await academic.Assignments.AnyAsync(x => x.CourseId == id && x.AccountId == account, ct))
        {
            await audit.Record(account, id, "Acceso", "Denegado", "Curso sin asignación.", ct: ct);
            throw new ApiError(403, "No tienes acceso a este curso.");
        }
        return await academic.Courses.FindAsync([id], ct) ?? throw new ApiError(404, "Curso no disponible.");
    }
    public async Task<Enrollment> Student(int course, int student, CancellationToken ct) =>
        await academic.Enrollments.AsNoTracking().Include(x => x.Student)
            .SingleOrDefaultAsync(x => x.CourseId == course && x.StudentId == student, ct)
        ?? throw new ApiError(404, "El estudiante no pertenece a este curso.");
}
public sealed class AuditTrail(AuditDb db)
{
    public async Task Record(int? user, int? course, string type, string result, string detail, long duration = 0, CancellationToken ct = default)
    {
        db.Events.Add(new() { AccountId = user, CourseId = course, Type = type, Result = result,
            Detail = detail.Length <= 300 ? detail : detail[..300], DurationMs = duration });
        await db.SaveChangesAsync(ct);
    }
}
public static class ApiText
{
    public static string Required(string? value, int max, string label)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized) || normalized.Length > max)
            throw new ApiError(400, $"{label} debe contener entre 1 y {max} caracteres.");
        return normalized;
    }
    public static string Optional(string? value, int max, string label) =>
        string.IsNullOrWhiteSpace(value) ? "" : Required(value, max, label);
    public static (int Page, int Size) Paging(int? page, int? size) =>
        (Math.Clamp(page ?? 1, 1, 10000), Math.Clamp(size ?? 20, 1, 100));
    public static DateTime? Date(DateTime? d) => d?.ToUniversalTime();
}
