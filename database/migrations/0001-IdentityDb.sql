CREATE TABLE [Accounts] (
    [Id] int NOT NULL IDENTITY,
    [Email] nvarchar(254) NOT NULL,
    [Name] nvarchar(120) NOT NULL,
    [PasswordHash] nvarchar(max) NOT NULL,
    [Role] nvarchar(max) NOT NULL,
    [Active] bit NOT NULL,
    [Preferences] nvarchar(max) NOT NULL,
    CONSTRAINT [PK_Accounts] PRIMARY KEY ([Id])
);
GO


CREATE TABLE [Sessions] (
    [Id] uniqueidentifier NOT NULL,
    [AccountId] int NOT NULL,
    [RefreshHash] nvarchar(64) NOT NULL,
    [Expires] datetime2 NOT NULL,
    [Revoked] bit NOT NULL,
    CONSTRAINT [PK_Sessions] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Sessions_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]) ON DELETE CASCADE
);
GO


CREATE UNIQUE INDEX [IX_Accounts_Email] ON [Accounts] ([Email]);
GO


CREATE INDEX [IX_Sessions_AccountId] ON [Sessions] ([AccountId]);
GO


CREATE INDEX [IX_Sessions_Expires] ON [Sessions] ([Expires]);
GO


CREATE UNIQUE INDEX [IX_Sessions_RefreshHash] ON [Sessions] ([RefreshHash]);
GO
