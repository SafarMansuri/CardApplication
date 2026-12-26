using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Repositories.Interfaces
{
    public interface IMerchantPaymentRepository
    {
        Task<PaginatedResult<MerchantPaymentSummary>> GetSummariesAsync(
            PaginationParams pagination,
            CancellationToken cancellationToken = default);

        Task<PaginatedResult<CardInfo>> GetTransactionsAsync(
            string merchantName,
            PaginationParams pagination,
            CancellationToken cancellationToken = default);

        Task<MerchantPaymentSummary?> SettleAllPendingAsync(
            string merchantName,
            CancellationToken cancellationToken = default);
    }
}
