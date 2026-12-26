using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Services.Interfaces
{
    public interface IMerchantPaymentService
    {
        Task<InternalActionResult<PaginatedResult<MerchantPaymentSummary>>> GetSummariesAsync(
            PaginationParams pagination,
            CancellationToken cancellationToken = default);

        Task<InternalActionResult<PaginatedResult<CardInfo>>> GetTransactionsAsync(
            string? merchantName,
            PaginationParams pagination,
            CancellationToken cancellationToken = default);

        Task<InternalActionResult<MerchantPaymentSummary>> SettleAllPendingAsync(
            string? merchantName,
            CancellationToken cancellationToken = default);
    }
}
