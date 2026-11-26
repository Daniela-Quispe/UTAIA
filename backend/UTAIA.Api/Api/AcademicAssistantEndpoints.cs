using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public static class AcademicAssistantEndpoints
{
    private sealed record RankRow(int Id,string Name,decimal? Score,decimal? Max,decimal? OrderScore,int? Position);

    public static void MapAcademicAssistant(this RouteGroupBuilder api)
    {
        api.MapGet("/cursos/{id:int}/evaluacion/evidencias", async (int id,string? view,string? students,string? person,
            int? part,string? component,decimal? below,bool? descending,ClaimsPrincipal user,Access access,
            Analytics analytics,AlertsDb alerts,CancellationToken ct) =>
        {
            if(view is not ("rank" or "profile" or "support" or "actions" or "activities" or "report" or "overview" or "progress" or "compare" or "missing") ||
                part is < 1 or > 2 || component is not (null or "ACD" or "APE" or "AA") || below is <0 or >10)
                throw new ApiError(400,"Los filtros académicos no son válidos.");
            var course=await access.Course(user,id,ct);
            var ids=ParseIds(students);
            foreach(var student in ids) await access.Student(id,student,ct);
            var data=await analytics.Load(course,ct,ids.Length==1?ids[0]:null);
            if(!string.IsNullOrWhiteSpace(person))
            {
                var query=ApiText.Required(person,100,"El nombre");
                var roster=data.Students.Where(s=>ids.Length==0||ids.Contains(s.Id)).ToArray();
                var exact=roster.Where(s=>Match(s.Name,query)).ToArray();
                var candidates=exact.Length>0?exact:roster.Where(s=>CultureInfo.InvariantCulture.CompareInfo.IndexOf(s.Name,query,
                    CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0).ToArray();
                if(candidates.Length!=1)
                    return Results.Ok(new { code=candidates.Length==0?"student_missing":"student_ambiguous",
                        candidates=candidates.Select(s=>s.Name),data=data.Notice });
                ids=[candidates[0].Id];
            }
            if(view=="profile" && ids.Length==0) return Results.Ok(new { code="student_required",data=data.Notice });
            var selected=data.Students.Where(s=>ids.Length==0||ids.Contains(s.Id)).ToArray();
            var selectedIds=selected.Select(s=>s.Id).ToArray();
            var scores=selected.ToDictionary(s=>s.Id,s=>Evaluation.Individual(data,s));
            var summary=Evaluation.Group(data,scores:scores).Where(x=>selectedIds.Contains(x.Id)).ToDictionary(s=>s.Id);
            bool withAlerts=view is "profile" or "support" or "actions" or "report";
            var signals=withAlerts
                ? await alerts.Alerts.AsNoTracking().Where(a=>a.CourseId==id&&a.State=="Vigente"&&selectedIds.Contains(a.StudentId))
                    .OrderByDescending(a=>a.Date).ThenBy(a=>a.Id).ToArrayAsync(ct)
                : [];
            var byStudent=signals.ToLookup(a=>a.StudentId);
            var supportOrder=selected.OrderByDescending(s=>byStudent[s.Id].Count()).ThenByDescending(s=>summary[s.Id].Late)
                .ThenBy(s=>s.Name).Select((s,index)=>(s.Id,index)).ToDictionary(s=>s.Id,s=>s.index);
            var profiles=view is "profile" or "support" or "actions" or "report" or "progress" or "compare" or "missing" ? selected.Select(s=>
            {
                var score=scores[s.Id];
                var choices=score?.Parts.Where(p=>part==null||p.Number==part)
                    .SelectMany(p=>p.Components.Where(c=>(component==null||c.Code==component)&&c.Score.HasValue&&c.Max>0)
                        .Select(c=>new {part=p.Number,c.Code,c.Name,c.Score,c.Max,ratio=c.Score!.Value/c.Max!.Value}))
                    .OrderBy(c=>c.ratio).ThenBy(c=>c.part).ThenBy(c=>c.Code).ToArray();
                var weak=choices?.FirstOrDefault();
                var weakest=weak==null?null:new {weak.part,weak.Code,weak.Name,weak.Score,weak.Max,
                    percentage=Analytics.Round(weak.ratio*100), compared=choices!.Length,
                    tied=choices.Count(c=>c.ratio==weak.ratio)};
                var evidence=byStudent[s.Id].Select(a=>WorkflowEndpoints.PublicAlert(a,s.Name,s.HasPhoto,
                    a.ActivityId is int activity?FindPart(data,activity):null)).ToArray();
                var trend=view=="profile"?Analytics.Timeline(data,s):null;
                var attention=score?.Parts.Where(p=>part==null||p.Number==part).SelectMany(p=>p.Components
                    .Where(c=>component==null||component==c.Code).SelectMany(c=>c.Items.Select(i=>new
                    {
                        part=p.Number,c.Code,i.Id,i.Name,i.Points,i.Contribution,i.Grade,i.Max,i.State,
                        rate=i.Points.HasValue&&i.Contribution is >0?i.Points.Value/i.Contribution.Value:(decimal?)null,i.Due
                    }))).Where(a=>a.rate.HasValue||a.State is "Sin entrega" or "Pendiente de calificar")
                    .OrderBy(a=>a.State=="Sin entrega"?0:a.State=="Pendiente de calificar"?1:2)
                    .ThenBy(a=>a.rate).ThenBy(a=>a.Id).Take(5).ToArray();
                var pendingItems=view=="progress" ? Analytics.Timeline(data,s)
                    .Where(a=>a.Grade==null&&a.Complete!=true&&a.State is "Sin entrega" or "Pendiente de calificar")
                    .Where(a=>part==null||FindLocation(data,a.Id).Part==part)
                    .Where(a=>component==null||FindLocation(data,a.Id).Code==component)
                    .Where(a=>score?.Parts.SelectMany(p=>p.Components).SelectMany(c=>c.Items)
                        .Any(i=>i.Id==a.Id&&i.State=="Todavía no habilitada")!=true)
                    .Select(a=>new {a.Name,a.State,late=a.State=="Sin entrega"&&a.Due<DateTime.UtcNow})
                    .ToArray() : null;
                var publicSummary=pendingItems==null?summary[s.Id]:summary[s.Id] with {Pending=pendingItems.Length,Late=pendingItems.Count(a=>a.late)};
                return new { s.Id,s.Name,score=view=="profile"?score:null, summary=publicSummary, weakest,
                    alerts=evidence,attention,trend,pendingItems,supportRank=supportOrder[s.Id] };
            }).ToArray() : [];
            var rows=selected.Select(s=>
            {
                var scope=scores[s.Id]?.Parts.Where(p=>part==null||p.Number==part).ToArray();
                decimal? value, max;
                if(component!=null)
                {
                    var values=scope?.SelectMany(p=>p.Components.Where(c=>c.Code==component)).ToArray()??[];
                    value=values.Length>0&&values.All(c=>c.Score.HasValue)?values.Sum(c=>c.Score):null;
                    max=values.Length>0&&values.All(c=>c.Max.HasValue)?values.Sum(c=>c.Max):null;
                    if(part==null&&value.HasValue&&max.HasValue){ value/=2; max/=2; }
                }
                else if(part.HasValue){value=scope?.SingleOrDefault()?.Score;max=scope?.SingleOrDefault()?.Max;}
                else {value=scores[s.Id]?.Final??(data.Evaluation.Length==0?Analytics.Average(data,s):null);max=10;}
                return new RankRow(s.Id,s.Name,value.HasValue?Analytics.Round(value.Value):null,max,
                    max>0?value/max:null,null);
            });
            RankRow[] rank=view=="rank"?(descending==true?rows.OrderBy(x=>x.OrderScore==null).ThenByDescending(x=>x.OrderScore):
                rows.OrderBy(x=>x.OrderScore==null).ThenBy(x=>x.OrderScore)).ThenBy(x=>x.Name).ThenBy(x=>x.Id)
                .Select((r,i)=>r with {Position=r.OrderScore.HasValue?i+1:null})
                .Where(r=>!below.HasValue || r.OrderScore*10<below).ToArray():[];
            var activityRows=view is "activities" or "report" && ids.Length==0 ? Analytics.Group(data,0,1)
                .Select(a=>(Result:a,Location:FindLocation(data,a.Id)))
                .Where(a=>(part==null||a.Location.Part==part)&&(component==null||a.Location.Code==component))
                .Select(a=>new {a.Result.Id,a.Result.Name,a.Result.Average,a.Result.GradeCount,a.Result.Pending,
                    a.Result.Ungraded,Part=a.Location.Part,Component=a.Location.Code}).ToArray():[];
            var metrics=view is "report" or "overview" && ids.Length==0?Analytics.Metrics(data,signals.Length):null;
            return Results.Ok(new { course=new {course.Id,course.Name,course.Period},data=data.Notice,structured=data.Evaluation.Length>0,
                selected=selected.Select(s=>new {s.Id,s.Name}), total=selected.Length, rank, profiles, activities=activityRows,metrics,
                averages=view is "report" or "overview" && ids.Length==0?new {first=Mean(summary.Values.Select(x=>x.First)),second=Mean(summary.Values.Select(x=>x.Second)),
                    final=Mean(summary.Values.Select(x=>x.Final))}:null });
        }).WithTags("Evidencias del asistente");
    }

    private static bool Match(string left,string right) => CultureInfo.InvariantCulture.CompareInfo.Compare(left,right,
        CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)==0;
    private static int[] ParseIds(string? input)
    {
        if(input==null)return [];
        var values=input.Split(',');
        if(values.Length>12||values.Any(x=>!int.TryParse(x,out var id)||id<1))
            throw new ApiError(400,"Selecciona hasta doce estudiantes del curso.");
        return values.Select(int.Parse).Distinct().ToArray();
    }
    private static (int? Part,string? Code) FindLocation(CourseData data,int activity)
    {
        var key=data.Activities.FirstOrDefault(a=>a.Id==activity)?.RemoteKey;
        foreach(var part in data.Evaluation)
            foreach(var component in part.Components)
                if(component.Items.Any(i=>i.Key==key))return(part.Number,component.Code);
        return (null,null);
    }
    private static int? FindPart(CourseData data,int activity) => FindLocation(data,activity).Part;
    private static decimal? Mean(IEnumerable<decimal?> values)
    {
        var known=values.OfType<decimal>().ToArray();
        return known.Length==0?null:Analytics.Round(known.Average());
    }
}
