using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Services.Interfaces
{
    public interface IExcelImportExportService
    {
        ExcelDownloadFile GenerateCardInfoTemplate();
        ExcelDownloadFile GenerateStockItemTemplate();

        Task<InternalActionResult<ExcelImportResult>> ImportCardInfoAsync(
            string fileName,
            byte[] fileBytes,
            int userId,
            string username,
            CancellationToken cancellationToken = default);

        Task<InternalActionResult<ExcelImportResult>> ImportStockItemsAsync(
            string fileName,
            byte[] fileBytes,
            int userId,
            string username,
            CancellationToken cancellationToken = default);

        Task<InternalActionResult<ExcelDownloadFile>> ExportCardInfoAsync(
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null);

        Task<InternalActionResult<ExcelDownloadFile>> ExportStockItemsAsync(
            string? search = null,
            string? status = null,
            string? inOut = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null);

        Task<InternalActionResult<PaginatedResult<ExcelImportFileInfo>>> GetImportHistoryAsync(
            PaginationParams pagination,
            string? module = null,
            string? search = null,
            DateFilterParams? dateFilter = null);

        Task<InternalActionResult<ExcelDownloadFile>> DownloadArchivedImportAsync(
            int id,
            CancellationToken cancellationToken = default);
    }
}
