using System.Data;
using CardApplicationAPI.Data.DBContext;
using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CardApplicationAPI.Repositories.Implementations
{
    public sealed class MerchantPaymentRepository(AppDbContext context) : IMerchantPaymentRepository
    {
        private readonly AppDbContext _context = context;

        public async Task<PaginatedResult<MerchantPaymentSummary>> GetSummariesAsync(
            PaginationParams pagination,
            CancellationToken cancellationToken = default)
        {
            var result = await BuildSummaryQuery(GetClassifiedTransactions())
                .ToPaginatedResultAsync(pagination, cancellationToken);
            return result;
        }

        public async Task<PaginatedResult<CardInfo>> GetTransactionsAsync(
            string merchantName,
            PaginationParams pagination,
            CancellationToken cancellationToken = default)
        {
            var normalizedMerchantName = merchantName.Trim().ToLowerInvariant();
            var query = GetClassifiedTransactions()
                .Where(x => x.Merchant!.ToLower() == normalizedMerchantName)
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.Id);
            var page = await query.ToPaginatedResultAsync(pagination, cancellationToken);
            return new PaginatedResult<CardInfo>
            {
                Items = page.Items.Select(CardInfoRepository.MapToModel),
                Pagination = page.Pagination
            };
        }

        public async Task<MerchantPaymentSummary?> SettleAllPendingAsync(
            string merchantName,
            CancellationToken cancellationToken = default)
        {
            var normalizedMerchantName = merchantName.Trim();
            await using var transaction = await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, cancellationToken);

            var entries = await _context.CardInfo
                .FromSqlInterpolated($"""
                    SELECT * FROM [CardInfo] WITH (UPDLOCK, ROWLOCK)
                    WHERE LOWER([Merchant]) = LOWER({normalizedMerchantName})
                      AND [MerchantPaymentRoute] IN ({MerchantPaymentRoutes.MerchantPaysBusiness}, {MerchantPaymentRoutes.MerchantPaysPartyDirectly})
                      AND [MerchantCommissionAmount] IS NOT NULL
                      AND [Deduction] IS NOT NULL
                      AND [limitUsed] = 1
                    """)
                .ToListAsync(cancellationToken);

            if (entries.Count == 0)
                return null;

            var pendingEntries = entries.Where(x => !x.MerchantIsSettled).ToList();
            if (pendingEntries.Count == 0)
                throw new InvalidOperationException("This merchant has no pending amount to settle.");

            var settledAt = DateTime.UtcNow;
            foreach (var entry in pendingEntries)
            {
                entry.MerchantIsSettled = true;
                entry.MerchantSettledAt = settledAt;
                entry.Updatedat = settledAt;
            }

            await _context.SaveChangesAsync(cancellationToken);
            var summary = await BuildSummaryQuery(GetClassifiedTransactions()
                    .Where(x => x.Merchant!.ToLower() == normalizedMerchantName.ToLower()))
                .SingleOrDefaultAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return summary;
        }

        private IQueryable<CardInfoEntity> GetClassifiedTransactions()
        {
            return _context.CardInfo.AsNoTracking()
                .Where(x =>
                    x.Merchant != null &&
                    x.Merchant != "" &&
                    x.limitUsed &&
                    x.Deduction != null &&
                    x.MerchantCommissionAmount != null &&
                    (x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysBusiness ||
                     x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysPartyDirectly));
        }

        private static IQueryable<MerchantPaymentSummary> BuildSummaryQuery(IQueryable<CardInfoEntity> query)
        {
            return query
                .GroupBy(x => x.Merchant!)
                .OrderBy(group => group.Key)
                .Select(group => new MerchantPaymentSummary(
                    group.Key,
                    group.Count(),
                    group.Sum(x => x.Deduction ?? 0m),
                    group.Sum(x => x.MerchantCommissionAmount ?? 0m),
                    group.Sum(x => x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysBusiness
                        ? (x.Deduction ?? 0m) + (x.MerchantCommissionAmount ?? 0m)
                        : 0m),
                    group.Sum(x => x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysPartyDirectly
                        ? x.MerchantCommissionAmount ?? 0m
                        : 0m),
                    group.Sum(x => x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysBusiness
                        ? (x.Deduction ?? 0m) + (x.MerchantCommissionAmount ?? 0m)
                        : x.MerchantCommissionAmount ?? 0m),
                    group.Sum(x => x.MerchantIsSettled
                        ? x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysBusiness
                            ? (x.Deduction ?? 0m) + (x.MerchantCommissionAmount ?? 0m)
                            : x.MerchantCommissionAmount ?? 0m
                        : 0m),
                    group.Sum(x => !x.MerchantIsSettled
                        ? x.MerchantPaymentRoute == MerchantPaymentRoutes.MerchantPaysBusiness
                            ? (x.Deduction ?? 0m) + (x.MerchantCommissionAmount ?? 0m)
                            : x.MerchantCommissionAmount ?? 0m
                        : 0m),
                    group.Sum(x => x.MerchantIsSettled ? x.MerchantCommissionAmount ?? 0m : 0m),
                    group.Sum(x => !x.MerchantIsSettled ? x.MerchantCommissionAmount ?? 0m : 0m),
                    group.All(x => x.MerchantIsSettled) ? "Paid" : "Pending"));
        }
    }
}
