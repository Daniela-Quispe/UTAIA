using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record MoodleInput(string? Url,string? Token,int? IntervalMinutes);
public sealed record SyncInput(int? CourseId);
public static class MoodleEndpoints
{
    public static object PublicRun(SyncRun row) => new
    {
        row.Id,row.CourseId,row.AccountId,row.Started,row.Finished,row.Status,row.Stage,row.Processed,row.Total,
        row.Created,row.Updated,row.Skipped,row.Students,row.Grades,
        durationMs=row.Finished.HasValue?(long?)(row.Finished.Value-row.Started).TotalMilliseconds:null,
        errors=Json.Read<string[]>(row.Errors)??[]
    };
    public static void MapMoodle(this RouteGroupBuilder api)
    {
        var admin=api.MapGroup("/moodle").RequireAuthorization(Roles.Admin).WithTags("Moodle");
        admin.MapGet("/estado",async (MoodleDb db,MoodleImport import,CancellationToken ct) =>
            import.Public(await db.Settings.FindAsync([1],ct)));
        admin.MapPut("/configuracion",async (MoodleInput input,MoodleImport import,AuditTrail audit,ClaimsPrincipal user,CancellationToken ct) =>
        {
            var cfg=await import.Save(input.Url,input.Token,input.IntervalMinutes,ct);
            await audit.Record(Access.UserId(user),null,"Moodle","Correcto","Configuración de conexión actualizada.",ct:ct);
            return import.Public(cfg);
        });
        admin.MapPost("/verificar",async (MoodleImport import,AuditTrail audit,ClaimsPrincipal user,CancellationToken ct) =>
        {
            var (config,message,valid)=await import.Verify(ct);
            await audit.Record(Access.UserId(user),null,"Moodle",valid?"Correcto":"Error","Prueba de servicio REST.",ct:ct);
            return Results.Json(new { valid,message,state=import.Public(config) },statusCode:valid?200:422);
        });
        admin.MapPost("/sincronizar",async (SyncInput input,ClaimsPrincipal user,AcademicDb academic,MoodleDb db,MoodleImport import,CancellationToken ct) =>
        {
            var settings=await import.Settings(ct);
            if(input.CourseId is { } id && !await academic.Courses.AnyAsync(x=>x.Id==id&&!x.Demo&&x.Origin==settings.Url,ct))
                throw new ApiError(404,"Selecciona un curso de la instancia Moodle activa.");
            await SyncWorker.Queue.WaitAsync(ct);
            try
            {
                if(await db.Runs.AnyAsync(x=>x.Status=="En cola"||x.Status=="En curso",ct)) throw new ApiError(409,"Ya existe una sincronización activa.");
                var run=new SyncRun { CourseId=input.CourseId, AccountId=Access.UserId(user) };
                db.Runs.Add(run);
                await db.SaveChangesAsync(ct);
                return Results.Accepted($"/api/moodle/sincronizaciones/{run.Id}",PublicRun(run));
            }
            finally { SyncWorker.Queue.Release(); }
        });
        admin.MapGet("/sincronizaciones",async (int? page,int? size,MoodleDb db,CancellationToken ct) =>
        {
            var (p,n)=ApiText.Paging(page,size);
            var list=await db.Runs.AsNoTracking().OrderByDescending(x=>x.Started).Skip((p-1)*n).Take(n).ToArrayAsync(ct);
            return new { items=list.Select(PublicRun),total=await db.Runs.CountAsync(ct),page=p,size=n };
        });
        admin.MapGet("/sincronizaciones/{id:guid}",async (Guid id,MoodleDb db,CancellationToken ct) =>
            PublicRun(await db.Runs.FindAsync([id],ct)??throw new ApiError(404,"Sincronización no disponible.")));
    }
    public static void MapMoodlePhoto(this RouteGroupBuilder api)
    {
        api.MapGet("/cursos/{id:int}/estudiantes/{studentId:int}/foto", async (HttpContext ctx,int id,int studentId,Access access,MoodleDb settings,MoodleClient moodle,CancellationToken ct) =>
        {
            var course=await access.Course(ctx.User,id,ct);
            var student=(await access.Student(id,studentId,ct)).Student;
            var config=await settings.Settings.FindAsync([1],ct);
            if (student.PhotoPath=="" || config==null || course.Origin!=config.Url) return Results.NotFound();
            var photo=await moodle.Photo(config,student.PhotoPath,ct);
            if (photo is null) return Results.NotFound();
            ctx.Response.Headers.CacheControl="private, no-store";
            return Results.File(photo.Value.Bytes, photo.Value.Type);
        }).RequireAuthorization().WithTags("Moodle");
    }

}
