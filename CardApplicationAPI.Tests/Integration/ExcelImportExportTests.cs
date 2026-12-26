using CardApplicationAPI.Tests.Infrastructure;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace CardApplicationAPI.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class ExcelImportExportTests : ApiTestBase
{
    private const string XlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private async Task<HttpResponseMessage> UploadAsync(string path, string fileName, byte[] bytes, HttpClient? client = null)
    {
        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(bytes);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(XlsxMime);
        form.Add(fileContent, "file", fileName);
        return await (client ?? Client).PostAsync(path, form);
    }

    [Fact]
    public async Task Templates_DownloadAsValidStyledWorkbooks()
    {
        using var cardResp = await Client.GetAsync("/api/CardInfo/import-template");
        Assert.Equal(HttpStatusCode.OK, cardResp.StatusCode);
        Assert.Equal(XlsxMime, cardResp.Content.Headers.ContentType?.MediaType);
        var cardBytes = await cardResp.Content.ReadAsByteArrayAsync();
        using (var wb = new XLWorkbook(new MemoryStream(cardBytes)))
        {
            var sheet = wb.Worksheet("CardSwipes");
            Assert.NotNull(wb.Worksheet("Instructions"));
            Assert.Equal("Date", sheet.Cell(1, 1).GetString());
            Assert.Equal("Party Name *", sheet.Cell(1, 2).GetString());
            Assert.Equal("Swipe Amount", sheet.Cell(1, 7).GetString());
            Assert.Equal(50000m, sheet.Cell(2, 7).GetValue<decimal>());
            Assert.Equal("Merchant Payment Route", sheet.Cell(1, 14).GetString());
            Assert.Equal("Merchant Commission Amount", sheet.Cell(1, 15).GetString());
            Assert.Equal("MerchantPaysBusiness", sheet.Cell(2, 14).GetString());
            Assert.Equal(50m, sheet.Cell(2, 15).GetValue<decimal>());
            Assert.True(sheet.Cell(1, 1).Style.Font.Bold);
            Assert.Equal(13, sheet.Cell(1, 1).Style.Font.FontSize);
            Assert.Equal(XLColor.FromHtml("#FFFF00").Color, sheet.Cell(1, 1).Style.Fill.BackgroundColor.Color);
        }

        using var stockResp = await Client.GetAsync("/api/StockItem/import-template");
        Assert.Equal(HttpStatusCode.OK, stockResp.StatusCode);
        var stockBytes = await stockResp.Content.ReadAsByteArrayAsync();
        using (var wb = new XLWorkbook(new MemoryStream(stockBytes)))
        {
            var sheet = wb.Worksheet("StockItems");
            Assert.NotNull(wb.Worksheet("Instructions"));
            Assert.Equal("No *", sheet.Cell(1, 1).GetString());
            Assert.Equal("Amount *", sheet.Cell(1, 12).GetString());
            Assert.True(sheet.Cell(1, 1).Style.Font.Bold);
            Assert.Equal(13, sheet.Cell(1, 1).Style.Font.FontSize);
        }
    }

    [Fact]
    public async Task CardInfo_ImportArchiveDownloadAndLiveExport_WorkEndToEnd()
    {
        using var userClient = await AsRole("User");
        var workbookBytes = BuildCardWorkbook(
            new[] { "2026-11-22", "Excel Party A", "HDFC", "Regalia", "4111222233334444", "5000", "15000", "120", "Yes", "IMEI-1",
                "", "", "Excel Merchant", "MerchantPaysBusiness", "50" },
            new[] { "2026-11-22", "Excel Party A", "ICICI", "Coral", "5222333344445555", "3000", "9000", "80", "No", "IMEI-2" });

        using var upload = await UploadAsync("/api/CardInfo/import", "Nov_Swipes.xlsx", workbookBytes, userClient);
        var bodyText = await upload.Content.ReadAsStringAsync();
        Assert.True(upload.StatusCode == HttpStatusCode.OK, bodyText);
        var result = JsonNode.Parse(bodyText)!["resultObject"]!;
        var importFileId = result["importFileId"]!.GetValue<int>();
        Assert.Equal(2, result["rowsImported"]!.GetValue<int>());
        Assert.Equal("user", result["uploadedByUsername"]!.GetValue<string>());

        var paymentSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Excel%20Party%20A")))!;
        Assert.Equal(1, paymentSummary["swipeCount"]!.GetValue<int>());
        Assert.Equal(5000m, Money(paymentSummary, "pendingAmount"));
        var merchantSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/MerchantPayment/summary")))!;
        Assert.Equal("Excel Merchant", merchantSummary["merchantName"]!.GetValue<string>());
        Assert.Equal(5050m, Money(merchantSummary, "pendingAmount"));

        var history = Items(await Send(HttpMethod.Get, "/api/ExcelImports?module=CardInfo&search=Nov_Swipes", client: userClient));
        var entry = Assert.Single(history)!;
        Assert.Equal(importFileId, entry["id"]!.GetValue<int>());
        Assert.Equal("SqlServer", entry["storageProvider"]!.GetValue<string>());
        Assert.False(entry.AsObject().ContainsKey("fileContent"));

        using var download = await userClient.GetAsync($"/api/ExcelImports/{importFileId}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(workbookBytes, await download.Content.ReadAsByteArrayAsync());

        using var export = await userClient.GetAsync("/api/CardInfo/export?limitUsed=true");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        using var exportWb = new XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync()));
        var exportSheet = exportWb.Worksheet("CardSwipes");
        Assert.Equal(2, exportSheet.LastRowUsed()!.RowNumber());
        Assert.Equal("Excel Party A", exportSheet.Cell(2, 2).GetString());
        Assert.Equal("4111222233334444", exportSheet.Cell(2, 5).GetString());
        Assert.Equal(15000m, exportSheet.Cell(2, 7).GetValue<decimal>());
        Assert.Equal("Yes", exportSheet.Cell(2, 9).GetString());
        Assert.Equal("Excel Merchant", exportSheet.Cell(2, 13).GetString());
        Assert.Equal("MerchantPaysBusiness", exportSheet.Cell(2, 14).GetString());
        Assert.Equal(50m, exportSheet.Cell(2, 15).GetValue<decimal>());
    }

    [Fact]
    public async Task StockItem_ImportArchiveDownloadAndLiveExport_WorkEndToEnd()
    {
        var workbookBytes = BuildStockWorkbook(
            new[] { "STK-EX-1", "IN", "Available", "2026-11-22", "", "Supplier Excel", "", "iPhone 16", "Black", "8699111", "85000", "70000", "Bank", "Imported IN" },
            new[] { "STK-EX-2", "OUT", "Sold", "", "2026-11-22", "Supplier Excel", "Buyer Excel", "iPhone 16", "Black", "8699222", "85000", "76000", "UPI", "Imported OUT" });

        using var upload = await UploadAsync("/api/StockItem/import", "Nov_Stock.xlsx", workbookBytes);
        var bodyText = await upload.Content.ReadAsStringAsync();
        Assert.True(upload.StatusCode == HttpStatusCode.OK, bodyText);
        var result = JsonNode.Parse(bodyText)!["resultObject"]!;
        var importFileId = result["importFileId"]!.GetValue<int>();
        Assert.Equal(2, result["rowsImported"]!.GetValue<int>());

        var totals = Result(await Send(HttpMethod.Get, "/api/StockPaymentInfo/summary/totals"));
        Assert.Equal(70000m, Money(totals, "pendingPayable"));
        Assert.Equal(76000m, Money(totals, "pendingReceivable"));

        using var download = await Client.GetAsync($"/api/ExcelImports/{importFileId}/download");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(workbookBytes, await download.Content.ReadAsByteArrayAsync());

        using var export = await Client.GetAsync("/api/StockItem/export?inOut=OUT");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        using var exportWb = new XLWorkbook(new MemoryStream(await export.Content.ReadAsByteArrayAsync()));
        var exportSheet = exportWb.Worksheet("StockItems");
        Assert.Equal(2, exportSheet.LastRowUsed()!.RowNumber());
        Assert.Equal("STK-EX-2", exportSheet.Cell(2, 1).GetString());
        Assert.Equal("Buyer Excel", exportSheet.Cell(2, 7).GetString());
        Assert.Equal("Pending", exportSheet.Cell(2, 15).GetString());
    }

    [Fact]
    public async Task InvalidImport_RollsBackAllRowsAndArchivesNothing()
    {
        var invalidCards = BuildCardWorkbook(
            new[] { "2026-11-22", "Valid Party", "HDFC", "Regalia", "4111", "100", "50", "10", "Yes", "" },
            new[] { "2026-11-22", "Broken Party", "", "Coral", "5222", "-50", "-25", "10", "Maybe", "" });

        using var cardResp = await UploadAsync("/api/CardInfo/import", "bad_cards.xlsx", invalidCards);
        Assert.Equal(HttpStatusCode.BadRequest, cardResp.StatusCode);
        var cardJson = JsonNode.Parse(await cardResp.Content.ReadAsStringAsync())!;
        var cardErrors = cardJson["resultObject"]!["errors"]!.AsArray();
        Assert.True(cardErrors.Count >= 3);
        Assert.Contains(cardErrors, error => error?["column"]?.GetValue<string>() == "Swipe Amount");

        var invalidStock = BuildStockWorkbook(
            new[] { "STK-OK", "IN", "Available", "2026-11-22", "", "Supplier", "", "Model", "Red", "", "100", "500", "Cash", "" },
            new[] { "STK-BAD", "OUT", "Sold", "", "2026-11-22", "Supplier", "", "Model", "Red", "", "100", "0", "Cash", "" });

        using var stockResp = await UploadAsync("/api/StockItem/import", "bad_stock.xlsx", invalidStock);
        Assert.Equal(HttpStatusCode.BadRequest, stockResp.StatusCode);

        using var nonXlsx = await UploadAsync("/api/CardInfo/import", "not_excel.csv", "a,b,c"u8.ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, nonXlsx.StatusCode);

        await Send(HttpMethod.Get, "/api/ExcelImports?module=Unknown", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/ExcelImports/999/download", status: HttpStatusCode.NotFound);

        await using var db = Database.CreateContext();
        Assert.Empty(await db.CardInfo.ToListAsync());
        Assert.Empty(await db.StockItems.ToListAsync());
        Assert.Empty(await db.ExcelImportFiles.ToListAsync());
    }

    [Fact]
    public async Task ExportsAndImportHistory_SupportDateRangeAndPresetFilters()
    {
        var cardBytes = BuildCardWorkbook(
            new[] { "2026-01-10", "Export Jan Party", "HDFC", "Regalia", "4111000011112222", "1000", "5000", "50", "Yes", "" },
            new[] { "2026-03-20", "Export Mar Party", "ICICI", "Coral", "5222000033334444", "2000", "8000", "80", "Yes", "" });
        using var cardUpload = await UploadAsync("/api/CardInfo/import", "DateFilter_Cards.xlsx", cardBytes);
        Assert.Equal(HttpStatusCode.OK, cardUpload.StatusCode);

        var stockBytes = BuildStockWorkbook(
            new[] { "STK-EXP-JAN", "IN", "Available", "2026-01-12", "", "Supplier Jan", "", "Pixel 10", "Black", "", "50000", "45000", "Bank", "" },
            new[] { "STK-EXP-APR", "OUT", "Sold", "2026-01-12", "2026-04-15", "Supplier Jan", "Buyer Apr", "Pixel 10", "Black", "", "55000", "52000", "UPI", "" });
        using var stockUpload = await UploadAsync("/api/StockItem/import", "DateFilter_Stock.xlsx", stockBytes);
        Assert.Equal(HttpStatusCode.OK, stockUpload.StatusCode);

        // CardInfo export filtered to March only
        using var cardExport = await Client.GetAsync("/api/CardInfo/export?fromDate=2026-03-01&toDate=2026-03-31");
        Assert.Equal(HttpStatusCode.OK, cardExport.StatusCode);
        using (var wb = new XLWorkbook(new MemoryStream(await cardExport.Content.ReadAsByteArrayAsync())))
        {
            var sheet = wb.Worksheet("CardSwipes");
            Assert.Equal(2, sheet.LastRowUsed()!.RowNumber());
            Assert.Equal("Export Mar Party", sheet.Cell(2, 2).GetString());
        }

        // StockItem export filtered to April using smart effective date (OutDate for OUT)
        using var stockExport = await Client.GetAsync("/api/StockItem/export?fromDate=2026-04-01&toDate=2026-04-30");
        Assert.Equal(HttpStatusCode.OK, stockExport.StatusCode);
        using (var wb = new XLWorkbook(new MemoryStream(await stockExport.Content.ReadAsByteArrayAsync())))
        {
            var sheet = wb.Worksheet("StockItems");
            Assert.Equal(2, sheet.LastRowUsed()!.RowNumber());
            Assert.Equal("STK-EXP-APR", sheet.Cell(2, 1).GetString());
        }

        // ExcelImports archive history supports datePreset=today & past date range
        var importsToday = Items(await Send(HttpMethod.Get, "/api/ExcelImports?datePreset=today"));
        Assert.Equal(2, importsToday.Count);

        var importsPast = Items(await Send(HttpMethod.Get, "/api/ExcelImports?toDate=2020-01-01"));
        Assert.Empty(importsPast);

        // Invalid date filters rejected on export and import history
        await Send(HttpMethod.Get, "/api/CardInfo/export?fromDate=2026-05-10&toDate=2026-05-01", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/StockItem/export?dateField=bad&fromDate=2026-01-01", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/ExcelImports?datePreset=invalid", status: HttpStatusCode.BadRequest);
    }

    private static byte[] BuildCardWorkbook(params string[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("CardSwipes");
        string[] headers =
        [
            "Date", "Party Name *", "Bank Name *", "Card Name *", "Card Number *",
            "Deduction", "Swipe Amount", "Profit", "Limit Used *", "IMEI", "Model", "POS",
            "Merchant", "Merchant Payment Route", "Merchant Commission Amount",
            "Swipe Person", "Remarks", "Additional Info"
        ];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 2, c + 1).Value = rows[r][c];
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static byte[] BuildStockWorkbook(params string[][] rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("StockItems");
        string[] headers = ["No *", "IN/OUT *", "Status", "In Date", "Out Date", "Party Name", "Sold To", "Model", "Colour", "IMEI", "GST/MRP", "Amount *", "Payment", "Remarks"];
        for (var i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 2, c + 1).Value = rows[r][c];
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }
}
