using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Utaia.Application;
using Utaia.Domain;
using Utaia.Infrastructure;
using Xunit;

namespace Utaia.Tests;

public sealed class MoodleTests
{
    [Fact]
    public async Task MalformedGradeItemIsReportedAndValidItemsAreKept()
    {
        await using var academicConn = new SqliteConnection("Data Source=:memory:");
        await using var alertConn = new SqliteConnection("Data Source=:memory:");
        await using var auditConn = new SqliteConnection("Data Source=:memory:");
        await using var syncConn = new SqliteConnection("Data Source=:memory:");
        foreach (var conn in new[] { academicConn, alertConn, auditConn, syncConn }) await conn.OpenAsync();
        await using var academic = new AcademicDb(Options<AcademicDb>(academicConn));
        await using var notifications = new AlertsDb(Options<AlertsDb>(alertConn));
        await using var audit = new AuditDb(Options<AuditDb>(auditConn));
        await using var sync = new MoodleDb(Options<MoodleDb>(syncConn));
        foreach (var db in new DbContext[] { academic, notifications, audit, sync }) await db.Database.EnsureCreatedAsync();
        using var http = new HttpClient(new GradeFixture());
        var client = new MoodleClient(http, new ConfigurationBuilder().Build(), new EphemeralDataProtectionProvider());
        sync.Settings.Add(new() { Url="http://127.0.0.1:8080", ProtectedToken=client.Protect("ficticio") });
        var run = new SyncRun();
        sync.Runs.Add(run);
        await sync.SaveChangesAsync();

        var importer = new MoodleImport(client, academic, sync, new AlertEngine(notifications,new Analytics(academic)), new AuditTrail(audit),
            new StudyPrivacy(new EphemeralDataProtectionProvider()));
        await importer.Execute(run, CancellationToken.None);

        Assert.Equal("Con errores",run.Status);
        Assert.Contains(Json.Read<string[]>(run.Errors)!, warning=>warning.Contains("ítem #21",StringComparison.Ordinal));
        Assert.Single(await academic.Courses.ToListAsync());
        var grade=await academic.Records.SingleAsync();
        Assert.Equal(8m,grade.Grade);
        Assert.Equal("Justifica la decisión con el resultado observado.",grade.Feedback);
        var assignment=await academic.Activities.SingleAsync(x=>x.Type=="assign");
        Assert.Contains("Contrasta dos hipótesis",assignment.Rubric,StringComparison.Ordinal);
        Assert.DoesNotContain("Criterio borrador",assignment.Rubric,StringComparison.Ordinal);
        Assert.True((await academic.Courses.SingleAsync()).Partial);
        Assert.Contains(await audit.Events.ToListAsync(), evt=>evt.Type=="Sincronización" && evt.Result=="Con errores");
    }

    [Fact]
    public async Task TimeoutRetriesOnceAndReportsSafeError()
    {
        var handler = new TimedOutTransport();
        using var transport = new HttpClient(handler);
        var protection = new EphemeralDataProtectionProvider();
        var config = new ConfigurationBuilder().Build();
        var client = new MoodleClient(transport, config, protection);
        var instance = new MoodSettings { Url="http://127.0.0.1:8080", ProtectedToken=client.Protect("local-test-secret") };
        var error = await Assert.ThrowsAsync<MoodleFailure>(() =>
            client.Call(instance, "core_webservice_get_site_info", CancellationToken.None));
        Assert.Equal("Se agotó el tiempo de espera de Moodle.", error.Message);
        Assert.Equal(2, handler.Attempts);
        Assert.DoesNotContain("local-test-secret", error.ToString());
    }

    private sealed class TimedOutTransport : HttpMessageHandler
    {
        public int Attempts { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Attempts++;
            return Task.FromException<HttpResponseMessage>(new TaskCanceledException("Transport timed out"));
        }
    }

    private static DbContextOptions<T> Options<T>(SqliteConnection connection) where T : DbContext
        => new DbContextOptionsBuilder<T>().UseSqlite(connection).Options;

    private sealed class GradeFixture : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var form = await request.Content!.ReadAsStringAsync(cancellationToken);
            var fn = form.Split('&').Single(part => part.StartsWith("wsfunction=",StringComparison.Ordinal)).Split('=',2)[1];
            var json = fn switch
            {
                "core_webservice_get_site_info" => """
                    {"functions":[{"name":"core_webservice_get_site_info"},{"name":"core_course_get_courses"},
                    {"name":"core_enrol_get_enrolled_users"},{"name":"core_course_get_contents"},{"name":"gradereport_user_get_grade_items"},
                    {"name":"mod_assign_get_assignments"},{"name":"core_grading_get_definitions"}]}
                    """,
                "core_course_get_courses" => """[{"id":2,"fullname":"Curso ficticio","shortname":"LAB"}]""",
                "core_enrol_get_enrolled_users" => """[{"id":10,"fullname":"Estudiante ficticio","roles":[{"shortname":"student"}]}]""",
                "core_course_get_contents" => """[{"modules":[{"id":51,"instance":7,"name":"Contrastar hipótesis","modname":"assign","visible":1}]}]""",
                "mod_assign_get_assignments" => """{"courses":[{"assignments":[]}]}""",
                "core_grading_get_definitions" => """
                    {"areas":[{"cmid":51,"definitions":[{"status":10,"method":"rubric","rubric":{"rubric_criteria":[{"description":"Criterio borrador"}]}},
                    {"status":20,"method":"rubric","rubric":{"rubric_criteria":[{"description":"<b>Contrasta dos hipótesis</b>","levels":[{"definition":"Registra resultados comparables"}]}]}}]}]}
                    """,
                "gradereport_user_get_grade_items" => """
                    {"usergrades":[{"userid":10,"gradeitems":[{"id":21,"itemtype":"manual","itemname":"Dato inválido","graderaw":"invalido","grademax":10},
                    {"id":22,"itemtype":"manual","itemname":"Prueba válida","graderaw":8,"grademax":10,
                    "feedback":"<p>Justifica la decisión con el resultado observado.</p>"}]}]}
                    """,
                _ => throw new InvalidOperationException("Función fuera del contrato de prueba.")
            };
            return new(System.Net.HttpStatusCode.OK) { Content=new StringContent(json) };
        }
    }
}
