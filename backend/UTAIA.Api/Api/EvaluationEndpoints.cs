using System.Security.Claims;
using Utaia.Application;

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
            var evaluations=Evaluation.Group(data,target);
            var groupRows=studentId.HasValue?evaluations.Where(s=>s.Id==studentId).ToArray():evaluations;
            if(below.HasValue) groupRows=groupRows.Where(s=>s.Final < below.Value).ToArray();
            var selected=studentId.HasValue?data.Students.SingleOrDefault(s=>s.Id==studentId):null;
            var details=selected==null?null:Evaluation.Individual(data,selected);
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
            var keys=data.Ordinary.ToDictionary(a=>a.Id,a=>a.RemoteKey);
            var activityResults=Analytics.Group(data,0,1).Select(a=>
            {
                var node=map.GetValueOrDefault(keys.GetValueOrDefault(a.Id)??"");
                return new { a.Id,a.Name,a.Type,a.Average,a.GradeCount,a.Pending,a.Ungraded,a.Date,a.ScoreMax,
                    part=node.Number==0?(int?)null:node.Number,component=node.Code, moodleLink=Analytics.ActivityLink(course,data.Activities.First(x=>x.Id==a.Id)) };
            }).Where(a=>(part==null||a.part==part)&&(component==null||a.component==component)).ToArray();
            var groupAverage= new {first=Mean(evaluations.Select(s=>s.First)),second=Mean(evaluations.Select(s=>s.Second)),
                final=Mean(evaluations.Select(s=>s.Final)),change=Mean(evaluations.Select(s=>s.Change)),
                firstCount=evaluations.Count(s=>s.First.HasValue),secondCount=evaluations.Count(s=>s.Second.HasValue),
                finalCount=evaluations.Count(s=>s.Final.HasValue),students=evaluations.Length };
            return new { structured=data.Evaluation.Length>0, group=groupAverage, details, students=groupRows, activities=activityResults,
                ranked=groupRows.Where(s=>s.Final.HasValue).OrderBy(s=>s.Final).ThenBy(s=>s.Name),
                improved=groupRows.Where(s=>s.Change.HasValue).OrderByDescending(s=>s.Change).ThenBy(s=>s.Name),
                data=data.Notice,course=new {course.Id,course.Name,course.Period},target,below };
        });
    }
    private static decimal? Mean(IEnumerable<decimal?> values)
    {
        var available=values.OfType<decimal>().ToArray();
        return available.Length==0?null:Analytics.Round(available.Average());
    }
}
