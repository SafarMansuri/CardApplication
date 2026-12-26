using CardApplicationAPI.Data.DBContext;
using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace CardApplicationAPI.Repositories.Implementations
{
    public class PaymentInfoRepository : IPaymentInfoRepository
    {
        private readonly AppDbContext _context;

        public PaymentInfoRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<PaginatedResult<PaymentInfo>> GetAllAsync(PaginationParams pagination, string? partyName, string? status, ResolvedDateFilter? dateFilter = null)
        {
            var query = _context.PaymentInfo.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(partyName))
            {
                var normalizedPartyName = partyName.Trim();
                query = query.Where(x => x.PartyName == normalizedPartyName);
            }
            if (!string.IsNullOrWhiteSpace(status))
                query = query.Where(x => x.PaymentStatus == status);

            if (dateFilter != null && dateFilter.HasRange)
            {
                query = dateFilter.DateField switch
                {
                    "lastpaidat" => query.ApplyNullableDateFilter(dateFilter, x => x.LastPaidAt),
                    "createdat" => query.ApplyDateFilter(dateFilter, x => x.Createdat),
                    "updatedat" => query.ApplyDateFilter(dateFilter, x => x.Updatedat),
                    _ => query.ApplyNullableDateFilter(dateFilter, x => x.Date)
                };
            }

            var result = await query.OrderBy(x => x.PartyName).ToPaginatedResultAsync(pagination);
            return new PaginatedResult<PaymentInfo>
            {
                Items = result.Items.Select(MapToModel),
                Pagination = result.Pagination
            };
        }

        public async Task<PartyPaymentDetail?> GetDetailAsync(int id, ResolvedDateFilter? dateFilter = null)
        {
            var summary = await _context.PaymentInfo.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (summary == null)
                return null;

            var scopedQuery = CardInfoRepository.ApplyDateFilter(_context.CardInfo.AsNoTracking(), dateFilter);
            var overallProfit = await scopedQuery.SumAsync(x => (decimal?)x.Profit) ?? 0m;

            var partySwipes = await scopedQuery
                .Where(x => x.PartyName == summary.PartyName)
                .Select(x => new
                {
                    x.Id,
                    x.CardNumber,
                    x.CardName,
                    x.BankName,
                    x.Deduction,
                    x.Profit,
                    x.Date,
                    x.Createdat,
                    x.limitUsed,
                    x.IsSettled,
                    x.SettledAt
                })
                .ToListAsync();

            var cards = partySwipes
                .GroupBy(x => NormalizeCardKey(x.CardNumber))
                .Select(group =>
                {
                    var latest = group.OrderByDescending(x => x.Date ?? x.Createdat).ThenByDescending(x => x.Id).First();
                    var totalAmount = group.Sum(x => x.Deduction ?? 0m);
                    var totalProfit = group.Sum(x => x.Profit ?? 0m);
                    var paidAmount = group.Where(x => x.limitUsed && x.IsSettled).Sum(x => x.Deduction ?? 0m);
                    var pendingAmount = group.Where(x => x.limitUsed && !x.IsSettled).Sum(x => x.Deduction ?? 0m);
                    var lastUsed = group.Where(x => x.Date.HasValue).Max(x => x.Date) ?? latest.Createdat;

                    return new PartyCardBreakdown(
                        latest.CardNumber.Trim(),
                        latest.CardName.Trim(),
                        latest.BankName?.Trim(),
                        group.Count(),
                        totalAmount,
                        totalProfit,
                        paidAmount,
                        pendingAmount,
                        lastUsed);
                })
                .OrderByDescending(x => x.TotalProfit)
                .ThenByDescending(x => x.TotalAmount)
                .ThenBy(x => x.CardNumber, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var totalSwipes = partySwipes.Count;
            var limitUsedSwipes = partySwipes.Count(x => x.limitUsed);
            var totalAmount = partySwipes.Sum(x => x.Deduction ?? 0m);
            var totalProfit = partySwipes.Sum(x => x.Profit ?? 0m);
            var paidAmount = partySwipes.Where(x => x.limitUsed && x.IsSettled).Sum(x => x.Deduction ?? 0m);
            var pendingAmount = partySwipes.Where(x => x.limitUsed && !x.IsSettled).Sum(x => x.Deduction ?? 0m);
            var settledBatchesCount = partySwipes
                .Where(x => x.limitUsed && x.IsSettled && x.SettledAt.HasValue)
                .Select(x => x.SettledAt!.Value)
                .Distinct()
                .Count();

            var datedSwipes = partySwipes.Where(x => x.Date.HasValue).Select(x => x.Date!.Value).ToList();
            DateTime? firstDate = datedSwipes.Count > 0 ? datedSwipes.Min() : null;
            DateTime? lastDate = datedSwipes.Count > 0 ? datedSwipes.Max() : null;

            return new PartyPaymentDetail(
                MapToModel(summary),
                cards.Count,
                totalSwipes,
                limitUsedSwipes,
                totalSwipes - limitUsedSwipes,
                totalAmount,
                totalProfit,
                totalSwipes == 0 ? 0m : Math.Round(totalProfit / totalSwipes, 2),
                totalAmount == 0m ? 0m : Math.Round(totalProfit / totalAmount * 100m, 2),
                overallProfit == 0m ? 0m : Math.Round(totalProfit / overallProfit * 100m, 2),
                paidAmount,
                pendingAmount,
                settledBatchesCount,
                firstDate,
                lastDate,
                cards);
        }

        public async Task<PaginatedResult<CardInfo>?> GetTransactionsAsync(
            int id,
            PaginationParams pagination,
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null)
        {
            var summary = await _context.PaymentInfo.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (summary == null)
                return null;

            var query = _context.CardInfo
                .AsNoTracking()
                .Where(x => x.PartyName == summary.PartyName);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x =>
                    x.CardNumber.ToLower().Contains(term) ||
                    x.CardName.ToLower().Contains(term) ||
                    (x.BankName != null && x.BankName.ToLower().Contains(term)) ||
                    (x.Model != null && x.Model.ToLower().Contains(term)) ||
                    (x.IMEI != null && x.IMEI.ToLower().Contains(term)) ||
                    (x.Merchant != null && x.Merchant.ToLower().Contains(term)) ||
                    (x.SwipePerson != null && x.SwipePerson.ToLower().Contains(term)) ||
                    (x.Remarks != null && x.Remarks.ToLower().Contains(term)));
            }

            if (isSettled.HasValue)
                query = query.Where(x => x.IsSettled == isSettled.Value);

            if (limitUsed.HasValue)
                query = query.Where(x => x.limitUsed == limitUsed.Value);

            query = CardInfoRepository.ApplyDateFilter(query, dateFilter);

            var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
            query = CardInfoRepository.ApplySort(query, string.IsNullOrWhiteSpace(sortBy) ? "date" : sortBy, asc);

            var page = await query.ToPaginatedResultAsync(pagination);
            return new PaginatedResult<CardInfo>
            {
                Items = page.Items.Select(CardInfoRepository.MapToModel),
                Pagination = page.Pagination
            };
        }

        public async Task<PaginatedResult<PartyPaymentHistoryItem>?> GetHistoryAsync(
            int id,
            PaginationParams pagination,
            ResolvedDateFilter? dateFilter = null)
        {
            ValidatePagination(pagination);

            var summary = await _context.PaymentInfo.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (summary == null)
                return null;

            var query = _context.CardInfo
                .AsNoTracking()
                .Where(x => x.PartyName == summary.PartyName && x.limitUsed && x.IsSettled && x.SettledAt != null);

            if (dateFilter != null && dateFilter.HasRange)
            {
                query = dateFilter.DateField switch
                {
                    "date" => query.ApplyNullableDateFilter(dateFilter, x => x.Date),
                    _ => query.ApplyNullableDateFilter(dateFilter, x => x.SettledAt)
                };
            }

            var settledRows = await query
                .Select(x => new { x.Id, x.CardNumber, x.Deduction, x.Profit, x.Date, x.SettledAt })
                .ToListAsync();

            var batches = settledRows
                .GroupBy(x => x.SettledAt!.Value)
                .OrderByDescending(g => g.Key)
                .Select(group =>
                {
                    var isLatestBatch = summary.LastPaidAt.HasValue && group.Key == summary.LastPaidAt.Value;
                    var dates = group.Where(x => x.Date.HasValue).Select(x => x.Date!.Value).ToList();
                    return new PartyPaymentHistoryItem(
                        group.Key,
                        group.Count(),
                        group.Select(x => NormalizeCardKey(x.CardNumber)).Distinct().Count(),
                        group.Sum(x => x.Deduction ?? 0m),
                        group.Sum(x => x.Profit ?? 0m),
                        dates.Count > 0 ? dates.Min() : null,
                        dates.Count > 0 ? dates.Max() : null,
                        isLatestBatch ? summary.LastPaidByUserId : null,
                        isLatestBatch ? summary.LastPaidByUsername : null,
                        group.Select(x => x.Id).OrderBy(x => x).ToList());
                })
                .ToList();

            return PaginateInMemory(batches, pagination);
        }

        public async Task<PartyAnalyticsResponse> GetAnalyticsAsync(
            PaginationParams pagination,
            string? search = null,
            string? status = null,
            string? sortBy = null,
            string? sortDir = null,
            int topCount = 5,
            ResolvedDateFilter? dateFilter = null)
        {
            ValidatePagination(pagination);

            var scopedQuery = CardInfoRepository.ApplyDateFilter(_context.CardInfo.AsNoTracking(), dateFilter);
            var rows = await scopedQuery
                .Select(x => new
                {
                    x.PartyName,
                    x.CardNumber,
                    x.BankName,
                    x.Deduction,
                    x.Profit,
                    x.Date,
                    x.Createdat,
                    x.limitUsed,
                    x.IsSettled
                })
                .ToListAsync();

            var paymentSummaries = await _context.PaymentInfo
                .AsNoTracking()
                .Select(x => new { x.Id, x.PartyName, x.LastPaidAt })
                .ToListAsync();

            var summaryLookup = paymentSummaries
                .GroupBy(x => x.PartyName.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var overallProfit = rows.Sum(x => x.Profit ?? 0m);
            var overallAmount = rows.Sum(x => x.Deduction ?? 0m);
            var overallPaid = rows.Where(x => x.limitUsed && x.IsSettled).Sum(x => x.Deduction ?? 0m);
            var overallPending = rows.Where(x => x.limitUsed && !x.IsSettled).Sum(x => x.Deduction ?? 0m);
            var overallUniqueCards = rows.Select(x => NormalizeCardKey(x.CardNumber)).Distinct().Count();

            var grouped = rows
                .GroupBy(x => x.PartyName.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(group =>
                {
                    var partyName = group.First().PartyName.Trim();
                    summaryLookup.TryGetValue(partyName, out var payInfo);
                    var totalSwipes = group.Count();
                    var limitUsedSwipes = group.Count(x => x.limitUsed);
                    var totalAmount = group.Sum(x => x.Deduction ?? 0m);
                    var totalProfit = group.Sum(x => x.Profit ?? 0m);
                    var paidAmount = group.Where(x => x.limitUsed && x.IsSettled).Sum(x => x.Deduction ?? 0m);
                    var pendingAmount = group.Where(x => x.limitUsed && !x.IsSettled).Sum(x => x.Deduction ?? 0m);
                    var paymentStatus = limitUsedSwipes == 0
                        ? "No Limit Used"
                        : (pendingAmount > 0m ? "Pending" : "Paid");
                    var banks = group
                        .Where(x => !string.IsNullOrWhiteSpace(x.BankName))
                        .Select(x => x.BankName!.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    var lastSwipeDate = group.Where(x => x.Date.HasValue).Max(x => x.Date);

                    return new
                    {
                        PaymentInfoId = payInfo?.Id,
                        PartyName = partyName,
                        UniqueCardsCount = group.Select(x => NormalizeCardKey(x.CardNumber)).Distinct().Count(),
                        Banks = (IReadOnlyList<string>)banks,
                        TotalSwipes = totalSwipes,
                        LimitUsedSwipes = limitUsedSwipes,
                        TotalAmount = totalAmount,
                        TotalProfit = totalProfit,
                        AvgProfitPerSwipe = totalSwipes == 0 ? 0m : Math.Round(totalProfit / totalSwipes, 2),
                        ProfitMarginPct = totalAmount == 0m ? 0m : Math.Round(totalProfit / totalAmount * 100m, 2),
                        ProfitSharePct = overallProfit == 0m ? 0m : Math.Round(totalProfit / overallProfit * 100m, 2),
                        PaidAmount = paidAmount,
                        PendingAmount = pendingAmount,
                        PaymentStatus = paymentStatus,
                        LastSwipeDate = lastSwipeDate,
                        LastPaidAt = payInfo?.LastPaidAt
                    };
                })
                .OrderByDescending(x => x.TotalProfit)
                .ThenByDescending(x => x.TotalAmount)
                .ThenBy(x => x.PartyName, StringComparer.OrdinalIgnoreCase)
                .Select((x, idx) => new PartyPerformanceItem(
                    x.PaymentInfoId,
                    idx + 1,
                    x.PartyName,
                    x.UniqueCardsCount,
                    x.Banks,
                    x.TotalSwipes,
                    x.LimitUsedSwipes,
                    x.TotalAmount,
                    x.TotalProfit,
                    x.AvgProfitPerSwipe,
                    x.ProfitMarginPct,
                    x.ProfitSharePct,
                    x.PaidAmount,
                    x.PendingAmount,
                    x.PaymentStatus,
                    x.LastSwipeDate,
                    x.LastPaidAt))
                .ToList();

            var overview = new PartyAnalyticsOverview(
                grouped.Count,
                overallUniqueCards,
                rows.Count,
                overallAmount,
                overallProfit,
                overallPaid,
                overallPending);

            var topParties = grouped.Take(topCount).ToList();

            IEnumerable<PartyPerformanceItem> filtered = grouped;
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(x => x.PartyName.Contains(term, StringComparison.OrdinalIgnoreCase));
            }
            if (!string.IsNullOrWhiteSpace(status))
                filtered = filtered.Where(x => string.Equals(x.PaymentStatus, status, StringComparison.OrdinalIgnoreCase));

            var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
            filtered = (sortBy?.ToLowerInvariant()) switch
            {
                "partyname" => asc ? filtered.OrderBy(x => x.PartyName, StringComparer.OrdinalIgnoreCase) : filtered.OrderByDescending(x => x.PartyName, StringComparer.OrdinalIgnoreCase),
                "uniquecardscount" => asc ? filtered.OrderBy(x => x.UniqueCardsCount).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.UniqueCardsCount).ThenBy(x => x.Rank),
                "totalswipes" => asc ? filtered.OrderBy(x => x.TotalSwipes).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.TotalSwipes).ThenBy(x => x.Rank),
                "totalamount" => asc ? filtered.OrderBy(x => x.TotalAmount).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.TotalAmount).ThenBy(x => x.Rank),
                "profitmarginpct" => asc ? filtered.OrderBy(x => x.ProfitMarginPct).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.ProfitMarginPct).ThenBy(x => x.Rank),
                "paidamount" => asc ? filtered.OrderBy(x => x.PaidAmount).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.PaidAmount).ThenBy(x => x.Rank),
                "pendingamount" => asc ? filtered.OrderBy(x => x.PendingAmount).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.PendingAmount).ThenBy(x => x.Rank),
                "lastswipedate" => asc ? filtered.OrderBy(x => x.LastSwipeDate).ThenBy(x => x.Rank) : filtered.OrderByDescending(x => x.LastSwipeDate).ThenBy(x => x.Rank),
                _ => asc ? filtered.OrderBy(x => x.TotalProfit).ThenByDescending(x => x.Rank) : filtered.OrderByDescending(x => x.TotalProfit).ThenBy(x => x.Rank)
            };

            return new PartyAnalyticsResponse(overview, topParties, PaginateInMemory(filtered.ToList(), pagination));
        }

        private static string NormalizeCardKey(string? cardNumber) =>
            (cardNumber ?? string.Empty).Trim().ToUpperInvariant();

        private static void ValidatePagination(PaginationParams pagination)
        {
            ArgumentNullException.ThrowIfNull(pagination);
            if (pagination.PageNumber < 1)
                throw new ArgumentException("Page number must be at least 1.", nameof(pagination));
            if (pagination.PageSize < 1 || pagination.PageSize > PaginationExtensions.MaxPageSize)
                throw new ArgumentException($"Page size must be between 1 and {PaginationExtensions.MaxPageSize}.", nameof(pagination));
        }

        private static PaginatedResult<T> PaginateInMemory<T>(IReadOnlyList<T> allItems, PaginationParams pagination)
        {
            var totalCount = allItems.Count;
            var totalPages = (int)Math.Ceiling(totalCount / (double)pagination.PageSize);
            var pageItems = allItems.Skip(pagination.Skip).Take(pagination.PageSize).ToList();
            return new PaginatedResult<T>
            {
                Items = pageItems,
                Pagination = new PaginationDetail
                {
                    TotalCount = totalCount,
                    PageSize = pagination.PageSize,
                    CurrentPage = pagination.PageNumber,
                    TotalPages = totalPages,
                    HasNext = pagination.PageNumber < totalPages,
                    HasPrevious = pagination.PageNumber > 1
                }
            };
        }

        public async Task<PaymentInfo?> MarkPaidAsync(
            int id,
            int paidByUserId,
            string paidByUsername,
            CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var summary = await _context.PaymentInfo.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (summary == null)
                return null;

            var pendingEntries = await _context.CardInfo
                .Where(x => x.PartyName == summary.PartyName &&
                    x.limitUsed &&
                    !x.IsSettled &&
                    (x.MerchantPaymentRoute == null || x.MerchantPaymentRoute != MerchantPaymentRoutes.MerchantPaysPartyDirectly))
                .ToListAsync(cancellationToken);
            if (pendingEntries.Count == 0)
                throw new InvalidOperationException("This party has no business-paid pending amount to settle.");

            var paidAt = DateTime.UtcNow;
            foreach (var entry in pendingEntries)
            {
                entry.IsSettled = true;
                entry.SettledAt = paidAt;
                entry.Updatedat = paidAt;
            }

            var partyEntries = await _context.CardInfo
                .Where(x => x.PartyName == summary.PartyName && x.limitUsed)
                .ToListAsync(cancellationToken);
            var totalAmount = partyEntries.Sum(x => x.Deduction ?? 0m);
            var pendingAmount = partyEntries.Where(x => !x.IsSettled).Sum(x => x.Deduction ?? 0m);
            summary.TotalAmount = totalAmount;
            summary.PaidAmount = totalAmount - pendingAmount;
            summary.PendingAmount = pendingAmount;
            summary.PaymentStatus = pendingAmount == 0m ? "Paid" : "Pending";
            summary.LastPaidAt = paidAt;
            summary.LastPaidByUserId = paidByUserId;
            summary.LastPaidByUsername = paidByUsername;
            summary.Updatedat = paidAt;

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return MapToModel(summary);
        }

        private static PaymentInfo MapToModel(CardApplicationAPI.Data.Entities.PaymentInfoEntity entity)
        {
            return new PaymentInfo
            {
                Id = entity.Id,
                Date = entity.Date,
                PartyName = entity.PartyName,
                SwipeCount = entity.SwipeCount,
                SwipeAmount = entity.SwipeAmount,
                TotalAmount = entity.TotalAmount,
                Profit = entity.Profit,
                TotalProfit = entity.TotalProfit,
                PaidAmount = entity.PaidAmount,
                PendingAmount = entity.PendingAmount,
                PaymentStatus = entity.PaymentStatus,
                LastPaidAt = entity.LastPaidAt,
                LastPaidByUserId = entity.LastPaidByUserId,
                LastPaidByUsername = entity.LastPaidByUsername,
                LimitUsed = entity.LimitUsed,
                CardName = entity.CardName,
                Merchant = entity.Merchant,
                SwipePerson = entity.SwipePerson,
                Remarks = entity.Remarks,
                Createdat = entity.Createdat,
                Updatedat = entity.Updatedat
            };
        }
    }
}
