using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Utaia.Infrastructure;
using Utaia.Domain;

namespace Utaia.Application;

public sealed record StudyOptions(string Kind="plan",int Days=7,int Minutes=30,string Instructions="",string? Component=null,bool Group=false)
{
    public static bool ValidDays(int days)=>days is 3 or 5 or 7 or 14 or 21 or 28;
    public StudyOptions Validated()
    {
        if(Kind is not ("plan" or "analysis") || !ValidDays(Days) || Minutes is <10 or >120 ||
            Component is not (null or "ACD" or "APE" or "AA") || Group && Kind!="analysis")
            throw new ApiError(400,"Elige una duración, dedicación o componente válido.");
        return this with {Instructions=ApiText.Optional(Instructions,600,"Las instrucciones")};
    }
}
public sealed record StudyEvidenceItem(string Id,string Activity,string Observation,string? Component,int? Part,
    decimal? Grade,decimal? Max,decimal? Normalized,string? Description,string? Url,DateTime? Date,string Status,
    string? Feedback=null,string? Rubric=null,decimal? Points=null,decimal? Contribution=null,decimal? Gap=null,
    decimal? MissedPoints=null, bool Late=false,DateTime? Due=null,DateTime? SubmittedAt=null,string? Priority=null,
    string? PriorityReason=null,int Rank=0,string[]? Related=null,int? Affected=null,int? Records=null,int? Population=null);
public sealed record StudyIntervention(string Title,string Context,string Problem,string Why,string Strategy,string[] StudentSteps,
    string Teacher,string? ResourceSuggestion,int Minutes,string Expected,string Priority,string PriorityReason,string[] Resources,bool CoverageOnly=false);
public sealed record StudyExercise(string Activity,string Action,string Exercise,string Objective,string Indicator,string[] Evidence,
    StudyIntervention? Intervention=null);
public sealed record StudySession(string Topic,string Instructions,string Product,string Teacher,string[] Resources,string? ResourceSuggestion);
public sealed record StudyDay(int Day,int Minutes,string Objective,string Activity,string Check,string[] Evidence,StudySession? Session=null);
public sealed record StudyText(string Diagnosis,string[] Strengths,string[] Difficulties,string[] Topics,string[] Objectives,
    string[] Strategies,string[] Outcomes,string[] FollowUp,StudyExercise[] Recommendations,StudyDay[] Schedule,string? Limitation);
public sealed record StudyProposal(int StudentId,StudyOptions Options,StudyText Text,StudyEvidenceItem[] Evidence,AcademicNotice Source,bool ModelApplied,
    string? Generation=null,string? Model=null);
public sealed record StudyDocument(string Course,string Period,string Student,string Teacher,StudyProposal Proposal);

public static class StudyEvidence
{
    public static async Task<object> Group(Course course,Analytics analytics,decimal threshold,int minimum,CancellationToken ct)
    {
        var data=await analytics.Load(course,ct);
        var activities=data.Ordinary.ToDictionary(a=>a.Id);
        var population=data.Students.Length;
        var rows=Analytics.Group(data,threshold,minimum).Where(x=>!x.Insufficient&&x.Average.HasValue&&x.GradeCount>0)
            .Select(x=>
            {
                var a=activities[x.Id];
                var affected=data.Students.Select(s=>Analytics.Normalize(a,data.Record(a,s)?.Grade)).Count(g=>g.HasValue&&g<threshold);
                var part=data.Evaluation.SelectMany(p=>p.Components.Where(c=>c.Items.Any(i=>i.Key==a.RemoteKey))
                    .Select(c=>new {p.Number,c.Code})).FirstOrDefault();
                var gap=Math.Max(0,threshold-x.Average!.Value);
                var reach=(decimal)affected/x.GradeCount;
                var label=gap>0&&reach>=.5m?"Alta":gap>0?"Media":"Baja";
                var observation=$"{affected} de {x.GradeCount} calificaciones bajo el umbral. Matrícula activa: {population}.";
                return new StudyEvidenceItem("A"+a.Id,a.Name,observation,part?.Code,part?.Number,x.Average,10,x.Average,
                    Nonempty(a.Description),Analytics.ActivityLink(course,a),x.Date,"Promedio grupal",
                    Rubric:Nonempty(a.Rubric),Gap:gap,Priority:label,
                    PriorityReason:observation+(gap>0?$" El promedio grupal está {gap:0.##} puntos bajo el umbral.":" El promedio grupal está en el umbral o por encima."),
                    Rank:(int)(gap*10+reach*50),Affected:affected,Records:x.GradeCount,Population:population);
            }).ToArray();
        var focus=rows.Where(r=>r.Gap>0).OrderByDescending(r=>r.Rank).ThenBy(r=>r.Normalized).ThenBy(r=>r.Id).Take(3).ToArray();
        var reference=new StudyEvidenceItem("G"+course.Id,course.Name,$"{population} matrículas activas.",null,null,null,null,null,null,
            null,data.Notice.Synced,"Resumen del curso");
        var profiles=focus.Length==0?[]:new[] {new {id=0,name="el curso",summary=new { },focus,
            strengths=rows.Where(r=>r.Gap==0).OrderByDescending(r=>r.Normalized).Take(2).ToArray(),
            alerts=Array.Empty<StudyEvidenceItem>(),reference,activities=rows,resources=Resources(course,activities.Values,focus),threshold}};
        return new {course=new {course.Id,course.Name,course.Period},profiles,data=data.Notice};
    }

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
            var evaluation=scores[student.Id];
            var map=(evaluation?.Parts.SelectMany(p=>p.Components).SelectMany(c=>c.Items)??[])
                .GroupBy(x=>x.Id).ToDictionary(g=>g.Key,g=>g.First());
            var now=DateTime.UtcNow;
            var activities=data.Ordinary.ToArray();
            var related=activities.ToDictionary(a=>a.Id,a=>Dependencies(a.Description,activities,a.Id));
            var candidates=activities.Select(a=>
            {
                var place=locations.GetValueOrDefault(a.RemoteKey);
                var row=timeline[a.Id];
                var grade=map.GetValueOrDefault(a.Id);
                var normalized=Analytics.Normalize(a,row.Grade);
                var state=normalized.HasValue?"Calificada":grade?.State??row.State;
                var submitted=data.Record(a,student)?.SubmittedAt;
                var due=a.Due;
                var late=due.HasValue&&((submitted.HasValue&&submitted>due)||(state=="Sin entrega"&&due<now));
                var gap=normalized.HasValue?Math.Max(0,threshold-normalized.Value): (decimal?)null;
                decimal? missed=gap*grade?.Contribution/Analytics.Scale;
                var activityAlerts=signals[student.Id].Where(x=>x.ActivityId==a.Id).Select(x=>AlertId(x.Id)).ToArray();
                var dependents=related.Where(x=>x.Value.Contains(a.Id)).Select(x=>"A"+x.Key).ToArray();
                var first=evaluation?.Parts.FirstOrDefault(p=>p.Number==1)?.Components.FirstOrDefault(c=>c.Code==place.Code);
                var second=evaluation?.Parts.FirstOrDefault(p=>p.Number==2)?.Components.FirstOrDefault(c=>c.Code==place.Code);
                var declining=first?.Score is { } f&&second?.Score is { } s&&s<f;
                var priority=Priority(normalized,grade?.Contribution,gap,missed,state,late,activityAlerts.Length,dependents.Length,
                    place.Number==2&&declining,row.Grade==0);
                var observation=normalized.HasValue?(row.Grade==0?"Cero registrado":gap>0?"Calificación bajo el umbral del curso":"Calificación registrada"):
                    state=="Sin entrega"&&late?"Entrega vencida sin registro":state;
                return new StudyEvidenceItem("A"+a.Id,a.Name,observation,place.Code,place.Number==0?null:place.Number,
                    row.Grade,a.Max,normalized.HasValue?Analytics.Round(normalized.Value):null,Nonempty(a.Description),row.MoodleLink,row.Date,state,
                    Nonempty(data.Record(a,student)?.Feedback),Nonempty(a.Rubric),grade?.Points,grade?.Contribution,gap,missed,late,due,submitted,
                    priority.Label,priority.Reason,priority.Rank,[..activityAlerts,..dependents]);
            }).ToArray();
            var scoped=candidates.Where(a=>component==null||component==a.Component).ToArray();
            var graded=scoped.Where(a=>a.Normalized.HasValue).OrderBy(a=>a.Normalized).ThenBy(a=>a.Activity).ToArray();
            var focus=scoped.Where(a=>a.Rank>0).OrderByDescending(a=>a.Rank).ThenByDescending(a=>a.MissedPoints)
                .ThenBy(a=>a.Normalized??decimal.MaxValue).ThenBy(a=>a.Due).ThenBy(a=>a.Id).Take(3).ToArray();
            var strengths=graded.Reverse().Where(a=>a.Normalized>=threshold).Take(3).ToArray();
            var resources=Resources(course,activities,focus);
            var nearby=signals[student.Id].Where(a=>component==null||a.ActivityId.HasValue&&scoped.Any(c=>c.Id=="A"+a.ActivityId))
                .Select(a=>new StudyEvidenceItem(AlertId(a.Id),a.Activity,
                    $"{a.Indicator} · {a.Observed:0.##} {AlertEngine.RuleKinds.First(r=>r.Kind==a.Kind).Unit}",
                    null,null,null,null,null,null,null,a.EvidenceDate??a.Date,"Alerta vigente",
                    Related:a.ActivityId.HasValue?["A"+a.ActivityId]:[])).ToArray();
            var summary=totals[student.Id];
            var reference=new StudyEvidenceItem("S"+student.Id,student.Name,
                $"Registro individual · {summary.Pending} pendientes · {summary.Late} atrasadas",null,null,null,null,null,null,null,
                data.Notice.Synced,"Resumen académico");
            var grades=timeline.Values.Where(a=>a.Grade.HasValue&&a.Date.HasValue).OrderBy(a=>a.Date)
                .Select(a=>new {id="A"+a.Id,a.Date,a.Grade,a.Max}).ToArray();
            var partials=evaluation?.Parts.Select(p=>new {p.Number,p.Name,p.Score,p.Max,p.Subtotal,p.Complete,
                components=p.Components.Select(c=>new {c.Code,c.Score,c.Max,c.Subtotal,c.Graded,c.Expected})});
            return new {student.Id,student.Name,summary,partials,grades,activities=candidates,focus,strengths,
                alerts=nearby,reference,resources,hasGrades=graded.Length>0,threshold};
        });
        return new {course=new {course.Id,course.Name,course.Period},profiles,data=data.Notice};
    }

    private static string? Nonempty(string? text)=>string.IsNullOrWhiteSpace(text)?null:text;
    private static string AlertId(Guid id)=>"L"+id.ToString("N")[..12];
    private static StudyEvidenceItem[] Resources(Course course,IEnumerable<Activity> activities,StudyEvidenceItem[] focus)=>
        activities.Where(a=>a.Type is "page" or "resource" or "book" or "url" or "folder" or "lesson" or "h5pactivity")
            .Where(a=>Analytics.ActivityLink(course,a)!=null)
            .Select(a=>new StudyEvidenceItem("R"+a.Id,a.Name,"Material visible en el curso",null,null,null,null,null,
                Nonempty(a.Description),Analytics.ActivityLink(course,a),null,"Recurso de Moodle",
                Related:focus.Where(e=>Matches(e,a)).Select(e=>e.Id).ToArray())).ToArray();

    private static int[] Dependencies(string description, Activity[] activities,int id)=>
        Regex.Matches(description,@"(?:prerrequisitos?|requisitos? previos?)\s*:\s*([^.;\r\n]+)",RegexOptions.IgnoreCase)
            .SelectMany(m=>m.Groups[1].Value.Split('|',StringSplitOptions.TrimEntries))
            .SelectMany(s=>activities.Where(a=>a.Id!=id&&a.Name.Equals(s.Trim('«','»','"',' '),StringComparison.OrdinalIgnoreCase)))
            .Select(a=>a.Id).Distinct().ToArray();

    private static bool Matches(StudyEvidenceItem item,Activity resource)
    {
        var terms=Keywords(item.Activity+" "+item.Description).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var overlap=Keywords(resource.Name+" "+resource.Description).Where(terms.Contains).ToArray();
        return overlap.Length>=2||overlap.Any(x=>x.Length>=8&&Keywords(item.Activity).Contains(x,StringComparer.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> Keywords(string value) =>
        Regex.Matches(value,@"\p{L}{5,}").Select(m=>m.Value)
            .Where(x=>x.ToLowerInvariant() is not ("actividad" or "evaluación" or "ficticia" or "docente" or "laboratorio" or "moodle" or "calificación" or "entrega" or "tareas" or "recursos" or "consigna"))
            .Distinct(StringComparer.OrdinalIgnoreCase);

    internal static (string Label,string Reason,int Rank) Priority(decimal? grade,decimal? contribution,decimal? gap,
        decimal? missed,string state,bool late,int alerts,int dependents,bool declining,bool zeroRegistered)
    {
        var factors=new List<string>();
        var rank=0;
        if(grade.HasValue&&gap>0)
        {
            rank=grade==0?90:30;
            rank+=(int)Math.Min(70,(missed??0)*32)+(int)Math.Min(25,gap.Value*4);
            factors.Add(zeroRegistered?"Hay un cero registrado.":grade==0?"La calificación corresponde al mínimo de la escala original.":
                $"La nota está {gap:0.##} puntos por debajo del umbral del curso.");
            if(missed.HasValue)factors.Add($"La brecha equivale a {missed:0.##} puntos ponderados respecto al umbral (aporte máximo {contribution:0.##}).");
        }
        else if(state=="Sin entrega"&&late)
        {
            rank=82+(int)Math.Min(50,(contribution??0)*14);
            factors.Add("Venció el plazo y Moodle no registra una entrega.");
            if(contribution.HasValue)factors.Add($"La actividad tiene un aporte máximo de {contribution:0.##} puntos.");
        }
        else if(state is "Pendiente de calificar" or "Entregada")
        {
            rank=16;
            factors.Add("La entrega está registrada sin calificación numérica. Corresponde verificar la devolución antes de concluir que hay una dificultad.");
        }
        else if(state is "Pendiente" or "Sin entrega")
        {
            rank=10;
            factors.Add("Hay una actividad abierta pendiente. Todavía no se puede atribuir un resultado académico.");
        }
        if(rank>0)
        {
            if(late&&grade.HasValue){rank+=12;factors.Add("La entrega registrada fue posterior al plazo.");}
            if(alerts>0){rank+=14;factors.Add("Existe una alerta vigente vinculada a esta actividad.");}
            if(dependents>0){rank+=20;factors.Add("La consigna de otra actividad la identifica como requisito previo.");}
            if(declining&&gap>0){rank+=12;factors.Add("El resultado del componente bajó de un parcial al siguiente. El componente tiene notas completas en ambos.");}
        }
        return (rank>=90?"Alta":rank>=40?"Media":"Baja",
            rank==0?"Los registros disponibles no justifican una intervención correctiva.":string.Join(" ",factors),rank);
    }
}

public static class StudyValidation
{
    public static StudyProposal? Group(JsonElement response)
    {
        var groups=response.Array("studyGroup");
        if(groups.Length==0)return null;
        try
        {
            var proposal=groups.Length==1?Json.Read<StudyProposal>(groups[0].GetRawText()):null;
            if(proposal is not {StudentId:0,Options.Group:true}
                || proposal.Evidence.Any(e=>e.Id.StartsWith('S')||e.Feedback!=null))
                throw new ApiError(422,"La propuesta no conserva el alcance grupal autorizado.");
            Generated(proposal);
            return proposal;
        }
        catch(Exception ex) when(ex is JsonException or NullReferenceException)
        { throw new ApiError(422,"No se pudo verificar la propuesta grupal."); }
    }

    public static StudyProposal[] Proposals(JsonElement response)
    {
        try
        {
            var value=response.Prop("studyProposals");
            if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()==0)return [];
            var proposals=Json.Read<StudyProposal[]>(value.GetRawText())??[];
            if(proposals.Length is <1 or >5 || proposals.Select(p=>p.StudentId).Distinct().Count()!=proposals.Length
                || proposals.Any(p=>p.StudentId<1||p.Options.Group))
                throw new ApiError(422,"Revisa el alcance de las propuestas.");
            foreach(var proposal in proposals)
            {
                Generated(proposal);
            }
            return proposals;
        }
        catch(Exception ex) when(ex is JsonException or NullReferenceException)
        { throw new ApiError(422,"El asistente devolvió una propuesta incompleta. Intenta regenerarla."); }
    }

    public static void Generated(StudyProposal proposal)
    {
        proposal.Options.Validated();
        var validOrigin=proposal.Generation=="qwen3"&&proposal.ModelApplied&&!string.IsNullOrWhiteSpace(proposal.Model)||
            proposal.Generation=="coverage"&&!proposal.ModelApplied&&proposal.Text.Recommendations.All(r=>r.Intervention?.CoverageOnly==true);
        if(!validOrigin||proposal.Evidence.Length is <1 or >30 || proposal.Evidence.Select(e=>e.Id).Distinct().Count()!=proposal.Evidence.Length
            || proposal.Evidence.Any(e=>e.Id.Length is <1 or >30))
            throw new ApiError(422,"La propuesta carece de origen o evidencias válidas.");
        Text(proposal.Text,proposal.Options,proposal.Evidence,true);
    }

    public static StudyText Text(StudyText? value,StudyOptions options,StudyEvidenceItem[] evidence,bool detailed=false)
    {
        if(value==null)throw new ApiError(400,"Completa el contenido de la propuesta.");
        var ids=evidence.Select(x=>x.Id).ToHashSet();
        void Cite(string[]? references)
        {
            if(references==null||references.Length is <1 or >5||references.Any(id=>!ids.Contains(id)))
                throw new ApiError(400,"La propuesta debe citar sus evidencias de origen.");
        }
        void Resources(string[]? resources)
        {
            if(resources==null||resources.Length>2||resources.Any(id=>!id.StartsWith('R')||!ids.Contains(id)))
                throw new ApiError(400,"Los materiales deben corresponder a los recursos autorizados de Moodle.");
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
            if(r.Intervention is { } i)
            {
                Lists([i.Title,i.Context,i.Problem,i.Why,i.Strategy,i.Teacher,i.Expected,i.PriorityReason],i.StudentSteps);
                if(i.StudentSteps.Length!=3||i.Minutes is <10 or >120||i.Priority is not ("Alta" or "Media" or "Baja"))
                    throw new ApiError(400,"Completa las acciones, la prioridad y la dedicación de cada intervención.");
                Resources(i.Resources);
                ApiText.Optional(i.ResourceSuggestion,650,"El ejercicio sugerido");
                if(detailed&&!evidence.Any(e=>e.Id==r.Evidence[0]&&e.Activity==r.Activity&&i.Priority==(e.Priority??"Baja")))
                    throw new ApiError(400,"La intervención debe mantener la actividad y prioridad verificadas.");
            }
            else if(detailed)throw new ApiError(400,"Incluye el contenido pedagógico de cada intervención.");
        }
        var count=options.Kind=="plan"?options.Days:0;
        if(value.Schedule==null||value.Schedule.Length!=count)throw new ApiError(400,"Completa el cronograma previsto.");
        for(var i=0;i<count;i++)
        {
            var d=value.Schedule[i];
            if(d==null||d.Day!=i+1||d.Minutes is <10 or >120)throw new ApiError(400,"Revisa los días y tiempos del cronograma.");
            Lists([d.Objective,d.Activity,d.Check]);
            Cite(d.Evidence);
            if(d.Session is { } s)
            {
                Lists([s.Topic,s.Instructions,s.Product,s.Teacher]);
                Resources(s.Resources);
                ApiText.Optional(s.ResourceSuggestion,650,"El ejercicio sugerido");
            }
            else if(detailed)throw new ApiError(400,"Completa el contenido de cada sesión.");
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
