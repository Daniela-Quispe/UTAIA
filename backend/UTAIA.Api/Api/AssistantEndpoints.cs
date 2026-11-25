using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Utaia.Application;
using Utaia.Infrastructure;
using Utaia.Domain;

namespace Utaia.Api;

public sealed record ConsultInput(int CourseId,int? StudentId,Guid? ConversationId,string? Question);
public sealed record RenameInput(string? Title);

public sealed class AgentBridge(IHttpClientFactory factory,IConfiguration cfg, AuditTrail audit)
{
    private string Base => (cfg["UTAIA_ASSISTANT_URL"] ?? "http://127.0.0.1:8000").TrimEnd('/');
    public async Task<object> State(CancellationToken ct)
    {
        try
        {
            using var timer=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timer.CancelAfter(TimeSpan.FromSeconds(3));
            using var http=factory.CreateClient("assistant");
            using var response=await http.GetAsync($"{Base}/health",timer.Token);
            if(response.IsSuccessStatusCode)
                return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:timer.Token));
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException) { }
        return new { available=false, model=cfg["UTAIA_MODEL"]??"qwen3:4b-instruct", message="El servicio de inteligencia artificial no está disponible." };
    }
    public async Task<string> Propose(HttpContext ctx,int course,int? student,string activity,CancellationToken ct)
    {
        var response=await Query(ctx,course,student,
            $"Propón una acción pedagógica breve para la actividad «{activity}», citando la evidencia que muestre esa actividad.",[],ct);
        var evidence=response.Array("evidence").Where(x=>x.Prop("value").Text("Actividad").Equals(activity,StringComparison.OrdinalIgnoreCase))
            .Select(x=>x.Text("id")).Where(x=>x.Length>0).ToHashSet();
        return response.Array("recommendations").Where(x=>x.Array("evidence").Any(r=>r.ValueKind==JsonValueKind.String &&
            evidence.Contains(r.GetString() ?? ""))).Select(x=>x.Text("text")).FirstOrDefault(x=>x.Length>0)??"";
    }
    public async Task<JsonElement> Query(HttpContext ctx,int course,int? student,string question,object[] history,CancellationToken ct)
    {
        var started=Stopwatch.StartNew();
        var account=Access.UserId(ctx.User);
        var key=cfg["UTAIA_AGENT_KEY"];
        var requestToken=ctx.Request.Headers.Authorization.ToString();
        if(!requestToken.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase))
            requestToken="Bearer "+ctx.Request.Cookies[Sessions.SessionCookie];
        try
        {
            if(string.IsNullOrWhiteSpace(key)) throw new ApiError(503,"El agente local no está configurado.");
            using var http=factory.CreateClient("assistant");
            using var call=new HttpRequestMessage(HttpMethod.Post,$"{Base}/consultas");
            call.Headers.TryAddWithoutValidation("X-UTAIA-Service",key);
            call.Headers.Authorization=AuthenticationHeaderValue.Parse(requestToken);
            call.Content=JsonContent.Create(new { courseId=course,studentId=student,question,history });
            using var response=await http.SendAsync(call,ct);
            if(!response.IsSuccessStatusCode)
            {
                var status=(int)response.StatusCode;
                throw new ApiError(status is 403 or 422 or 429 or 503 or 504 ? status : 502,status switch
                {
                    403=>"La consulta está fuera del alcance autorizado.",
                    422=>"No se pudieron verificar evidencias suficientes para responder.",
                    429=>"El modelo está atendiendo otra consulta. Intenta de nuevo.",
                    503=>"El modelo local no está disponible.",
                    504=>"La consulta superó el tiempo de espera del modelo.",
                    _=>"El asistente no pudo entregar una respuesta verificable."
                });
            }
            var data=await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:ct);
            if(data.Prop("answer").ValueKind!=JsonValueKind.String) throw new ApiError(502,"Respuesta del agente no verificable.");
            foreach(var tool in data.Array("tools").Take(12))
            {
                var name=tool.Text("name");
                if(name.Length>64||name.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='_')) continue;
                var success=tool.Is("ok");
                var duration=Math.Clamp(tool.Int("durationMs"),0,120000);
                var evidence=Math.Clamp(tool.Int("evidenceCount"),0,30);
                var anchor=tool.Int("studentId");
                await audit.Record(account,course,"Herramienta",success?"Correcto":"Error",
                    $"{name}; curso #{course}; estudiante {(anchor>0?$"#{anchor}":"—")}; evidencias: {evidence}.",duration,ct);
            }
            await audit.Record(account,course,"Consulta al agente","Correcto","Consulta académica procesada.",started.ElapsedMilliseconds,ct);
            return data;
        }
        catch (Exception ex) when (ex is ApiError or HttpRequestException or JsonException || ex is OperationCanceledException && !ct.IsCancellationRequested)
        {
            await audit.Record(account,course,"Consulta al agente","Error","El agente no entregó una respuesta verificada.",started.ElapsedMilliseconds,ct);
            if(ex is ApiError) throw;
            throw new ApiError(ex is OperationCanceledException ? 504 : 503,"No se obtuvo una respuesta del modelo local.");
        }
    }
}

public static class AssistantEndpoints
{
    public static void MapAssistant(this RouteGroupBuilder api)
    {
        var agent=api.MapGroup("/agente").WithTags("Asistente").RequireAuthorization();
        agent.MapGet("/estado",(AgentBridge bridge,CancellationToken ct)=>bridge.State(ct));
        agent.MapGet("/conversaciones",async (ClaimsPrincipal user,Access access,AcademicDb db,string? q,CancellationToken ct)=>
        {
            var allowed=access.Courses(user);
            var term=ApiText.Optional(q,100,"La búsqueda").ToLowerInvariant();
            return await db.Conversations.AsNoTracking().Where(c=>c.AccountId==Access.UserId(user)&&allowed.Any(a=>a.Id==c.CourseId)&&c.Title.ToLower().Contains(term))
                .OrderByDescending(c=>c.Updated).Take(60).Select(c=>new {c.Id,c.CourseId,c.StudentId,c.Title,c.Updated}).ToArrayAsync(ct);
        });
        agent.MapGet("/conversaciones/{id:guid}",async (Guid id,ClaimsPrincipal user,Access access,AcademicDb db,CancellationToken ct)=>
        {
            var conv=await Owned(id,user,access,db,ct);
            var messages=await db.Exchanges.Where(e=>e.ConversationId==id).OrderByDescending(e=>e.Date).Take(50).ToListAsync(ct);
            messages.Reverse();
            return new { conversation=conv, messages=messages.Select(e=>new {e.Id,e.Question,e.Date,response=Json.Read(e.Response)}) };
        });
        agent.MapPatch("/conversaciones/{id:guid}",async (Guid id,RenameInput body,ClaimsPrincipal user,Access access,AcademicDb db,CancellationToken ct)=>
        {
            var conv=await Owned(id,user,access,db,ct);
            conv.Title=ApiText.Required(body.Title,100,"El título");
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        agent.MapDelete("/conversaciones/{id:guid}",async (Guid id,ClaimsPrincipal user,Access access,AcademicDb db,CancellationToken ct)=>
        {
            var conv=await Owned(id,user,access,db,ct);
            db.Conversations.Remove(conv);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        agent.MapPost("/consultas",async (HttpContext ctx,ConsultInput body,Access access,AcademicDb db,AgentBridge bridge,CancellationToken ct)=>
        {
            var question=ApiText.Required(body.Question,1000,"La pregunta");
            await access.Course(ctx.User,body.CourseId,ct);
            if(body.StudentId.HasValue) await access.Student(body.CourseId,body.StudentId.Value,ct);
            var conversation=body.ConversationId.HasValue?await Owned(body.ConversationId.Value,ctx.User,access,db,ct):null;
            if(conversation!=null && (conversation.CourseId!=body.CourseId||conversation.StudentId!=body.StudentId))
                throw new ApiError(409,"Abre otra conversación para cambiar de contexto.");
            var history=conversation==null?[]:await db.Exchanges.AsNoTracking().Where(e=>e.ConversationId==conversation.Id)
                .OrderByDescending(e=>e.Date).Take(4).ToArrayAsync(ct);
            var context=history.Reverse().Select(e=>(object)new { question=e.Question,answer=Json.Read(e.Response).Text("answer") }).ToArray();
            var response=await bridge.Query(ctx,body.CourseId,body.StudentId,question,context,ct);
            if (conversation==null)
            {
                var title=question.Split('\n')[0];
                conversation=new Conversation { AccountId=Access.UserId(ctx.User),CourseId=body.CourseId,StudentId=body.StudentId,
                    Title=title.Length<=75?title:title[..72]+"…" };
                db.Conversations.Add(conversation);
            }
            conversation.Updated=DateTime.UtcNow;
            db.Exchanges.Add(new Exchange { ConversationId=conversation.Id,Question=question,Response=response.GetRawText() });
            await db.SaveChangesAsync(ct);
            return new { conversationId=conversation.Id, response };
        }).RequireRateLimiting("assistant");
    }

    private static async Task<Conversation> Owned(Guid id,ClaimsPrincipal user,Access access,AcademicDb db,CancellationToken ct)
    {
        var c=await db.Conversations.SingleOrDefaultAsync(x=>x.Id==id&&x.AccountId==Access.UserId(user),ct)
            ??throw new ApiError(404,"Conversación no disponible.");
        await access.Course(user,c.CourseId,ct);
        if(c.StudentId.HasValue) await access.Student(c.CourseId,c.StudentId.Value,ct);
        return c;
    }
}
