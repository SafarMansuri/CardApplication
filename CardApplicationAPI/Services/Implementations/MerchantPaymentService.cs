using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using CardApplicationAPI.Services.Interfaces;

namespace CardApplicationAPI.Services.Implementations
{
    public sealed class MerchantPaymentService(IMerchantPaymentRepository repository) : IMerchantPaymentService
    {
        private readonly IMerchantPaymentRepository _repository = repository;

        public async Task<InternalActionResult<PaginatedResult<MerchantPaymentSummary>>> GetSummariesAsync(
            PaginationParams pagination,
            CancellationToken cancellationToken = default)
        {
            var paginationValidation = ValidatePagination(pagination);
            if (paginationValidation != null)
                return FactoryResponse<PaginatedResult<MerchantPaymentSummary>>.CreateFail(
                    paginationValidation, ApplicationActionStatusCodes.ValidationFailed);

            var result = await _repository.GetSummariesAsync(pagination, cancellationToken);
            return FactoryResponse<PaginatedResult<MerchantPaymentSummary>>.CreateSuccess(
                result, "Merchant payment summaries retrieved successfully.");
        }

        public async Task<InternalActionResult<PaginatedResult<CardInfo>>> GetTransactionsAsync(
            string? merchantName,
            PaginationParams pagination,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(merchantName))
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail(
                    "MerchantName is required.", ApplicationActionStatusCodes.ValidationFailed);
            var paginationValidation = ValidatePagination(pagination);
            if (paginationValidation != null)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail(
                    paginationValidation, ApplicationActionStatusCodes.ValidationFailed);

            var result = await _repository.GetTransactionsAsync(merchantName.Trim(), pagination, cancellationToken);
            return FactoryResponse<PaginatedResult<CardInfo>>.CreateSuccess(
                result, "Merchant transactions retrieved successfully.");
        }

        public async Task<InternalActionResult<MerchantPaymentSummary>> SettleAllPendingAsync(
            string? merchantName,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(merchantName))
                return FactoryResponse<MerchantPaymentSummary>.CreateFail(
                    "MerchantName is required.", ApplicationActionStatusCodes.ValidationFailed);

            try
            {
                var result = await _repository.SettleAllPendingAsync(merchantName.Trim(), cancellationToken);
                if (result == null)
                    return FactoryResponse<MerchantPaymentSummary>.CreateFail(
                        "No classified merchant payment records were found.", ApplicationActionStatusCodes.NotFound);

                return FactoryResponse<MerchantPaymentSummary>.CreateSuccess(
                    result, "All pending merchant payments were settled successfully.");
            }
            catch (InvalidOperationException ex)
            {
                return FactoryResponse<MerchantPaymentSummary>.CreateFail(ex.Message, ApplicationActionStatusCodes.Conflict);
            }
        }

        private static string? ValidatePagination(PaginationParams pagination)
        {
            if (pagination.PageNumber < 1)
                return "Page number must be at least 1.";
            if (pagination.PageSize < 1 || pagination.PageSize > PaginationExtensions.MaxPageSize)
                return $"Page size must be between 1 and {PaginationExtensions.MaxPageSize}.";
            return null;
        }
    }
}
