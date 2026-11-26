IF COL_LENGTH(N'dbo.Activities', N'Description') IS NULL
    ALTER TABLE dbo.Activities ADD Description nvarchar(max) NOT NULL DEFAULT N'';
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
