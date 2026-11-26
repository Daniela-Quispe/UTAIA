using Microsoft.EntityFrameworkCore;
using Utaia.Api;
using Utaia.Application;
using Utaia.Domain;

namespace Utaia.Infrastructure;

public static class Bootstrap
{
    private static DbContext[] Contexts(IServiceProvider sp) =>
        [sp.GetRequiredService<IdentityDb>(), sp.GetRequiredService<AcademicDb>(), sp.GetRequiredService<MoodleDb>(),
        sp.GetRequiredService<AlertsDb>(), sp.GetRequiredService<ReportsDb>(), sp.GetRequiredService<AuditDb>()];

    public static async Task WriteSchema(IServiceProvider services, string directory)
    {
        Directory.CreateDirectory(directory);
        await using var scope = services.CreateAsyncScope();
        foreach(var db in Contexts(scope.ServiceProvider))
        {
            var file = Path.Combine(directory, $"0001-{db.GetType().Name}.sql");
            await File.WriteAllTextAsync(file, db.Database.GenerateCreateScript());
        }
    }

    public static async Task Initialize(IServiceProvider services, AuthSettings settings)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var auth = sp.GetRequiredService<IdentityDb>();
        var academic = sp.GetRequiredService<AcademicDb>();
        foreach (var db in Contexts(sp))
            await db.Database.EnsureCreatedAsync();
        if (academic.Database.IsSqlite())
            await academic.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS Evaluations (CourseId INTEGER NOT NULL PRIMARY KEY,
                    Layout TEXT NOT NULL, Fingerprint TEXT NOT NULL, FOREIGN KEY (CourseId) REFERENCES Courses(Id) ON DELETE CASCADE);
                """);
        else if (academic.Database.IsSqlServer())
            await academic.Database.ExecuteSqlRawAsync("""
                IF OBJECT_ID(N'dbo.Evaluations', N'U') IS NULL
                    CREATE TABLE dbo.Evaluations (CourseId int NOT NULL PRIMARY KEY, Layout nvarchar(max) NOT NULL, Fingerprint nvarchar(max) NOT NULL,
                    FOREIGN KEY (CourseId) REFERENCES dbo.Courses(Id) ON DELETE CASCADE);
                """);
        await StudySchema.Ensure(academic);
        var passwords = sp.GetRequiredService<Sessions>();
        if (!await auth.Accounts.AnyAsync())
        {
            await Add(settings.Demo ? "admin@utaia.demo" : Environment.GetEnvironmentVariable("UTAIA_ADMIN_EMAIL") ?? "admin@utaia.local",
                "Administración UTAIA", Roles.Admin, settings.AdminPassword);
        }
        if (!settings.Demo) return;
        var teacher = await FindOrAdd("docente@utaia.demo", "María Andrade");
        var restricted = await FindOrAdd("docente-b@utaia.demo", "Álvaro Torres");
        if (await academic.Courses.AnyAsync(c => c.Demo))
        {
            await EnsurePartialDemo();
            return;
        }

        var now = DateTime.UtcNow;
        var roster = new[]
        {
            "Lucía Herrera", "Mateo Paredes", "Camila Morales", "Gabriel Cevallos", "Sofía Molina", "Emilia Vásconez",
            "Daniel Salazar", "Valentina Pérez", "Lucas Núñez", "Isabel Acosta", "Nicolás Lara", "Martina Aguirre",
            "Julieta León", "Paula Medina", "Tomás Romero", "Joaquín Cruz", "Diego Zamora", "Ana Belén Vera",
            "Clara Suárez", "Pedro Beltrán", "Sebastián Ríos", "Mariana Torres", "Elena Vega", "Iván Navarro",
            "Andrea Pinto", "Miguel Álvarez", "Alba Reyes", "Hugo Cárdenas", "Sara Granja", "Darío Dávila",
            "Victoria Andrade", "Adrián Luna"
        };
        var names = new[] { "Metodologías Ágiles", "Arquitectura de Software", "Calidad de Software", "Metodologías Ágiles" };
        var codes = new[] { "ISW-401", "ISW-402", "ISW-403", "ISW-401" };
        var activityNames = new[] { "Diagnóstico de metodologías", "Práctica de Scrum", "Historias de usuario", "Estimación ágil",
            "Tablero Kanban", "Retrospectiva de sprint", "Proyecto integrador", "Lectura · Manifiesto ágil" };
        using var tx = await academic.Database.BeginTransactionAsync();
        for (int c = 0; c < names.Length; c++)
        {
            var course = new Course { Name = names[c], Code = codes[c], Demo = true, MoodleId = c+2, Origin="demo",
                Category = "Ingeniería de Software", Period = c == 3 ? "Enero – junio 2026" : "Julio – diciembre 2026",
                Synced = now, LastAttempt = now, Starts = new DateTime(2026, c == 3 ? 1 : 7, 1, 0,0,0,DateTimeKind.Utc),
                Ends = new DateTime(2026, c == 3 ? 6 : 12, 29, 0,0,0,DateTimeKind.Utc) };
            academic.Courses.Add(course);
            await academic.SaveChangesAsync();
            academic.Assignments.Add(new TeacherCourse { CourseId = course.Id, AccountId = (c == 2 ? restricted : teacher).Id });
            var learners = roster.Take(c == 1 ? 24 : c == 2 ? 14 : 32).Select((s,i) => new Student
                { Name = s, MoodleId = (c+1)*100+i, AcademicCode = $"EST-{(c+1)*100+i}", Origin = "demo" }).ToArray();
            var assessments = activityNames.Select((name,i) => new Activity
            {
                CourseId=course.Id, RemoteKey=$"sample:{i}", Name = c == 1 && i is 1 or 2 ? (i == 1 ? "Patrones de diseño" : "Modelo de componentes") : name,
                Type = i == 7 ? "page" : i is 0 or 3 ? "quiz" : "assign", Min=0, Max = i == 7 ? null : i % 2 == 0 ? 10 : 20,
                Due = now.Date.AddDays(c == 3 ? -200 + 10*i : -39+6*i), Evaluated = i < 7 ? now.Date.AddDays(c == 3 ? -200 + 10*i : -39+6*i) : null,
                TrackCompletion = true
            }).ToArray();
            academic.Students.AddRange(learners);
            academic.Activities.AddRange(assessments);
            await academic.SaveChangesAsync();
            academic.Enrollments.AddRange(learners.Select(s => new Enrollment { CourseId = course.Id, StudentId = s.Id }));
            for (int i = 0; i < learners.Length; i++)
            for (int j = 0; j < assessments.Length; j++)
            {
                var task = assessments[j];
                var sample = new[] { 6.7m, 7.8m, 7.35m, 8.6m, 7.05m, 8.54m, 8.9m };
                var variance = (i % 9 - 3.8m) / 2.3m + (i * 7 % 11 - 5) / 10m;
                bool pending = j is 4 or 5 && (i is 1 or 11 or 19);
                bool waiting = j == 6 && (i == 1 || i >= learners.Length - 4);
                bool graded = j < 7 && i < learners.Length - 2 && !pending && !waiting && !(j == 6 && c == 2 && i > 1);
                var score = (j < 7 ? sample[j] : 0) + variance + (c == 3 ? -.38m : 0);
                if (j == 6 && i is 0 or 5 or 14) score -= 4.5m;
                if (j == 0 && i == 4) score = 0;
                var normalized = Math.Clamp(score,0,10);
                academic.Records.Add(new ActivityRecord { CourseId=course.Id, ActivityId=task.Id, StudentId=learners[i].Id,
                    GradeKnown = task.Max.HasValue, Grade = graded ? Analytics.Round(normalized * task.Max!.Value / 10) : null,
                    GradedAt = graded ? task.Evaluated : null, Complete = j == 7 ? i % 4 != 0 : graded || waiting,
                    Submitted = task.Type == "assign" ? graded || waiting : null, SubmittedAt = graded || waiting ? task.Due?.AddDays(-1) : null });
            }
            await academic.SaveChangesAsync();
        }
        await tx.CommitAsync();
        var alerts = sp.GetRequiredService<AlertEngine>();
        foreach (var course in await academic.Courses.Where(c=>c.Demo).ToListAsync())
            await alerts.Evaluate(course, CancellationToken.None);
        await EnsurePartialDemo();

        async Task EnsurePartialDemo()
        {
            if (await academic.Courses.AnyAsync(c=>c.Demo&&c.Code=="ISW-DEMO-PARCIAL")) return;
            var course=new Course { Name="Seminario de Integración", Code="ISW-DEMO-PARCIAL", Origin="demo",
                Demo=true, MoodleId=12, Category="Ingeniería de Software", Period="Julio – diciembre 2026",
                Synced=DateTime.UtcNow, LastAttempt=DateTime.UtcNow, Partial=true,
                ImportWarnings=Json.Write(new[]{"La muestra ficticia no contiene calificaciones ni evidencias de finalización."}) };
            await using var demoTransaction=await academic.Database.BeginTransactionAsync();
            academic.Courses.Add(course);
            await academic.SaveChangesAsync();
            academic.Assignments.Add(new TeacherCourse { CourseId=course.Id, AccountId=teacher.Id });
            await academic.SaveChangesAsync();
            await demoTransaction.CommitAsync();
        }

        async Task<Account> FindOrAdd(string email, string name) =>
            await auth.Accounts.SingleOrDefaultAsync(u=>u.Email==email) ?? await Add(email,name,Roles.Teacher,settings.DemoPassword);
        async Task<Account> Add(string email, string name, string role, string password)
        {
            if (password.Length < 12) throw new InvalidOperationException($"Configura una contraseña inicial segura para {role}.");
            var account = new Account { Email = email, Name=name, Role=role };
            account.PasswordHash = passwords.Protect(account, password);
            auth.Accounts.Add(account);
            await auth.SaveChangesAsync();
            return account;
        }
    }

    public static async Task RecoverMoodleRuns(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MoodleDb>();
        await db.Runs.Where(x => x.Status == "En curso").ExecuteUpdateAsync(x => x
            .SetProperty(v => v.Status, "Fallida").SetProperty(v => v.Finished, DateTime.UtcNow)
            .SetProperty(v => v.Stage, "Interrumpida por reinicio"));
    }
}
