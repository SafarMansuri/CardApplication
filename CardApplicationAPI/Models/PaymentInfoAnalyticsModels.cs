using CardApplicationAPI.Models.ResponseModel;

namespace CardApplicationAPI.Models
{
    public sealed record PartyCardBreakdown(
        string CardNumber,
        string CardName,
        string? BankName,
        int SwipeCount,
        decimal TotalAmount,
        decimal TotalProfit,
        decimal PaidAmount,
        decimal PendingAmount,
        DateTime? LastUsedDate);

    public sealed record PartyPaymentDetail(
        PaymentInfo Summary,
        int UniqueCardsCount,
        int TotalSwipes,
        int LimitUsedSwipes,
        int NonLimitUsedSwipes,
        decimal TotalAmount,
        decimal TotalProfit,
        decimal AvgProfitPerSwipe,
        decimal ProfitMarginPct,
        decimal ProfitSharePct,
        decimal PaidAmount,
        decimal PendingAmount,
        int SettledBatchesCount,
        DateTime? FirstSwipeDate,
        DateTime? LastSwipeDate,
        IReadOnlyList<PartyCardBreakdown> Cards);

    public sealed record PartyPaymentHistoryItem(
        DateTime SettledAt,
        int SwipeCount,
        int UniqueCardsCount,
        decimal AmountPaid,
        decimal ProfitInBatch,
        DateTime? FirstSwipeDate,
        DateTime? LastSwipeDate,
        int? PaidByUserId,
        string? PaidByUsername,
        IReadOnlyList<int> CardInfoIds);

    public sealed record PartyAnalyticsOverview(
        int TotalParties,
        int TotalUniqueCards,
        int TotalSwipes,
        decimal TotalAmount,
        decimal TotalProfit,
        decimal TotalPaidAmount,
        decimal TotalPendingAmount);

    public sealed record PartyPerformanceItem(
        int? PaymentInfoId,
        int Rank,
        string PartyName,
        int UniqueCardsCount,
        IReadOnlyList<string> Banks,
        int TotalSwipes,
        int LimitUsedSwipes,
        decimal TotalAmount,
        decimal TotalProfit,
        decimal AvgProfitPerSwipe,
        decimal ProfitMarginPct,
        decimal ProfitSharePct,
        decimal PaidAmount,
        decimal PendingAmount,
        string PaymentStatus,
        DateTime? LastSwipeDate,
        DateTime? LastPaidAt);

    public sealed record PartyAnalyticsResponse(
        PartyAnalyticsOverview Overview,
        IReadOnlyList<PartyPerformanceItem> TopParties,
        PaginatedResult<PartyPerformanceItem> Parties);
}
