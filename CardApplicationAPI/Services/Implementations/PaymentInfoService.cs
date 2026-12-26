using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using CardApplicationAPI.Services.Interfaces;

namespace CardApplicationAPI.Services.Implementations
{
    public class PaymentInfoService : IPaymentInfoService
    {
        private readonly IPaymentInfoRepository _repository;

        private static readonly HashSet<string> AllowedDateFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "date", "lastPaidAt", "createdAt", "updatedAt"
        };

        private static readonly HashSet<string> AllowedHistoryDateFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "settledAt", "date"
        };

        private static readonly HashSet<string> AllowedAnalyticsSortFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "totalProfit", "totalAmount", "uniqueCardsCount", "totalSwipes",
            "profitMarginPct", "paidAmount", "pendingAmount", "partyName", "lastSwipeDate"
        };

        public PaymentInfoService(IPaymentInfoRepository repository)
        {
            _repository = repository;
        }

        public async Task<InternalActionResult<PaginatedResult<PaymentInfo>>> GetAllAsync(PaginationParams pagination, string? partyName, string? status, DateFilterParams? dateFilter = null)
        {
            var normalizedStatus = status?.Trim();
            if (!string.IsNullOrWhiteSpace(normalizedStatus))
            {
                normalizedStatus = char.ToUpperInvariant(normalizedStatus[0]) + normalizedStatus[1..].ToLowerInvariant();
                if (normalizedStatus != "Pending" && normalizedStatus != "Paid")
                    return FactoryResponse<PaginatedResult<PaymentInfo>>.CreateFail("Status must be Pending or Paid.", ApplicationActionStatusCodes.ValidationFailed);
            }

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PaginatedResult<PaymentInfo>>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var result = await _repository.GetAllAsync(pagination, partyName, normalizedStatus, resolvedDate);
            return FactoryResponse<PaginatedResult<PaymentInfo>>.CreateSuccess(result, "Payment summaries retrieved successfully.");
        }

        public async Task<InternalActionResult<PartyPaymentDetail>> GetDetailAsync(int id, DateFilterParams? dateFilter = null)
        {
            if (id <= 0)
                return FactoryResponse<PartyPaymentDetail>.CreateFail("Payment summary id is invalid.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", CardInfoService.AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PartyPaymentDetail>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var detail = await _repository.GetDetailAsync(id, resolvedDate);
            if (detail == null)
                return FactoryResponse<PartyPaymentDetail>.CreateFail("Payment summary not found.", ApplicationActionStatusCodes.NotFound);

            return FactoryResponse<PartyPaymentDetail>.CreateSuccess(detail, "Party payment detail retrieved successfully.");
        }

        public async Task<InternalActionResult<PaginatedResult<CardInfo>>> GetTransactionsAsync(
            int id,
            PaginationParams pagination,
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null)
        {
            if (id <= 0)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail("Payment summary id is invalid.", ApplicationActionStatusCodes.ValidationFailed);

            sortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
            if (sortBy != null && !CardInfoService.AllowedSortFields.Contains(sortBy))
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail("Invalid sortBy field.", ApplicationActionStatusCodes.ValidationFailed);

            sortDir = string.IsNullOrWhiteSpace(sortDir) ? null : sortDir.Trim().ToLowerInvariant();
            if (sortDir != null && sortDir != "asc" && sortDir != "desc")
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail("SortDir must be asc or desc.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", CardInfoService.AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var page = await _repository.GetTransactionsAsync(id, pagination, search, isSettled, limitUsed, sortBy, sortDir, resolvedDate);
            if (page == null)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail("Payment summary not found.", ApplicationActionStatusCodes.NotFound);

            return FactoryResponse<PaginatedResult<CardInfo>>.CreateSuccess(page, "Party transactions retrieved successfully.");
        }

        public async Task<InternalActionResult<PaginatedResult<PartyPaymentHistoryItem>>> GetHistoryAsync(
            int id,
            PaginationParams pagination,
            DateFilterParams? dateFilter = null)
        {
            if (id <= 0)
                return FactoryResponse<PaginatedResult<PartyPaymentHistoryItem>>.CreateFail("Payment summary id is invalid.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "settledAt", AllowedHistoryDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PaginatedResult<PartyPaymentHistoryItem>>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var page = await _repository.GetHistoryAsync(id, pagination, resolvedDate);
            if (page == null)
                return FactoryResponse<PaginatedResult<PartyPaymentHistoryItem>>.CreateFail("Payment summary not found.", ApplicationActionStatusCodes.NotFound);

            return FactoryResponse<PaginatedResult<PartyPaymentHistoryItem>>.CreateSuccess(page, "Party payment history retrieved successfully.");
        }

        public async Task<InternalActionResult<PartyAnalyticsResponse>> GetAnalyticsAsync(
            PaginationParams pagination,
            string? search = null,
            string? status = null,
            string? sortBy = null,
            string? sortDir = null,
            int topCount = 5,
            DateFilterParams? dateFilter = null)
        {
            if (topCount < 1 || topCount > 20)
                return FactoryResponse<PartyAnalyticsResponse>.CreateFail("topCount must be between 1 and 20.", ApplicationActionStatusCodes.ValidationFailed);

            string? normalizedStatus = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                var trimmed = status.Trim();
                if (string.Equals(trimmed, "Pending", StringComparison.OrdinalIgnoreCase))
                    normalizedStatus = "Pending";
                else if (string.Equals(trimmed, "Paid", StringComparison.OrdinalIgnoreCase))
                    normalizedStatus = "Paid";
                else if (string.Equals(trimmed, "No Limit Used", StringComparison.OrdinalIgnoreCase) || string.Equals(trimmed, "NoLimitUsed", StringComparison.OrdinalIgnoreCase))
                    normalizedStatus = "No Limit Used";
                else
                    return FactoryResponse<PartyAnalyticsResponse>.CreateFail("Status must be Pending, Paid, or No Limit Used.", ApplicationActionStatusCodes.ValidationFailed);
            }

            sortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
            if (sortBy != null && !AllowedAnalyticsSortFields.Contains(sortBy))
                return FactoryResponse<PartyAnalyticsResponse>.CreateFail("Invalid sortBy field.", ApplicationActionStatusCodes.ValidationFailed);

            sortDir = string.IsNullOrWhiteSpace(sortDir) ? null : sortDir.Trim().ToLowerInvariant();
            if (sortDir != null && sortDir != "asc" && sortDir != "desc")
                return FactoryResponse<PartyAnalyticsResponse>.CreateFail("SortDir must be asc or desc.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", CardInfoService.AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PartyAnalyticsResponse>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var result = await _repository.GetAnalyticsAsync(pagination, search, normalizedStatus, sortBy, sortDir, topCount, resolvedDate);
            return FactoryResponse<PartyAnalyticsResponse>.CreateSuccess(result, "Party analytics retrieved successfully.");
        }

        public async Task<InternalActionResult<PaymentInfo>> MarkPaidAsync(
            int id,
            int paidByUserId,
            string paidByUsername,
            CancellationToken cancellationToken = default)
        {
            if (id <= 0 || paidByUserId <= 0 || string.IsNullOrWhiteSpace(paidByUsername))
                return FactoryResponse<PaymentInfo>.CreateFail("Payment summary or authenticated user is invalid.", ApplicationActionStatusCodes.ValidationFailed);

            try
            {
                var result = await _repository.MarkPaidAsync(id, paidByUserId, paidByUsername, cancellationToken);
                if (result == null)
                    return FactoryResponse<PaymentInfo>.CreateFail("Payment summary not found.", ApplicationActionStatusCodes.NotFound);
                return FactoryResponse<PaymentInfo>.CreateSuccess(result, "Business-paid party swipes marked as paid successfully.");
            }
            catch (InvalidOperationException ex)
            {
                return FactoryResponse<PaymentInfo>.CreateFail(ex.Message, ApplicationActionStatusCodes.Conflict);
            }
        }
    }
}
