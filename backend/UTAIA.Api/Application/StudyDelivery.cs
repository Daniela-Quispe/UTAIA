using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Application;

public sealed record MailConfirmation(Guid PlanId,int Revision,string Address,string Mode);

public sealed class StudyDelivery(AcademicDb db,Access access,StudyPrivacy privacy,ReportGenerator reports,AuditTrail audit,
    GmailSettings settings,IGmailSmtp smtp)
{
    public const string Sending="En proceso", Simulated="Simulado";
    public static readonly TimeSpan Reservation=TimeSpan.FromMinutes(2);

    public static string Status(StudyPlan plan)=>plan.DeliveryStatus==Sending&&plan.Attempted<DateTime.UtcNow-Reservation
        ?MailResult.Unknown:plan.DeliveryStatus;

    public StudyMail? Mailbox(StudyPlan plan)
    {
        var value=privacy.ReadMailbox(plan.ProtectedDelivery);
        return value.Length==0?null:Json.Read<StudyMail>(value);
    }

    public static object PublicMail(StudyMail mail)=>new {mail.To,mail.Subject,mail.Body,mail.Html,mail.Filename,mail.Mode,mail.MessageId};

    public async Task<string> Address(int courseId,int studentId,CancellationToken ct)
    {
        var address=await db.StudentContacts.AsNoTracking().Where(c=>c.CourseId==courseId&&c.StudentId==studentId)
            .Select(c=>c.ProtectedAddress).SingleOrDefaultAsync(ct);
        return address==null?"":StudyPrivacy.NormalizeAddress(privacy.ReadAddress(address));
    }

    public async Task<Dictionary<(int Course,int Student),string>> Addresses(StudyPlan[] rows,CancellationToken ct)
    {
        var ids=rows.Select(p=>p.Id).ToArray();
        var contacts=await db.StudentContacts.AsNoTracking().Where(c=>db.StudyPlans.Any(p=>ids.Contains(p.Id)&&
            p.CourseId==c.CourseId&&p.StudentId==c.StudentId)).ToArrayAsync(ct);
        return contacts.ToDictionary(c=>(c.CourseId,c.StudentId),c=>StudyPrivacy.NormalizeAddress(privacy.ReadAddress(c.ProtectedAddress)));
    }

    private string BlockReason(Course course,string address)
    {
        if(address.Length==0)return "Moodle no entregó un correo disponible. Sincroniza el curso y reintenta.";
        if(!settings.Enabled)return "";
        if(course.Synced is not { } sync||sync<DateTime.UtcNow.AddDays(-2))
            return "Actualiza los datos de Moodle para verificar el correo antes de enviar.";
        if(course.Demo||Reserved(address))
            return "Esta matrícula tiene una dirección de laboratorio. Usa el modo simulado o la prueba administrativa de SMTP.";
        return "";
    }

    private static bool Reserved(string address)
    {
        var host=address[(address.LastIndexOf('@')+1)..].ToLowerInvariant();
        return host.EndsWith(".demo")||host.EndsWith(".test")||host.EndsWith(".invalid")||host.EndsWith(".example")||
            host is "example.com" or "example.net" or "example.org";
    }

    public async Task<object> Preview(StudyPlan plan,Course course,CancellationToken ct)
    {
        var enrollment=await access.Student(plan.CourseId,plan.StudentId,ct);
        var doc=StudyPlanner.Document(plan);
        var address=enrollment.Active?await Address(course.Id,plan.StudentId,ct):"";
        var mail=StudyMailContent.Build(address,plan,doc,settings.Mode,settings.InstitutionalBrand);
        var reason=enrollment.Active?BlockReason(course,address):"La matrícula ya no está activa.";
        return new {mode=settings.Mode,canSend=reason.Length==0,reason,course=doc.Course,student=doc.Student,teacher=doc.Teacher,
            title="Plan de estudio personalizado",duration=doc.Proposal.Options.Days,
            hasPhoto=enrollment.Student.PhotoPath.Length>0,measured=course.Synced,message=PublicMail(mail),
            token=privacy.ConfirmMail(Json.Write(new MailConfirmation(plan.Id,plan.Revision,address,settings.Mode)))};
    }

    public async Task<string> Confirm(StudyPlan plan,string? token,CancellationToken ct)
    {
        var address=await Address(plan.CourseId,plan.StudentId,ct);
        if(!settings.Enabled&&string.IsNullOrEmpty(token))return address;
        var value=token is {Length:>0 and <=4000}?privacy.ReadConfirmation(token):"";
        var offered=value.Length==0?null:Json.Read<MailConfirmation>(value);
        if(offered!=new MailConfirmation(plan.Id,plan.Revision,address,settings.Mode))
            throw new ApiError(409,"El correo, la modalidad o la versión cambió. Vuelve a revisar la vista previa.");
        return address;
    }

    public async Task<StudyPlan> Send(System.Security.Claims.ClaimsPrincipal user,StudyPlan plan,Course course,int revision,
        bool confirmed,string? token,CancellationToken ct,string? approvedAddress=null)
    {
        if(!confirmed)throw new ApiError(400,"Confirma el envío de esta versión.");
        if(plan.Superseded||plan.State is not (StudyPlanner.Approved or StudyPlanner.Sent)||plan.Kind!="plan")
            throw new ApiError(409,"Solo se envía la versión vigente de un plan aprobado.");
        if(plan.State==StudyPlanner.Sent||plan.DeliveryStatus is Sending or MailResult.Unknown)return plan;
        StudyPlanner.Check(plan,revision);
        if(!(await access.Student(plan.CourseId,plan.StudentId,ct)).Active)
            throw new ApiError(409,"El estudiante debe tener una matrícula activa.");
        approvedAddress??=await Confirm(plan,token,ct);
        var address=await Address(plan.CourseId,plan.StudentId,ct);
        if(address!=approvedAddress)
            throw new ApiError(409,"El correo cambió. El plan está aprobado. Revisa la vista previa antes de enviarlo.");
        var reason=BlockReason(course,address);
        StudyMail? mail=null;
        if(reason.Length==0)
        {
            try
            {
                var pdf=Pdf(plan);
                mail=StudyMailContent.Build(address,plan,StudyPlanner.Document(plan),settings.Mode,settings.InstitutionalBrand,pdf);
                if(plan.ProtectedApprovedPdf.Length==0)plan.ProtectedApprovedPdf=privacy.ProtectPdf(pdf);
                plan.ProtectedDelivery=privacy.ProtectMailbox(Json.Write(mail));
            }
            catch(Exception ex) when(ex is IOException or InvalidOperationException or CryptographicException or FormatException)
            {reason="No se pudo preparar el PDF aprobado. El plan sigue disponible para revisión y reintento.";}
        }
        var now=DateTime.UtcNow;
        var external=reason.Length==0&&settings.Enabled;
        plan.Attempted=now;
        plan.Attempts++;
        plan.Revision++;
        plan.DeliveryError=reason;
        plan.DeliveryStatus=external?Sending:reason.Length==0?Simulated:MailResult.Failed;
        if(plan.DeliveryStatus==Simulated){plan.State=StudyPlanner.Sent;plan.Delivered=now;}
        var attempt=new StudyMailAttempt {PlanId=plan.Id,Number=plan.Attempts,Started=now,Mode=settings.Mode,
            Finished=external?null:now,Status=plan.DeliveryStatus,Detail=reason,MessageId=mail?.MessageId??""};
        db.StudyMailAttempts.Add(attempt);
        try {await db.SaveChangesAsync(ct);}
        catch(DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var current=await db.StudyPlans.SingleAsync(x=>x.Id==plan.Id,ct);
            if(!current.Superseded&&(current.State==StudyPlanner.Sent||current.DeliveryStatus is Sending or MailResult.Unknown))
                return current;
            throw;
        }
        if(external)
        {
            // The committed reservation precedes any network request. A crash during submission preserves the block.
            await audit.Record(StudyPlanner.Teacher(user),plan.CourseId,"Envío de plan",Sending,$"Intento {attempt.Number} · {plan.Id} · SMTP.",
                ct:CancellationToken.None);
            MailResult response;
            try {response=await smtp.Send(mail!,CancellationToken.None);}
            catch(Exception) {response=GmailSmtp.Uncertain();}
            attempt.Status=plan.DeliveryStatus=response.Status;
            attempt.Detail=response.Detail;
            attempt.Finished=DateTime.UtcNow;
            plan.DeliveryError=response.Status==MailResult.Accepted?"":response.Detail;
            if(response.Status==MailResult.Accepted){plan.State=StudyPlanner.Sent;plan.Delivered=attempt.Finished;}
            plan.Revision++;
            await db.SaveChangesAsync(CancellationToken.None);
        }
        await audit.Record(StudyPlanner.Teacher(user),plan.CourseId,"Envío de plan",plan.DeliveryStatus,
            $"Intento {attempt.Number} · {plan.Id} · {attempt.Mode}.",ct:CancellationToken.None);
        return plan;
    }

    public byte[] Pdf(StudyPlan plan)
    {
        if(plan.ProtectedApprovedPdf.Length>0)return privacy.ReadPdf(plan.ProtectedApprovedPdf);
        // Earlier simulated sends already retained the approved attachment in the protected mailbox.
        if(plan.State==StudyPlanner.Sent&&Mailbox(plan) is {Attachment.Length:>0} legacy)
            return Convert.FromBase64String(legacy.Attachment);
        return reports.Pdf(StudyReport.AsReport(plan,StudyPlanner.Document(plan)));
    }

    public void FreezePdf(StudyPlan plan)
    {
        try {plan.ProtectedApprovedPdf=privacy.ProtectPdf(Pdf(plan));}
        catch(Exception ex) when(ex is IOException or InvalidOperationException or CryptographicException or FormatException)
        {plan.DeliveryError="El PDF requiere una nueva comprobación. La aprobación quedó registrada.";}
    }

    public async Task<object> History(StudyPlan plan,CancellationToken ct)
    {
        var rows=await db.StudyMailAttempts.AsNoTracking().Where(x=>x.PlanId==plan.Id).OrderByDescending(x=>x.Number).ToArrayAsync(ct);
        return rows.Select(row=>new {row.Number,row.Started,row.Finished,row.Mode,row.Detail,row.MessageId,
            status=row.Status==Sending&&row.Started<DateTime.UtcNow-Reservation?MailResult.Unknown:row.Status});
    }
}
