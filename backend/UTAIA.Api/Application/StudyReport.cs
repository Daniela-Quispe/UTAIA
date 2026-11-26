using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public static class StudyReport
{
    public static Report AsReport(StudyPlan plan,StudyDocument doc)
    {
        var proposal=doc.Proposal;
        var text=proposal.Text;
        var sections=new List<ReportSection>
        {
            new("resumen","Diagnóstico académico",[text.Diagnosis,..new[]{text.Limitation}.OfType<string>()]),
            new("fortalezas","Fortalezas observadas",text.Strengths.Length>0?text.Strengths:["Cobertura insuficiente para identificar una fortaleza diferenciada."]),
            new("dificultades","Dificultades observadas",text.Difficulties),
            new("temas","Temas y objetivos",[..text.Topics,..text.Objectives]),
            new("estrategias","Estrategias y resultados esperados",[..text.Strategies,..text.Outcomes]),
            new("seguimiento","Criterios de seguimiento",text.FollowUp)
        };
        if(text.Schedule.Length>0)
            sections.Insert(5,new("cronograma","Cronograma diario",[],new(["Día y dedicación","Actividad, objetivo y comprobación"],
                text.Schedule.Select(d=>new [] {$"Día {d.Day} · {d.Minutes} min",
                    $"{d.Activity} Objetivo: {d.Objective} Comprobación: {d.Check} Evidencia: {string.Join(", ",d.Evidence)}."}).ToArray(),[])));
        sections.Add(new("recomendaciones","Recomendaciones y ejercicios",[],new(["Actividad","Estrategia y comprobación"],
            text.Recommendations.Select(r=>new [] {r.Activity,$"{r.Action} {r.Exercise} {r.Indicator} · {string.Join(", ",r.Evidence)}"}).ToArray(),[])));
        sections.Add(new("evidencias","Evidencias y recursos de Moodle",[],new(["Referencia","Registro o recurso"],
            proposal.Evidence.Select(e=>new [] {e.Id,
                string.Join(" · ",new[]{e.Activity,e.Observation,e.Grade.HasValue?$"{e.Grade:0.##} / {e.Max:0.##}":null,
                    e.Date?.ToString("dd/MM/yyyy"),e.Description,e.Url}.OfType<string>())}).ToArray(),[])));
        if(plan.Comments.Length>0)sections.Add(new("revision","Comentarios de revisión",[plan.Comments]));
        var indicators=new List<ReportIndicator>
        {
            new("Estado de aprobación",plan.State,plan.Reviewed?.ToString("dd/MM/yyyy HH:mm 'UTC'")??"Revisión docente"),
            new("Versión",plan.Version.ToString(),plan.Superseded?"Versión histórica":"Versión vigente")
        };
        if(plan.Kind=="plan")indicators.Add(new("Duración",proposal.Options.Days+" días",proposal.Options.Minutes+" min por día previstos"));
        var edition=new ReportEdition(plan.Kind=="plan"?"plan-estudio":"refuerzo",null,indicators.ToArray(),sections.Where(s=>s.Table!=null||s.Notes.Length>0).ToArray(),false);
        var payload=new ReportPayload(doc.Course,doc.Period,doc.Student,plan.Created,proposal.Source,null,[],[],[],[],doc.Teacher,Edition:edition);
        return new Report {Id=plan.Id,CourseId=plan.CourseId,StudentId=plan.StudentId,
            Title=$"{ReportContent.Types[edition.Type]} · {doc.Student} · v{plan.Version}",Payload=Json.Write(payload),Date=plan.Created};
    }
}
