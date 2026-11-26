using System.Net;
using Utaia.Domain;

namespace Utaia.Application;

public sealed record StudyMail(string To,string Subject,string Body,string Filename,string Attachment,string Mode="Simulado",
    string Html="",string MessageId="");

public static class StudyMailContent
{
    public static string Subject(StudyDocument doc)=>$"UTAIA · Plan de estudio de {doc.Student} · {doc.Course}";

    public static StudyMail Build(string address,StudyPlan plan,StudyDocument doc,string mode,bool institutional,byte[]? pdf=null)
    {
        var text=doc.Proposal.Text;
        var options=doc.Proposal.Options;
        var intro=$"Tu docente, {doc.Teacher}, comparte un plan de refuerzo para {doc.Course} durante el período {doc.Period}.";
        const string purpose="El plan organiza una práctica guiada a partir de las actividades y resultados registrados. Úsalo para preparar un avance y conversar sobre él con tu docente.";
        var practices=text.Recommendations.Select(r=>r.Intervention?.Title??r.Activity).ToArray();
        var actions=text.Schedule.Take(3).Select(d=>$"Día {d.Day} · {d.Minutes} min · {d.Session?.Topic??d.Activity}. {d.Session?.Instructions??d.Objective}")
            .ToArray();
        var topics=text.Topics.Length>0?text.Topics:practices;
        var sections=new (string Title,string[] Lines)[]
        {
            ("Motivo académico",[purpose,text.Diagnosis]),
            ("Temas y recomendaciones",[..topics,..practices.Where(p=>!topics.Contains(p))]),
            ("Objetivos de aprendizaje",text.Objectives.Length>0?text.Objectives:text.Recommendations.Select(r=>r.Objective).ToArray()),
            ("Duración y primeras sesiones",[$"{options.Days} días de {options.Minutes} minutos.",..actions]),
            ("Cómo desarrollar el plan",["Consulta el cronograma y los recursos en el PDF. Conserva el producto indicado en cada sesión y lleva tus preguntas al siguiente encuentro con tu docente."]),
        };
        const string closing="Empieza por una práctica que puedas completar hoy. Guarda ese primer avance para reconocer lo que ya puedes hacer y decidir qué reforzar después.";
        var body=string.Join("\n\n",new[] {$"Hola, {doc.Student}.",intro}.Concat(
            sections.Select(s=>s.Title+"\n"+string.Join("\n",s.Lines.Select(l=>"• "+l)))).Concat([closing,doc.Teacher,"UTAIA · Asistencia Académica"]));
        var html=Layout($"Hola, {doc.Student}.",intro,sections,closing,doc.Teacher,institutional);
        return new(address,Subject(doc),body,StudyPlanner.FileName(plan),
            pdf==null?"":Convert.ToBase64String(pdf),mode,html,$"utaia-plan-{plan.Id:N}@utaia.local");
    }

    public static StudyMail Test(string to,Guid request,bool institutional)
    {
        const string title="Prueba del servicio de correo de UTAIA";
        const string body="Este correo comprueba el servicio de notificaciones. No contiene información de estudiantes ni archivos adjuntos.";
        return new(to,title,body,"","","SMTP",Layout(title,body,[],"","UTAIA",institutional),$"utaia-test-{request:N}@utaia.local");
    }

    private static string Layout(string title,string intro,(string Title,string[] Lines)[] sections,string closing,string signed,bool institutional)
    {
        static string E(string value)=>WebUtility.HtmlEncode(value);
        var blocks=string.Concat(sections.Select(s=>"<h2 style=\"font-size:17px;margin:22px 0 7px;color:#851c30\">"
            +E(s.Title)+"</h2><ul style=\"padding-left:20px;margin:0 0 10px\">"+
            string.Concat(s.Lines.Select(l=>"<li style=\"margin:0 0 6px\">"+E(l)+"</li>"))+"</ul>"));
        var organization=institutional?" · Universidad Técnica de Ambato":"";
        return "<!doctype html><html lang=\"es\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"></head>"
            +"<body style=\"margin:0;background:#f8f4f4;font-family:Arial,sans-serif;color:#29232b;line-height:1.55\">"
            +"<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\"><tr><td align=\"center\" style=\"padding:12px\">"
            +"<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" style=\"max-width:640px;background:#fff\">"
            +"<tr><td style=\"background:#851c30;border-bottom:5px solid #e6ae28;padding:20px 24px;color:white\">"
            +"<span aria-label=\"Logotipo UTAIA\" style=\"font-weight:bold;font-size:24px;letter-spacing:2px\">UTA<span style=\"color:#ffd462\">IA</span></span>"
            +"<br><span style=\"font-size:13px\">Asistencia Académica"+organization+"</span></td></tr>"
            +"<tr><td style=\"padding:23px 24px\"><h1 style=\"font-size:24px;margin:0 0 10px;color:#851c30\">"+E(title)+"</h1><p>"+E(intro)
            +"</p>"+blocks+(closing.Length>0?"<p style=\"background:#fff4d8;border-left:4px solid #d39b18;padding:12px\">"+E(closing)+"</p>":"")
            +"<p style=\"margin:20px 0 0\"><strong>"+E(signed)+"</strong></p></td></tr>"
            +"<tr><td style=\"padding:12px 24px;background:#f8eded;color:#612434;font-size:13px\">UTAIA · Asistencia Académica"
            +organization+"</td></tr></table></td></tr></table></body></html>";
    }
}
