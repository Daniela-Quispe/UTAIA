using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record StudyCreate(int StudentId,StudyOptions? Options);
public sealed record StudyEdit(int Revision,StudyText? Text);
public sealed record StudyRegenerate(int Revision,StudyOptions? Options);
public sealed record StudyReview(int Revision,string? Decision,string? Comments,bool Send=false,string? Token=null);
public sealed record StudySend(int Revision,bool Confirmed,string? Token=null);

public static class StudyEndpoints
{
    public static void MapStudyPlans(this RouteGroupBuilder api)
    {
        var plans=api.MapGroup("").RequireAuthorization().WithTags("Planes de estudio");
        plans.MapGet("/cursos/{id:int}/planes/evidencias",async (HttpContext ctx,int id,string? students,string? person,int? lowest,string? component,bool? group,
            Access access,Analytics analytics,AlertsDb alerts,AcademicDb db,StudyPlanner planner,CancellationToken ct)=>
        {
            StudyPlanner.Teacher(ctx.User);
            var course=await access.Course(ctx.User,id,ct);
            if(lowest is <1 or >5||component is not (null or "ACD" or "APE" or "AA"))
                throw new ApiError(400,"Revisa el componente o el número de estudiantes.");
            int[] ids=[];
            if(students!=null)
            {
                var values=students.Split(',');
                if(values.Length is <1 or >5||values.Any(s=>!int.TryParse(s,out var n)||n<1))
                    throw new ApiError(400,"Elige hasta cinco matrículas.");
                ids=values.Select(int.Parse).Distinct().ToArray();
                foreach(var student in ids)await planner.ActiveStudent(id,student,ct);
            }
            var settings=await AcademicEndpoints.GroupSettings(db,id,ct);
            if(group==true)
                return await StudyEvidence.Group(course,analytics,settings.LowThreshold,settings.MinimumGrades,ct);
            return await StudyEvidence.Build(course,analytics,alerts,ids,person,lowest,component,settings.LowThreshold,ct);
        });
        plans.MapGet("/cursos/{id:int}/planes",async (HttpContext ctx,int id,int? studentId,string? state,string? kind,int? page,int? size,
            Access access,AcademicDb db,CancellationToken ct)=>
        {
            var teacher=StudyPlanner.Teacher(ctx.User);
            await access.Course(ctx.User,id,ct);
            if(studentId.HasValue)await access.Student(id,studentId.Value,ct);
            if(state is not (null or StudyPlanner.Pending or StudyPlanner.Approved or StudyPlanner.Rejected or StudyPlanner.Sent)||
                kind is not (null or "plan" or "analysis"))
                throw new ApiError(400,"Elige un estado de plan válido.");
            var query=db.StudyPlans.AsNoTracking().Where(p=>p.CourseId==id&&p.TeacherId==teacher&&
                (!studentId.HasValue||p.StudentId==studentId)&&(state==null||p.State==state)&&(kind==null||p.Kind==kind));
            var (p,n)=ApiText.Paging(page,size);
            var items=await query.OrderByDescending(v=>v.Created).ThenByDescending(v=>v.Id).Skip((p-1)*n).Take(n).ToArrayAsync(ct);
            return new {items=items.Select(StudyPlanner.Summary),total=await query.CountAsync(ct),page=p,size=n};
        });
        plans.MapPost("/cursos/{id:int}/planes",async (HttpContext ctx,int id,StudyCreate request,StudyPlanner planner,CancellationToken ct)=>
        {
            if(request.StudentId<1)throw new ApiError(400,"Selecciona un estudiante.");
            var plan=await planner.Generate(ctx,id,request.StudentId,request.Options??new(),null,ct);
            return Results.Created($"/api/planes/{plan.Id}",planner.Detail(plan));
        }).RequireRateLimiting("assistant");
        plans.MapGet("/planes/{id:guid}",async (HttpContext ctx,Guid id,StudyPlanner service,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            return service.Detail(await service.Owned(ctx.User,id,ct));
        });
        plans.MapPatch("/planes/{id:guid}",async (HttpContext ctx,Guid id,StudyEdit edit,StudyPlanner service,CancellationToken ct)=>
        {
            var row=await service.Owned(ctx.User,id,ct);
            var plan=await service.Edit(ctx.User,row,edit.Revision,edit.Text,ct);
            return Results.Created($"/api/planes/{plan.Id}",service.Detail(plan));
        });
        plans.MapPost("/planes/{id:guid}/regenerar",async (HttpContext ctx,Guid id,StudyRegenerate request,StudyPlanner planner,CancellationToken ct)=>
        {
            var row=await planner.Owned(ctx.User,id,ct);
            StudyPlanner.Check(row,request.Revision);
            var options=request.Options??StudyPlanner.Document(row).Proposal.Options;
            if(options.Kind!=row.Kind)throw new ApiError(400,"Mantén el tipo de propuesta en esta serie.");
            var plan=await planner.Generate(ctx,row.CourseId,row.StudentId,options,row,ct);
            return Results.Created($"/api/planes/{plan.Id}",planner.Detail(plan));
        }).RequireRateLimiting("assistant");
        plans.MapGet("/planes/{id:guid}/correo",async (HttpContext ctx,Guid id,StudyPlanner service,StudyDelivery delivery,Access access,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var plan=await service.Owned(ctx.User,id,ct);
            return await delivery.Preview(plan,await access.Course(ctx.User,plan.CourseId,ct),ct);
        });
        plans.MapGet("/planes/{id:guid}/intentos",async (HttpContext ctx,Guid id,StudyPlanner service,StudyDelivery delivery,CancellationToken ct)=>
            await delivery.History(await service.Owned(ctx.User,id,ct),ct));
        plans.MapPost("/planes/{id:guid}/revision",async (HttpContext ctx,Guid id,StudyReview request,StudyPlanner service,StudyDelivery delivery,Access access,CancellationToken ct)=>
        {
            var plan=await service.Owned(ctx.User,id,ct);
            string? address=null;
            if(request.Send)
            {
                if(request.Decision!=StudyPlanner.Approved||plan.Kind!="plan")
                    throw new ApiError(409,"Solo un plan puede aprobarse con envío.");
                if(plan.State==StudyPlanner.Sent||plan.DeliveryStatus is StudyDelivery.Sending or MailResult.Unknown)
                    return service.Detail(plan);
                address=await delivery.Confirm(plan,request.Token,ct);
            }
            await service.Review(ctx.User,plan,request.Revision,request.Decision,request.Comments,ct);
            if(address!=null)
                plan=await delivery.Send(ctx.User,plan,await access.Course(ctx.User,plan.CourseId,ct),plan.Revision,true,null,ct,address);
            return service.Detail(plan);
        });
        plans.MapPost("/planes/{id:guid}/envio",async (HttpContext ctx,Guid id,StudySend request,StudyPlanner service,StudyDelivery delivery,Access access,CancellationToken ct)=>
        {
            var plan=await service.Owned(ctx.User,id,ct);
            return service.Detail(await delivery.Send(ctx.User,plan,await access.Course(ctx.User,plan.CourseId,ct),request.Revision,request.Confirmed,request.Token,ct));
        });
        plans.MapGet("/planes/{id:guid}/pdf",async (HttpContext ctx,Guid id,StudyPlanner service,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var plan=await service.Owned(ctx.User,id,ct);
            return Results.File(service.StudyPdf(plan),"application/pdf",StudyPlanner.FileName(plan));
        });
        plans.MapGet("/planes/{id:guid}/correo/pdf",async (HttpContext ctx,Guid id,StudyPlanner service,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var plan=await service.Owned(ctx.User,id,ct);
            return Results.File(service.StudyPdf(plan),"application/pdf",enableRangeProcessing:true);
        });
        plans.MapGet("/planes/{id:guid}/adjunto",async (HttpContext ctx,Guid id,StudyPlanner service,CancellationToken ct)=>
        {
            ctx.Response.Headers.CacheControl="no-store";
            var plan=await service.Owned(ctx.User,id,ct);
            var mail=service.Mailbox(plan)??throw new ApiError(404,"El historial todavía no contiene el adjunto.");
            return Results.File(Convert.FromBase64String(mail.Attachment),"application/pdf",mail.Filename);
        });
    }
}
