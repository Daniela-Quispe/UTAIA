namespace Utaia.Domain;

public static class Roles
{
    public const string Admin = "Administrador";
    public const string Teacher = "Docente";
}
public sealed class Account
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Teacher;
    public bool Active { get; set; } = true;
    public string Preferences { get; set; } = "{}";
}
public sealed class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int AccountId { get; set; }
    public string RefreshHash { get; set; } = "";
    public DateTime Expires { get; set; }
    public bool Revoked { get; set; }
}
public sealed class Course
{
    public int Id { get; set; }
    public int MoodleId { get; set; }
    public string Origin { get; set; } = "";
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public string Category { get; set; } = "";
    public string Period { get; set; } = "";
    public string ImportedPeriod { get; set; } = "";
    public string MoodleBase { get; set; } = "";
    public DateTime? Starts { get; set; }
    public DateTime? Ends { get; set; }
    public DateTime? Synced { get; set; }
    public DateTime? LastAttempt { get; set; }
    public bool Partial { get; set; }
    public bool Demo { get; set; }
    public string ImportWarnings { get; set; } = "[]";
}
public sealed class Student
{
    public int Id { get; set; }
    public int MoodleId { get; set; }
    public string Origin { get; set; } = "";
    public string Name { get; set; } = "";
    public string AcademicCode { get; set; } = "";
    public string PhotoPath { get; set; } = "";
}
public sealed class Enrollment
{
    public int CourseId { get; set; }
    public int StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public bool Active { get; set; } = true;
}
public sealed class TeacherCourse
{
    public int AccountId { get; set; }
    public int CourseId { get; set; }
}
public sealed class ImportedTeacher
{
    public int CourseId { get; set; }
    public int MoodleId { get; set; }
    public string Name { get; set; } = "";
}
public sealed class Activity
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public string RemoteKey { get; set; } = "";
    public int? ModuleId { get; set; }
    public int? InstanceId { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public string ScaleType { get; set; } = "numeric";
    public decimal Min { get; set; }
    public decimal? Max { get; set; }
    public decimal? Weight { get; set; }
    public DateTime? Due { get; set; }
    public DateTime? Evaluated { get; set; }
    public bool TrackCompletion { get; set; }
    public bool Available { get; set; } = true;
    public bool OfficialTotal { get; set; }
    public string ResourceUrl { get; set; } = "";
    public string Description { get; set; } = "";
    public string Rubric { get; set; } = "";
}
public sealed class ActivityRecord
{
    public int CourseId { get; set; }
    public int ActivityId { get; set; }
    public int StudentId { get; set; }
    public decimal? Grade { get; set; }
    public string DisplayGrade { get; set; } = "";
    public DateTime? GradedAt { get; set; }
    public bool? Complete { get; set; }
    public bool? Submitted { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public bool GradeKnown { get; set; }
    public string Feedback { get; set; } = "";
}
public sealed class EvaluationSchema
{
    public int CourseId { get; set; }
    public string Layout { get; set; } = "[]";
    public string Fingerprint { get; set; } = "";
}
public sealed class MoodSettings
{
    public int Id { get; set; } = 1;
    public string Url { get; set; } = "";
    public string ProtectedToken { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Functions { get; set; } = "[]";
    public string Status { get; set; } = "Sin configurar";
    public DateTime? Checked { get; set; }
    public int IntervalMinutes { get; set; }
}
public sealed class SyncRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int? CourseId { get; set; }
    public int? AccountId { get; set; }
    public DateTime Started { get; set; } = DateTime.UtcNow;
    public DateTime? Finished { get; set; }
    public string Status { get; set; } = "En cola";
    public string Stage { get; set; } = "Esperando inicio";
    public int Processed { get; set; }
    public int Total { get; set; }
    public int Created { get; set; }
    public int Updated { get; set; }
    public int Skipped { get; set; }
    public int Students { get; set; }
    public int Grades { get; set; }
    public string Errors { get; set; } = "[]";
}
public sealed class AlertRule
{
    public int CourseId { get; set; }
    public string Kind { get; set; } = "";
    public decimal Threshold { get; set; }
    public bool Active { get; set; } = true;
}
public sealed class Alert
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int CourseId { get; set; }
    public int StudentId { get; set; }
    public string Kind { get; set; } = "";
    public string State { get; set; } = "Vigente";
    public string Signature { get; set; } = "";
    public string Activity { get; set; } = "";
    public int? ActivityId { get; set; }
    public string Indicator { get; set; } = "";
    public decimal Observed { get; set; }
    public decimal Threshold { get; set; }
    public string Evidence { get; set; } = "[]";
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public DateTime? EvidenceDate { get; set; }
}
public sealed class AnalysisSettings
{
    public int CourseId { get; set; }
    public decimal LowThreshold { get; set; } = 7;
    public int MinimumGrades { get; set; } = 3;
}
public sealed class Recommendation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int CourseId { get; set; }
    public int? StudentId { get; set; }
    public string Activity { get; set; } = "";
    public string Action { get; set; } = "";
    public string Objective { get; set; } = "";
    public string Evidence { get; set; } = "{}";
    public string State { get; set; } = "Propuesta";
    public string Observations { get; set; } = "";
    public string History { get; set; } = "[]";
    public string Origin { get; set; } = "Motor pedagógico UTAIA";
    public string Key { get; set; } = "";
    public DateTime Date { get; set; } = DateTime.UtcNow;
}
public sealed class Report
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int CourseId { get; set; }
    public int? StudentId { get; set; }
    public string Title { get; set; } = "";
    public string Payload { get; set; } = "{}";
    public DateTime Date { get; set; } = DateTime.UtcNow;
}
public sealed class AuditEvent
{
    public long Id { get; set; }
    public int? AccountId { get; set; }
    public int? CourseId { get; set; }
    public string Type { get; set; } = "";
    public string Result { get; set; } = "";
    public string Detail { get; set; } = "";
    public long DurationMs { get; set; }
    public DateTime Date { get; set; } = DateTime.UtcNow;
}
public sealed class Conversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int AccountId { get; set; }
    public int CourseId { get; set; }
    public int? StudentId { get; set; }
    public string Title { get; set; } = "Nueva conversación";
    public DateTime Updated { get; set; } = DateTime.UtcNow;
}
public sealed class Exchange
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ConversationId { get; set; }
    public string Question { get; set; } = "";
    public string Response { get; set; } = "{}";
    public DateTime Date { get; set; } = DateTime.UtcNow;
}
