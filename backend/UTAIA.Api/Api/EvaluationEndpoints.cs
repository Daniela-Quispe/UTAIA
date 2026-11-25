using System.Security.Claims;
using Utaia.Application;
using Microsoft.EntityFrameworkCore;

namespace Utaia.Api;

public static class EvaluationEndpoints
{
    public static void MapEvaluation(this RouteGroupBuilder api)
    {
        var group=api.MapGroup("/cursos/{id:int}/evaluacion").RequireAuthorization().WithTags("Evaluación por parciales");
        group.MapGet("",async (int id,int? studentId,int? part,string? component,string? state,decimal? target,decimal? below,
            ClaimsPrincipal user,Access access,Analytics analytics,CancellationToken ct) =>
        {
            if (part is <1 or >2 || component is not (null or "ACD" or "APE" or "AA") || target is <0 or >10 || below is <0 or >10)
                throw new ApiError(400,"Revisa los filtros de evaluación y los valores en la escala de 0 a 10.");
            var course=await access.Course(user,id,ct);
            if(studentId.HasValue) await access.Student(id,studentId.Value,ct);
            var data=await analytics.Load(course,ct);
            var scores=data.Students.ToDictionary(s=>s.Id,s=>Evaluation.Individual(data,s));
            var evaluations=Evaluation.Group(data,target,scores);
            var groupRows=studentId.HasValue?evaluations.Where(s=>s.Id==studentId).ToArray():evaluations;
            if(below.HasValue) groupRows=groupRows.Where(s=>s.Final < below.Value).ToArray();
            var details=studentId.HasValue?scores.GetValueOrDefault(studentId.Value):null;
            if(details!=null)
                details=details with { Parts=details.Parts.Where(p=>part==null||p.Number==part).Select(p=>p with
                {
                    Components=p.Components.Where(c=>component==null||c.Code==component).Select(c=>c with
                    {
                        Items=c.Items.Where(i=>state==null||i.State==state).ToArray()
                    }).ToArray()
                }).ToArray() };

            var map=data.Evaluation.SelectMany(p=>p.Components.SelectMany(c=>c.Items.Select(i=>(p.Number,c.Code,i.Key))))
                .GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>g.First());
            var keys=data.Ordinary.ToDictionary(a=>a.Id);
            var activityResults=Analytics.Group(data,0,1).Select(a=>
            {
                var item=keys[a.Id];
                var node=map.GetValueOrDefault(item.RemoteKey);
                return new { a.Id,a.Name,a.Type,a.Average,a.GradeCount,a.Pending,a.Ungraded,a.Date,a.ScoreMax,
                    part=node.Number==0?(int?)null:node.Number,component=node.Code, moodleLink=Analytics.ActivityLink(course,item) };
            }).Where(a=>(part==null||a.part==part)&&(component==null||a.component==component)).ToArray();
            var components=scores.Values.OfType<EvaluationScore>().SelectMany(s=>s.Parts.SelectMany(p=>p.Components
                .Select(c=>(p.Number,c.Code,c.Max,c.Score)))).GroupBy(c=>(c.Number,c.Code,c.Max)).Select(g=>new {
                    part=g.Key.Number,code=g.Key.Code,max=g.Key.Max,average=Mean(g.Select(x=>x.Score)),count=g.Count(x=>x.Score.HasValue)
                });
            var groupAverage= new {first=Mean(evaluations.Select(s=>s.First)),second=Mean(evaluations.Select(s=>s.Second)),
                final=Mean(evaluations.Select(s=>s.Final)),change=Mean(evaluations.Select(s=>s.Change)),
                firstCount=evaluations.Count(s=>s.First.HasValue),secondCount=evaluations.Count(s=>s.Second.HasValue),
                finalCount=evaluations.Count(s=>s.Final.HasValue),students=evaluations.Length,components };
            return new { structured=data.Evaluation.Length>0, group=groupAverage, details, students=groupRows, activities=activityResults,
                ranked=groupRows.Where(s=>s.Final.HasValue).OrderBy(s=>s.Final).ThenBy(s=>s.Name),
                improved=groupRows.Where(s=>s.Change.HasValue).OrderByDescending(s=>s.Change).ThenBy(s=>s.Name),
                data=data.Notice,course=new {course.Id,course.Name,course.Period},target,below };
        });
        group.MapGet("/comparar",async (int id,string? student,string? against,string? otherCourse,
            ClaimsPrincipal user,Access access,Analytics analytics,CancellationToken ct) =>
        {
            var course=await access.Course(user,id,ct);
            var primary=await analytics.Load(course,ct);
            if(!string.IsNullOrWhiteSpace(otherCourse))
            {
                var search=ApiText.Required(otherCourse,100,"El curso").ToLowerInvariant();
                var matches=await access.Courses(user).AsNoTracking().Where(c=>c.Id!=id &&
                    (c.Name.ToLower().Contains(search)||c.Code.ToLower()==search)).OrderBy(c=>c.Name).Take(8).ToArrayAsync(ct);
                if(matches.Length!=1)
                    return Results.Ok(new { candidates=matches.Select(x=>new { x.Name,x.Code,x.Period }), data=primary.Notice });
                var second=await analytics.Load(matches[0],ct);
                return Results.Ok(new {kind="courses",items=new[]{CourseRow(primary),CourseRow(second)},data=primary.Notice,
                    otherData=second.Notice});
            }
            var first=ApiText.Required(student,100,"El primer estudiante");
            var next=ApiText.Required(against,100,"El segundo estudiante");
            var left=primary.Students.Where(s=>s.Name.Contains(first,StringComparison.OrdinalIgnoreCase)).Take(8).ToArray();
            var right=primary.Students.Where(s=>s.Name.Contains(next,StringComparison.OrdinalIgnoreCase)).Take(8).ToArray();
            if (left.Length!=1||right.Length!=1||left[0].Id==right[0].Id)
                return Results.Ok(new {candidates=left.Concat(right).Select(s=>s.Name).Distinct(),data=primary.Notice});
            var results=Evaluation.Group(primary);
            return Results.Ok(new {kind="students",items=new[] {
                results.Single(s=>s.Id==left[0].Id),results.Single(s=>s.Id==right[0].Id)},data=primary.Notice});
        });
    }
    private static object CourseRow(CourseData data)
    {
        var results=Evaluation.Group(data);
        return new {data.Course.Name,data.Course.Code,data.Course.Period,students=data.Students.Length,
            first=Mean(results.Select(s=>s.First)),second=Mean(results.Select(s=>s.Second)),final=Mean(results.Select(s=>s.Final))};
    }
    private static decimal? Mean(IEnumerable<decimal?> values)
    {
        var available=values.OfType<decimal>().ToArray();
        return available.Length==0?null:Analytics.Round(available.Average());
    }
}
