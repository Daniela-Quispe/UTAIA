using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Utaia.Domain;

namespace Utaia.Infrastructure;

public sealed class IdentityDb(DbContextOptions<IdentityDb> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Session> Sessions => Set<Session>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Account>().Property(x => x.Email).HasMaxLength(254);
        m.Entity<Account>().Property(x => x.Name).HasMaxLength(120);
        m.Entity<Account>().HasIndex(x => x.Email).IsUnique();
        m.Entity<Session>().Property(x => x.RefreshHash).HasMaxLength(64);
        m.Entity<Session>().HasIndex(x => x.RefreshHash).IsUnique();
        m.Entity<Session>().HasIndex(x => x.Expires);
        m.Entity<Session>().HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
    }
}
public sealed class AcademicDb(DbContextOptions<AcademicDb> options) : DbContext(options)
{
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<TeacherCourse> Assignments => Set<TeacherCourse>();
    public DbSet<ImportedTeacher> ImportedTeachers => Set<ImportedTeacher>();
    public DbSet<Activity> Activities => Set<Activity>();
    public DbSet<ActivityRecord> Records => Set<ActivityRecord>();
    public DbSet<EvaluationSchema> Evaluations => Set<EvaluationSchema>();
    public DbSet<Recommendation> Recommendations => Set<Recommendation>();
    public DbSet<StudentContact> StudentContacts => Set<StudentContact>();
    public DbSet<StudyPlan> StudyPlans => Set<StudyPlan>();
    public DbSet<StudyMailAttempt> StudyMailAttempts => Set<StudyMailAttempt>();
    public DbSet<SmtpCheck> SmtpChecks => Set<SmtpCheck>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Exchange> Exchanges => Set<Exchange>();
    public DbSet<AnalysisSettings> Analysis => Set<AnalysisSettings>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<Course>().Property(x => x.Origin).HasMaxLength(280);
        m.Entity<Course>().Property(x => x.Period).HasMaxLength(120);
        m.Entity<Course>().HasIndex(x => new { x.Origin, x.MoodleId }).IsUnique();
        m.Entity<Course>().HasIndex(x => x.Period);
        m.Entity<Student>().Property(x => x.Origin).HasMaxLength(280);
        m.Entity<Student>().Property(x => x.Name).HasMaxLength(200);
        m.Entity<Student>().HasIndex(x => new { x.Origin, x.MoodleId }).IsUnique();
        m.Entity<Student>().HasIndex(x => x.Name);
        m.Entity<Enrollment>().HasKey(x => new { x.CourseId, x.StudentId });
        m.Entity<Enrollment>().HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        m.Entity<Enrollment>().HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId);
        m.Entity<TeacherCourse>().HasKey(x => new { x.AccountId, x.CourseId });
        m.Entity<TeacherCourse>().HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        m.Entity<ImportedTeacher>().HasKey(x => new { x.CourseId, x.MoodleId });
        m.Entity<ImportedTeacher>().HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        m.Entity<Activity>().Property(x => x.RemoteKey).HasMaxLength(100);
        m.Entity<Activity>().HasIndex(x => new { x.CourseId, x.RemoteKey }).IsUnique();
        m.Entity<Activity>().HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        m.Entity<ActivityRecord>().HasKey(x => new { x.CourseId, x.ActivityId, x.StudentId });
        m.Entity<ActivityRecord>().HasIndex(x => new { x.CourseId, x.StudentId });
        m.Entity<ActivityRecord>().HasOne<Activity>().WithMany().HasForeignKey(x => x.ActivityId);
        m.Entity<ActivityRecord>().HasOne<Enrollment>().WithMany()
            .HasForeignKey(x => new { x.CourseId, x.StudentId }).OnDelete(DeleteBehavior.NoAction);
        m.Entity<AnalysisSettings>().HasKey(x => x.CourseId);
        m.Entity<EvaluationSchema>().HasKey(x => x.CourseId);
        m.Entity<EvaluationSchema>().Property(x => x.CourseId).ValueGeneratedNever();
        m.Entity<EvaluationSchema>().HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId);
        m.Entity<AnalysisSettings>().Property(x => x.CourseId).ValueGeneratedNever();
        m.Entity<Recommendation>().Property(x => x.Key).HasMaxLength(120);
        m.Entity<Recommendation>().HasIndex(x => new { x.CourseId, x.Key }).IsUnique();
        m.Entity<StudentContact>().HasKey(x => new { x.CourseId, x.StudentId });
        m.Entity<StudentContact>().HasOne<Enrollment>().WithMany()
            .HasForeignKey(x => new { x.CourseId, x.StudentId }).OnDelete(DeleteBehavior.NoAction);
        m.Entity<StudyPlan>().HasIndex(x => new { x.SeriesId, x.Version }).IsUnique();
        m.Entity<StudyPlan>().HasIndex(x => new { x.TeacherId, x.CourseId, x.StudentId, x.Created });
        m.Entity<StudyPlan>().Property(x => x.Revision).IsConcurrencyToken();
        m.Entity<StudyPlan>().Property(x => x.State).HasMaxLength(30);
        m.Entity<StudyPlan>().Property(x => x.Kind).HasMaxLength(20);
        m.Entity<StudyPlan>().Property(x => x.DeliveryStatus).HasMaxLength(20);
        m.Entity<StudyPlan>().HasOne<Enrollment>().WithMany()
            .HasForeignKey(x => new { x.CourseId, x.StudentId }).OnDelete(DeleteBehavior.NoAction);
        m.Entity<StudyMailAttempt>().HasKey(x=>new {x.PlanId,x.Number});
        m.Entity<StudyMailAttempt>().HasOne<StudyPlan>().WithMany().HasForeignKey(x=>x.PlanId).OnDelete(DeleteBehavior.NoAction);
        m.Entity<SmtpCheck>().HasIndex(x=>new {x.Kind,x.Started});
        m.Entity<SmtpCheck>().Property(x=>x.Kind).HasMaxLength(20);
        m.Entity<Conversation>().HasIndex(x => new { x.AccountId, x.Updated });
        m.Entity<Exchange>().HasIndex(x => new { x.ConversationId, x.Date });
        m.Entity<Exchange>().HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId);
        m.Entity<Activity>().Property(x => x.Min).HasPrecision(18, 6);
        m.Entity<Activity>().Property(x => x.Max).HasPrecision(18, 6);
        m.Entity<Activity>().Property(x => x.Weight).HasPrecision(18, 8);
        m.Entity<ActivityRecord>().Property(x => x.Grade).HasPrecision(18, 6);
        m.Entity<AnalysisSettings>().Property(x => x.LowThreshold).HasPrecision(7, 3);
    }
}
public sealed class MoodleDb(DbContextOptions<MoodleDb> options) : DbContext(options)
{
    public DbSet<MoodSettings> Settings => Set<MoodSettings>();
    public DbSet<SyncRun> Runs => Set<SyncRun>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<MoodSettings>().Property(x => x.Id).ValueGeneratedNever();
        m.Entity<SyncRun>().HasIndex(x => x.Started);
        m.Entity<SyncRun>().HasIndex(x => new { x.Status, x.Finished });
    }
}
public sealed class AlertsDb(DbContextOptions<AlertsDb> options) : DbContext(options)
{
    public DbSet<AlertRule> Rules => Set<AlertRule>();
    public DbSet<Alert> Alerts => Set<Alert>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<AlertRule>().HasKey(x => new { x.CourseId, x.Kind });
        m.Entity<AlertRule>().Property(x => x.Kind).HasMaxLength(40);
        m.Entity<AlertRule>().Property(x => x.Threshold).HasPrecision(9, 3);
        m.Entity<Alert>().Property(x => x.Signature).HasMaxLength(120);
        m.Entity<Alert>().HasIndex(x => new { x.CourseId, x.Signature }).IsUnique();
        m.Entity<Alert>().HasIndex(x => new { x.CourseId, x.State, x.Date });
        m.Entity<Alert>().Property(x => x.Observed).HasPrecision(12, 4);
        m.Entity<Alert>().Property(x => x.Threshold).HasPrecision(9, 3);
    }
}
public sealed class ReportsDb(DbContextOptions<ReportsDb> options) : DbContext(options)
{
    public DbSet<Report> Reports => Set<Report>();
    protected override void OnModelCreating(ModelBuilder m) =>
        m.Entity<Report>().HasIndex(x => new { x.CourseId, x.Date });
}
public sealed class AuditDb(DbContextOptions<AuditDb> options) : DbContext(options)
{
    public DbSet<AuditEvent> Events => Set<AuditEvent>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.Entity<AuditEvent>().Property(x => x.Type).HasMaxLength(60);
        m.Entity<AuditEvent>().Property(x => x.Result).HasMaxLength(60);
        m.Entity<AuditEvent>().Property(x => x.Detail).HasMaxLength(300);
        m.Entity<AuditEvent>().HasIndex(x => new { x.Type, x.Date });
        m.Entity<AuditEvent>().HasIndex(x => x.Date);
    }
}
public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static JsonElement Read(string value) => JsonSerializer.Deserialize<JsonElement>(value, Options);
    public static T? Read<T>(string value) => JsonSerializer.Deserialize<T>(value, Options);
}
