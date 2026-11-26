using Microsoft.EntityFrameworkCore;

namespace Utaia.Infrastructure;

internal static class StudySchema
{
    public static async Task Ensure(AcademicDb db)
    {
        if (db.Database.IsSqlite())
        {
            await db.Database.ExecuteSqlRawAsync("""
                CREATE TABLE IF NOT EXISTS StudentContacts (
                    CourseId INTEGER NOT NULL, StudentId INTEGER NOT NULL, ProtectedAddress TEXT NOT NULL,
                    PRIMARY KEY (CourseId, StudentId), FOREIGN KEY (CourseId, StudentId) REFERENCES Enrollments(CourseId, StudentId));
                CREATE TABLE IF NOT EXISTS StudyPlans (
                    Id TEXT NOT NULL PRIMARY KEY, SeriesId TEXT NOT NULL, Version INTEGER NOT NULL, Revision INTEGER NOT NULL,
                    CourseId INTEGER NOT NULL, StudentId INTEGER NOT NULL, TeacherId INTEGER NOT NULL, Kind TEXT NOT NULL,
                    State TEXT NOT NULL, Superseded INTEGER NOT NULL, Payload TEXT NOT NULL, Created TEXT NOT NULL, Reviewed TEXT,
                    Comments TEXT NOT NULL, DeliveryStatus TEXT NOT NULL, Attempted TEXT, Delivered TEXT, Attempts INTEGER NOT NULL,
                    DeliveryError TEXT NOT NULL, ProtectedDelivery TEXT NOT NULL,
                    FOREIGN KEY (CourseId, StudentId) REFERENCES Enrollments(CourseId, StudentId));
                CREATE UNIQUE INDEX IF NOT EXISTS IX_StudyPlans_SeriesId_Version ON StudyPlans(SeriesId, Version);
                CREATE INDEX IF NOT EXISTS IX_StudyPlans_TeacherId_CourseId_StudentId_Created ON StudyPlans(TeacherId,CourseId,StudentId,Created);
                CREATE TABLE IF NOT EXISTS StudyMailAttempts (
                    PlanId TEXT NOT NULL, Number INTEGER NOT NULL, Started TEXT NOT NULL, Finished TEXT, Mode TEXT NOT NULL,
                    Status TEXT NOT NULL, Detail TEXT NOT NULL, MessageId TEXT NOT NULL, PRIMARY KEY (PlanId,Number),
                    FOREIGN KEY (PlanId) REFERENCES StudyPlans(Id));
                CREATE TABLE IF NOT EXISTS SmtpChecks (
                    Id TEXT NOT NULL PRIMARY KEY, AccountId INTEGER NOT NULL, Kind TEXT NOT NULL, Started TEXT NOT NULL,
                    Finished TEXT, Status TEXT NOT NULL, Detail TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS IX_SmtpChecks_Kind_Started ON SmtpChecks(Kind,Started);
                """);
            var pdf = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('StudyPlans') WHERE name='ProtectedApprovedPdf'").SingleAsync();
            if (pdf == 0)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE StudyPlans ADD COLUMN ProtectedApprovedPdf TEXT NOT NULL DEFAULT '';");
            var described = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('Activities') WHERE name='Description'").SingleAsync();
            if (described == 0)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Activities ADD COLUMN Description TEXT NOT NULL DEFAULT '';");
            var rubrics = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('Activities') WHERE name='Rubric'").SingleAsync();
            if (rubrics == 0)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Activities ADD COLUMN Rubric TEXT NOT NULL DEFAULT '';");
            var feedback = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM pragma_table_info('Records') WHERE name='Feedback'").SingleAsync();
            if (feedback == 0)
                await db.Database.ExecuteSqlRawAsync("ALTER TABLE Records ADD COLUMN Feedback TEXT NOT NULL DEFAULT '';");
        }
        else if (db.Database.IsSqlServer())
        {
            await db.Database.ExecuteSqlRawAsync(SqlServer);
        }
    }

    internal const string SqlServer = """
        IF COL_LENGTH(N'dbo.Activities', N'Description') IS NULL
            ALTER TABLE dbo.Activities ADD Description nvarchar(max) NOT NULL DEFAULT N'';
        IF COL_LENGTH(N'dbo.Activities', N'Rubric') IS NULL
            ALTER TABLE dbo.Activities ADD Rubric nvarchar(max) NOT NULL DEFAULT N'';
        IF COL_LENGTH(N'dbo.Records', N'Feedback') IS NULL
            ALTER TABLE dbo.Records ADD Feedback nvarchar(max) NOT NULL DEFAULT N'';
        IF OBJECT_ID(N'dbo.StudentContacts', N'U') IS NULL
            CREATE TABLE dbo.StudentContacts (
                CourseId int NOT NULL, StudentId int NOT NULL, ProtectedAddress nvarchar(max) NOT NULL,
                PRIMARY KEY (CourseId, StudentId), FOREIGN KEY (CourseId, StudentId) REFERENCES dbo.Enrollments(CourseId, StudentId));
        IF OBJECT_ID(N'dbo.StudyPlans', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.StudyPlans (
                Id uniqueidentifier NOT NULL PRIMARY KEY, SeriesId uniqueidentifier NOT NULL, Version int NOT NULL, Revision int NOT NULL,
                CourseId int NOT NULL, StudentId int NOT NULL, TeacherId int NOT NULL, Kind nvarchar(20) NOT NULL,
                State nvarchar(30) NOT NULL, Superseded bit NOT NULL, Payload nvarchar(max) NOT NULL, Created datetime2 NOT NULL, Reviewed datetime2 NULL,
                Comments nvarchar(max) NOT NULL, DeliveryStatus nvarchar(20) NOT NULL, Attempted datetime2 NULL, Delivered datetime2 NULL, Attempts int NOT NULL,
                DeliveryError nvarchar(max) NOT NULL, ProtectedDelivery nvarchar(max) NOT NULL,
                FOREIGN KEY (CourseId, StudentId) REFERENCES dbo.Enrollments(CourseId, StudentId));
            CREATE UNIQUE INDEX IX_StudyPlans_SeriesId_Version ON dbo.StudyPlans(SeriesId, Version);
            CREATE INDEX IX_StudyPlans_TeacherId_CourseId_StudentId_Created ON dbo.StudyPlans(TeacherId,CourseId,StudentId,Created);
        END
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
        """;
}
