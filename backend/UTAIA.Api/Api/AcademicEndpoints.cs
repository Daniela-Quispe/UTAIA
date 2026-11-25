using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record AnalysisInput(decimal LowThreshold, int MinimumGrades);
public sealed record PeriodInput(string? Period);
public static class AcademicEndpoints
{
    public static object CourseDto(Course course, int? students = null) => new
    {
        course.Id, course.Name, course.Code, course.Category, course.Period, course.Starts, course.Ends, course.Demo,
        course.Synced, course.LastAttempt, course.Partial, students,
        moodleLink = course.MoodleBase.Length == 0 ? null : $"{course.MoodleBase}/course/view.php?id={course.MoodleId}"
    };
    public static async Task<AnalysisSettings> GroupSettings(AcademicDb db, int id, CancellationToken ct) =>
        await db.Analysis.FindAsync([id],ct) ?? new AnalysisSettings { CourseId = id };

    public static void MapAcademic(this RouteGroupBuilder api)
    {
        var courses = api.MapGroup("/cursos").WithTags("Académico").RequireAuthorization();
        courses.MapGet("", async (ClaimsPrincipal user, Access access, AcademicDb db, string? q, string? period,
            string? sort, int? page, int? size, CancellationToken ct) =>
        {
            var search = ApiText.Optional(q,120,"La búsqueda").ToLowerInvariant();
            var (p,n) = ApiText.Paging(page,size);
            var all = access.Courses(user).AsNoTracking();
            var periods = await all.Where(x => x.Period != "").Select(x=>x.Period).Distinct().OrderBy(x=>x).ToArrayAsync(ct);
            var filter = all.Where(x => (period == null || x.Period == period) && (x.Name.ToLower().Contains(search) || x.Code.ToLower().Contains(search)));
            var total = await filter.CountAsync(ct);
            var ordered = sort == "nombre" ? filter.OrderBy(x => x.Name).ThenBy(x=>x.Id) : filter.OrderByDescending(x=>x.Starts).ThenBy(x=>x.Id);
            var rows = await ordered.Skip((p-1)*n).Take(n).Select(x => new { Course=x, Students=db.Enrollments.Count(e=>e.CourseId==x.Id && e.Active) }).ToArrayAsync(ct);
            return new { items=rows.Select(x=>CourseDto(x.Course,x.Students)), total, page=p, size=n, periods };
        });
        courses.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, Access access, AcademicDb db, CancellationToken ct) =>
            CourseDto(await access.Course(user,id,ct), await db.Enrollments.CountAsync(x=>x.CourseId==id && x.Active,ct)));
        courses.MapPatch("/{id:int}/periodo", async (int id, PeriodInput body, ClaimsPrincipal user, Access access, AcademicDb db, CancellationToken ct) =>
        {
            var course = await access.Course(user,id,ct);
            course.Period = ApiText.Optional(body.Period,120,"El período");
            await db.SaveChangesAsync(ct);
            return CourseDto(course);
        }).RequireAuthorization(Roles.Admin);
        courses.MapGet("/{id:int}/estudiantes", async (int id, ClaimsPrincipal user, Access access, AcademicDb db,
            string? q,string? state, int? page,int? size,CancellationToken ct) =>
        {
            await access.Course(user,id,ct);
            var search = ApiText.Optional(q,120,"La búsqueda").ToLowerInvariant();
            var (p,n)=ApiText.Paging(page,size);
            var query=db.Enrollments.AsNoTracking().Include(x=>x.Student).Where(x=>x.CourseId==id &&
                (state == "activa" ? x.Active : state != "inactiva" || !x.Active) &&
                (x.Student.Name.ToLower().Contains(search) || x.Student.AcademicCode.ToLower().Contains(search)));
            var count=await query.CountAsync(ct);
            var rows=await query.OrderBy(x=>x.Student.Name).ThenBy(x=>x.StudentId).Skip((p-1)*n).Take(n).ToArrayAsync(ct);
            return new { items=rows.Select(Analytics.Public), total=count, page=p, size=n };
        });
        courses.MapGet("/{id:int}/estudiantes/{studentId:int}/seguimiento", async (int id,int studentId, ClaimsPrincipal user, Access access,
            Analytics analytics, AlertsDb alerts, AcademicDb db, CancellationToken ct) =>
        {
            var course=await access.Course(user,id,ct);
            var enrollment=await access.Student(id,studentId,ct);
            var data=await analytics.Load(course,ct,studentId);
            var student=data.Students.Single();
            var activities=Analytics.Timeline(data,student);
            var official=data.Activities.Where(a=>a.OfficialTotal).Select(a=>new { grade=data.Record(a,student)?.Grade,max=a.Max }).FirstOrDefault();
            var signals=await alerts.Alerts.AsNoTracking().Where(a=>a.CourseId==id && a.StudentId==studentId).OrderByDescending(x=>x.Date).Take(20).ToArrayAsync(ct);
            var recs=await db.Recommendations.AsNoTracking().Where(r=>r.CourseId==id && r.StudentId==studentId)
                .OrderByDescending(x=>x.Date).Take(10).ToArrayAsync(ct);
            var avg=Analytics.Average(data,student);
            var points=data.Ordinary.Select(a => (A:a, R:data.Record(a,student)))
                .Where(x=>Analytics.Normalize(x.A,x.R?.Grade).HasValue && (x.R?.GradedAt ?? x.A.Evaluated ?? x.A.Due).HasValue)
                .Select(x=>new TrendPoint((x.R?.GradedAt ?? x.A.Evaluated ?? x.A.Due)!.Value,
                    Analytics.Round(Analytics.Normalize(x.A,x.R?.Grade)!.Value),1,x.A.Name)).OrderBy(x=>x.Date);
            var evaluation=Evaluation.Individual(data,student);
            var summary=Evaluation.Group(data,scores:new Dictionary<int,EvaluationScore?> { [student.Id]=evaluation }).Single();
            return new { student, course=CourseDto(course), average=avg.HasValue ? Analytics.Round(avg.Value):(decimal?)null, scale=10,
                official, evaluation, summary.Progress, summary.Pending, summary.Late, activities, trend=points,
                states=activities.GroupBy(a=>a.State).ToDictionary(x=>x.Key,x=>x.Count()),
                alerts=signals.Select(a=>WorkflowEndpoints.PublicAlert(a,student.Name)), recommendations=recs.Select(WorkflowEndpoints.PublicRecommendation),
                data=data.Notice, moodleLink=course.MoodleBase=="" ? null : $"{course.MoodleBase}/user/view.php?id={enrollment.Student.MoodleId}&course={course.MoodleId}" };
        });
        courses.MapGet("/{id:int}/indicadores", async (int id, ClaimsPrincipal user, Access access, Analytics analytics, AlertsDb alerts, CancellationToken ct) =>
        {
            var data=await analytics.Load(await access.Course(user,id,ct),ct);
            return Analytics.Metrics(data,await alerts.Alerts.CountAsync(x=>x.CourseId==id && x.State=="Vigente",ct));
        });
        courses.MapGet("/{id:int}/analisis-grupal", async (int id, ClaimsPrincipal user, Access access, AcademicDb db, Analytics analytics,
            DateTime? from,DateTime? to,CancellationToken ct) =>
        {
            if (from>to) throw new ApiError(400,"La fecha inicial debe ser anterior a la fecha final.");
            var context=await analytics.Load(await access.Course(user,id,ct),ct);
            var s=await GroupSettings(db,id,ct);
            var rows=Analytics.Group(context,s.LowThreshold,s.MinimumGrades,ApiText.Date(from),ApiText.Date(to));
            var ids=rows.Select(x=>x.Id).ToHashSet();
            var trend=Analytics.Trend(context,context.Ordinary.Where(x=>ids.Contains(x.Id)));
            return new { items=rows, trend, scale=10, s.LowThreshold, s.MinimumGrades,
                data=context.Notice, distribution=Analytics.Metrics(context,0).Distribution, students=context.Students.Length,
                heatmap=rows.Take(25).Select(a=> new { a.Id, a.Name, a.Average, coverage=context.Students.Length==0?0:100*a.GradeCount/context.Students.Length,
                    completion=a.CompletionCount==0?(int?)null:100*a.Complete/a.CompletionCount }) };
        });
        courses.MapPut("/{id:int}/analisis-grupal/parametros", async (int id, AnalysisInput body, ClaimsPrincipal user, Access access, AcademicDb db,CancellationToken ct) =>
        {
            await access.Course(user,id,ct);
            if (body.LowThreshold is < 0 or > 10 || body.MinimumGrades is < 1 or > 1000) throw new ApiError(400,"Revisa el umbral y la cobertura mínima.");
            var s=await db.Analysis.FindAsync([id],ct);
            if (s==null){s=new AnalysisSettings { CourseId=id }; db.Analysis.Add(s);}
            s.LowThreshold=body.LowThreshold; s.MinimumGrades=body.MinimumGrades;
            await db.SaveChangesAsync(ct);
            return s;
        });
        courses.MapGet("/{id:int}/comparacion", async (int id,int other,ClaimsPrincipal user, Access access, Analytics analytics, CancellationToken ct) =>
        {
            var left=await access.Course(user,id,ct); var right=await access.Course(user,other,ct);
            if (left.Id==right.Id || left.Period=="" || right.Period=="" || left.Period==right.Period ||
                left.Demo!=right.Demo || !left.Code.Equals(right.Code,StringComparison.OrdinalIgnoreCase) || left.Code=="")
                throw new ApiError(422,"Selecciona períodos distintos del mismo curso y origen.");
            var l=await analytics.Load(left,ct); var r=await analytics.Load(right,ct);
            return new { first=new { course=CourseDto(left), metric=Analytics.Metrics(l,0) },
                second=new { course=CourseDto(right), metric=Analytics.Metrics(r,0) } };
        });
        courses.MapGet("/{id:int}/actividades", async (int id,ClaimsPrincipal user,Access access,Analytics analytics,string? q,string? type,CancellationToken ct) =>
        {
            var data=await analytics.Load(await access.Course(user,id,ct),ct);
            var search=ApiText.Optional(q,120,"La búsqueda");
            var rows=Analytics.Group(data,0,1).ToDictionary(a=>a.Id);
            return new { data=data.Notice, items=data.Ordinary.Where(x=>x.Name.Contains(search,StringComparison.OrdinalIgnoreCase) && (type==null||x.Type==type))
                .Select(a=>new { a.Id,a.Name,a.Type,a.Due,a.TrackCompletion,a.ScaleType,a.Max,a.Min, stats=rows[a.Id],moodleLink=Analytics.ActivityLink(data.Course,a) }) };
        });
        courses.MapGet("/{id:int}/calificaciones", async (int id,ClaimsPrincipal user,Access access,Analytics analytics,
            int? studentId,int? activityId,int? page,int? size,CancellationToken ct) =>
        {
            var course=await access.Course(user,id,ct);
            if(studentId.HasValue) await access.Student(id,studentId.Value,ct);
            var data=await analytics.Load(course,ct,studentId);
            var (p,n)=ApiText.Paging(page,size);
            var rows=GradeRows(data,activityId).ToArray();
            return new { items=rows.Skip((p-1)*n).Take(n),total=rows.Length,page=p,size=n, data=data.Notice };
        });
        courses.MapGet("/{id:int}/calificaciones/descarga", async (int id,ClaimsPrincipal user,Access access,Analytics analytics,CancellationToken ct) =>
        {
            var data=await analytics.Load(await access.Course(user,id,ct),ct);
            var content=new StringBuilder("Estudiante;Actividad;Nota;Escala máxima;Estado;Fuente\r\n");
            foreach (var r in GradeRows(data,null))
                content.AppendLine(string.Join(';',new[]{r.Student,r.Activity,r.DisplayGrade.Length>0?r.DisplayGrade:r.Grade?.ToString(CultureInfo.InvariantCulture)??"",
                    r.Max?.ToString(CultureInfo.InvariantCulture)??"",r.State,data.Notice.Source}.Select(Csv)));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(content.ToString())).ToArray(),"text/csv; charset=utf-8",$"UTAIA-calificaciones-{id}.csv");
        });
        api.MapGet("/buscar", async (string? q,ClaimsPrincipal user,Access access,AcademicDb db,CancellationToken ct) =>
        {
            var search=ApiText.Optional(q,120,"La búsqueda").ToLowerInvariant();
            var allowed=access.Courses(user);
            if (search.Length<2) return Results.Ok(new { courses=Array.Empty<object>(), students=Array.Empty<object>() });
            var c=await allowed.Where(x=>x.Name.ToLower().Contains(search)||x.Code.ToLower().Contains(search)).OrderBy(x=>x.Name).Take(6).ToListAsync(ct);
            var s=await db.Enrollments.Where(e=>allowed.Any(x=>x.Id==e.CourseId)&&e.Student.Name.ToLower().Contains(search))
                .OrderBy(x=>x.Student.Name).Take(8).Select(x=>new { id=x.StudentId, x.CourseId, x.Student.Name }).ToArrayAsync(ct);
            return Results.Ok(new { courses=c.Select(x=>CourseDto(x)),students=s });
        }).RequireAuthorization();
    }
    private sealed record GradeRow(int StudentId,string Student,int ActivityId,string Activity,decimal? Grade,string DisplayGrade,decimal? Max,string State,DateTime? Date,bool Official);
    private static IEnumerable<GradeRow> GradeRows(CourseData data,int? activityId) => data.Students.SelectMany(s=>
        data.Activities.Where(a=>(a.Max.HasValue || a.ScaleType=="qualitative")&&(!activityId.HasValue||a.Id==activityId)).Select(a=>
        {
            var record=data.Record(a,s);
            return new GradeRow(s.Id,s.Name,a.Id,a.Name,record?.Grade,record?.DisplayGrade??"",a.Max,Analytics.ActivityState(record),record?.GradedAt,a.OfficialTotal);
        }));
    private static string Csv(string value)
    {
        if(value.Length>0 && ("=+-@\t\r\n".Contains(value[0]))) value="'"+value;
        return "\""+value.Replace("\"","\"\"")+"\"";
    }
}
