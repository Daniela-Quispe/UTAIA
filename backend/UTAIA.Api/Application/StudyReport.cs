using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public static class StudyReport
{
    public static Report AsReport(StudyPlan plan,StudyDocument doc)
    {
        var proposal=doc.Proposal;
        var text=proposal.Text;
        string Resources(string[] ids,string? suggestion)
        {
            var materials=proposal.Evidence.Where(e=>ids.Contains(e.Id))
                .Select(e=>string.Join(" · ",new[]{e.Activity,e.Url,e.Id}.OfType<string>())).ToArray();
            return materials.Length>0?string.Join(" | ",materials):
                !string.IsNullOrWhiteSpace(suggestion)?"Práctica sugerida. "+suggestion:"Sin material vinculado de Moodle.";
        }
        var sections=new List<ReportSection>
        {
            new("resumen","Diagnóstico académico",[text.Diagnosis,..new[]{text.Limitation}.OfType<string>()]),
            new("fortalezas","Fortalezas observadas",text.Strengths.Length>0?text.Strengths:["Cobertura insuficiente para identificar una fortaleza diferenciada."]),
            new("dificultades","Dificultades observadas",text.Difficulties),
            new("temas","Temas y objetivos",[..text.Topics,..text.Objectives]),
            new("estrategias","Estrategias y resultados esperados",[..text.Strategies,..text.Outcomes]),
            new("seguimiento","Criterios de seguimiento",text.FollowUp)
        };
        for(var index=0;index<text.Recommendations.Length;index++)
        {
            var r=text.Recommendations[index];
            if(r.Intervention is not { } i)
            {
                sections.Add(new($"refuerzo-{index}",r.Activity,[r.Action,r.Exercise,r.Objective,r.Indicator,string.Join(", ",r.Evidence)]));
                continue;
            }
            var steps=i.StudentSteps.Select((step,n)=>
                $"{n+1}. {step} ({i.Minutes/3+(n<i.Minutes%3?1:0)} min)").ToArray();
            sections.Add(new($"refuerzo-{index}",i.Title,
                [$"{r.Activity} · Prioridad {i.Priority.ToLowerInvariant()} · {i.Minutes} min estimados",
                ..(i.CoverageOnly?new[]{"Verificación de cobertura. El tema debe confirmarse antes de practicar."}:Array.Empty<string>()),
                $"Contexto académico. {i.Context}",$"Problema identificado. {i.Problem}",$"Por qué se recomienda. {i.Why}",
                $"Justificación de la prioridad. {i.PriorityReason}",$"En qué consiste. {i.Strategy}",$"Objetivo de aprendizaje. {r.Objective}",
                "Acciones del estudiante",..steps,$"Acompañamiento docente. {i.Teacher}",
                $"Recursos de aprendizaje. {Resources(i.Resources,i.ResourceSuggestion)}",
                $"Resultado esperado. {i.Expected}",$"Indicador de seguimiento. {r.Indicator}",$"Evidencias. {string.Join(", ",r.Evidence)}"]));
        }
        var weeks=text.Schedule.Chunk(7).ToArray();
        for(var week=0;week<weeks.Length;week++)
            sections.Add(new($"cronograma-{week}",$"Cronograma diario · Semana {week+1}",[],
                new(["Día y dedicación","Sesión, actividad y seguimiento"],weeks[week].Select(d=>new[]
                {
                    $"Día {d.Day} · {d.Minutes} min",
                    d.Session is { } session?$"{session.Topic}\nObjetivo. {d.Objective}\nInstrucciones. {session.Instructions}\n"
                        +$"Recursos necesarios. {Resources(session.Resources,session.ResourceSuggestion)}\n"
                        +$"Evidencia a presentar. {session.Product}\nCriterio de evaluación. {d.Check}\n"
                        +$"Seguimiento docente. {session.Teacher}\nRegistros. {string.Join(", ",d.Evidence)}"
                        :$"{d.Activity} Objetivo: {d.Objective} Comprobación: {d.Check} Evidencia: {string.Join(", ",d.Evidence)}."
                }).ToArray(),[])));
        sections.Add(new("evidencias","Evidencias y recursos de Moodle",[],new(["Referencia","Registro o recurso"],
            proposal.Evidence.Select(e=>new [] {e.Id,
                string.Join(" · ",new[]{e.Activity,e.Observation,e.Grade.HasValue?$"{e.Grade:0.##} / {e.Max:0.##}":null,
                    e.Contribution.HasValue?(e.Points.HasValue?$"Aporte {e.Points:0.##} / {e.Contribution:0.##} puntos":
                        $"Aporte máximo {e.Contribution:0.##} puntos · Aporte obtenido pendiente"):null,
                    e.Date?.ToString("dd/MM/yyyy"),e.Due.HasValue?$"Vencimiento {e.Due:dd/MM/yyyy}":null,
                    e.SubmittedAt.HasValue?$"Entrega {e.SubmittedAt:dd/MM/yyyy}":null,e.Late?"Atrasada":null,e.Description,
                    e.Feedback!=null?"Retroalimentación docente. "+e.Feedback:null,e.Rubric!=null?"Rúbrica de Moodle. "+e.Rubric:null,
                    e.Url}.OfType<string>())}).ToArray(),[])));
        if(plan.Comments.Length>0)sections.Add(new("revision","Comentarios de revisión",[plan.Comments]));
        var indicators=new List<ReportIndicator>
        {
            new("Estado de aprobación",plan.State,plan.Reviewed?.ToString("dd/MM/yyyy HH:mm 'UTC'")??"Revisión docente"),
            new("Versión",plan.Version.ToString(),plan.Superseded?"Versión histórica":"Versión vigente")
        };
        if(plan.Kind=="plan")indicators.Add(new("Duración",proposal.Options.Days+" días",proposal.Options.Minutes+" min por día previstos"));
        if(proposal.Generation is "qwen3" or "qwen3-edited")
            indicators.Add(new("Generación pedagógica",proposal.Model??"Qwen3",proposal.Generation=="qwen3-edited"?"Con edición docente":"Contenido validado"));
        if(proposal.Generation=="coverage")
            indicators.Add(new("Origen","Verificación de registros","Información académica insuficiente para proponer una práctica"));
        var edition=new ReportEdition(plan.Kind=="plan"?"plan-estudio":"refuerzo",null,indicators.ToArray(),sections.Where(s=>s.Table!=null||s.Notes.Length>0).ToArray(),false);
        var payload=new ReportPayload(doc.Course,doc.Period,doc.Student,plan.Created,proposal.Source,null,[],[],[],[],doc.Teacher,Edition:edition);
        return new Report {Id=plan.Id,CourseId=plan.CourseId,StudentId=plan.StudentId,
            Title=$"{ReportContent.Types[edition.Type]} · {doc.Student} · v{plan.Version}",Payload=Json.Write(payload),Date=plan.Created};
    }
}
