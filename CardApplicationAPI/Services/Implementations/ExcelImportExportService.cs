using CardApplicationAPI.Data.Entities;
using CardApplicationAPI.Helpers;
using CardApplicationAPI.Models;
using CardApplicationAPI.Models.ResponseModel;
using CardApplicationAPI.Repositories.Interfaces;
using CardApplicationAPI.Services.Interfaces;
using ClosedXML.Excel;
using System.Globalization;

namespace CardApplicationAPI.Services.Implementations
{
    public class ExcelImportExportService : IExcelImportExportService
    {
        public const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        public const long MaxFileSizeBytes = 10 * 1024 * 1024;
        public const int MaxRowsPerImport = 5000;

        private static readonly string[] CardHeaders =
        [
            "Date", "Party Name *", "Bank Name *", "Card Name *", "Card Number *",
            "Deduction", "Swipe Amount", "Profit", "Limit Used *", "IMEI", "Model",
            "POS", "Merchant", "Merchant Payment Route", "Merchant Commission Amount",
            "Swipe Person", "Remarks", "Additional Info"
        ];

        private static readonly string[] StockHeaders =
        [
            "No *", "IN/OUT *", "Status", "In Date", "Out Date",
            "Party Name", "Sold To", "Model", "Colour", "IMEI",
            "GST/MRP", "Amount *", "Payment", "Remarks"
        ];

        private static readonly HashSet<string> CardSortFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "id", "date", "partyName", "cardName", "cardNumber", "bankName", "swipeAmount", "deduction",
            "profit", "limitUsed", "isSettled", "merchant", "merchantPaymentRoute",
            "merchantCommissionAmount", "merchantIsSettled", "merchantSettledAt"
        };

        private static readonly HashSet<string> StockSortFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "id", "no", "inDate", "outDate", "amount", "partyName", "status", "inOut"
        };

        private static readonly HashSet<string> ImportHistoryDateFields = new(StringComparer.OrdinalIgnoreCase)
        {
            "uploadedAt"
        };

        private readonly IExcelImportRepository _repository;
        private readonly IExcelFileStorage _fileStorage;

        public ExcelImportExportService(IExcelImportRepository repository, IExcelFileStorage fileStorage)
        {
            _repository = repository;
            _fileStorage = fileStorage;
        }

        public ExcelDownloadFile GenerateCardInfoTemplate()
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("CardSwipes");
            var widths = new double[] { 15, 24, 18, 22, 24, 16, 16, 15, 17, 22, 20, 14, 22, 30, 20, 18, 34, 28 };
            ApplyColumnSetup(sheet, widths, textCols: [5, 10], dateCols: [1], moneyCols: [6, 7, 8]);
            WriteStyledHeaders(sheet, CardHeaders);

            WriteCardRow(sheet, 2, new CardInfo
            {
                Date = new DateTime(2026, 11, 22), PartyName = "Ramesh Enterprises", BankName = "HDFC",
                CardName = "HDFC Regalia", CardNumber = "4111222233334444", Deduction = 25000m, SwipeAmount = 50000m, Profit = 450m,
                limitUsed = true, IMEI = "359000112233445", Model = "iPhone 16 Pro", POS = "POS-01",
                Merchant = "City Electronics", MerchantPaymentRoute = MerchantPaymentRoutes.MerchantPaysBusiness,
                MerchantCommissionAmount = 50m, SwipePerson = "Amit",
                Remarks = "Party limit swipe - creates pending payment", AdditionalInfo = "Sample row 1 - delete before import"
            });
            WriteCardRow(sheet, 3, new CardInfo
            {
                Date = new DateTime(2026, 11, 22), PartyName = "Walk-in Customer", BankName = "ICICI",
                CardName = "ICICI Coral", CardNumber = "5222333344445555", Deduction = 12000m, SwipeAmount = 30000m, Profit = 200m,
                limitUsed = false, Model = "Galaxy S25", POS = "POS-02",
                Merchant = "City Electronics", SwipePerson = "Priya",
                Remarks = "No party payment required (Limit Used = No)", AdditionalInfo = "Sample row 2 - delete before import"
            });

            var dv = sheet.Range("I2:I1000").CreateDataValidation();
            dv.List("\"Yes,No\"", true);
            dv.IgnoreBlanks = true;
            dv.InputTitle = "Limit Used";
            dv.InputMessage = "Choose Yes (adds to Party PaymentInfo) or No (excluded from Party PaymentInfo).";

            AddInstructionsSheet(workbook, [
                ["IMPORTANT", "Read First", "Delete sample rows 2-3", "Do NOT rename or remove Row 1 headers. Delete the 2 sample rows and enter real rows starting at Row 2."],
                ["Date", "Optional", "YYYY-MM-DD", "Swipe date, e.g. 2026-11-22."],
                ["Party Name *", "Required", "Text (max 150)", "Party name. Groups PaymentInfo when Limit Used = Yes."],
                ["Bank Name *", "Required", "Text (max 50)", "Issuing bank name, e.g. HDFC, ICICI, Axis."],
                ["Card Name *", "Required", "Text (max 100)", "Card variant/name, e.g. HDFC Regalia."],
                ["Card Number *", "Required", "Text (max 100)", "Formatted as Text (@) so Excel preserves all digits."],
                ["Deduction", "Optional", "Decimal >= 0", "Swipe deduction amount."],
                ["Swipe Amount", "Optional", "Decimal >= 0", "Card credit limit. Deduction cannot exceed it when both are provided; it does not affect payment calculations."],
                ["Profit", "Optional", "Decimal >= 0", "Profit earned on swipe."],
                ["Limit Used *", "Required", "Yes / No", "Yes = creates/updates PaymentInfo; No = excluded from PaymentInfo."],
                ["Merchant", "Optional", "Text (max 200)", "Required together with Merchant Payment Route and Merchant Commission Amount for merchant accounting."],
                ["Merchant Payment Route", "Optional", "MerchantPaysBusiness / MerchantPaysPartyDirectly", "MerchantPaysBusiness: merchant pays the business, which pays the party. MerchantPaysPartyDirectly: merchant pays the party; only commission is due to the business."],
                ["Merchant Commission Amount", "Optional", "Decimal >= 0", "Per-swipe commission charged on top. Required with Merchant and Merchant Payment Route for merchant accounting."],
                ["IMEI / Model / POS / Swipe Person / Remarks / Additional Info", "Optional", "Text", "Optional descriptive fields."]
            ]);

            return new ExcelDownloadFile("CardSwipe_Import_Template.xlsx", ExcelContentType, SaveWorkbook(workbook));
        }

        public ExcelDownloadFile GenerateStockItemTemplate()
        {
            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("StockItems");
            var widths = new double[] { 18, 14, 15, 15, 15, 24, 24, 22, 15, 22, 16, 16, 16, 36 };
            ApplyColumnSetup(sheet, widths, textCols: [1, 10], dateCols: [4, 5], moneyCols: [11, 12]);
            WriteStyledHeaders(sheet, StockHeaders);

            WriteStockRow(sheet, 2, new StockItem
            {
                No = "STK-001", InOut = "IN", Status = "Available", InDate = new DateTime(2026, 11, 22),
                PartyName = "Ramesh Distributors", Model = "iPhone 16 Pro 256GB", Colour = "Black",
                Imei = "869900001112223", GstMrp = 119900m, Amount = 105000m, Payment = "Bank",
                Remarks = "Sample IN row (Payable to Supplier) - delete before import"
            });
            WriteStockRow(sheet, 3, new StockItem
            {
                No = "STK-002", InOut = "OUT", Status = "Sold", OutDate = new DateTime(2026, 11, 22),
                PartyName = "Ramesh Distributors", SoldTo = "Kiran Mobile", Model = "iPhone 16 Pro 256GB", Colour = "Black",
                Imei = "869900001112224", GstMrp = 119900m, Amount = 112000m, Payment = "UPI",
                Remarks = "Sample OUT row (Receivable from Buyer) - delete before import"
            });

            var dvInOut = sheet.Range("B2:B1000").CreateDataValidation();
            dvInOut.List("\"IN,OUT\"", true);
            dvInOut.InputTitle = "IN/OUT";
            dvInOut.InputMessage = "Choose IN (supplier payable) or OUT (buyer receivable).";

            var dvStatus = sheet.Range("C2:C1000").CreateDataValidation();
            dvStatus.List("\"Available,Sold,Returned\"", true);
            dvStatus.InputTitle = "Status";
            dvStatus.InputMessage = "Choose Available, Sold, or Returned.";

            AddInstructionsSheet(workbook, [
                ["IMPORTANT", "Read First", "Delete sample rows 2-3", "Do NOT rename or remove Row 1 headers. Delete the 2 sample rows and enter real rows starting at Row 2."],
                ["No *", "Required", "Text", "Stock/invoice/serial number."],
                ["IN/OUT *", "Required", "IN / OUT", "IN creates Pending Payable to Party Name; OUT creates Pending Receivable from Sold To."],
                ["Status", "Optional", "Available / Sold / Returned", "Available items count toward Dashboard available inventory."],
                ["In Date / Out Date", "Optional", "YYYY-MM-DD", "Stock arrival and dispatch dates."],
                ["Party Name", "Required when IN", "Text", "Supplier name (required for IN)."],
                ["Sold To", "Required when OUT", "Text", "Buyer name (required for OUT)."],
                ["Amount *", "Required", "Decimal > 0", "Positive transaction amount; initializes StockPaymentInfo OutstandingAmount."],
                ["Model / Colour / IMEI / GST/MRP / Payment / Remarks", "Optional", "Text / Decimal", "Optional descriptive and pricing fields."]
            ]);

            return new ExcelDownloadFile("StockItems_Import_Template.xlsx", ExcelContentType, SaveWorkbook(workbook));
        }

        public async Task<InternalActionResult<ExcelImportResult>> ImportCardInfoAsync(
            string fileName,
            byte[] fileBytes,
            int userId,
            string username,
            CancellationToken cancellationToken = default)
        {
            var fileValidation = ValidateUploadFile(fileName, fileBytes);
            if (fileValidation != null)
                return FailImport("CardInfo", fileName, fileBytes?.Length ?? 0, userId, username, fileValidation, []);

            XLWorkbook workbook;
            try
            {
                workbook = new XLWorkbook(new MemoryStream(fileBytes, writable: false));
            }
            catch
            {
                return FailImport("CardInfo", fileName, fileBytes.Length, userId, username, "Uploaded file is not a valid .xlsx Excel workbook.", []);
            }

            using (workbook)
            {
                var sheet = workbook.Worksheets.FirstOrDefault(w => string.Equals(w.Name, "CardSwipes", StringComparison.OrdinalIgnoreCase))
                    ?? workbook.Worksheets.FirstOrDefault();
                if (sheet == null)
                    return FailImport("CardInfo", fileName, fileBytes.Length, userId, username, "Workbook contains no worksheets.", []);

                var headerMap = BuildHeaderMap(sheet);
                var missingHeaders = new List<ExcelImportRowError>();
                foreach (var req in new[] { ("partyname", "Party Name *"), ("bankname", "Bank Name *"), ("cardname", "Card Name *"), ("cardnumber", "Card Number *"), ("limitused", "Limit Used *") })
                {
                    if (!headerMap.ContainsKey(req.Item1))
                        missingHeaders.Add(new ExcelImportRowError(1, req.Item2, $"Required header column '{req.Item2}' is missing."));
                }
                if (missingHeaders.Count > 0)
                    return FailImport("CardInfo", fileName, fileBytes.Length, userId, username, "Excel header validation failed.", missingHeaders);

                var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
                var cards = new List<CardInfo>();
                var errors = new List<ExcelImportRowError>();

                for (var r = 2; r <= lastRow; r++)
                {
                    if (IsRowBlank(sheet, r, headerMap.Values))
                        continue;

                    if (cards.Count >= MaxRowsPerImport)
                    {
                        errors.Add(new ExcelImportRowError(r, "Row", $"Import exceeds the maximum allowed limit of {MaxRowsPerImport} rows."));
                        break;
                    }

                    var partyName = GetText(sheet, r, headerMap, "partyname");
                    var bankName = GetText(sheet, r, headerMap, "bankname");
                    var cardName = GetText(sheet, r, headerMap, "cardname");
                    var cardNumber = GetText(sheet, r, headerMap, "cardnumber");
                    var imei = GetText(sheet, r, headerMap, "imei");
                    var model = GetText(sheet, r, headerMap, "model");
                    var pos = GetText(sheet, r, headerMap, "pos");
                    var merchant = GetText(sheet, r, headerMap, "merchant");
                    var merchantRouteRaw = GetText(sheet, r, headerMap, "merchantpaymentroute");
                    var swipePerson = GetText(sheet, r, headerMap, "swipeperson");
                    var remarks = GetText(sheet, r, headerMap, "remarks");
                    var additionalInfo = GetText(sheet, r, headerMap, "additionalinfo");

                    if (string.IsNullOrWhiteSpace(partyName))
                        errors.Add(new ExcelImportRowError(r, "Party Name", "Party Name is required."));
                    else if (partyName.Length > 150)
                        errors.Add(new ExcelImportRowError(r, "Party Name", "Party Name cannot exceed 150 characters."));

                    if (string.IsNullOrWhiteSpace(bankName))
                        errors.Add(new ExcelImportRowError(r, "Bank Name", "Bank Name is required."));
                    else if (bankName.Length > 50)
                        errors.Add(new ExcelImportRowError(r, "Bank Name", "Bank Name cannot exceed 50 characters."));

                    if (string.IsNullOrWhiteSpace(cardName))
                        errors.Add(new ExcelImportRowError(r, "Card Name", "Card Name is required."));
                    else if (cardName.Length > 100)
                        errors.Add(new ExcelImportRowError(r, "Card Name", "Card Name cannot exceed 100 characters."));

                    if (string.IsNullOrWhiteSpace(cardNumber))
                        errors.Add(new ExcelImportRowError(r, "Card Number", "Card Number is required."));
                    else if (cardNumber.Length > 100)
                        errors.Add(new ExcelImportRowError(r, "Card Number", "Card Number cannot exceed 100 characters."));

                    if (imei?.Length > 100) errors.Add(new ExcelImportRowError(r, "IMEI", "IMEI cannot exceed 100 characters."));
                    if (model?.Length > 200) errors.Add(new ExcelImportRowError(r, "Model", "Model cannot exceed 200 characters."));
                    if (merchant?.Length > 200) errors.Add(new ExcelImportRowError(r, "Merchant", "Merchant cannot exceed 200 characters."));
                    if (swipePerson?.Length > 150) errors.Add(new ExcelImportRowError(r, "Swipe Person", "Swipe Person cannot exceed 150 characters."));

                    if (!TryGetBool(sheet, r, headerMap, "limitused", required: true, out var limitUsed, out var boolErr))
                        errors.Add(new ExcelImportRowError(r, "Limit Used", boolErr!));

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "deduction", out var deduction, out var dedErr))
                        errors.Add(new ExcelImportRowError(r, "Deduction", dedErr!));
                    else if (deduction < 0m)
                        errors.Add(new ExcelImportRowError(r, "Deduction", "Deduction cannot be negative."));

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "swipeamount", out var swipeAmount, out var swipeAmountErr))
                        errors.Add(new ExcelImportRowError(r, "Swipe Amount", swipeAmountErr!));
                    else if (swipeAmount < 0m)
                        errors.Add(new ExcelImportRowError(r, "Swipe Amount", "Swipe Amount cannot be negative."));

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "profit", out var profit, out var profErr))
                        errors.Add(new ExcelImportRowError(r, "Profit", profErr!));
                    else if (profit < 0m)
                        errors.Add(new ExcelImportRowError(r, "Profit", "Profit cannot be negative."));

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "merchantcommissionamount", out var merchantCommission, out var commissionErr))
                        errors.Add(new ExcelImportRowError(r, "Merchant Commission Amount", commissionErr!));
                    else if (merchantCommission < 0m)
                        errors.Add(new ExcelImportRowError(r, "Merchant Commission Amount", "Merchant Commission Amount cannot be negative."));

                    var merchantRoute = MerchantPaymentRoutes.Normalize(merchantRouteRaw);
                    if (!string.IsNullOrWhiteSpace(merchantRouteRaw) && merchantRoute == null)
                        errors.Add(new ExcelImportRowError(r, "Merchant Payment Route",
                            $"Must be {MerchantPaymentRoutes.MerchantPaysBusiness} or {MerchantPaymentRoutes.MerchantPaysPartyDirectly}."));

                    if (merchantRoute != null || merchantCommission.HasValue)
                    {
                        if (string.IsNullOrWhiteSpace(merchant) || merchantRoute == null || !merchantCommission.HasValue)
                            errors.Add(new ExcelImportRowError(r, "Merchant Payment",
                                "Merchant, Merchant Payment Route, and Merchant Commission Amount must all be provided."));
                        if (!limitUsed || !deduction.HasValue)
                            errors.Add(new ExcelImportRowError(r, "Merchant Payment",
                                "Merchant-account swipes require Limit Used = Yes and a Deduction amount."));
                    }

                    if (deduction.HasValue && swipeAmount.HasValue && deduction > swipeAmount)
                        errors.Add(new ExcelImportRowError(r, "Deduction",
                            "Deduction cannot exceed Swipe Amount (the card limit)."));

                    if (!TryGetOptionalDate(sheet, r, headerMap, "date", out var date, out var dateErr))
                        errors.Add(new ExcelImportRowError(r, "Date", dateErr!));

                    cards.Add(new CardInfo
                    {
                        Date = date,
                        PartyName = partyName ?? string.Empty,
                        BankName = bankName,
                        CardName = cardName ?? string.Empty,
                        CardNumber = cardNumber ?? string.Empty,
                        Deduction = deduction,
                        SwipeAmount = swipeAmount,
                        Profit = profit,
                        limitUsed = limitUsed,
                        IMEI = imei,
                        Model = model,
                        POS = pos,
                        Merchant = merchant,
                        MerchantPaymentRoute = merchantRoute,
                        MerchantCommissionAmount = merchantCommission,
                        SwipePerson = swipePerson,
                        Remarks = remarks,
                        AdditionalInfo = additionalInfo
                    });
                }

                if (cards.Count == 0 && errors.Count == 0)
                    return FailImport("CardInfo", fileName, fileBytes.Length, userId, username, "Excel file contains no data rows to import.", []);

                if (errors.Count > 0)
                    return FailImport("CardInfo", fileName, fileBytes.Length, userId, username, $"Import failed with {errors.Count} validation error(s). No rows were saved.", errors);

                var safeName = SanitizeFileName(fileName, "CardSwipes.xlsx");
                var stored = await _fileStorage.StoreAsync("CardInfo", safeName, fileBytes, cancellationToken);
                var archive = new ExcelImportFileEntity
                {
                    Module = "CardInfo",
                    OriginalFileName = safeName,
                    ContentType = ExcelContentType,
                    FileSizeBytes = fileBytes.Length,
                    RowsImported = cards.Count,
                    StorageProvider = stored.StorageProvider,
                    StorageKey = stored.StorageKey,
                    FileContent = stored.InlineContent,
                    UploadedByUserId = userId,
                    UploadedByUsername = username
                };

                var saved = await _repository.ImportCardInfoBatchAsync(cards, archive, cancellationToken);
                return FactoryResponse<ExcelImportResult>.CreateSuccess(
                    new ExcelImportResult(saved.Id, saved.Module, saved.OriginalFileName, saved.FileSizeBytes,
                        saved.RowsImported, saved.UploadedByUserId, saved.UploadedByUsername, saved.UploadedAt, []),
                    $"Imported {saved.RowsImported} card swipe record(s) successfully.");
            }
        }

        public async Task<InternalActionResult<ExcelImportResult>> ImportStockItemsAsync(
            string fileName,
            byte[] fileBytes,
            int userId,
            string username,
            CancellationToken cancellationToken = default)
        {
            var fileValidation = ValidateUploadFile(fileName, fileBytes);
            if (fileValidation != null)
                return FailImport("StockItem", fileName, fileBytes?.Length ?? 0, userId, username, fileValidation, []);

            XLWorkbook workbook;
            try
            {
                workbook = new XLWorkbook(new MemoryStream(fileBytes, writable: false));
            }
            catch
            {
                return FailImport("StockItem", fileName, fileBytes.Length, userId, username, "Uploaded file is not a valid .xlsx Excel workbook.", []);
            }

            using (workbook)
            {
                var sheet = workbook.Worksheets.FirstOrDefault(w => string.Equals(w.Name, "StockItems", StringComparison.OrdinalIgnoreCase))
                    ?? workbook.Worksheets.FirstOrDefault();
                if (sheet == null)
                    return FailImport("StockItem", fileName, fileBytes.Length, userId, username, "Workbook contains no worksheets.", []);

                var headerMap = BuildHeaderMap(sheet);
                var missingHeaders = new List<ExcelImportRowError>();
                foreach (var req in new[] { ("no", "No *"), ("inout", "IN/OUT *"), ("amount", "Amount *") })
                {
                    if (!headerMap.ContainsKey(req.Item1))
                        missingHeaders.Add(new ExcelImportRowError(1, req.Item2, $"Required header column '{req.Item2}' is missing."));
                }
                if (missingHeaders.Count > 0)
                    return FailImport("StockItem", fileName, fileBytes.Length, userId, username, "Excel header validation failed.", missingHeaders);

                var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
                var items = new List<StockItem>();
                var errors = new List<ExcelImportRowError>();

                for (var r = 2; r <= lastRow; r++)
                {
                    if (IsRowBlank(sheet, r, headerMap.Values))
                        continue;

                    if (items.Count >= MaxRowsPerImport)
                    {
                        errors.Add(new ExcelImportRowError(r, "Row", $"Import exceeds the maximum allowed limit of {MaxRowsPerImport} rows."));
                        break;
                    }

                    var no = GetText(sheet, r, headerMap, "no");
                    var inOutRaw = GetText(sheet, r, headerMap, "inout");
                    var statusRaw = GetText(sheet, r, headerMap, "status");
                    var partyName = GetText(sheet, r, headerMap, "partyname");
                    var soldTo = GetText(sheet, r, headerMap, "soldto");
                    var model = GetText(sheet, r, headerMap, "model");
                    var colour = GetText(sheet, r, headerMap, "colour");
                    var imei = GetText(sheet, r, headerMap, "imei");
                    var payment = GetText(sheet, r, headerMap, "payment");
                    var remarks = GetText(sheet, r, headerMap, "remarks");

                    if (string.IsNullOrWhiteSpace(no))
                        errors.Add(new ExcelImportRowError(r, "No", "Stock number (No) is required."));

                    var inOut = inOutRaw?.Trim().ToUpperInvariant();
                    if (inOut != "IN" && inOut != "OUT")
                        errors.Add(new ExcelImportRowError(r, "IN/OUT", "IN/OUT must be IN or OUT."));

                    if (inOut == "IN" && string.IsNullOrWhiteSpace(partyName))
                        errors.Add(new ExcelImportRowError(r, "Party Name", "Party Name is required for IN stock."));

                    if (inOut == "OUT" && string.IsNullOrWhiteSpace(soldTo))
                        errors.Add(new ExcelImportRowError(r, "Sold To", "Sold To is required for OUT stock."));

                    string? status = null;
                    if (!string.IsNullOrWhiteSpace(statusRaw))
                    {
                        var trimmed = statusRaw.Trim();
                        status = char.ToUpperInvariant(trimmed[0]) + trimmed[1..].ToLowerInvariant();
                    }

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "amount", out var amount, out var amountErr))
                        errors.Add(new ExcelImportRowError(r, "Amount", amountErr!));
                    else if (amount is null or <= 0m)
                        errors.Add(new ExcelImportRowError(r, "Amount", "Amount must be greater than zero."));

                    if (!TryGetOptionalDecimal(sheet, r, headerMap, "gstmrp", out var gstMrp, out var gstErr))
                        errors.Add(new ExcelImportRowError(r, "GST/MRP", gstErr!));
                    else if (gstMrp < 0m)
                        errors.Add(new ExcelImportRowError(r, "GST/MRP", "GST/MRP cannot be negative."));

                    if (!TryGetOptionalDate(sheet, r, headerMap, "indate", out var inDate, out var inDateErr))
                        errors.Add(new ExcelImportRowError(r, "In Date", inDateErr!));

                    if (!TryGetOptionalDate(sheet, r, headerMap, "outdate", out var outDate, out var outDateErr))
                        errors.Add(new ExcelImportRowError(r, "Out Date", outDateErr!));

                    items.Add(new StockItem
                    {
                        No = no ?? string.Empty,
                        InOut = inOut,
                        Status = status,
                        InDate = inDate,
                        OutDate = outDate,
                        PartyName = partyName,
                        SoldTo = soldTo,
                        Model = model,
                        Colour = colour,
                        Imei = imei,
                        GstMrp = gstMrp,
                        Amount = amount,
                        Payment = payment,
                        Remarks = remarks
                    });
                }

                if (items.Count == 0 && errors.Count == 0)
                    return FailImport("StockItem", fileName, fileBytes.Length, userId, username, "Excel file contains no data rows to import.", []);

                if (errors.Count > 0)
                    return FailImport("StockItem", fileName, fileBytes.Length, userId, username, $"Import failed with {errors.Count} validation error(s). No rows were saved.", errors);

                var safeName = SanitizeFileName(fileName, "StockItems.xlsx");
                var stored = await _fileStorage.StoreAsync("StockItem", safeName, fileBytes, cancellationToken);
                var archive = new ExcelImportFileEntity
                {
                    Module = "StockItem",
                    OriginalFileName = safeName,
                    ContentType = ExcelContentType,
                    FileSizeBytes = fileBytes.Length,
                    RowsImported = items.Count,
                    StorageProvider = stored.StorageProvider,
                    StorageKey = stored.StorageKey,
                    FileContent = stored.InlineContent,
                    UploadedByUserId = userId,
                    UploadedByUsername = username
                };

                var saved = await _repository.ImportStockItemsBatchAsync(items, archive, cancellationToken);
                return FactoryResponse<ExcelImportResult>.CreateSuccess(
                    new ExcelImportResult(saved.Id, saved.Module, saved.OriginalFileName, saved.FileSizeBytes,
                        saved.RowsImported, saved.UploadedByUserId, saved.UploadedByUsername, saved.UploadedAt, []),
                    $"Imported {saved.RowsImported} stock item(s) successfully.");
            }
        }

        public async Task<InternalActionResult<ExcelDownloadFile>> ExportCardInfoAsync(
            string? search = null,
            bool? isSettled = null,
            bool? limitUsed = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null)
        {
            sortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
            if (sortBy != null && !CardSortFields.Contains(sortBy))
                return FactoryResponse<ExcelDownloadFile>.CreateFail("Invalid sortBy field.", ApplicationActionStatusCodes.ValidationFailed);

            sortDir = string.IsNullOrWhiteSpace(sortDir) ? null : sortDir.Trim().ToLowerInvariant();
            if (sortDir != null && sortDir != "asc" && sortDir != "desc")
                return FactoryResponse<ExcelDownloadFile>.CreateFail("SortDir must be asc or desc.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "date", CardInfoService.AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<ExcelDownloadFile>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var rows = await _repository.GetCardInfoForExportAsync(search, isSettled, limitUsed, sortBy, sortDir, resolvedDate);

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("CardSwipes");
            var exportHeaders = CardHeaders.Concat(["Is Settled", "Settled At", "Merchant Is Settled", "Merchant Settled At"]).ToArray();
            var widths = new double[] { 15, 24, 18, 22, 24, 16, 16, 15, 17, 22, 20, 14, 22, 30, 20, 18, 34, 28, 14, 20, 22, 24 };
            ApplyColumnSetup(sheet, widths, textCols: [5, 10], dateCols: [1, 20, 22], moneyCols: [6, 7, 8, 15]);
            WriteStyledHeaders(sheet, exportHeaders);

            var rowIndex = 2;
            foreach (var item in rows)
            {
                WriteCardRow(sheet, rowIndex, item);
                sheet.Cell(rowIndex, 19).Value = item.IsSettled ? "Yes" : "No";
                sheet.Cell(rowIndex, 19).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Cell(rowIndex, 19).Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                if (item.SettledAt.HasValue)
                    sheet.Cell(rowIndex, 20).Value = item.SettledAt.Value;
                sheet.Cell(rowIndex, 20).Style.NumberFormat.Format = "yyyy-mm-dd";
                sheet.Cell(rowIndex, 20).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Cell(rowIndex, 20).Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                sheet.Cell(rowIndex, 21).Value = item.MerchantIsSettled ? "Yes" : "No";
                sheet.Cell(rowIndex, 21).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Cell(rowIndex, 21).Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                if (item.MerchantSettledAt.HasValue)
                    sheet.Cell(rowIndex, 22).Value = item.MerchantSettledAt.Value;
                sheet.Cell(rowIndex, 22).Style.NumberFormat.Format = "yyyy-mm-dd";
                sheet.Cell(rowIndex, 22).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Cell(rowIndex, 22).Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                rowIndex++;
            }

            var fileName = $"CardSwipes_Export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";
            return FactoryResponse<ExcelDownloadFile>.CreateSuccess(
                new ExcelDownloadFile(fileName, ExcelContentType, SaveWorkbook(workbook)),
                "Card swipes exported successfully.");
        }

        public async Task<InternalActionResult<ExcelDownloadFile>> ExportStockItemsAsync(
            string? search = null,
            string? status = null,
            string? inOut = null,
            string? sortBy = null,
            string? sortDir = null,
            DateFilterParams? dateFilter = null)
        {
            string? normalizedStatus = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                var trimmed = status.Trim();
                normalizedStatus = char.ToUpperInvariant(trimmed[0]) + trimmed[1..].ToLowerInvariant();
                if (normalizedStatus is not ("Available" or "Sold" or "Returned"))
                    return FactoryResponse<ExcelDownloadFile>.CreateFail("Status must be Available, Sold, or Returned.", ApplicationActionStatusCodes.ValidationFailed);
            }

            string? normalizedInOut = null;
            if (!string.IsNullOrWhiteSpace(inOut))
            {
                normalizedInOut = inOut.Trim().ToUpperInvariant();
                if (normalizedInOut is not ("IN" or "OUT"))
                    return FactoryResponse<ExcelDownloadFile>.CreateFail("InOut must be IN or OUT.", ApplicationActionStatusCodes.ValidationFailed);
            }

            sortBy = string.IsNullOrWhiteSpace(sortBy) ? null : sortBy.Trim();
            if (sortBy != null && !StockSortFields.Contains(sortBy))
                return FactoryResponse<ExcelDownloadFile>.CreateFail("Invalid sortBy field.", ApplicationActionStatusCodes.ValidationFailed);

            sortDir = string.IsNullOrWhiteSpace(sortDir) ? null : sortDir.Trim().ToLowerInvariant();
            if (sortDir != null && sortDir != "asc" && sortDir != "desc")
                return FactoryResponse<ExcelDownloadFile>.CreateFail("SortDir must be asc or desc.", ApplicationActionStatusCodes.ValidationFailed);

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "effective", StockItemService.AllowedDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<ExcelDownloadFile>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var rows = await _repository.GetStockItemsForExportAsync(search, normalizedStatus, normalizedInOut, sortBy, sortDir, resolvedDate);

            using var workbook = new XLWorkbook();
            var sheet = workbook.Worksheets.Add("StockItems");
            var exportHeaders = StockHeaders.Concat(["Payment Status"]).ToArray();
            var widths = new double[] { 18, 14, 15, 15, 15, 24, 24, 22, 15, 22, 16, 16, 16, 36, 18 };
            ApplyColumnSetup(sheet, widths, textCols: [1, 10], dateCols: [4, 5], moneyCols: [11, 12]);
            WriteStyledHeaders(sheet, exportHeaders);

            var rowIndex = 2;
            foreach (var item in rows)
            {
                WriteStockRow(sheet, rowIndex, item);
                sheet.Cell(rowIndex, 15).Value = item.PaymentStatus;
                sheet.Cell(rowIndex, 15).Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                sheet.Cell(rowIndex, 15).Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                rowIndex++;
            }

            var fileName = $"StockItems_Export_{DateTime.UtcNow:yyyyMMdd_HHmmss}.xlsx";
            return FactoryResponse<ExcelDownloadFile>.CreateSuccess(
                new ExcelDownloadFile(fileName, ExcelContentType, SaveWorkbook(workbook)),
                "Stock items exported successfully.");
        }

        public async Task<InternalActionResult<PaginatedResult<ExcelImportFileInfo>>> GetImportHistoryAsync(
            PaginationParams pagination,
            string? module = null,
            string? search = null,
            DateFilterParams? dateFilter = null)
        {
            string? normalizedModule = null;
            if (!string.IsNullOrWhiteSpace(module))
            {
                var trimmed = module.Trim();
                if (string.Equals(trimmed, "CardInfo", StringComparison.OrdinalIgnoreCase))
                    normalizedModule = "CardInfo";
                else if (string.Equals(trimmed, "StockItem", StringComparison.OrdinalIgnoreCase))
                    normalizedModule = "StockItem";
                else
                    return FactoryResponse<PaginatedResult<ExcelImportFileInfo>>.CreateFail("Module must be CardInfo or StockItem.", ApplicationActionStatusCodes.ValidationFailed);
            }

            var dateValidation = DateFilterHelper.Resolve(dateFilter, "uploadedAt", ImportHistoryDateFields, out var resolvedDate);
            if (dateValidation != null)
                return FactoryResponse<PaginatedResult<ExcelImportFileInfo>>.CreateFail(dateValidation, ApplicationActionStatusCodes.ValidationFailed);

            var page = await _repository.GetAllAsync(pagination, normalizedModule, search, resolvedDate);
            return FactoryResponse<PaginatedResult<ExcelImportFileInfo>>.CreateSuccess(page, "Excel import history retrieved successfully.");
        }

        public async Task<InternalActionResult<ExcelDownloadFile>> DownloadArchivedImportAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            var entity = await _repository.GetEntityByIdAsync(id);
            if (entity == null)
                return FactoryResponse<ExcelDownloadFile>.CreateFail("Excel import file not found.", ApplicationActionStatusCodes.NotFound);

            var content = await _fileStorage.ReadAsync(entity, cancellationToken);
            if (content == null || content.Length == 0)
                return FactoryResponse<ExcelDownloadFile>.CreateFail("Stored Excel file content is unavailable.", ApplicationActionStatusCodes.NotFound);

            return FactoryResponse<ExcelDownloadFile>.CreateSuccess(
                new ExcelDownloadFile(entity.OriginalFileName, entity.ContentType, content),
                "Excel import file retrieved successfully.");
        }

        private static string? ValidateUploadFile(string fileName, byte[]? fileBytes)
        {
            if (fileBytes == null || fileBytes.Length == 0)
                return "An Excel (.xlsx) file is required.";
            if (fileBytes.Length > MaxFileSizeBytes)
                return $"File exceeds the maximum allowed size of {MaxFileSizeBytes / (1024 * 1024)} MB.";
            if (!string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                return "Only .xlsx Excel files are supported.";
            return null;
        }

        private static InternalActionResult<ExcelImportResult> FailImport(
            string module, string fileName, long size, int userId, string username, string message, IReadOnlyList<ExcelImportRowError> errors)
        {
            var result = FactoryResponse<ExcelImportResult>.CreateFail(message, ApplicationActionStatusCodes.ValidationFailed);
            result.ResultObject = new ExcelImportResult(0, module, fileName, size, 0, userId, username, DateTime.UtcNow, errors);
            return result;
        }

        private static Dictionary<string, int> BuildHeaderMap(IXLWorksheet sheet)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastCol = sheet.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
            for (var c = 1; c <= lastCol; c++)
            {
                var raw = sheet.Cell(1, c).GetString();
                var key = NormalizeHeader(raw);
                if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
                    map[key] = c;
            }
            return map;
        }

        private static string NormalizeHeader(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var chars = value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray();
            return new string(chars);
        }

        private static bool IsRowBlank(IXLWorksheet sheet, int row, IEnumerable<int> columns) =>
            columns.All(c => sheet.Cell(row, c).IsEmpty() || string.IsNullOrWhiteSpace(sheet.Cell(row, c).GetFormattedString()));

        private static string? GetText(IXLWorksheet sheet, int row, Dictionary<string, int> map, string key)
        {
            if (!map.TryGetValue(key, out var col)) return null;
            var cell = sheet.Cell(row, col);
            if (cell.IsEmpty()) return null;
            var value = cell.DataType == XLDataType.Text ? cell.GetString() : cell.GetFormattedString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static bool TryGetBool(IXLWorksheet sheet, int row, Dictionary<string, int> map, string key, bool required, out bool value, out string? error)
        {
            value = false;
            error = null;
            if (!map.TryGetValue(key, out var col) || sheet.Cell(row, col).IsEmpty())
            {
                if (required)
                {
                    error = "Value is required (Yes or No).";
                    return false;
                }
                return true;
            }

            var cell = sheet.Cell(row, col);
            if (cell.DataType == XLDataType.Boolean)
            {
                value = cell.GetBoolean();
                return true;
            }

            var text = cell.GetFormattedString().Trim().ToLowerInvariant();
            if (text is "yes" or "true" or "1" or "y") { value = true; return true; }
            if (text is "no" or "false" or "0" or "n") { value = false; return true; }
            error = "Must be Yes/No (or True/False).";
            return false;
        }

        private static bool TryGetOptionalDecimal(IXLWorksheet sheet, int row, Dictionary<string, int> map, string key, out decimal? value, out string? error)
        {
            value = null;
            error = null;
            if (!map.TryGetValue(key, out var col) || sheet.Cell(row, col).IsEmpty())
                return true;

            var cell = sheet.Cell(row, col);
            if (cell.DataType == XLDataType.Number)
            {
                value = Convert.ToDecimal(cell.GetDouble());
                return true;
            }

            var text = cell.GetFormattedString().Trim();
            if (string.IsNullOrWhiteSpace(text))
                return true;

            if (decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.InvariantCulture, out var parsed))
            {
                value = parsed;
                return true;
            }

            error = $"Invalid decimal number '{text}'.";
            return false;
        }

        private static bool TryGetOptionalDate(IXLWorksheet sheet, int row, Dictionary<string, int> map, string key, out DateTime? value, out string? error)
        {
            value = null;
            error = null;
            if (!map.TryGetValue(key, out var col) || sheet.Cell(row, col).IsEmpty())
                return true;

            var cell = sheet.Cell(row, col);
            if (cell.DataType == XLDataType.DateTime)
            {
                value = cell.GetDateTime();
                return true;
            }

            if (cell.DataType == XLDataType.Number)
            {
                try
                {
                    value = DateTime.FromOADate(cell.GetDouble());
                    return true;
                }
                catch
                {
                    error = "Invalid Excel date serial number.";
                    return false;
                }
            }

            var text = cell.GetFormattedString().Trim();
            if (string.IsNullOrWhiteSpace(text))
                return true;

            string[] formats = ["yyyy-MM-dd", "dd-MM-yyyy", "dd/MM/yyyy", "MM/dd/yyyy", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ssZ"];
            if (DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var exact) ||
                DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out exact))
            {
                value = exact;
                return true;
            }

            error = $"Invalid date '{text}'. Use YYYY-MM-DD.";
            return false;
        }

        private static string SanitizeFileName(string? fileName, string fallback)
        {
            var baseName = Path.GetFileName(fileName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(baseName))
                return fallback;
            foreach (var invalid in Path.GetInvalidFileNameChars())
                baseName = baseName.Replace(invalid, '_');
            if (!baseName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                baseName += ".xlsx";
            return baseName.Length > 255 ? baseName[..250] + ".xlsx" : baseName;
        }

        private static void WriteStyledHeaders(IXLWorksheet sheet, string[] headers)
        {
            sheet.Row(1).Height = 28;
            for (var i = 0; i < headers.Length; i++)
            {
                var cell = sheet.Cell(1, i + 1);
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Font.FontName = "Calibri";
                cell.Style.Font.FontSize = 13;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFFF00");
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                cell.Style.Alignment.WrapText = true;
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
            }
            sheet.SheetView.FreezeRows(1);
            sheet.Range(1, 1, 1, headers.Length).SetAutoFilter();
        }

        private static void ApplyColumnSetup(IXLWorksheet sheet, double[] widths, int[] textCols, int[] dateCols, int[] moneyCols)
        {
            sheet.Style.Font.FontName = "Calibri";
            sheet.Style.Font.FontSize = 11;
            for (var i = 0; i < widths.Length; i++)
                sheet.Column(i + 1).Width = widths[i];
            foreach (var col in textCols)
                sheet.Column(col).Style.NumberFormat.Format = "@";
            foreach (var col in dateCols)
                sheet.Column(col).Style.NumberFormat.Format = "yyyy-mm-dd";
            foreach (var col in moneyCols)
                sheet.Column(col).Style.NumberFormat.Format = "#,##0.00";
        }

        private static void WriteCardRow(IXLWorksheet sheet, int row, CardInfo item)
        {
            sheet.Row(row).Height = 20;
            if (item.Date.HasValue) sheet.Cell(row, 1).Value = item.Date.Value;
            sheet.Cell(row, 2).Value = item.PartyName;
            sheet.Cell(row, 3).Value = item.BankName ?? string.Empty;
            sheet.Cell(row, 4).Value = item.CardName;
            sheet.Cell(row, 5).Value = item.CardNumber;
            if (item.Deduction.HasValue) sheet.Cell(row, 6).Value = item.Deduction.Value;
            if (item.SwipeAmount.HasValue) sheet.Cell(row, 7).Value = item.SwipeAmount.Value;
            if (item.Profit.HasValue) sheet.Cell(row, 8).Value = item.Profit.Value;
            sheet.Cell(row, 9).Value = item.limitUsed ? "Yes" : "No";
            sheet.Cell(row, 10).Value = item.IMEI ?? string.Empty;
            sheet.Cell(row, 11).Value = item.Model ?? string.Empty;
            sheet.Cell(row, 12).Value = item.POS ?? string.Empty;
            sheet.Cell(row, 13).Value = item.Merchant ?? string.Empty;
            sheet.Cell(row, 14).Value = item.MerchantPaymentRoute ?? string.Empty;
            if (item.MerchantCommissionAmount.HasValue) sheet.Cell(row, 15).Value = item.MerchantCommissionAmount.Value;
            sheet.Cell(row, 16).Value = item.SwipePerson ?? string.Empty;
            sheet.Cell(row, 17).Value = item.Remarks ?? string.Empty;
            sheet.Cell(row, 18).Value = item.AdditionalInfo ?? string.Empty;

            var range = sheet.Range(row, 1, row, 18);
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
            range.Style.Border.InsideBorderColor = XLColor.FromHtml("#BFBFBF");
        }

        private static void WriteStockRow(IXLWorksheet sheet, int row, StockItem item)
        {
            sheet.Row(row).Height = 20;
            sheet.Cell(row, 1).Value = item.No;
            sheet.Cell(row, 2).Value = item.InOut ?? string.Empty;
            sheet.Cell(row, 3).Value = item.Status ?? string.Empty;
            if (item.InDate.HasValue) sheet.Cell(row, 4).Value = item.InDate.Value;
            if (item.OutDate.HasValue) sheet.Cell(row, 5).Value = item.OutDate.Value;
            sheet.Cell(row, 6).Value = item.PartyName ?? string.Empty;
            sheet.Cell(row, 7).Value = item.SoldTo ?? string.Empty;
            sheet.Cell(row, 8).Value = item.Model ?? string.Empty;
            sheet.Cell(row, 9).Value = item.Colour ?? string.Empty;
            sheet.Cell(row, 10).Value = item.Imei ?? string.Empty;
            if (item.GstMrp.HasValue) sheet.Cell(row, 11).Value = item.GstMrp.Value;
            if (item.Amount.HasValue) sheet.Cell(row, 12).Value = item.Amount.Value;
            sheet.Cell(row, 13).Value = item.Payment ?? string.Empty;
            sheet.Cell(row, 14).Value = item.Remarks ?? string.Empty;

            var range = sheet.Range(row, 1, row, 14);
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
            range.Style.Border.InsideBorderColor = XLColor.FromHtml("#BFBFBF");
        }

        private static void AddInstructionsSheet(XLWorkbook workbook, string[][] rows)
        {
            var sheet = workbook.Worksheets.Add("Instructions");
            WriteStyledHeaders(sheet, ["Column", "Required", "Format / Allowed Values", "Notes & Example"]);
            sheet.Column(1).Width = 24;
            sheet.Column(2).Width = 18;
            sheet.Column(3).Width = 24;
            sheet.Column(4).Width = 64;
            for (var i = 0; i < rows.Length; i++)
            {
                var r = i + 2;
                sheet.Row(r).Height = 24;
                for (var c = 0; c < rows[i].Length; c++)
                {
                    var cell = sheet.Cell(r, c + 1);
                    cell.Value = rows[i][c];
                    cell.Style.Alignment.WrapText = true;
                    cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                    cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                    cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#BFBFBF");
                }
            }
        }

        private static byte[] SaveWorkbook(XLWorkbook workbook)
        {
            using var ms = new MemoryStream();
            workbook.SaveAs(ms);
            return ms.ToArray();
        }
    }
}
