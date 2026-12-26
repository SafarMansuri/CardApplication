using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Repositories.Interfaces
{
    public interface IPaymentInfoRepository
    {
        Task<PaginatedResult<PaymentInfo>> GetAllAsync(PaginationParams pagination, string? partyName, string? status, ResolvedDateFilter? dateFilter = null);
        Task<PartyPaymentDetail?> GetDetailAsync(int id, ResolvedDateFilter? dateFilter = null);
        Task<PaginatedResult<CardInfo>?> GetTransactionsAsync(
            int id,
            PaginationParams pagination,
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null);
        Task<PaginatedResult<PartyPaymentHistoryItem>?> GetHistoryAsync(
            int id,
            PaginationParams pagination,
            ResolvedDateFilter? dateFilter = null);
        Task<PartyAnalyticsResponse> GetAnalyticsAsync(
            PaginationParams pagination,
            string? search = null,
            string? status = null,
            string? sortBy = null,
            string? sortDir = null,
            int topCount = 5,
            ResolvedDateFilter? dateFilter = null);
        Task<PaymentInfo?> MarkPaidAsync(int id, int paidByUserId, string paidByUsername, CancellationToken cancellationToken = default);
    }
}
