-- ============================================================
-- ClearAllBusinessData.sql
-- Deletes ALL business data from the CardApplication database.
-- Users table is also cleared (re-seed via POST /api/Auth/seed).
-- EF migration history and schema are NOT touched.
--
-- WARNING: This is IRREVERSIBLE. Back up the database first!
-- ============================================================

SET NOCOUNT ON;
SET XACT_ABORT ON;

IF DB_NAME() IN (N'master', N'model', N'msdb', N'tempdb')
    THROW 50001, 'Select the target application database before running this script. System databases are not supported.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    -- Children first (FK dependencies), then parents

    -- Stock: History → PaymentInfo → Items
    DELETE FROM [dbo].[StockPaymentHistory];
    DELETE FROM [dbo].[StockPaymentInfo];
    DELETE FROM [dbo].[StockItems];

    -- Bank: Transactions → Accounts
    DELETE FROM [dbo].[BankTransactions];
    DELETE FROM [dbo].[BankAccounts];

    -- Card & Payment (no FK between them, but clear both)
    DELETE FROM [dbo].[PaymentInfo];
    DELETE FROM [dbo].[CardInfo];

    -- Cash
    DELETE FROM [dbo].[CashLedger];

    -- Excel archives
    DELETE FROM [dbo].[ExcelImportFiles];

    -- Auth
    DELETE FROM [dbo].[RefreshTokens];
    DELETE FROM [dbo].[Users];

    -- Reseed identity columns so IDs start from 1
    DBCC CHECKIDENT ('[dbo].[StockPaymentHistory]', RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[StockPaymentInfo]',    RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[StockItems]',           RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[BankTransactions]',     RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[BankAccounts]',         RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[PaymentInfo]',          RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[CardInfo]',             RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[CashLedger]',           RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[ExcelImportFiles]',     RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[RefreshTokens]',        RESEED, 0);
    DBCC CHECKIDENT ('[dbo].[Users]',                RESEED, 0);

    COMMIT TRANSACTION;

    SELECT DB_NAME() AS [DatabaseName],
           N'All business data deleted and identity columns reseeded. Run POST /api/Auth/seed to recreate the master user.' AS [Result];
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0
        ROLLBACK TRANSACTION;
    THROW;
END CATCH;
