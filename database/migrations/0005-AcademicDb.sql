IF COL_LENGTH(N'dbo.StudyPlans', N'ProtectedApprovedPdf') IS NULL
    ALTER TABLE dbo.StudyPlans ADD ProtectedApprovedPdf nvarchar(max) NOT NULL DEFAULT N'';
IF OBJECT_ID(N'dbo.StudyMailAttempts', N'U') IS NULL
    CREATE TABLE dbo.StudyMailAttempts (
        PlanId uniqueidentifier NOT NULL, Number int NOT NULL, Started datetime2 NOT NULL, Finished datetime2 NULL,
        Mode nvarchar(max) NOT NULL, Status nvarchar(max) NOT NULL, Detail nvarchar(max) NOT NULL,
        MessageId nvarchar(max) NOT NULL, PRIMARY KEY (PlanId,Number),
        FOREIGN KEY (PlanId) REFERENCES dbo.StudyPlans(Id));
IF OBJECT_ID(N'dbo.SmtpChecks', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.SmtpChecks (
        Id uniqueidentifier NOT NULL PRIMARY KEY, AccountId int NOT NULL, Kind nvarchar(20) NOT NULL, Started datetime2 NOT NULL,
        Finished datetime2 NULL, Status nvarchar(max) NOT NULL, Detail nvarchar(max) NOT NULL);
    CREATE INDEX IX_SmtpChecks_Kind_Started ON dbo.SmtpChecks(Kind,Started);
END
