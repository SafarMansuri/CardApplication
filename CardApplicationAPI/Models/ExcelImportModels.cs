namespace CardApplicationAPI.Models
{
    public sealed record ExcelImportRowError(int RowNumber, string Column, string Message);

    public sealed record ExcelImportResult(
        int ImportFileId,
        string Module,
        string FileName,
        long FileSizeBytes,
        int RowsImported,
        int UploadedByUserId,
        string UploadedByUsername,
        DateTime UploadedAt,
        IReadOnlyList<ExcelImportRowError> Errors);

    public sealed record ExcelImportFileInfo(
        int Id,
        string Module,
        string OriginalFileName,
        string ContentType,
        long FileSizeBytes,
        int RowsImported,
        string StorageProvider,
        int UploadedByUserId,
        string UploadedByUsername,
        DateTime UploadedAt);

    public sealed record ExcelDownloadFile(
        string FileName,
        string ContentType,
        byte[] Content);

    public sealed record StoredExcelFileResult(
        string StorageProvider,
        string? StorageKey,
        byte[]? InlineContent);
}
