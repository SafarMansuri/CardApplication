using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Repositories.Interfaces
{
    public interface IExcelImportRepository
    {
        Task<PaginatedResult<ExcelImportFileInfo>> GetAllAsync(
            PaginationParams pagination,
            string? module = null,
            string? search = null,
            ResolvedDateFilter? dateFilter = null);
        Task<ExcelImportFileEntity?> GetEntityByIdAsync(int id);
        Task<ExcelImportFileInfo> ImportCardInfoBatchAsync(
            IReadOnlyList<CardInfo> cards,
            ExcelImportFileEntity archiveEntity,
            CancellationToken cancellationToken = default);
        Task<ExcelImportFileInfo> ImportStockItemsBatchAsync(
            IReadOnlyList<StockItem> stockItems,
            ExcelImportFileEntity archiveEntity,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<CardInfo>> GetCardInfoForExportAsync(
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null);
        Task<IReadOnlyList<StockItem>> GetStockItemsForExportAsync(
            string? search = null,
            string? status = null,
            string? inOut = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null);
    }
}
