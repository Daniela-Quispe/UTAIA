using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Utaia.Infrastructure;
using Utaia.Domain;

namespace Utaia.Application;

public sealed record StudyOptions(string Kind="plan",int Days=7,int Minutes=30,string Instructions="",string? Component=null)
{
    public StudyOptions Validated()
    {
        if(Kind is not ("plan" or "analysis") || Days is not (3 or 5 or 7 or 14) || Minutes is <10 or >120 ||
            Component is not (null or "ACD" or "APE" or "AA"))
            throw new ApiError(400,"Elige una duración, dedicación o componente válido.");
        return this with {Instructions=ApiText.Optional(Instructions,600,"Las instrucciones")};
    }
}
public sealed record StudyEvidenceItem(string Id,string Activity,string Observation,string? Component,int? Part,
    decimal? Grade,decimal? Max,decimal? Normalized,string? Description,string? Url,DateTime? Date,string Status);
public sealed record StudyExercise(string Activity,string Action,string Exercise,string Objective,string Indicator,string[] Evidence);
public sealed record StudyDay(int Day,int Minutes,string Objective,string Activity,string Check,string[] Evidence);
public sealed record StudyText(string Diagnosis,string[] Strengths,string[] Difficulties,string[] Topics,string[] Objectives,
    string[] Strategies,string[] Outcomes,string[] FollowUp,StudyExercise[] Recommendations,StudyDay[] Schedule,string? Limitation);
public sealed record StudyProposal(int StudentId,StudyOptions Options,StudyText Text,StudyEvidenceItem[] Evidence,AcademicNotice Source,bool ModelApplied);
public sealed record StudyDocument(string Course,string Period,string Student,string Teacher,StudyProposal Proposal);

public static class StudyEvidence
{
    public static async Task<object> Build(Course course,Analytics analytics,AlertsDb alerts,int[] ids,string? person,
        int? lowest,string? component,decimal threshold,CancellationToken ct)
    {
        var data=await analytics.Load(course,ct,ids.Length==1?ids[0]:null);
        var scores=data.Students.ToDictionary(s=>s.Id,s=>Evaluation.Individual(data,s));
        var totals=Evaluation.Group(data,scores:scores).ToDictionary(s=>s.Id);
        var roster=data.Students.Where(s=>s.Active&&(ids.Length==0||ids.Contains(s.Id))).ToArray();
        if(!string.IsNullOrWhiteSpace(person))
        {
            const CompareOptions mode=CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace;
            var query=ApiText.Required(person,100,"El nombre");
            var compare=CultureInfo.InvariantCulture.CompareInfo;
            var exact=roster.Where(s=>compare.Compare(s.Name,query,mode)==0).ToArray();
            roster=exact.Length>0?exact:roster.Where(s=>compare.IndexOf(s.Name,query,mode)>=0).ToArray();
            if(roster.Length!=1)return new {code=roster.Length==0?"student_missing":"student_ambiguous",candidates=roster.Select(s=>s.Name)};
        }
        else if(lowest is int n)
            roster=roster.Where(s=>totals[s.Id].Final.HasValue).OrderBy(s=>totals[s.Id].Final).ThenBy(s=>s.Name).Take(n).ToArray();
        else if(ids.Length==0)return new {code="student_required"};
        if(roster.Length==0)return new {code="student_missing"};

        var selected=roster.Select(s=>s.Id).ToArray();
        var signals=(await alerts.Alerts.AsNoTracking().Where(a=>a.CourseId==course.Id&&selected.Contains(a.StudentId)&&a.State=="Vigente")
            .OrderByDescending(a=>a.Date).ToArrayAsync(ct)).ToLookup(a=>a.StudentId);
        var locations=data.Evaluation.SelectMany(p=>p.Components.SelectMany(c=>c.Items.Select(i=>(i.Key,p.Number,c.Code))))
            .GroupBy(x=>x.Key).ToDictionary(g=>g.Key,g=>g.First());
        var profiles=roster.Select(student=>
        {
            var timeline=Analytics.Timeline(data,student).ToDictionary(a=>a.Id);
            var candidates=data.Ordinary.Select(a=>
            {
                var place=locations.GetValueOrDefault(a.RemoteKey);
                var date=timeline[a.Id].Date;
                var state=timeline[a.Id].State;
                var normalized=Analytics.Normalize(a,timeline[a.Id].Grade);
                var observation=normalized.HasValue?(normalized<threshold?"Calificación bajo el umbral del curso":"Calificación registrada"):state;
                if(state=="Sin entrega"&&a.Due<DateTime.UtcNow)observation="Entrega vencida sin registro";
                return new StudyEvidenceItem("A"+a.Id,a.Name,observation,place.Code,place.Number==0?null:place.Number,
                    timeline[a.Id].Grade,a.Max,normalized.HasValue?Analytics.Round(normalized.Value):null,
                    a.Description.Length>0?a.Description:null,Analytics.ActivityLink(course,a),date,state);
            }).Where(a=>component==null||component==a.Component).ToArray();
            var graded=candidates.Where(a=>a.Normalized.HasValue).OrderBy(a=>a.Normalized).ThenBy(a=>a.Activity).ToArray();
            var issues=candidates.Where(a=>a.Observation=="Entrega vencida sin registro"||a.Status=="Pendiente de calificar")
                .OrderBy(a=>a.Status=="Sin entrega"?0:1).ThenBy(a=>a.Date).Take(3);
            var focus=issues.Concat(graded.Where(a=>a.Normalized<threshold).Take(3)).DistinctBy(a=>a.Id).Take(4).ToArray();
            var strengths=graded.Reverse().Where(a=>a.Normalized>=threshold).Take(2).ToArray();
            var subjects=focus.SelectMany(e=>Keywords(e.Activity+" "+(e.Description??""))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var resources=data.Ordinary.Where(a=>a.Type is "page" or "resource" or "book" or "url")
                .Select(a=>(Item:a,Matches:Keywords(a.Name).Count(subjects.Contains)))
                .Where(x=>x.Matches>=2).OrderByDescending(x=>x.Matches).ThenBy(x=>x.Item.Id).Take(2)
                .Select(x=>new StudyEvidenceItem("R"+x.Item.Id,x.Item.Name,"Recurso del curso con términos coincidentes",null,null,null,null,null,
                    x.Item.Description.Length>0?x.Item.Description:null,Analytics.ActivityLink(course,x.Item),null,"Recurso de Moodle")).ToArray();
            var nearby=signals[student.Id].Where(a=>component==null||a.ActivityId.HasValue&&candidates.Any(c=>c.Id=="A"+a.ActivityId))
                .Take(3).Select(a=>new StudyEvidenceItem("L"+a.Id.ToString("N")[..12],a.Activity,
                    $"{a.Indicator} · {a.Observed:0.##} {AlertEngine.RuleKinds.First(r=>r.Kind==a.Kind).Unit}",
                    null,null,null,null,null,null,null,a.EvidenceDate??a.Date,"Alerta vigente")).ToArray();
            var summary=totals[student.Id];
            var reference=new StudyEvidenceItem("S"+student.Id,student.Name,
                $"Registro individual · {summary.Pending} pendientes · {summary.Late} atrasadas",null,null,null,null,null,null,null,
                data.Notice.Synced,"Resumen académico");
            return new {student.Id,student.Name,summary,focus,strengths,alerts=nearby,reference,resources,hasGrades=graded.Length>0};
        });
        return new {course=new {course.Id,course.Name,course.Period},profiles,data=data.Notice};
    }

    private static IEnumerable<string> Keywords(string value) =>
        Regex.Matches(value,@"\p{L}{5,}").Select(m=>m.Value)
            .Where(x=>x.ToLowerInvariant() is not ("actividad" or "evaluación" or "ficticia" or "docente" or "laboratorio" or "moodle"))
            .Distinct(StringComparer.OrdinalIgnoreCase);
}

public static class StudyValidation
{
    public static StudyProposal[] Proposals(JsonElement response)
    {
        try
        {
            var value=response.Prop("studyProposals");
            if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()==0)return [];
            var proposals=Json.Read<StudyProposal[]>(value.GetRawText())??[];
            if(proposals.Length is <1 or >5 || proposals.Select(p=>p.StudentId).Distinct().Count()!=proposals.Length)
                throw new ApiError(422,"Revisa el alcance de las propuestas.");
            foreach(var proposal in proposals)
            {
                proposal.Options.Validated();
                if(proposal.StudentId<1 || proposal.Evidence.Length is <1 or >12 || proposal.Evidence.Any(e=>e.Id.Length is <1 or >30))
                    throw new ApiError(422,"La propuesta carece de evidencias válidas.");
                Text(proposal.Text,proposal.Options,proposal.Evidence);
            }
            return proposals;
        }
        catch(Exception ex) when(ex is JsonException or NullReferenceException)
        { throw new ApiError(422,"El asistente devolvió una propuesta incompleta. Intenta regenerarla."); }
    }

    public static StudyText Text(StudyText? value,StudyOptions options,StudyEvidenceItem[] evidence)
    {
        if(value==null)throw new ApiError(400,"Completa el contenido de la propuesta.");
        var ids=evidence.Select(x=>x.Id).ToHashSet();
        void Cite(string[]? references)
        {
            if(references==null||references.Length is <1 or >4||references.Any(id=>!ids.Contains(id)))
                throw new ApiError(400,"La propuesta debe citar sus evidencias de origen.");
        }
        ApiText.Required(value.Diagnosis,1000,"El diagnóstico");
        Lists(value.Strengths,value.Difficulties,value.Topics,value.Objectives,value.Strategies,value.Outcomes,value.FollowUp);
        ApiText.Optional(value.Limitation,1000,"La limitación");
        if(value.Recommendations==null||value.Recommendations.Length is <1 or >5)
            throw new ApiError(400,"Incluye de una a cinco recomendaciones.");
        foreach(var r in value.Recommendations)
        {
            if(r==null)throw new ApiError(400,"Completa las recomendaciones.");
            ApiText.Required(r.Activity,250,"La actividad");
            Lists([r.Action,r.Exercise,r.Objective,r.Indicator]);
            Cite(r.Evidence);
        }
        var count=options.Kind=="plan"?options.Days:0;
        if(value.Schedule==null||value.Schedule.Length!=count)throw new ApiError(400,"Completa el cronograma previsto.");
        for(var i=0;i<count;i++)
        {
            var d=value.Schedule[i];
            if(d==null||d.Day!=i+1||d.Minutes is <10 or >120)throw new ApiError(400,"Revisa los días y tiempos del cronograma.");
            Lists([d.Objective,d.Activity,d.Check]);
            Cite(d.Evidence);
        }
        return value;
    }

    private static void Lists(params string[][] lists)
    {
        foreach(var lines in lists)
        {
            if(lines==null||lines.Length>12)throw new ApiError(400,"Revisa las secciones del plan.");
            foreach(var line in lines)ApiText.Required(line,650,"El contenido");
        }
    }
}
