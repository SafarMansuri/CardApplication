using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Services.Interfaces
{
    public interface IPaymentInfoService
    {
        Task<InternalActionResult<PaginatedResult<PaymentInfo>>> GetAllAsync(PaginationParams pagination, string? partyName, string? status, DateFilterParams? dateFilter = null);
        Task<InternalActionResult<PartyPaymentDetail>> GetDetailAsync(int id, DateFilterParams? dateFilter = null);
        Task<InternalActionResult<PaginatedResult<CardInfo>>> GetTransactionsAsync(
            int id,
            PaginationParams pagination,
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null);
        Task<InternalActionResult<PaginatedResult<PartyPaymentHistoryItem>>> GetHistoryAsync(
            int id,
            PaginationParams pagination,
            DateFilterParams? dateFilter = null);
        Task<InternalActionResult<PartyAnalyticsResponse>> GetAnalyticsAsync(
            PaginationParams pagination,
            string? search = null,
            string? status = null,
            string? sortBy = null,
            string? sortDir = null,
            int topCount = 5,
            DateFilterParams? dateFilter = null);
        Task<InternalActionResult<PaymentInfo>> MarkPaidAsync(
            int id,
            int paidByUserId,
            string paidByUsername,
            CancellationToken cancellationToken = default);
    }
}
