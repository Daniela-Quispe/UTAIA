using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record SmtpTest(Guid RequestId,string? To,bool Confirmed);

public static class NotificationEndpoints
{
    public static void MapNotifications(this RouteGroupBuilder api)
    {
        var feed=api.MapGroup("").RequireAuthorization().WithTags("Notificaciones");
        feed.MapGet("/notificaciones",async (HttpContext ctx,int? courseId,string? q,DateOnly? from,DateOnly? to,
            string? state,string? delivery,string? mode,int? page,int? size,AcademicDb db,Access access,
            StudyDelivery mail,GmailSettings settings,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var teacher=StudyPlanner.Teacher(ctx.User);
            if(courseId.HasValue)await access.Course(ctx.User,courseId.Value,ct);
            if(mode is not (null or "Simulado" or "SMTP")||from>to||to==DateOnly.MaxValue)
                throw new ApiError(400,"Comprueba las fechas y la modalidad seleccionadas.");
            var query=Filter(Owned(db,teacher).Where(p=>courseId==null||p.CourseId==courseId),state,delivery);
            if(!string.IsNullOrWhiteSpace(q))
            {
                var term=ApiText.Required(q,120,"La búsqueda").ToUpperInvariant();
                query=query.Where(p=>db.Students.Any(s=>s.Id==p.StudentId&&s.Name.ToUpper().Contains(term)));
            }
            if(from is { } first)
            {
                var start=first.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc).AddHours(5);
                query=query.Where(p=>(p.Attempted??p.Reviewed??p.Created)>=start);
            }
            if(to is { } last)
            {
                var end=last.AddDays(1).ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc).AddHours(5);
                query=query.Where(p=>(p.Attempted??p.Reviewed??p.Created)<end);
            }
            if(mode=="Simulado")
                query=query.Where(p=>db.StudyMailAttempts.Any(a=>a.PlanId==p.Id&&a.Number==p.Attempts&&a.Mode=="Simulado")||
                    p.Attempts>0&&!db.StudyMailAttempts.Any(a=>a.PlanId==p.Id));
            if(mode=="SMTP")
                query=query.Where(p=>db.StudyMailAttempts.Any(a=>a.PlanId==p.Id&&a.Number==p.Attempts&&a.Mode=="SMTP"));
            var (index,limit)=ApiText.Paging(page,size);
            var total=await query.CountAsync(ct);
            var rows=await query.OrderByDescending(p=>p.Attempted??p.Reviewed??p.Created).ThenBy(p=>p.Id)
                .Skip((index-1)*limit).Take(limit).ToArrayAsync(ct);
            var ids=rows.Select(p=>p.Id).ToArray();
            var attempts=await db.StudyMailAttempts.AsNoTracking().Where(a=>ids.Contains(a.PlanId)).ToArrayAsync(ct);
            var studentIds=rows.Select(p=>p.StudentId).Distinct().ToArray();
            var photos=await db.Students.AsNoTracking().Where(s=>studentIds.Contains(s.Id)&&s.PhotoPath!="").Select(s=>s.Id).ToArrayAsync(ct);
            var contacts=await mail.Addresses(rows,ct);
            var items=new List<object>();
            foreach(var row in rows)
            {
                var doc=StudyPlanner.Document(row);
                var saved=mail.Mailbox(row);
                var lastAttempt=attempts.FirstOrDefault(a=>a.PlanId==row.Id&&a.Number==row.Attempts);
                var recipient=saved?.To??contacts.GetValueOrDefault((row.CourseId,row.StudentId),"");
                items.Add(new {row.Id,row.CourseId,row.StudentId,row.State,row.Version,row.Superseded,row.Attempts,
                    deliveryStatus=StudyDelivery.Status(row),row.DeliveryError,date=row.Attempted??row.Reviewed??row.Created,
                    student=doc.Student,course=doc.Course,teacher=doc.Teacher,email=recipient,hasPhoto=photos.Contains(row.StudentId),
                    mode=lastAttempt?.Mode??saved?.Mode??(row.Attempts>0?"Simulado":null),hasMessage=saved!=null,
                    subject=saved?.Subject??StudyMailContent.Subject(doc)});
            }
            return new {items,total,page=index,size=limit,activeMode=settings.Mode};
        });
        feed.MapGet("/cursos/{id:int}/notificaciones/resumen",async (HttpContext ctx,int id,string? kind,string? person,int? student,AcademicDb db,
            Access access,CancellationToken ct)=>
        {
            var teacher=StudyPlanner.Teacher(ctx.User);
            var course=await access.Course(ctx.User,id,ct);
            if(student.HasValue)await access.Student(id,student.Value,ct);
            var query=Owned(db,teacher).Where(p=>p.CourseId==id&&(!student.HasValue||p.StudentId==student));
            if(!string.IsNullOrWhiteSpace(person))
            {
                var term=ApiText.Required(person,120,"El nombre").ToUpperInvariant();
                query=query.Where(p=>db.Students.Any(s=>s.Id==p.StudentId&&s.Name.ToUpper().Contains(term)));
            }
            query=kind switch
            {
                "pending"=>Filter(query,StudyPlanner.Pending,null).Where(p=>!p.Superseded),
                "sent"=>Filter(query,StudyPlanner.Sent,null),
                "approved"=>Filter(query,StudyPlanner.Approved,null).Where(p=>!p.Superseded&&
                    (p.DeliveryStatus=="Pendiente"||p.DeliveryStatus==MailResult.Failed)),
                "failed"=>Filter(query,null,MailResult.Failed),
                null or "history"=>query,
                _=>throw new ApiError(400,"Elige un filtro de notificaciones válido.")
            };
            var total=await query.CountAsync(ct);
            var rows=await query.OrderByDescending(p=>p.Attempted??p.Reviewed??p.Created).ThenBy(p=>p.Id).Take(20).ToArrayAsync(ct);
            return new {course=course.Name,total,items=rows.Select(row=>
            {
                var doc=StudyPlanner.Document(row);
                return new {row.Id,row.StudentId,student=doc.Student,row.Kind,row.Version,row.State,row.Superseded,
                    delivery=StudyDelivery.Status(row),row.Attempts,date=row.Attempted??row.Reviewed??row.Created};
            })};
        });

        var admin=api.MapGroup("/correo").RequireAuthorization(Roles.Admin).WithTags("SMTP");
        admin.MapGet("/estado",async (AcademicDb db,GmailSettings settings,CancellationToken ct)=>
        {
            var check=await db.SmtpChecks.AsNoTracking().Where(x=>x.Kind=="Conexión").OrderByDescending(x=>x.Started).FirstOrDefaultAsync(ct);
            return new {mode=settings.Mode,server=GmailSettings.Host,port=GmailSettings.Port,security="STARTTLS",settings.Sender,
                credentialsAvailable=settings.Ready,requested=settings.Requested,authorized=settings.Authorized,
                testAvailable=settings.Enabled&&settings.Ready&&settings.TestTo.Length>0,lastCheck=check==null?null:PublicCheck(check)};
        });
        admin.MapPost("/comprobar",async (HttpContext ctx,AcademicDb db,IGmailSmtp smtp,AuditTrail audit,CancellationToken ct)=>
        {
            var now=DateTime.UtcNow;
            var result=await smtp.Verify(ct);
            var row=new SmtpCheck {Id=Guid.NewGuid(),AccountId=Access.UserId(ctx.User),Kind="Conexión",Started=now,Finished=DateTime.UtcNow,
                Status=result.Status,Detail=result.Detail};
            db.SmtpChecks.Add(row);
            await db.SaveChangesAsync(ct);
            await audit.Record(row.AccountId,null,"Correo SMTP",row.Status,"Comprobación administrativa de conexión.",ct:ct);
            return PublicCheck(row);
        }).RequireRateLimiting("assistant");
        admin.MapPost("/prueba",async (HttpContext ctx,SmtpTest input,AcademicDb db,IGmailSmtp smtp,GmailSettings settings,AuditTrail audit,CancellationToken ct)=>
        {
            var account=Access.UserId(ctx.User);
            var to=StudyPrivacy.NormalizeAddress(input.To??"");
            if(!input.Confirmed||input.RequestId==Guid.Empty)throw new ApiError(400,"Confirma el envío del correo de prueba.");
            if(!settings.Enabled||!settings.Ready||to.Length==0||!to.Equals(settings.TestTo,StringComparison.OrdinalIgnoreCase))
                throw new ApiError(409,"El envío de prueba requiere SMTP activo y la dirección autorizada de la configuración.");
            var row=await db.SmtpChecks.SingleOrDefaultAsync(x=>x.Id==input.RequestId,ct);
            if(row==null)
            {
                row=new SmtpCheck {Id=input.RequestId,Kind="Prueba",AccountId=account,Started=DateTime.UtcNow,Status=StudyDelivery.Sending};
                db.SmtpChecks.Add(row);
                try {await db.SaveChangesAsync(ct);}
                catch(DbUpdateException)
                {
                    db.ChangeTracker.Clear();
                    var existing=await db.SmtpChecks.SingleOrDefaultAsync(x=>x.Id==input.RequestId,ct);
                    return existing==null?throw new ApiError(409,"No se pudo reservar la prueba."):OwnedCheck(existing,account);
                }
                var response=await smtp.Send(StudyMailContent.Test(to,input.RequestId,settings.InstitutionalBrand),CancellationToken.None);
                row.Status=response.Status;
                row.Detail=response.Detail;
                row.Finished=DateTime.UtcNow;
                await db.SaveChangesAsync(CancellationToken.None);
                await audit.Record(account,null,"Correo SMTP",row.Status,"Prueba administrativa de envío.",ct:CancellationToken.None);
            }
            return OwnedCheck(row,account);
        }).RequireRateLimiting("assistant");
    }

    private static IQueryable<StudyPlan> Owned(AcademicDb db,int teacher)=>db.StudyPlans.AsNoTracking().Where(p=>p.Kind=="plan"&&p.TeacherId==teacher&&
        db.Assignments.Any(x=>x.AccountId==teacher&&x.CourseId==p.CourseId));

    private static IQueryable<StudyPlan> Filter(IQueryable<StudyPlan> query,string? state,string? delivery)
    {
        if(state is not (null or StudyPlanner.Pending or StudyPlanner.Approved or StudyPlanner.Sent or StudyPlanner.Rejected)||
            delivery is not (null or "Pendiente" or StudyDelivery.Simulated or StudyDelivery.Sending or MailResult.Accepted or MailResult.Failed or MailResult.Unknown))
            throw new ApiError(400,"Elige un estado de notificación válido.");
        if(state!=null)query=query.Where(p=>p.State==state);
        var limit=DateTime.UtcNow-StudyDelivery.Reservation;
        return delivery switch
        {
            MailResult.Unknown=>query.Where(p=>p.DeliveryStatus==MailResult.Unknown||p.DeliveryStatus==StudyDelivery.Sending&&p.Attempted<limit),
            StudyDelivery.Sending=>query.Where(p=>p.DeliveryStatus==StudyDelivery.Sending&&p.Attempted>=limit),
            "Pendiente"=>query.Where(p=>p.State==StudyPlanner.Approved&&!p.Superseded&&p.DeliveryStatus=="Pendiente"),
            null=>query,
            _=>query.Where(p=>p.DeliveryStatus==delivery)
        };
    }

    private static object PublicCheck(SmtpCheck row)=>new {row.Id,row.Kind,row.Started,row.Finished,row.Detail,
        status=row.Status==StudyDelivery.Sending&&row.Started<DateTime.UtcNow-StudyDelivery.Reservation?MailResult.Unknown:row.Status};
    private static object OwnedCheck(SmtpCheck row,int account)=>row.AccountId==account&&row.Kind=="Prueba"?PublicCheck(row):
        throw new ApiError(404,"Prueba no disponible.");
}
