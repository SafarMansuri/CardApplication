using CardApplicationAPI.Data.DBContext;
using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CardApplicationAPI.Repositories.Implementations
{
    public class ExcelImportRepository : IExcelImportRepository
    {
        private readonly AppDbContext _context;

        public ExcelImportRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<PaginatedResult<ExcelImportFileInfo>> GetAllAsync(
            PaginationParams pagination,
            string? module = null,
            string? search = null,
            ResolvedDateFilter? dateFilter = null)
        {
            var query = _context.ExcelImportFiles.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(module))
                query = query.Where(x => x.Module == module);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x =>
                    x.OriginalFileName.ToLower().Contains(term) ||
                    x.UploadedByUsername.ToLower().Contains(term));
            }

            query = query.ApplyDateFilter(dateFilter, x => x.UploadedAt);

            var page = await query
                .OrderByDescending(x => x.UploadedAt)
                .ThenByDescending(x => x.Id)
                .Select(x => new ExcelImportFileInfo(
                    x.Id,
                    x.Module,
                    x.OriginalFileName,
                    x.ContentType,
                    x.FileSizeBytes,
                    x.RowsImported,
                    x.StorageProvider,
                    x.UploadedByUserId,
                    x.UploadedByUsername,
                    x.UploadedAt))
                .ToPaginatedResultAsync(pagination);

            return page;
        }

        public async Task<ExcelImportFileEntity?> GetEntityByIdAsync(int id)
        {
            return await _context.ExcelImportFiles
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task<ExcelImportFileInfo> ImportCardInfoBatchAsync(
            IReadOnlyList<CardInfo> cards,
            ExcelImportFileEntity archiveEntity,
            CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var now = DateTime.UtcNow;
            var entities = cards.Select(model => new CardInfoEntity
            {
                CardName = model.CardName.Trim(),
                CardNumber = model.CardNumber.Trim(),
                SwipeAmount = model.SwipeAmount,
                IMEI = string.IsNullOrWhiteSpace(model.IMEI) ? null : model.IMEI.Trim(),
                PartyName = model.PartyName.Trim(),
                Deduction = model.Deduction,
                Profit = model.Profit,
                Date = model.Date,
                POS = string.IsNullOrWhiteSpace(model.POS) ? null : model.POS.Trim(),
                Model = string.IsNullOrWhiteSpace(model.Model) ? null : model.Model.Trim(),
                SwipePerson = string.IsNullOrWhiteSpace(model.SwipePerson) ? null : model.SwipePerson.Trim(),
                Merchant = string.IsNullOrWhiteSpace(model.Merchant) ? null : model.Merchant.Trim(),
                MerchantPaymentRoute = model.MerchantPaymentRoute,
                MerchantCommissionAmount = model.MerchantCommissionAmount,
                MerchantIsSettled = false,
                MerchantSettledAt = null,
                Remarks = string.IsNullOrWhiteSpace(model.Remarks) ? null : model.Remarks.Trim(),
                limitUsed = model.limitUsed,
                AdditionalInfo = string.IsNullOrWhiteSpace(model.AdditionalInfo) ? null : model.AdditionalInfo.Trim(),
                BankName = model.BankName!.Trim(),
                IsSettled = false,
                SettledAt = null,
                Createdat = now,
                Updatedat = now
            }).ToList();

            _context.CardInfo.AddRange(entities);
            await _context.SaveChangesAsync(cancellationToken);

            var affectedParties = entities
                .Select(x => x.PartyName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var partyName in affectedParties)
                await SyncPaymentInfoForPartyAsync(partyName, cancellationToken);

            archiveEntity.UploadedAt = now;
            _context.ExcelImportFiles.Add(archiveEntity);
            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return MapFileInfo(archiveEntity);
        }

        public async Task<ExcelImportFileInfo> ImportStockItemsBatchAsync(
            IReadOnlyList<StockItem> stockItems,
            ExcelImportFileEntity archiveEntity,
            CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            var now = DateTime.UtcNow;
            var entities = stockItems.Select(model => new StockItemEntity
            {
                No = model.No.Trim(),
                InDate = model.InDate,
                OutDate = model.OutDate,
                Imei = string.IsNullOrWhiteSpace(model.Imei) ? null : model.Imei.Trim(),
                Colour = string.IsNullOrWhiteSpace(model.Colour) ? null : model.Colour.Trim(),
                Model = string.IsNullOrWhiteSpace(model.Model) ? null : model.Model.Trim(),
                GstMrp = model.GstMrp,
                Amount = model.Amount,
                PartyName = string.IsNullOrWhiteSpace(model.PartyName) ? null : model.PartyName.Trim(),
                Payment = string.IsNullOrWhiteSpace(model.Payment) ? null : model.Payment.Trim(),
                InOut = model.InOut,
                Status = string.IsNullOrWhiteSpace(model.Status) ? null : model.Status.Trim(),
                SoldTo = string.IsNullOrWhiteSpace(model.SoldTo) ? null : model.SoldTo.Trim(),
                Remarks = string.IsNullOrWhiteSpace(model.Remarks) ? null : model.Remarks.Trim(),
                CreatedAt = now,
                UpdatedAt = now
            }).ToList();

            _context.StockItems.AddRange(entities);
            await _context.SaveChangesAsync(cancellationToken);

            var obligations = entities.Select(stock =>
            {
                var isReceivable = string.Equals(stock.InOut, "OUT", StringComparison.OrdinalIgnoreCase);
                var responsibleParty = isReceivable ? stock.SoldTo : stock.PartyName;
                return new StockPaymentInfoEntity
                {
                    No = stock.No,
                    AccountName = responsibleParty,
                    AccountNo = null,
                    Ifsc = null,
                    Amount = stock.Amount,
                    Date = stock.InDate ?? stock.OutDate ?? stock.CreatedAt,
                    PartyName = responsibleParty,
                    Bank = stock.Payment,
                    InOut = stock.InOut,
                    PaymentType = isReceivable ? "Receivable" : "Payable",
                    PaymentStatus = "Pending",
                    OutstandingAmount = stock.Amount ?? 0m,
                    Remarks = stock.Remarks,
                    StockItemId = stock.Id,
                    CreatedAt = now,
                    UpdatedAt = now
                };
            }).ToList();

            _context.StockPaymentInfo.AddRange(obligations);
            archiveEntity.UploadedAt = now;
            _context.ExcelImportFiles.Add(archiveEntity);
            await _context.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return MapFileInfo(archiveEntity);
        }

        public async Task<IReadOnlyList<CardInfo>> GetCardInfoForExportAsync(
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null)
        {
            var query = _context.CardInfo.AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x =>
                    x.PartyName.ToLower().Contains(term) ||
                    x.CardNumber.ToLower().Contains(term) ||
                    (x.BankName != null && x.BankName.ToLower().Contains(term)) ||
                    x.CardName.ToLower().Contains(term));
            }

            if (isSettled.HasValue)
                query = query.Where(x => x.IsSettled == isSettled.Value);

            if (limitUsed.HasValue)
                query = query.Where(x => x.limitUsed == limitUsed.Value);

            query = CardInfoRepository.ApplyDateFilter(query, dateFilter);

            var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
            query = (sortBy?.ToLowerInvariant()) switch
            {
                "id" => asc ? query.OrderBy(x => x.Id) : query.OrderByDescending(x => x.Id),
                "date" => asc ? query.OrderBy(x => x.Date).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Date).ThenByDescending(x => x.Id),
                "partyname" => asc ? query.OrderBy(x => x.PartyName).ThenBy(x => x.Id) : query.OrderByDescending(x => x.PartyName).ThenByDescending(x => x.Id),
                "cardname" => asc ? query.OrderBy(x => x.CardName).ThenBy(x => x.Id) : query.OrderByDescending(x => x.CardName).ThenByDescending(x => x.Id),
                "cardnumber" => asc ? query.OrderBy(x => x.CardNumber).ThenBy(x => x.Id) : query.OrderByDescending(x => x.CardNumber).ThenByDescending(x => x.Id),
                "bankname" => asc ? query.OrderBy(x => x.BankName).ThenBy(x => x.Id) : query.OrderByDescending(x => x.BankName).ThenByDescending(x => x.Id),
                "swipeamount" => asc ? query.OrderBy(x => x.SwipeAmount).ThenBy(x => x.Id) : query.OrderByDescending(x => x.SwipeAmount).ThenByDescending(x => x.Id),
                "deduction" => asc ? query.OrderBy(x => x.Deduction).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Deduction).ThenByDescending(x => x.Id),
                "merchant" => asc ? query.OrderBy(x => x.Merchant).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Merchant).ThenByDescending(x => x.Id),
                "merchantpaymentroute" => asc ? query.OrderBy(x => x.MerchantPaymentRoute).ThenBy(x => x.Id) : query.OrderByDescending(x => x.MerchantPaymentRoute).ThenByDescending(x => x.Id),
                "merchantcommissionamount" => asc ? query.OrderBy(x => x.MerchantCommissionAmount).ThenBy(x => x.Id) : query.OrderByDescending(x => x.MerchantCommissionAmount).ThenByDescending(x => x.Id),
                "merchantissettled" => asc ? query.OrderBy(x => x.MerchantIsSettled).ThenBy(x => x.Id) : query.OrderByDescending(x => x.MerchantIsSettled).ThenByDescending(x => x.Id),
                "merchantsettledat" => asc ? query.OrderBy(x => x.MerchantSettledAt).ThenBy(x => x.Id) : query.OrderByDescending(x => x.MerchantSettledAt).ThenByDescending(x => x.Id),
                "profit" => asc ? query.OrderBy(x => x.Profit).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Profit).ThenByDescending(x => x.Id),
                "limitused" => asc ? query.OrderBy(x => x.limitUsed).ThenBy(x => x.Id) : query.OrderByDescending(x => x.limitUsed).ThenByDescending(x => x.Id),
                "issettled" => asc ? query.OrderBy(x => x.IsSettled).ThenBy(x => x.Id) : query.OrderByDescending(x => x.IsSettled).ThenByDescending(x => x.Id),
                _ => asc ? query.OrderBy(x => x.Id) : query.OrderByDescending(x => x.Id)
            };

            var items = await query.ToListAsync();
            return items.Select(entity => new CardInfo
            {
                Id = entity.Id,
                CardName = entity.CardName,
                CardNumber = entity.CardNumber,
                SwipeAmount = entity.SwipeAmount,
                IMEI = entity.IMEI,
                PartyName = entity.PartyName,
                Deduction = entity.Deduction,
                Profit = entity.Profit,
                Date = entity.Date,
                POS = entity.POS,
                Model = entity.Model,
                SwipePerson = entity.SwipePerson,
                Merchant = entity.Merchant,
                MerchantPaymentRoute = entity.MerchantPaymentRoute,
                MerchantCommissionAmount = entity.MerchantCommissionAmount,
                MerchantIsSettled = entity.MerchantIsSettled,
                MerchantSettledAt = entity.MerchantSettledAt,
                Remarks = entity.Remarks,
                limitUsed = entity.limitUsed,
                AdditionalInfo = entity.AdditionalInfo,
                BankName = entity.BankName,
                IsSettled = entity.IsSettled,
                SettledAt = entity.SettledAt,
                Createdat = entity.Createdat,
                Updatedat = entity.Updatedat
            }).ToList();
        }

        public async Task<IReadOnlyList<StockItem>> GetStockItemsForExportAsync(
            string? search = null,
            string? status = null,
            string? inOut = null,
            string? sortBy = null,
            string? sortDir = null,
            ResolvedDateFilter? dateFilter = null)
        {
            var query = _context.StockItems
                .AsNoTracking()
                .Include(x => x.PaymentInfo)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x =>
                    x.No.ToLower().Contains(term) ||
                    (x.Model != null && x.Model.ToLower().Contains(term)) ||
                    (x.Imei != null && x.Imei.ToLower().Contains(term)) ||
                    (x.PartyName != null && x.PartyName.ToLower().Contains(term)) ||
                    (x.SoldTo != null && x.SoldTo.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                var normalizedStatus = status.Trim().ToLower();
                query = query.Where(x => x.Status != null && x.Status.ToLower() == normalizedStatus);
            }

            if (!string.IsNullOrWhiteSpace(inOut))
            {
                var normalizedInOut = inOut.Trim().ToUpper();
                query = query.Where(x => x.InOut != null && x.InOut.ToUpper() == normalizedInOut);
            }

            query = StockItemRepository.ApplyDateFilter(query, dateFilter);

            var asc = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase);
            query = (sortBy?.ToLowerInvariant()) switch
            {
                "id" => asc ? query.OrderBy(x => x.Id) : query.OrderByDescending(x => x.Id),
                "no" => asc ? query.OrderBy(x => x.No).ThenBy(x => x.Id) : query.OrderByDescending(x => x.No).ThenByDescending(x => x.Id),
                "indate" => asc ? query.OrderBy(x => x.InDate).ThenBy(x => x.Id) : query.OrderByDescending(x => x.InDate).ThenByDescending(x => x.Id),
                "outdate" => asc ? query.OrderBy(x => x.OutDate).ThenBy(x => x.Id) : query.OrderByDescending(x => x.OutDate).ThenByDescending(x => x.Id),
                "amount" => asc ? query.OrderBy(x => x.Amount).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Amount).ThenByDescending(x => x.Id),
                "partyname" => asc ? query.OrderBy(x => x.PartyName).ThenBy(x => x.Id) : query.OrderByDescending(x => x.PartyName).ThenByDescending(x => x.Id),
                "status" => asc ? query.OrderBy(x => x.Status).ThenBy(x => x.Id) : query.OrderByDescending(x => x.Status).ThenByDescending(x => x.Id),
                "inout" => asc ? query.OrderBy(x => x.InOut).ThenBy(x => x.Id) : query.OrderByDescending(x => x.InOut).ThenByDescending(x => x.Id),
                _ => asc ? query.OrderBy(x => x.Id) : query.OrderByDescending(x => x.Id)
            };

            var items = await query.ToListAsync();
            return items.Select(entity => new StockItem
            {
                Id = entity.Id,
                No = entity.No,
                InDate = entity.InDate,
                OutDate = entity.OutDate,
                Imei = entity.Imei,
                Colour = entity.Colour,
                Model = entity.Model,
                GstMrp = entity.GstMrp,
                Amount = entity.Amount,
                PartyName = entity.PartyName,
                Payment = entity.Payment,
                InOut = entity.InOut,
                Status = entity.Status,
                SoldTo = entity.SoldTo,
                Remarks = entity.Remarks,
                PaymentStatus = entity.PaymentInfo?.OrderByDescending(x => x.Id).FirstOrDefault()?.PaymentStatus ?? "Pending",
                CreatedAt = entity.CreatedAt,
                UpdatedAt = entity.UpdatedAt
            }).ToList();
        }

        private async Task SyncPaymentInfoForPartyAsync(string partyName, CancellationToken cancellationToken)
        {
            var entries = await _context.CardInfo
                .AsNoTracking()
                .Where(x => x.PartyName == partyName && x.limitUsed)
                .OrderByDescending(x => x.Date)
                .ThenByDescending(x => x.Id)
                .ToListAsync(cancellationToken);

            var existingSummary = await _context.PaymentInfo
                .FirstOrDefaultAsync(x => x.PartyName == partyName, cancellationToken);

            if (entries.Count == 0)
            {
                if (existingSummary != null)
                    _context.PaymentInfo.Remove(existingSummary);
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }

            var latest = entries[0];
            var totalAmount = entries.Sum(x => x.Deduction ?? 0m);
            var totalProfit = entries.Sum(x => x.Profit ?? 0m);
            var pendingAmount = entries.Where(x => !x.IsSettled).Sum(x => x.Deduction ?? 0m);
            var summary = existingSummary ?? new PaymentInfoEntity();
            summary.PartyName = latest.PartyName!;
            summary.Date = latest.Date;
            summary.SwipeCount = entries.Count;
            summary.SwipeAmount = latest.Deduction;
            summary.TotalAmount = totalAmount;
            summary.Profit = latest.Profit;
            summary.TotalProfit = totalProfit;
            summary.PaidAmount = totalAmount - pendingAmount;
            summary.PendingAmount = pendingAmount;
            summary.PaymentStatus = pendingAmount == 0m ? "Paid" : "Pending";
            summary.LimitUsed = latest.limitUsed;
            summary.CardName = latest.CardName;
            summary.Merchant = latest.Merchant;
            summary.SwipePerson = latest.SwipePerson;
            summary.Remarks = latest.Remarks;
            summary.Updatedat = DateTime.UtcNow;

            if (existingSummary == null)
            {
                summary.Createdat = DateTime.UtcNow;
                _context.PaymentInfo.Add(summary);
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        private static ExcelImportFileInfo MapFileInfo(ExcelImportFileEntity entity) => new(
            entity.Id,
            entity.Module,
            entity.OriginalFileName,
            entity.ContentType,
            entity.FileSizeBytes,
            entity.RowsImported,
            entity.StorageProvider,
            entity.UploadedByUserId,
            entity.UploadedByUsername,
            entity.UploadedAt);
    }
}
