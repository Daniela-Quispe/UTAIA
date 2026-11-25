CREATE TABLE [Reports] (
    [Id] uniqueidentifier NOT NULL,
    [CourseId] int NOT NULL,
    [StudentId] int NULL,
    [Title] nvarchar(max) NOT NULL,
    [Payload] nvarchar(max) NOT NULL,
    [Date] datetime2 NOT NULL,
    CONSTRAINT [PK_Reports] PRIMARY KEY ([Id])
);
GO


CREATE INDEX [IX_Reports_CourseId_Date] ON [Reports] ([CourseId], [Date]);
GO
