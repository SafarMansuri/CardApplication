    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
        THROW 50001, 'Select the target application database before running this script. System databases are not supported.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF OBJECT_ID(N'[dbo].[ExcelImportFiles]', N'U') IS NULL
        BEGIN
            CREATE TABLE [dbo].[ExcelImportFiles] (
                [Id] int NOT NULL IDENTITY(1,1),
                [Module] nvarchar(30) NOT NULL,
                [OriginalFileName] nvarchar(255) NOT NULL,
                [ContentType] nvarchar(150) NOT NULL,
                [FileSizeBytes] bigint NOT NULL,
                [RowsImported] int NOT NULL,
                [StorageProvider] nvarchar(30) NOT NULL,
                [StorageKey] nvarchar(500) NULL,
                [FileContent] varbinary(max) NULL,
                [UploadedByUserId] int NOT NULL,
                [UploadedByUsername] nvarchar(100) NOT NULL,
                [UploadedAt] datetime2 NOT NULL,
                CONSTRAINT [PK_ExcelImportFiles] PRIMARY KEY ([Id]),
                CONSTRAINT [CK_ExcelImportFiles_FileSizeBytes] CHECK ([FileSizeBytes] > 0),
                CONSTRAINT [CK_ExcelImportFiles_Module] CHECK ([Module] IN ('CardInfo', 'StockItem')),
                CONSTRAINT [CK_ExcelImportFiles_RowsImported] CHECK ([RowsImported] > 0)
            );
        END;

        IF NOT EXISTS (
            SELECT 1
            FROM sys.indexes
            WHERE [name] = N'IX_ExcelImportFiles_Module_UploadedAt'
              AND [object_id] = OBJECT_ID(N'[dbo].[ExcelImportFiles]')
        )
        BEGIN
            CREATE INDEX [IX_ExcelImportFiles_Module_UploadedAt]
                ON [dbo].[ExcelImportFiles] ([Module], [UploadedAt]);
        END;

        IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL
           AND NOT EXISTS (
               SELECT 1
               FROM [dbo].[__EFMigrationsHistory]
               WHERE [MigrationId] = N'20261122120000_AddExcelImportFiles'
           )
        BEGIN
            INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
            VALUES (N'20261122120000_AddExcelImportFiles', N'10.0.12');
        END;

        COMMIT TRANSACTION;

        SELECT DB_NAME() AS [DatabaseName],
               N'ExcelImportFiles table and index ensured; EF migration 20261122120000_AddExcelImportFiles registered.' AS [Result];
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
