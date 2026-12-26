namespace CardApplicationAPI.Models
{
    /// <summary>Route values that determine which account is responsible for each merchant swipe.</summary>
    public static class MerchantPaymentRoutes
    {
        public const string MerchantPaysBusiness = "MerchantPaysBusiness";
        public const string MerchantPaysPartyDirectly = "MerchantPaysPartyDirectly";

        public static string? Normalize(string? value)
        {
            if (string.Equals(value?.Trim(), MerchantPaysBusiness, StringComparison.OrdinalIgnoreCase))
                return MerchantPaysBusiness;
            if (string.Equals(value?.Trim(), MerchantPaysPartyDirectly, StringComparison.OrdinalIgnoreCase))
                return MerchantPaysPartyDirectly;
            return null;
        }
    }

    /// <summary>Merchant-level amounts and full-settlement status derived from classified card swipes.</summary>
    /// <param name="MerchantName">The merchant's display name.</param>
    /// <param name="SwipeCount">Number of classified merchant swipes.</param>
    /// <param name="TotalAmountUsed">Sum of the swipe deductions, excluding card credit limits.</param>
    /// <param name="TotalCommission">Sum of per-swipe commissions.</param>
    /// <param name="BusinessRouteAmountDue">Deductions plus commissions for merchant-pays-business swipes.</param>
    /// <param name="DirectRouteCommissionDue">Commissions due for merchant-pays-party-directly swipes.</param>
    /// <param name="TotalAmountDue">Total merchant amount due across both routes.</param>
    /// <param name="PaidAmount">Merchant amount already settled.</param>
    /// <param name="PendingAmount">Merchant amount not yet settled.</param>
    /// <param name="PaidCommission">Commission amount already settled.</param>
    /// <param name="PendingCommission">Commission amount not yet settled.</param>
    /// <param name="PaymentStatus">Paid when all classified swipe amounts are settled; otherwise Pending.</param>
    public sealed record MerchantPaymentSummary(
        string MerchantName,
        int SwipeCount,
        decimal TotalAmountUsed,
        decimal TotalCommission,
        decimal BusinessRouteAmountDue,
        decimal DirectRouteCommissionDue,
        decimal TotalAmountDue,
        decimal PaidAmount,
        decimal PendingAmount,
        decimal PaidCommission,
        decimal PendingCommission,
        string PaymentStatus);
}
