CREATE TABLE [Runs] (
    [Id] uniqueidentifier NOT NULL,
    [CourseId] int NULL,
    [AccountId] int NULL,
    [Started] datetime2 NOT NULL,
    [Finished] datetime2 NULL,
    [Status] nvarchar(450) NOT NULL,
    [Stage] nvarchar(max) NOT NULL,
    [Processed] int NOT NULL,
    [Total] int NOT NULL,
    [Created] int NOT NULL,
    [Updated] int NOT NULL,
    [Skipped] int NOT NULL,
    [Students] int NOT NULL,
    [Grades] int NOT NULL,
    [Errors] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Runs] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Settings] (
    [Id] int NOT NULL,
    [Url] nvarchar(max) NOT NULL,
    [ProtectedToken] nvarchar(max) NOT NULL,
    [Name] nvarchar(max) NOT NULL,
    [Version] nvarchar(max) NOT NULL,
    [Functions] nvarchar(max) NOT NULL,
    [Status] nvarchar(max) NOT NULL,
    [Checked] datetime2 NULL,
    [IntervalMinutes] int NOT NULL,
    CONSTRAINT [PK_Settings] PRIMARY KEY ([Id])
);
GO


CREATE INDEX [IX_Runs_Started] ON [Runs] ([Started]);
GO


CREATE INDEX [IX_Runs_Status_Finished] ON [Runs] ([Status], [Finished]);
GO
