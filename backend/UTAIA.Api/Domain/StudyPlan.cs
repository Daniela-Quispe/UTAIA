namespace Utaia.Domain;

public sealed class StudentContact
{
    public int CourseId { get; set; }
    public int StudentId { get; set; }
    public string ProtectedAddress { get; set; } = "";
}

public sealed class StudyPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SeriesId { get; set; }
    public int Version { get; set; } = 1;
    public int Revision { get; set; }
    public int CourseId { get; set; }
    public int StudentId { get; set; }
    public int TeacherId { get; set; }
    public string Kind { get; set; } = "plan";
    public string State { get; set; } = "Pendiente de revisión";
    public bool Superseded { get; set; }
    public string Payload { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime? Reviewed { get; set; }
    public string Comments { get; set; } = "";
    public string DeliveryStatus { get; set; } = "Pendiente";
    public DateTime? Attempted { get; set; }
    public DateTime? Delivered { get; set; }
    public int Attempts { get; set; }
    public string DeliveryError { get; set; } = "";
    public string ProtectedDelivery { get; set; } = "";
    public string ProtectedApprovedPdf { get; set; } = "";
}

public sealed class StudyMailAttempt
{
    public Guid PlanId { get; set; }
    public int Number { get; set; }
    public DateTime Started { get; set; }
    public DateTime? Finished { get; set; }
    public string Mode { get; set; } = "";
    public string Status { get; set; } = "";
    public string Detail { get; set; } = "";
    public string MessageId { get; set; } = "";
}

public sealed class SmtpCheck
{
    public Guid Id { get; set; }
    public int AccountId { get; set; }
    public string Kind { get; set; } = "";
    public DateTime Started { get; set; }
    public DateTime? Finished { get; set; }
    public string Status { get; set; } = "";
    public string Detail { get; set; } = "";
}
