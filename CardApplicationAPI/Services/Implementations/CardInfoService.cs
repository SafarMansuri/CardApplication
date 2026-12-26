using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using CardApplicationAPI.Services.Interfaces;

namespace CardApplicationAPI.Services.Implementations
{
    public class CardInfoService : ICardInfoService
    {
        private readonly ICardInfoRepository _repository;

        public CardInfoService(ICardInfoRepository repository)
        {
            _repository = repository;
        }

        internal static readonly HashSet<string> AllowedSortFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "id", "date", "partyName", "cardName", "cardNumber", "bankName", "swipeAmount", "deduction",
            "profit", "pos", "model", "swipePerson", "merchant", "limitUsed",
            "merchantPaymentRoute", "merchantCommissionAmount", "merchantIsSettled", "merchantSettledAt",
            "isSettled", "settledAt", "createdat", "updatedat"
        };

        internal static readonly HashSet<string> AllowedDateFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "date", "settledAt", "createdAt"
        };

        public async Task<InternalActionResult<PaginatedResult<CardInfo>>> GetAllAsync(
            PaginationParams pagination,
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null)
        {
            var sortValidation = ValidateSort(ref sortBy, ref sortDir);
            if (sortValidation != null)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail(sortValidation, ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PaginatedResult<CardInfo>>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var result = await _repository.GetAllAsync(pagination, search, isSettled, limitUsed, sortBy, sortDir, resolvedDate);
            return FactoryResponse<PaginatedResult<CardInfo>>.CreateSuccess(result, "Card info retrieved successfully.");
        }

        private static string? ValidateSort(ref string? sortBy, ref string? sortDir)
        {
            sortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
            if (sortBy != null && !AllowedSortFields.Contains(sortBy))
                return "Invalid sortBy field.";

            sortDir = string.IsNullOrWhiteSpace(sortDir) ? null : sortDir.Trim().ToLowerInvariant();
            if (sortDir != null && sortDir != "asc" && sortDir != "desc")
                return "SortDir must be asc or desc.";

            return null;
        }

        public async Task<InternalActionResult<CardInfo?>> GetByIdAsync(int id)
        {
            var user = await _repository.GetByIdAsync(id);
            if (user == null)
                return FactoryResponse<CardInfo?>.CreateFail("Card info not found.", ApplicationActionStatusCodes.NotFound);

            return FactoryResponse<CardInfo?>.CreateSuccess(user, "Card info retrieved successfully.");
        }

        public async Task<InternalActionResult<CardInfo>> AddAsync(CardInfo user)
        {
            var validation = Validate(user);
            if (validation != null)
                return FactoryResponse<CardInfo>.CreateFail(validation, ApplicationActionStatusCodes.ValidationFailed);
            var created = await _repository.CreateAsync(user);
            return FactoryResponse<CardInfo>.CreateSuccess(created, "Card info added successfully.");
        }

        public async Task<InternalActionResult<bool>> UpdateAsync(CardInfo user)
        {
            var validation = Validate(user);
            if (validation != null)
                return FactoryResponse<bool>.CreateFail(validation, ApplicationActionStatusCodes.ValidationFailed);
            var existing = await _repository.GetByIdAsync(user.Id);
            if (existing == null)
                return FactoryResponse<bool>.CreateFail("Card info not found.", ApplicationActionStatusCodes.NotFound);
            if (existing.IsSettled || existing.MerchantIsSettled)
                return FactoryResponse<bool>.CreateFail("Settled card info cannot be updated.", ApplicationActionStatusCodes.Conflict);
            try
            {
                await _repository.UpdateAsync(user);
            }
            catch (InvalidOperationException ex)
            {
                return FactoryResponse<bool>.CreateFail(ex.Message, ApplicationActionStatusCodes.Conflict);
            }
            return FactoryResponse<bool>.CreateSuccess(true, "Card info updated successfully.");
        }

        public async Task<InternalActionResult<bool>> DeleteAsync(int id)
        {
            var existing = await _repository.GetByIdAsync(id);
            if (existing == null)
                return FactoryResponse<bool>.CreateFail("Card info not found.", ApplicationActionStatusCodes.NotFound);
            if (existing.IsSettled || existing.MerchantIsSettled)
                return FactoryResponse<bool>.CreateFail("Settled card info cannot be deleted.", ApplicationActionStatusCodes.Conflict);
            try
            {
                await _repository.DeleteAsync(id);
            }
            catch (InvalidOperationException ex)
            {
                return FactoryResponse<bool>.CreateFail(ex.Message, ApplicationActionStatusCodes.Conflict);
            }
            return FactoryResponse<bool>.CreateSuccess(true, "Card info deleted successfully.");
        }

        public async Task<InternalActionResult<CardInfo?>> MarkPartyPaidDirectlyAsync(int id, CancellationToken cancellationToken = default)
        {
            if (id <= 0)
                return FactoryResponse<CardInfo?>.CreateFail("Card info id is invalid.", ApplicationActionStatusCodes.ValidationFailed);

            try
            {
                var result = await _repository.MarkPartyPaidDirectlyAsync(id, cancellationToken);
                if (result == null)
                    return FactoryResponse<CardInfo?>.CreateFail("Card info not found.", ApplicationActionStatusCodes.NotFound);

                return FactoryResponse<CardInfo?>.CreateSuccess(result, "Direct party swipe marked as paid successfully.");
            }
            catch (InvalidOperationException ex)
            {
                return FactoryResponse<CardInfo?>.CreateFail(ex.Message, ApplicationActionStatusCodes.Conflict);
            }
        }

        private static string? Validate(CardInfo model)
        {
            if (string.IsNullOrWhiteSpace(model.CardName) || string.IsNullOrWhiteSpace(model.CardNumber) || string.IsNullOrWhiteSpace(model.PartyName))
                return "CardName, CardNumber, and PartyName are required.";
            if (string.IsNullOrWhiteSpace(model.BankName) || model.BankName.Length > 50)
                return "BankName is required and cannot exceed 50 characters.";
            if (model.SwipeAmount < 0 || model.Deduction < 0 || model.Profit < 0)
                return "SwipeAmount, Deduction, and Profit cannot be negative.";
            if (model.MerchantCommissionAmount < 0)
                return "MerchantCommissionAmount cannot be negative.";
            if (model.SwipeAmount.HasValue && model.Deduction.HasValue && model.Deduction > model.SwipeAmount)
                return "Deduction cannot exceed SwipeAmount (the card limit).";

            var route = MerchantPaymentRoutes.Normalize(model.MerchantPaymentRoute);
            if (!string.IsNullOrWhiteSpace(model.MerchantPaymentRoute) && route == null)
                return $"MerchantPaymentRoute must be {MerchantPaymentRoutes.MerchantPaysBusiness} or {MerchantPaymentRoutes.MerchantPaysPartyDirectly}.";

            var hasMerchantAccountFields = route != null || model.MerchantCommissionAmount.HasValue;
            if (hasMerchantAccountFields)
            {
                if (string.IsNullOrWhiteSpace(model.Merchant) || route == null || !model.MerchantCommissionAmount.HasValue)
                    return "Merchant, MerchantPaymentRoute, and MerchantCommissionAmount must all be provided for merchant-account swipes.";
                if (!model.limitUsed || !model.Deduction.HasValue)
                    return "Merchant-account swipes require LimitUsed=true and a Deduction amount.";
            }

            model.MerchantPaymentRoute = route;
            model.Merchant = string.IsNullOrWhiteSpace(model.Merchant) ? null : model.Merchant.Trim();
            return null;
        }
    }
}
