CREATE TABLE [Analysis] (
    [CourseId] int NOT NULL,
    [LowThreshold] decimal(7,3) NOT NULL,
    [MinimumGrades] int NOT NULL,
    CONSTRAINT [PK_Analysis] PRIMARY KEY ([CourseId])
);
GO


CREATE TABLE [Conversations] (
    [Id] uniqueidentifier NOT NULL,
    [AccountId] int NOT NULL,
    [CourseId] int NOT NULL,
    [StudentId] int NULL,
    [Title] nvarchar(max) NOT NULL,
    [Updated] datetime2 NOT NULL,
    CONSTRAINT [PK_Conversations] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Courses] (
    [Id] int NOT NULL IDENTITY,
    [MoodleId] int NOT NULL,
    [Origin] nvarchar(280) NOT NULL,
    [Name] nvarchar(max) NOT NULL,
    [Code] nvarchar(max) NOT NULL,
    [Category] nvarchar(max) NOT NULL,
    [Period] nvarchar(120) NOT NULL,
    [ImportedPeriod] nvarchar(max) NOT NULL,
    [MoodleBase] nvarchar(max) NOT NULL,
    [Starts] datetime2 NULL,
    [Ends] datetime2 NULL,
    [Synced] datetime2 NULL,
    [LastAttempt] datetime2 NULL,
    [Partial] bit NOT NULL,
    [Demo] bit NOT NULL,
    [ImportWarnings] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Courses] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Recommendations] (
    [Id] uniqueidentifier NOT NULL,
    [CourseId] int NOT NULL,
    [StudentId] int NULL,
    [Activity] nvarchar(max) NOT NULL,
    [Action] nvarchar(max) NOT NULL,
    [Objective] nvarchar(max) NOT NULL,
    [Evidence] nvarchar(max) NOT NULL,
    [State] nvarchar(max) NOT NULL,
    [Observations] nvarchar(max) NOT NULL,
    [History] nvarchar(max) NOT NULL,
    [Origin] nvarchar(max) NOT NULL,
    [Key] nvarchar(120) NOT NULL,
    [Date] datetime2 NOT NULL,
    CONSTRAINT [PK_Recommendations] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Students] (
    [Id] int NOT NULL IDENTITY,
    [MoodleId] int NOT NULL,
    [Origin] nvarchar(280) NOT NULL,
    [Name] nvarchar(200) NOT NULL,
    [AcademicCode] nvarchar(max) NOT NULL,
    [PhotoPath] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Students] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Exchanges] (
    [Id] uniqueidentifier NOT NULL,
    [ConversationId] uniqueidentifier NOT NULL,
    [Question] nvarchar(max) NOT NULL,
    [Response] nvarchar(max) NOT NULL,
    [Date] datetime2 NOT NULL,
    CONSTRAINT [PK_Exchanges] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Exchanges_Conversations_ConversationId] FOREIGN KEY ([ConversationId]) REFERENCES [Conversations] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [Activities] (
    [Id] int NOT NULL IDENTITY,
    [CourseId] int NOT NULL,
    [RemoteKey] nvarchar(100) NOT NULL,
    [ModuleId] int NULL,
    [InstanceId] int NULL,
    [Name] nvarchar(max) NOT NULL,
    [Type] nvarchar(max) NOT NULL,
    [ScaleType] nvarchar(max) NOT NULL,
    [Min] decimal(18,6) NOT NULL,
    [Max] decimal(18,6) NULL,
    [Weight] decimal(18,8) NULL,
    [Due] datetime2 NULL,
    [Evaluated] datetime2 NULL,
    [TrackCompletion] bit NOT NULL,
    [Available] bit NOT NULL,
    [OfficialTotal] bit NOT NULL,
    [ResourceUrl] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Activities] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Activities_Courses_CourseId] FOREIGN KEY ([CourseId]) REFERENCES [Courses] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [Assignments] (
    [AccountId] int NOT NULL,
    [CourseId] int NOT NULL,
    CONSTRAINT [PK_Assignments] PRIMARY KEY ([AccountId], [CourseId]),
    CONSTRAINT [FK_Assignments_Courses_CourseId] FOREIGN KEY ([CourseId]) REFERENCES [Courses] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [ImportedTeachers] (
    [CourseId] int NOT NULL,
    [MoodleId] int NOT NULL,
    [Name] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_ImportedTeachers] PRIMARY KEY ([CourseId], [MoodleId]),
    CONSTRAINT [FK_ImportedTeachers_Courses_CourseId] FOREIGN KEY ([CourseId]) REFERENCES [Courses] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [Enrollments] (
    [CourseId] int NOT NULL,
    [StudentId] int NOT NULL,
    [Active] bit NOT NULL,
    CONSTRAINT [PK_Enrollments] PRIMARY KEY ([CourseId], [StudentId]),
    CONSTRAINT [FK_Enrollments_Courses_CourseId] FOREIGN KEY ([CourseId]) REFERENCES [Courses] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_Enrollments_Students_StudentId] FOREIGN KEY ([StudentId]) REFERENCES [Students] ([Id]) ON DELETE CASCADE
);
GO


CREATE TABLE [Records] (
    [CourseId] int NOT NULL,
    [ActivityId] int NOT NULL,
    [StudentId] int NOT NULL,
    [Grade] decimal(18,6) NULL,
    [DisplayGrade] nvarchar(max) NOT NULL,
    [GradedAt] datetime2 NULL,
    [Complete] bit NULL,
    [Submitted] bit NULL,
    [SubmittedAt] datetime2 NULL,
    [GradeKnown] bit NOT NULL,
    CONSTRAINT [PK_Records] PRIMARY KEY ([CourseId], [ActivityId], [StudentId]),
    CONSTRAINT [FK_Records_Activities_ActivityId] FOREIGN KEY ([ActivityId]) REFERENCES [Activities] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_Records_Enrollments_CourseId_StudentId] FOREIGN KEY ([CourseId], [StudentId]) REFERENCES [Enrollments] ([CourseId], [StudentId])
);
GO


CREATE UNIQUE INDEX [IX_Activities_CourseId_RemoteKey] ON [Activities] ([CourseId], [RemoteKey]);
GO


CREATE INDEX [IX_Assignments_CourseId] ON [Assignments] ([CourseId]);
GO


CREATE INDEX [IX_Conversations_AccountId_Updated] ON [Conversations] ([AccountId], [Updated]);
GO


CREATE UNIQUE INDEX [IX_Courses_Origin_MoodleId] ON [Courses] ([Origin], [MoodleId]);
GO


CREATE INDEX [IX_Courses_Period] ON [Courses] ([Period]);
GO


CREATE INDEX [IX_Enrollments_StudentId] ON [Enrollments] ([StudentId]);
GO


CREATE INDEX [IX_Exchanges_ConversationId_Date] ON [Exchanges] ([ConversationId], [Date]);
GO


CREATE UNIQUE INDEX [IX_Recommendations_CourseId_Key] ON [Recommendations] ([CourseId], [Key]);
GO


CREATE INDEX [IX_Records_ActivityId] ON [Records] ([ActivityId]);
GO


CREATE INDEX [IX_Records_CourseId_StudentId] ON [Records] ([CourseId], [StudentId]);
GO


CREATE INDEX [IX_Students_Name] ON [Students] ([Name]);
GO


CREATE UNIQUE INDEX [IX_Students_Origin_MoodleId] ON [Students] ([Origin], [MoodleId]);
GO
