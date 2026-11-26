using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;

namespace Utaia.Api;

public sealed record StateInput(string? State,string? Action,string? Observations);
public sealed record TargetInput(int? StudentId);
public static class WorkflowEndpoints
{
    public static object PublicAlert(Alert a,string? name=null,bool hasPhoto=false,int? part=null)
    {
        var unit=AlertEngine.RuleKinds.First(x=>x.Kind==a.Kind).Unit;
        var high=a.Kind is "promedio" or "finalizacion" ? a.Observed<=a.Threshold/2 : a.Observed>=a.Threshold*2;
        var priority=high?"Alta":a.Kind=="pendientes"?"Informativa":"Moderada";
        return new { a.Id,a.StudentId,student=name,hasPhoto,part,a.Kind,rule=AlertEngine.RuleName(a.Kind),
            a.State,a.Activity,a.ActivityId,a.Indicator,a.Observed,a.Threshold,unit,priority,a.Date,a.EvidenceDate,
            evidence=Json.Read<EvidenceValue[]>(a.Evidence)??[] };
    }
    public static object PublicRecommendation(Recommendation r) => new { r.Id,r.StudentId,r.Activity,r.Action,r.Objective,
        evidence=Json.Read(r.Evidence),r.State,r.Observations,history=Json.Read(r.History),r.Origin,r.Date };
    public static void MapWorkflows(this RouteGroupBuilder api, bool alertsEndpoints, bool recommendationsEndpoints, bool reportsEndpoints, bool auditEndpoints)
    {
        var app=api.MapGroup("").RequireAuthorization().WithTags("Seguimiento");
        if (alertsEndpoints)
        {
            app.MapGet("/cursos/{id:int}/alertas",async (int id,int? studentId,string? state,string? kind,int? page,int? size,ClaimsPrincipal user,
                Access access,AlertsDb db,AcademicDb academic,CancellationToken ct) =>
            {
                var course=await access.Course(user,id,ct);
                if(studentId.HasValue) await access.Student(id,studentId.Value,ct);
                var (p,n)=ApiText.Paging(page,size);
                var query=db.Alerts.AsNoTracking().Where(x=>x.CourseId==id && (state==null||x.State==state) && (kind==null||x.Kind==kind) &&
                    (studentId==null||x.StudentId==studentId));
                var rows=await query.OrderByDescending(x=>x.Date).ThenBy(x=>x.Id).Skip((p-1)*n).Take(n).ToArrayAsync(ct);
                var ids=rows.Select(a=>a.StudentId).ToArray();
                var names=await academic.Students.Where(s=>ids.Contains(s.Id)).ToDictionaryAsync(s=>s.Id,s=>new {s.Name,s.PhotoPath},ct);
                var layout=await academic.Evaluations.AsNoTracking().Where(e=>e.CourseId==id).Select(e=>e.Layout).SingleOrDefaultAsync(ct);
                var activities=rows.Select(x=>x.ActivityId).OfType<int>().Distinct().ToArray();
                var keys=await academic.Activities.AsNoTracking().Where(x=>x.CourseId==id&&activities.Contains(x.Id)).ToDictionaryAsync(x=>x.Id,x=>x.RemoteKey,ct);
                var parts=(layout==null?[]:Json.Read<EvaluationPart[]>(layout)??[]).SelectMany(p=>p.Components
                    .SelectMany(c=>c.Items.Select(i=>(i.Key,p.Number)))).GroupBy(x=>x.Key).ToDictionary(x=>x.Key,x=>(int?)x.First().Number);
                return new { items=rows.Select(a=>PublicAlert(a,names.GetValueOrDefault(a.StudentId)?.Name,
                    names.GetValueOrDefault(a.StudentId)?.PhotoPath is { Length:>0 },
                    a.ActivityId is int activity?parts.GetValueOrDefault(keys.GetValueOrDefault(activity)??""):null)),
                    total=await query.CountAsync(ct),page=p,size=n,
                    data=Notice(course) };
            });
            app.MapGet("/cursos/{id:int}/alertas/reglas",async (int id,ClaimsPrincipal user,Access access,AlertEngine engine,CancellationToken ct) =>
            {
                await access.Course(user,id,ct);
                return await RuleRows(engine,id,ct);
            });
            app.MapPut("/cursos/{id:int}/alertas/reglas",async (int id,RuleInput[] body,ClaimsPrincipal user,Access access,AlertEngine engine,AuditTrail audit,CancellationToken ct) =>
            {
                await access.Course(user,id,ct);
                await engine.SaveRules(id,body,ct);
                await audit.Record(Access.UserId(user),id,"Reglas","Correcto","Reglas académicas actualizadas.",ct:ct);
                return await RuleRows(engine,id,ct);
            });
            app.MapPost("/cursos/{id:int}/alertas/evaluar",async (int id,ClaimsPrincipal user,Access access,AlertEngine engine,CancellationToken ct) =>
            {
                var (created,message)=await engine.Evaluate(await access.Course(user,id,ct),ct);
                return new { created,message };
            });
            app.MapPatch("/alertas/{id:guid}/estado",async (Guid id,StateInput body,ClaimsPrincipal user,Access access,AlertsDb db,AuditTrail audit,CancellationToken ct) =>
            {
                var a=await db.Alerts.FindAsync([id],ct)??throw new ApiError(404,"Alerta no disponible.");
                await access.Course(user,a.CourseId,ct);
                if(body.State is not ("Vigente" or "Revisada" or "Descartada")) throw new ApiError(400,"Selecciona un estado válido.");
                a.State=body.State; await db.SaveChangesAsync(ct);
                await audit.Record(Access.UserId(user),a.CourseId,"Alertas","Correcto",$"Estado de alerta: {a.State}.",ct:ct);
                return PublicAlert(a);
            });
        }
        if (recommendationsEndpoints)
        {
            app.MapGet("/cursos/{id:int}/recomendaciones",async (int id,int? studentId,string? state,int? page,int? size,ClaimsPrincipal user,
                Access access,AcademicDb db,CancellationToken ct) =>
            {
                var c=await access.Course(user,id,ct);
                if(studentId.HasValue) await access.Student(id,studentId.Value,ct);
                var (p,n)=ApiText.Paging(page,size);
                var q=db.Recommendations.AsNoTracking().Where(x=>x.CourseId==id&&(state==null||x.State==state)&&(studentId==null||x.StudentId==studentId));
                var rows=await q.OrderByDescending(x=>x.Date).ThenBy(x=>x.Id).Skip((p-1)*n).Take(n).ToListAsync(ct);
                return new { items=rows.Select(PublicRecommendation),total=await q.CountAsync(ct),page=p,size=n,data=Notice(c) };
            });
            app.MapPost("/cursos/{id:int}/recomendaciones/generar",async (int id,TargetInput body,HttpContext ctx,Access access,AcademicDb db,AlertsDb alerts,
                Analytics analytics,AuditTrail audit,AgentBridge agent,CancellationToken ct) =>
            {
                var c=await access.Course(ctx.User,id,ct);
                if(ctx.Request.Query["pedagogica"]=="true")
                {
                    var teacher=StudyPlanner.Teacher(ctx.User);
                    if(body.StudentId.HasValue)throw new ApiError(400,"Usa el perfil del estudiante para la propuesta individual.");
                    var result=await agent.Query(ctx,id,null,"Prepara propuestas pedagógicas grupales para el curso.",[],ct,study:new("analysis",Group:true));
                    var group=StudyValidation.Group(result);
                    if(group==null)
                    {
                        if(result.Array("studyFailures").Length>0)throw new ApiError(422,result.Text("answer"));
                        return Results.Ok(new {count=0,message=result.Text("answer")});
                    }
                    var rows=group.Text.Recommendations.Select(r=>
                    {
                        var e=group.Evidence.First(x=>x.Id==r.Evidence[0]);
                        var refs=r.Evidence.Concat(r.Intervention!.Resources).ToHashSet();
                        return new Recommendation {CourseId=id,Activity=r.Activity,Action=r.Exercise,Objective=r.Objective,
                            Origin=group.ModelApplied?"Qwen3 · "+group.Model:"Verificación de registros",Key=$"pedagogica:{Guid.NewGuid():N}",
                            Evidence=Json.Write(new {activity=e.Activity,indicator="Promedio de la actividad",value=e.Grade,unit="puntos / 10",
                                date=e.Date??group.Source.Synced,source=group.Source.Source,graded=e.Records,pedagogy=r,
                                references=group.Evidence.Where(x=>refs.Contains(x.Id)),limitation=group.Text.Limitation})};
                    }).ToArray();
                    db.Recommendations.AddRange(rows);
                    await db.SaveChangesAsync(ct);
                    await audit.Record(teacher,id,"Recomendaciones","Correcto",$"Intervenciones grupales validadas: {rows.Length}.",ct:ct);
                    return Results.Ok(new {count=rows.Length,message="Intervenciones grupales guardadas para revisión docente."});
                }
                if(body.StudentId.HasValue) await access.Student(id,body.StudentId.Value,ct);
                var data=await analytics.Load(c,ct,body.StudentId);
                if(c.Partial||c.Synced==null) return Results.Ok(new { count=0,message="Datos insuficientes. Actualiza el curso antes de generar recomendaciones." });
                var signals=await alerts.Alerts.Where(a=>a.CourseId==id&&a.State=="Vigente"&&
                    (!body.StudentId.HasValue||a.StudentId==body.StudentId)).OrderByDescending(x=>x.Date).Take(12).ToArrayAsync(ct);
                var existing=(await db.Recommendations.Where(r=>r.CourseId==id).Select(r=>r.Key).ToArrayAsync(ct)).ToHashSet();
                var templates=new List<Recommendation>();
                foreach(var a in signals.Take(8))
                {
                    var key=$"alerta:{a.Id}";
                    if(!existing.Add(key)) continue;
                    string act=a.Kind switch
                    {
                        "atraso"=>$"Revisar la consigna de «{a.Activity}» en una tutoría breve, acordar un avance verificable y solicitar una entrega de recuperación.",
                        "descenso"=>$"Revisar los errores de «{a.Activity}» junto al estudiante y proponer dos ejercicios graduados antes de la siguiente evaluación.",
                        "finalizacion"=>"Dividir las actividades con seguimiento pendiente en dos bloques y comprobar las entregas en una revisión individual.",
                        _=>$"Planificar una sesión guiada de refuerzo sobre «{a.Activity}» y registrar una práctica de comprobación."
                    };
                    templates.Add(new Recommendation { CourseId=id,StudentId=a.StudentId,Activity=a.Activity,Action=act,
                        Objective="Comprobar avances en una práctica posterior con la rúbrica de la actividad.",
                        Key=key,Evidence=Json.Write(new { activity=a.Activity,indicator=a.Indicator,value=a.Observed,unit=AlertEngine.RuleKinds.First(x=>x.Kind==a.Kind).Unit,
                            date=a.EvidenceDate??a.Date,source=data.Notice.Source,alertId=a.Id }) });
                }
                if(body.StudentId==null)
                {
                    var s=await AcademicEndpoints.GroupSettings(db,id,ct);
                    foreach(var row in Analytics.Group(data,s.LowThreshold,s.MinimumGrades).Where(x=>x.Low && x.Date.HasValue).Take(4))
                    {
                        if(!existing.Add($"grupo:{row.Id}")) continue;
                        templates.Add(new Recommendation { CourseId=id, Key=$"grupo:{row.Id}", Activity=row.Name,
                            Action=$"Realizar una corrección comentada de «{row.Name}», con un ejemplo resuelto y una práctica breve que evalúe el mismo objetivo.",
                            Objective="Comparar el dominio de la actividad en una evaluación formativa.",
                            Evidence=Json.Write(new { activity=row.Name,indicator="Promedio de la actividad",value=row.Average,unit="puntos / 10",date=row.Date,
                                source=data.Notice.Source,graded=row.GradeCount }) });
                    }
                }
                if(templates.Count>0 && ctx.Request.Query["asistida"]=="true")
                {
                    var proposal=await agent.Propose(ctx,id,templates[0].StudentId,templates[0].Activity,ct);
                    if(proposal.Length>0)
                    {
                        templates[0].Action=proposal;
                        templates[0].Origin="UTAIA Assistant · propuesta de IA";
                    }
                }
                db.Recommendations.AddRange(templates);
                await db.SaveChangesAsync(ct);
                await audit.Record(Access.UserId(ctx.User),id,"Recomendaciones","Correcto",$"Propuestas generadas: {templates.Count}.",ct:ct);
                return Results.Ok(new { count=templates.Count,message=templates.Count>0?"Propuestas vinculadas a evidencia.":
                    signals.Length>0?"Las señales ya tienen propuestas registradas.":"Datos insuficientes para proponer una intervención específica." });
            });
            app.MapPatch("/recomendaciones/{id:guid}/estado",async (Guid id,StateInput body,ClaimsPrincipal user,Access access,AcademicDb db,AuditTrail audit,CancellationToken ct) =>
            {
                var row=await db.Recommendations.FindAsync([id],ct)??throw new ApiError(404,"Recomendación no disponible.");
                await access.Course(user,row.CourseId,ct);
                if(body.State is not ("Aceptada" or "Ajustada" or "Descartada")) throw new ApiError(400,"Selecciona un estado válido.");
                if(body.State=="Ajustada") row.Action=ApiText.Required(body.Action,1200,"La acción");
                if(body.Observations!=null) row.Observations=ApiText.Optional(body.Observations,1200,"La observación");
                row.State=body.State;
                var history=(Json.Read<List<HistoryEvent>>(row.History)??[]).TakeLast(49).ToList();
                history.Add(new(DateTime.UtcNow,row.State,Access.UserId(user),row.Observations,row.Action));
                row.History=Json.Write(history);
                await db.SaveChangesAsync(ct);
                await audit.Record(Access.UserId(user),row.CourseId,"Recomendaciones","Correcto",$"Propuesta {row.State.ToLowerInvariant()}.",ct:ct);
                return PublicRecommendation(row);
            });
        }
        if (reportsEndpoints)
        {
            app.MapGet("/cursos/{id:int}/informes",async (int id,int? page,int? size,int? studentId,ClaimsPrincipal user,Access access,ReportsDb db,CancellationToken ct) =>
            {
                await access.Course(user,id,ct);
                var (p,n)=ApiText.Paging(page,size);
                var q=db.Reports.AsNoTracking().Where(x=>x.CourseId==id&&(studentId==null||x.StudentId==studentId));
                var rows=await q.OrderByDescending(r=>r.Date).ThenBy(x=>x.Id).Skip((p-1)*n).Take(n).Select(x=>new { x.Id,x.Title,x.Date,x.StudentId }).ToListAsync(ct);
                return new { items=rows,total=await q.CountAsync(ct),page=p,size=n };
            });
            app.MapPost("/cursos/{id:int}/informes",async (int id,ReportOptions target,HttpContext ctx,Access access,ReportGenerator generator,
                IdentityDb identity,AcademicDb academic,AgentBridge bridge,AuditTrail audit,MoodleDb moodleDb,MoodleClient moodle,CancellationToken ct) =>
            {
                target=ReportContent.Validate(target);
                var user=ctx.User;
                var course=await access.Course(user,id,ct);
                var account=Access.UserId(user);
                System.Text.Json.JsonElement analysis=default,proposals=default;
                if(target.ExchangeId is Guid exchangeId)
                {
                    var exchange=await (from e in academic.Exchanges.AsNoTracking() join conversation in academic.Conversations.AsNoTracking()
                        on e.ConversationId equals conversation.Id where e.Id==exchangeId&&conversation.AccountId==account&&conversation.CourseId==id
                        select e.Response).SingleOrDefaultAsync(ct)??throw new ApiError(404,"Análisis del asistente no disponible.");
                    analysis=Json.Read(exchange);
                    var selected=analysis.Int("studentId");
                    if(target.StudentId.HasValue&&target.StudentId!=selected)throw new ApiError(400,"El estudiante debe coincidir con el análisis original.");
                    target=target with {StudentId=selected>0?selected:null,Part=analysis.Prop("academic").Int("part") is (1 or 2) and var part?part:target.Part};
                }
                byte[]? photo=null;
                if(target.StudentId.HasValue)
                {
                    var student=(await access.Student(id,target.StudentId.Value,ct)).Student;
                    if(target.IncludePhoto==true&&student.PhotoPath.Length>0)
                    {
                        var setup=await moodleDb.Settings.FindAsync([1],ct);
                        if(setup!=null&&setup.Url==course.Origin)
                        {
                            var file=await moodle.Photo(setup,student.PhotoPath,ct);
                            if(file is {Type:"image/png" or "image/jpeg"})photo=file.Value.Bytes;
                        }
                    }
                }
                var tick=System.Diagnostics.Stopwatch.StartNew();
                var author=await identity.Accounts.Where(a=>a.Id==account).Select(a=>a.Name).SingleOrDefaultAsync(ct);
                if(target.IncludeAi==true)
                {
                    var scope=target.Part==1?" en el primer parcial":target.Part==2?" en el segundo parcial":"";
                    try { proposals=await bridge.Query(ctx,id,target.StudentId,$"Genera recomendaciones pedagógicas personalizadas para cada estudiante{scope}.",[],ct); }
                    catch(ApiError error) when(error.Status is 429 or 502 or 503 or 504) { }
                    var current=await academic.Courses.AsNoTracking().Where(c=>c.Id==id).Select(c=>c.Synced).SingleAsync(ct);
                    if(current!=course.Synced)throw new ApiError(409,"Los datos cambiaron durante la consulta. Genera el informe para la última sincronización.");
                }
                var report=await generator.Generate(course,target,ct,author,proposals,analysis,photo);
                await audit.Record(account,id,"Informes","Correcto","Informe académico generado.",tick.ElapsedMilliseconds,ct);
                return Results.Created($"/api/informes/{report.Id}",new {report.Id,report.Title,report.Date});
            });
            app.MapGet("/informes/{id:guid}",async (Guid id,ClaimsPrincipal user,Access access,ReportsDb db,CancellationToken ct) =>
            {
                var report=await db.Reports.FindAsync([id],ct)??throw new ApiError(404,"Informe no disponible.");
                await access.Course(user,report.CourseId,ct);
                return new {report.Id,report.Title,report.Date,payload=Json.Read(report.Payload)};
            });
            app.MapGet("/informes/{id:guid}/descarga",async (Guid id,bool? inline,ClaimsPrincipal user,Access access,ReportsDb db,ReportGenerator generator,CancellationToken ct) =>
            {
                var report=await db.Reports.FindAsync([id],ct)??throw new ApiError(404,"Informe no disponible.");
                await access.Course(user,report.CourseId,ct);
                return Results.File(generator.Pdf(report),"application/pdf",inline==true?null:$"UTAIA-{id.ToString()[..8]}.pdf");
            });
        }
        if (auditEndpoints) api.MapGet("/auditoria",async (string? type,string? result,string? q,DateTime? from,DateTime? to,int? page,int? size,
            AuditDb db,IdentityDb identity,CancellationToken ct) =>
        {
            var (p,n)=ApiText.Paging(page,size);
            var search=ApiText.Optional(q,120,"La búsqueda").ToLowerInvariant();
            from=ApiText.Date(from);to=ApiText.Date(to);
            var query=db.Events.AsNoTracking().Where(a=>(type==null||a.Type==type)&&(result==null||a.Result==result)&&
                (from==null||a.Date>=from)&&(to==null||a.Date<=to)&&
                (a.Detail.ToLower().Contains(search)||a.Type.ToLower().Contains(search)));
            var rows=await query.OrderByDescending(a=>a.Date).ThenByDescending(a=>a.Id).Skip((p-1)*n).Take(n).ToArrayAsync(ct);
            var ids=rows.Select(x=>x.AccountId).OfType<int>().ToArray();
            var names=await identity.Accounts.Where(a=>ids.Contains(a.Id)).ToDictionaryAsync(a=>a.Id,a=>a.Name,ct);
            var types=await db.Events.Select(x=>x.Type).Distinct().OrderBy(x=>x).ToListAsync(ct);
            return new { items=rows.Select(a=>new {a.Id,a.AccountId,user=a.AccountId is int uid?names.GetValueOrDefault(uid)??$"Usuario #{uid}":"Sistema",
                a.CourseId,a.Type,a.Result,a.Detail,a.DurationMs,a.Date}),total=await query.CountAsync(ct),page=p,size=n, types };
        }).RequireAuthorization(Roles.Admin).WithTags("Auditoría");
    }
    private sealed record HistoryEvent(DateTime Date,string State,int By,string Observations,string Action);
    private static AcademicNotice Notice(Course c) => new(c.Demo?"Datos ficticios UTAIA":"Moodle",c.Synced,c.Partial,
        c.Synced<DateTime.UtcNow.AddDays(-2),Json.Read<string[]>(c.ImportWarnings)??[]);
    private static async Task<object[]> RuleRows(AlertEngine engine,int id,CancellationToken ct) =>
        (await engine.Rules(id,ct)).Select(r=>
        {
            var def=AlertEngine.RuleKinds.First(x=>x.Kind==r.Kind);
            return (object)new {r.Kind,r.Active,r.Threshold,def.Unit,def.Name,def.Max};
        }).ToArray();
}
