IF COL_LENGTH(N'dbo.Activities', N'Rubric') IS NULL
    ALTER TABLE dbo.Activities ADD Rubric nvarchar(max) NOT NULL DEFAULT N'';
IF COL_LENGTH(N'dbo.Records', N'Feedback') IS NULL
    ALTER TABLE dbo.Records ADD Feedback nvarchar(max) NOT NULL DEFAULT N'';
