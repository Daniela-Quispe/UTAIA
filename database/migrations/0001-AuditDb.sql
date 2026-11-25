CREATE TABLE [Events] (
    [Id] bigint NOT NULL IDENTITY,
    [AccountId] int NULL,
    [CourseId] int NULL,
    [Type] nvarchar(60) NOT NULL,
    [Result] nvarchar(60) NOT NULL,
    [Detail] nvarchar(300) NOT NULL,
    [DurationMs] bigint NOT NULL,
    [Date] datetime2 NOT NULL,
    CONSTRAINT [PK_Events] PRIMARY KEY ([Id])
);
GO


CREATE INDEX [IX_Events_Date] ON [Events] ([Date]);
GO


CREATE INDEX [IX_Events_Type_Date] ON [Events] ([Type], [Date]);
GO
