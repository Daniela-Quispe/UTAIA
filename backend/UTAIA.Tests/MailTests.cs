using System.Security.Claims;
using MailKit.Net.Smtp;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using MimeKit;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;
using Xunit;

namespace Utaia.Tests;

public sealed class MailTests
{
    private const string Address="student@valid-lab-address.net";

    [Fact]
    public async Task NoCredentialsAndSimulationNeverConnect()
    {
        var settings=new GmailSettings(new ConfigurationBuilder().Build());
        Assert.Equal("Simulado",settings.Mode);
        Assert.Equal(MailResult.Failed,(await new GmailSmtp(settings).Verify(default)).Status);
        var incomplete=new GmailSettings(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {["UTAIA_MAIL_MODE"]="smtp",["UTAIA_SMTP_ENABLE_REAL"]="1",["UTAIA_SMTP_USER"]="sender@gmail.com"}).Build());
        Assert.True(incomplete.Requested);
        Assert.False(incomplete.Enabled);
        Assert.Equal("Simulado",incomplete.Mode);
        Assert.Equal(MailResult.Failed,(await new GmailSmtp(incomplete).Verify(default)).Status);
        Assert.Equal(MailResult.Failed,GmailSmtp.Rejected(535,SmtpErrorCode.UnexpectedStatusCode).Status);
        Assert.Contains("límite",GmailSmtp.Rejected(452,SmtpErrorCode.MessageNotAccepted).Detail);
    }

    [Fact]
    public void InterruptedSubmissionRemainsBlockedAfterItsReservationExpires()
    {
        var row=new StudyPlan {State=StudyPlanner.Approved,DeliveryStatus=StudyDelivery.Sending,
            Attempted=DateTime.UtcNow-StudyDelivery.Reservation-TimeSpan.FromSeconds(1)};
        Assert.Equal(MailResult.Unknown,StudyDelivery.Status(row));
        var error=Assert.Throws<ApiError>(()=>StudyPlanner.Check(row,row.Revision));
        Assert.Equal(409,error.Status);
    }

    [Theory]
    [InlineData(MailResult.Accepted,"Enviado",1)]
    [InlineData(MailResult.Unknown,"Aprobado",1)]
    [InlineData(MailResult.Failed,"Aprobado",2)]
    public async Task DurableReservationAndRetryDependOnKnownOutcome(string outcome,string state,int sends)
    {
        await using var connection=new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var auditConnection=new SqliteConnection("Data Source=:memory:");
        await auditConnection.OpenAsync();
        await using var academic=new AcademicDb(new DbContextOptionsBuilder<AcademicDb>().UseSqlite(connection).Options);
        await using var audits=new AuditDb(new DbContextOptionsBuilder<AuditDb>().UseSqlite(auditConnection).Options);
        await academic.Database.EnsureCreatedAsync();
        await audits.Database.EnsureCreatedAsync();
        var privacy=new StudyPrivacy(new EphemeralDataProtectionProvider());
        var id=Guid.NewGuid();
        var c=new Course {Id=1,Name="Curso de prueba",Synced=DateTime.UtcNow};
        var plan=new StudyPlan {Id=id,SeriesId=id,CourseId=1,StudentId=2,TeacherId=3,State=StudyPlanner.Approved,
            ProtectedApprovedPdf=privacy.ProtectPdf([1,2,3]),Payload=Json.Write(Document())};
        academic.AddRange(c,new Student {Id=2,Name="Estudiante de prueba"},new Enrollment {CourseId=1,StudentId=2},
            new StudentContact {CourseId=1,StudentId=2,ProtectedAddress=privacy.ProtectAddress(Address)},plan);
        await academic.SaveChangesAsync();
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {["UTAIA_MAIL_MODE"]="smtp",["UTAIA_SMTP_ENABLE_REAL"]="1",["UTAIA_SMTP_USER"]="sender@gmail.com",["UTAIA_SMTP_APP_PASSWORD"]="abcdefghijklmnop"}).Build();
        var gateway=new Probe(async mail=>
        {
            await using var other=new AcademicDb(new DbContextOptionsBuilder<AcademicDb>().UseSqlite(connection).Options);
            Assert.Equal(StudyDelivery.Sending,(await other.StudyPlans.SingleAsync()).DeliveryStatus);
            Assert.Equal(StudyDelivery.Sending,(await other.StudyMailAttempts.OrderByDescending(x=>x.Number).FirstAsync()).Status);
            Assert.Equal(new byte[]{1,2,3},Convert.FromBase64String(mail.Attachment));
            Assert.Equal("utaia-plan-"+id.ToString("N")+"@utaia.local",mail.MessageId);
            return new(outcome,"Respuesta del transporte de prueba.");
        });
        var service=new StudyDelivery(academic,new Access(academic,new AuditTrail(audits)),privacy,null!,new AuditTrail(audits),new GmailSettings(config),gateway);
        var teacher=new ClaimsPrincipal(new ClaimsIdentity([new("sub","3"),new(ClaimTypes.Role,Roles.Teacher)],"prueba"));
        static string Token(StudyPrivacy locker,StudyPlan item,string address)=>locker.ConfirmMail(Json.Write(new MailConfirmation(item.Id,item.Revision,address,"SMTP")));
        var invalid=await Assert.ThrowsAsync<ApiError>(()=>service.Send(teacher,plan,c,plan.Revision,true,null,default));
        Assert.Equal(409,invalid.Status);
        await service.Send(teacher,plan,c,plan.Revision,true,Token(privacy,plan,Address),default);
        await service.Send(teacher,plan,c,plan.Revision,true,Token(privacy,plan,Address),default);
        Assert.Equal(state,plan.State);
        Assert.Equal(sends,gateway.Calls);
        Assert.Equal(sends,await academic.StudyMailAttempts.CountAsync());
        Assert.All(await audits.Events.ToArrayAsync(),e=>Assert.DoesNotContain(Address,e.Detail));
    }

    [Fact]
    public void MimeContainsEscapedHtmlTextAndTheExactPdf()
    {
        var doc=Document() with {Student="<script>Prueba</script>"};
        var message=StudyMailContent.Build(Address,new StudyPlan(),doc,"SMTP",false,[8,9,10]);
        Assert.DoesNotContain("<script>",message.Html);
        Assert.Contains("&lt;script&gt;",message.Html);
        using var mime=GmailSmtp.Message(message,"sender@gmail.com");
        Assert.Contains("Motivo académico",mime.TextBody);
        Assert.Contains("Asistencia Académica",mime.HtmlBody);
        var part=Assert.IsType<MimePart>(Assert.Single(mime.Attachments));
        using var encoded=new MemoryStream();
        Assert.NotNull(part.Content);
        part.Content.DecodeTo(encoded);
        Assert.Equal(new byte[]{8,9,10},encoded.ToArray());
    }

    [Fact]
    public void PdfForLegacySentPlanUsesItsOriginalMailboxAttachment()
    {
        var privacy=new StudyPrivacy(new EphemeralDataProtectionProvider());
        var legacy=new StudyPlan {State=StudyPlanner.Sent};
        legacy.ProtectedDelivery=privacy.ProtectMailbox(Json.Write(new
        {
            to=Address,subject="Plan de prueba",body="Mensaje de prueba",filename="plan.pdf",attachment=Convert.ToBase64String([1,2,3])
        }));
        var delivery=new StudyDelivery(null!,null!,privacy,null!,null!,null!,null!);
        Assert.Equal(new byte[]{1,2,3},delivery.Pdf(legacy));
    }

    private static StudyDocument Document()=>new("Curso ficticio","Noviembre","Estudiante de prueba","Docente de prueba",
        new StudyProposal(2,new(),new("Revisar el avance.",[],[],["Práctica de prueba"],["Objetivo"],[],[],[],[],[],null),
            [],new("Moodle",DateTime.UtcNow,false,false,[]),false));

    private sealed class Probe(Func<StudyMail,Task<MailResult>> submit) : IGmailSmtp
    {
        public int Calls { get; private set; }
        public Task<MailResult> Verify(CancellationToken ct)=>Task.FromResult(new MailResult(MailResult.Connected,"Prueba."));
        public Task<MailResult> Send(StudyMail mail,CancellationToken ct)
        {
            Calls++;
            return submit(mail);
        }
    }
}
