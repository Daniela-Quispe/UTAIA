CREATE TABLE [Alerts] (
    [Id] uniqueidentifier NOT NULL,
    [CourseId] int NOT NULL,
    [StudentId] int NOT NULL,
    [Kind] nvarchar(max) NOT NULL,
    [State] nvarchar(450) NOT NULL,
    [Signature] nvarchar(120) NOT NULL,
    [Activity] nvarchar(max) NOT NULL,
    [ActivityId] int NULL,
    [Indicator] nvarchar(max) NOT NULL,
    [Observed] decimal(12,4) NOT NULL,
    [Threshold] decimal(9,3) NOT NULL,
    [Evidence] nvarchar(max) NOT NULL,
    [Date] datetime2 NOT NULL,
    [EvidenceDate] datetime2 NULL,
    CONSTRAINT [PK_Alerts] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Rules] (
    [CourseId] int NOT NULL,
    [Kind] nvarchar(40) NOT NULL,
    [Threshold] decimal(9,3) NOT NULL,
    [Active] bit NOT NULL,
    CONSTRAINT [PK_Rules] PRIMARY KEY ([CourseId], [Kind])
);
GO


CREATE UNIQUE INDEX [IX_Alerts_CourseId_Signature] ON [Alerts] ([CourseId], [Signature]);
GO


CREATE INDEX [IX_Alerts_CourseId_State_Date] ON [Alerts] ([CourseId], [State], [Date]);
GO
