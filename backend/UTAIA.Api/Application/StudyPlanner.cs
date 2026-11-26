using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Utaia.Api;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record StudyReference(Guid Id,int StudentId,int Version,string Kind,string Student);
public sealed record StudyMail(string To,string Subject,string Body,string Filename,string Attachment,string Mode="Simulado");

public sealed class StudyPlanner(AcademicDb db,IdentityDb identity,Access access,AgentBridge agent,StudyPrivacy privacy,ReportGenerator reports,AuditTrail audit)
{
    public const string Pending="Pendiente de revisión", Approved="Aprobado", Rejected="Rechazado", Sent="Enviado";
    public static int Teacher(ClaimsPrincipal user)
    {
        if(!user.IsInRole(Roles.Teacher))throw new ApiError(403,"El flujo de planes requiere una cuenta docente.");
        return Access.UserId(user);
    }

    public async Task<StudyPlan> Owned(ClaimsPrincipal user,Guid id,CancellationToken ct)
    {
        var teacher=Teacher(user);
        var plan=await db.StudyPlans.SingleOrDefaultAsync(x=>x.Id==id&&x.TeacherId==teacher,ct)
            ??throw new ApiError(404,"Propuesta no disponible.");
        await access.Course(user,plan.CourseId,ct);
        await access.Student(plan.CourseId,plan.StudentId,ct);
        return plan;
    }

    private async Task<string> TeacherName(int id,CancellationToken ct) =>
        await identity.Accounts.AsNoTracking().Where(x=>x.Id==id).Select(x=>x.Name).SingleAsync(ct);

    public async Task<Enrollment> ActiveStudent(int course,int student,CancellationToken ct)
    {
        var enrollment=await access.Student(course,student,ct);
        if(!enrollment.Active)throw new ApiError(409,"El estudiante debe tener una matrícula activa.");
        return enrollment;
    }

    public static StudyDocument Document(StudyPlan plan) =>
        Json.Read<StudyDocument>(plan.Payload)??throw new ApiError(409,"La propuesta guardada no se pudo recuperar.");

    public static object Summary(StudyPlan plan)
    {
        var doc=Document(plan);
        return new {plan.Id,plan.SeriesId,plan.Version,plan.Revision,plan.CourseId,plan.StudentId,plan.Kind,plan.State,plan.Superseded,
            plan.Created,plan.Reviewed,plan.DeliveryStatus,plan.Delivered,student=doc.Student,teacher=doc.Teacher,days=doc.Proposal.Options.Days};
    }

    public object Detail(StudyPlan plan)=>new
    {
        summary=Summary(plan),document=Document(plan),plan.Comments,plan.Attempted,plan.Attempts,plan.DeliveryError,
        mailbox=Mailbox(plan) is { } mail?new {mail.To,mail.Subject,mail.Body,mail.Filename,mail.Mode}:null
    };

    public async Task<StudyPlan> Generate(HttpContext ctx,int courseId,int studentId,StudyOptions options,StudyPlan? parent,CancellationToken ct)
    {
        var teacher=Teacher(ctx.User);
        var course=await access.Course(ctx.User,courseId,ct);
        await ActiveStudent(courseId,studentId,ct);
        options=(options with {Group=false}).Validated();
        var output=await agent.Query(ctx,courseId,studentId,"Prepara una propuesta pedagógica individual.",[],ct,study:options);
        var proposal=StudyValidation.Proposals(output).SingleOrDefault(p=>p.StudentId==studentId&&p.Options==options)
            ??throw new ApiError(422,output.Array("studyFailures").FirstOrDefault().Text("message") is {Length:>0} message
                ?message:"El asistente no devolvió una propuesta para el estudiante seleccionado.");
        var student=await ActiveStudent(courseId,studentId,ct);
        var doc=new StudyDocument(course.Name,course.Period,student.Student.Name,await TeacherName(teacher,ct),proposal);
        var created=Add(teacher,courseId,studentId,doc,parent);
        await db.SaveChangesAsync(ct);
        await audit.Record(teacher,courseId,"Plan de estudio","Correcto",$"Propuesta individual guardada · {created.Id}.",ct:ct);
        return created;
    }

    public async Task<JsonElement> CaptureAssistant(ClaimsPrincipal user,int courseId,int? pinned,JsonElement response,
        Exchange[] history,CancellationToken ct)
    {
        StudyValidation.Group(response);
        var proposals=StudyValidation.Proposals(response);
        if(proposals.Length==0)return response;
        var teacher=Teacher(user);
        var course=await access.Course(user,courseId,ct);
        var responsible=await TeacherName(teacher,ct);
        var references=new List<StudyReference>();
        var prior=history.Select(h=>Json.Read(h.Response).Array("savedPlans"))
            .FirstOrDefault(v=>v.Any(x=>x.Text("kind")=="plan"))??[];
        foreach(var proposal in proposals)
        {
            if(pinned.HasValue&&pinned!=proposal.StudentId)
                throw new ApiError(403,"La propuesta está fuera del alcance de esta conversación.");
            var student=await ActiveStudent(courseId,proposal.StudentId,ct);
            StudyPlan? parent=null;
            if(response.Is("studyRevision"))
            {
                var candidate=prior.FirstOrDefault(x=>x.Int("studentId")==proposal.StudentId&&x.Text("kind")=="plan");
                if(!Guid.TryParse(candidate.Text("id"),out var id))
                    throw new ApiError(409,"Necesitas un plan previo del estudiante en esta conversación.");
                parent=await Owned(user,id,ct);
                if(parent.CourseId!=courseId||parent.StudentId!=student.StudentId)
                    throw new ApiError(403,"La propuesta está fuera del alcance de esta conversación.");
            }
            var doc=new StudyDocument(course.Name,course.Period,student.Student.Name,responsible,proposal);
            var row=Add(teacher,courseId,student.StudentId,doc,parent);
            references.Add(new(row.Id,row.StudentId,row.Version,row.Kind,doc.Student));
        }
        var payload=JsonNode.Parse(response.GetRawText())!.AsObject();
        payload.Remove("studyProposals");
        payload.Remove("studyRevision");
        payload["savedPlans"]=JsonSerializer.SerializeToNode(references,Json.Options);
        return Json.Read(payload.ToJsonString());
    }

    private StudyPlan Add(int teacher,int course,int student,StudyDocument doc,StudyPlan? parent)
    {
        var plan=new StudyPlan {TeacherId=teacher,CourseId=course,StudentId=student,Kind=doc.Proposal.Options.Kind,Payload=Json.Write(doc)};
        plan.SeriesId=parent?.SeriesId??plan.Id;
        if(parent!=null)
        {
            Check(parent,parent.Revision);
            plan.Version=parent.Version+1;
            parent.Superseded=true;
            parent.Revision++;
        }
        db.StudyPlans.Add(plan);
        return plan;
    }

    public async Task<StudyPlan> Edit(ClaimsPrincipal user,StudyPlan plan,int revision,StudyText? text,CancellationToken ct)
    {
        Check(plan,revision);
        await ActiveStudent(plan.CourseId,plan.StudentId,ct);
        var doc=Document(plan);
        var updated=StudyValidation.Text(text,doc.Proposal.Options,doc.Proposal.Evidence,
            doc.Proposal.Generation is "qwen3" or "qwen3-edited" or "coverage");
        var proposal=doc.Proposal with {Text=updated,Generation=doc.Proposal.Generation=="qwen3"?"qwen3-edited":doc.Proposal.Generation};
        var row=Add(plan.TeacherId,plan.CourseId,plan.StudentId,doc with {Proposal=proposal},plan);
        await db.SaveChangesAsync(ct);
        await audit.Record(Teacher(user),plan.CourseId,"Plan de estudio","Correcto",$"Nueva versión editada · {row.Id}.",ct:ct);
        return row;
    }

    public async Task Review(ClaimsPrincipal user,StudyPlan plan,int revision,string? decision,string? comments,CancellationToken ct)
    {
        Check(plan,revision);
        await ActiveStudent(plan.CourseId,plan.StudentId,ct);
        if(decision is not (Approved or Rejected))throw new ApiError(400,"Selecciona aprobar o rechazar.");
        if(plan.State!=Pending)throw new ApiError(409,"Solo se pueden revisar propuestas pendientes.");
        plan.Comments=decision==Rejected?ApiText.Required(comments,1200,"El motivo de rechazo"):ApiText.Optional(comments,1200,"Los comentarios");
        plan.State=decision;
        plan.Reviewed=DateTime.UtcNow;
        plan.Revision++;
        await db.SaveChangesAsync(ct);
        await audit.Record(Teacher(user),plan.CourseId,"Plan de estudio","Correcto",$"Versión {plan.Version} · {decision} · {plan.Id}.",ct:ct);
    }

    public async Task<StudyPlan> Send(ClaimsPrincipal user,StudyPlan plan,int revision,bool confirmed,CancellationToken ct)
    {
        if(!confirmed)throw new ApiError(400,"Confirma el envío simulado de esta versión.");
        if(plan.Superseded||plan.State is not (Approved or Sent)||plan.Kind!="plan")
            throw new ApiError(409,"Solo se envía la versión vigente de un plan aprobado.");
        if(plan.State==Sent)return plan;
        Check(plan,revision);
        await ActiveStudent(plan.CourseId,plan.StudentId,ct);
        var contact=await db.StudentContacts.FindAsync([plan.CourseId,plan.StudentId],ct);
        var address=contact==null?"":StudyPrivacy.NormalizeAddress(privacy.ReadAddress(contact.ProtectedAddress));
        plan.Attempted=DateTime.UtcNow;
        plan.Attempts++;
        plan.Revision++;
        plan.DeliveryStatus="Fallido";
        plan.DeliveryError="Moodle no entregó un correo disponible. Sincroniza el curso y reintenta.";
        if(address.Length>0)
        {
            var doc=Document(plan);
            try
            {
                var mail=CreateMail(address,plan,doc);
                // The simulated mailbox and state are committed together. There is no external side effect.
                plan.ProtectedDelivery=privacy.ProtectMailbox(Json.Write(mail));
                plan.DeliveryStatus="Simulado";
                plan.DeliveryError="";
                plan.Delivered=plan.Attempted;
                plan.State=Sent;
            }
            catch(Exception ex) when(ex is IOException or InvalidOperationException or CryptographicException)
            { plan.DeliveryError="El buzón local no pudo preparar el PDF. Reintenta el envío simulado."; }
        }
        try { await db.SaveChangesAsync(ct); }
        catch(DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            var current=await Owned(user,plan.Id,ct);
            if(current.State==Sent&&!current.Superseded)return current;
            throw;
        }
        await audit.Record(Teacher(user),plan.CourseId,"Envío de plan",plan.DeliveryStatus,$"Registro en el buzón de prueba · {plan.Id}.",ct:ct);
        return plan;
    }

    private StudyMail CreateMail(string address,StudyPlan plan,StudyDocument doc)
    {
        var text=doc.Proposal.Text;
        var schedule=text.Schedule.Select(d=>$"Día {d.Day} · {d.Minutes} min. {d.Session?.Topic??d.Activity}. {d.Session?.Instructions} Comprobación: {d.Check}");
        var followUp=text.Recommendations.Any(r=>r.Intervention!=null)?
            text.Recommendations.Select(r=>$"{r.Activity} · {r.Indicator}"):text.FollowUp;
        var body=string.Join("\n",new[] {$"Hola, {doc.Student}:",$"Comparto el plan de estudio aprobado para {doc.Course}.","",
            text.Diagnosis,"","Objetivos",string.Join("\n",text.Objectives),"","Cronograma",string.Join("\n\n",schedule),"",
            "Seguimiento",string.Join("\n",followUp),"",$"Atentamente,\n{doc.Teacher}"});
        return new(address,$"Plan de estudio aprobado · {doc.Course}",body,FileName(plan),
            Convert.ToBase64String(StudyPdf(plan)));
    }

    public StudyMail? Mailbox(StudyPlan plan)
    {
        var json=privacy.ReadMailbox(plan.ProtectedDelivery);
        return json.Length==0?null:Json.Read<StudyMail>(json);
    }

    public byte[] StudyPdf(StudyPlan plan)=>reports.Pdf(StudyReport.AsReport(plan,Document(plan)));
    public static string FileName(StudyPlan plan)=>$"UTAIA-plan-{plan.SeriesId.ToString()[..8]}-v{plan.Version}.pdf";

    public static void Check(StudyPlan plan,int revision)
    {
        if(plan.Superseded||plan.Revision!=revision)
            throw new ApiError(409,"La propuesta cambió. Abre la versión vigente antes de continuar.");
    }
}
