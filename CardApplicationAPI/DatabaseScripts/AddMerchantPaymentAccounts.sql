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
              AND [name] = N'MerchantPaymentRoute'
        )
        BEGIN
            ALTER TABLE [dbo].[CardInfo]
                ADD [MerchantPaymentRoute] nvarchar(30) NULL;
        END;

        IF NOT EXISTS (
            SELECT 1
            FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[dbo].[CardInfo]')
              AND [name] = N'MerchantCommissionAmount'
        )
        BEGIN
            ALTER TABLE [dbo].[CardInfo]
                ADD [MerchantCommissionAmount] decimal(18,2) NULL;
        END;

        IF NOT EXISTS (
            SELECT 1
            FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[dbo].[CardInfo]')
              AND [name] = N'MerchantIsSettled'
        )
        BEGIN
            ALTER TABLE [dbo].[CardInfo]
                ADD [MerchantIsSettled] bit NOT NULL CONSTRAINT [DF_CardInfo_MerchantIsSettled] DEFAULT CAST(0 AS bit);
        END;

        IF NOT EXISTS (
            SELECT 1
            FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'[dbo].[CardInfo]')
              AND [name] = N'MerchantSettledAt'
        )
        BEGIN
            ALTER TABLE [dbo].[CardInfo]
                ADD [MerchantSettledAt] datetime2 NULL;
        END;

        IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL
           AND NOT EXISTS (
               SELECT 1
               FROM [dbo].[__EFMigrationsHistory]
               WHERE [MigrationId] = N'20261223110000_AddMerchantPaymentAccounts'
           )
        BEGIN
            INSERT INTO [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
            VALUES (N'20261223110000_AddMerchantPaymentAccounts', N'10.0.12');
        END;

        COMMIT TRANSACTION;

        SELECT DB_NAME() AS [DatabaseName],
               N'CardInfo merchant payment columns ensured; EF migration 20261223110000_AddMerchantPaymentAccounts registered.' AS [Result];
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
            ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
