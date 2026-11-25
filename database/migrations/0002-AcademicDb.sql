IF OBJECT_ID(N'dbo.Evaluations', N'U') IS NULL
    CREATE TABLE dbo.Evaluations (
        CourseId int NOT NULL PRIMARY KEY,
        Layout nvarchar(max) NOT NULL,
        Fingerprint nvarchar(max) NOT NULL,
        CONSTRAINT FK_Evaluations_Courses FOREIGN KEY (CourseId) REFERENCES dbo.Courses(Id) ON DELETE CASCADE
    );
