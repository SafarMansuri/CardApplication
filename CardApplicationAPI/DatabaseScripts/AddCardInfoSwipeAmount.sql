    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
        THROW 50001, 'Select the target application database before running this script. System databases are not supported.', 1;

    BEGIN TRY
        BEGIN TRANSACTION;

        IF NOT EXISTS (
            SELECT 1
            FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[dbo].[CardInfo]')
              AND [name] = N'SwipeAmount'
        )
        BEGIN
            ALTER TABLE [dbo].[CardInfo]
                ADD [SwipeAmount] decimal(18,2) NULL;
        END;

        IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL
           AND NOT EXISTS (
               SELECT 1
               FROM [dbo].[__EFMigrationsHistory]
               WHERE [MigrationId] = N'20261223100000_AddCardInfoSwipeAmount'
           )
        BEGIN
            INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
            VALUES (N'20261223100000_AddCardInfoSwipeAmount', N'10.0.12');
        END;

        COMMIT TRANSACTION;

        SELECT DB_NAME() AS [DatabaseName],
               N'CardInfo.SwipeAmount column ensured; EF migration 20261223100000_AddCardInfoSwipeAmount registered.' AS [Result];
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
