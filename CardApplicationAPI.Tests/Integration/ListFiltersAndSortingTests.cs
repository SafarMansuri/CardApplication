using CardApplicationAPI.Tests.Infrastructure;
using System.Net;

namespace CardApplicationAPI.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class ListFiltersAndSortingTests : ApiTestBase
{
    [Fact]
    public async Task CardInfo_SearchFiltersAndSorting_WorkAndValidate()
    {
        var first = TestData.Card(party: "Zeta Party", amount: 200m, profit: 20m);
        first.CardName = "Alpha Visa";
        first.CardNumber = "4111-AAA";
        first.BankName = "HDFC";
        first.limitUsed = true;
        first.Id = await Create("/api/CardInfo", first);

        var second = TestData.Card(party: "Alpha Party", amount: 500m, profit: 50m);
        second.CardName = "Beta Master";
        second.CardNumber = "5222-BBB";
        second.BankName = "ICICI";
        second.limitUsed = false;
        second.Id = await Create("/api/CardInfo", second);

        var summaryId = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Zeta%20Party"))[0]!["id"]!.GetValue<int>();
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{summaryId}/mark-paid");

        var searchParty = Items(await Send(HttpMethod.Get, "/api/CardInfo?search=zeta"));
        Assert.Single(searchParty);
        Assert.Equal(first.Id, searchParty[0]!["id"]!.GetValue<int>());

        var searchBank = Items(await Send(HttpMethod.Get, "/api/CardInfo?search=icici"));
        Assert.Single(searchBank);
        Assert.Equal(second.Id, searchBank[0]!["id"]!.GetValue<int>());

        var settledOnly = Items(await Send(HttpMethod.Get, "/api/CardInfo?isSettled=true&limitUsed=true"));
        Assert.Single(settledOnly);
        Assert.Equal(first.Id, settledOnly[0]!["id"]!.GetValue<int>());

        var sortedAsc = Items(await Send(HttpMethod.Get, "/api/CardInfo?sortBy=partyName&sortDir=asc"));
        Assert.Equal(new[] { second.Id, first.Id }, sortedAsc.Select(x => x!["id"]!.GetValue<int>()));

        var sortedDeductionDesc = Items(await Send(HttpMethod.Get, "/api/CardInfo?sortBy=deduction&sortDir=desc"));
        Assert.Equal(new[] { second.Id, first.Id }, sortedDeductionDesc.Select(x => x!["id"]!.GetValue<int>()));

        await Send(HttpMethod.Get, "/api/CardInfo?sortBy=unknownField", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/CardInfo?sortDir=sideways", status: HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Users_SearchRoleFilterSortingAndSummary_WorkAndValidate()
    {
        await Create("/api/Users", new
        {
            username = "rahul.emp",
            password = Password,
            fullName = "Rahul Sharma",
            nickName = "Rocky",
            role = "User"
        });

        var summary = Result(await Send(HttpMethod.Get, "/api/Users/summary"));
        Assert.Equal(4, summary["total"]!.GetValue<int>());
        Assert.Equal(1, summary["masters"]!.GetValue<int>());
        Assert.Equal(1, summary["admins"]!.GetValue<int>());
        Assert.Equal(2, summary["users"]!.GetValue<int>());

        var nickSearch = Items(await Send(HttpMethod.Get, "/api/Users?search=rocky&role=user"));
        Assert.Single(nickSearch);
        Assert.Equal("rahul.emp", nickSearch[0]!["username"]!.GetValue<string>());

        var sortedDesc = Items(await Send(HttpMethod.Get, "/api/Users?sortBy=username&sortDir=desc"));
        var usernames = sortedDesc.Select(x => x!["username"]!.GetValue<string>()).ToArray();
        Assert.Equal(usernames.OrderByDescending(x => x, StringComparer.OrdinalIgnoreCase), usernames);

        await Send(HttpMethod.Get, "/api/Users?role=SuperAdmin", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/Users?sortBy=password", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/Users?sortDir=up", status: HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task StockItem_SearchFiltersSortingAndPaymentStatus_WorkAndValidate()
    {
        var inStock = TestData.Stock("IN", 700m);
        inStock.No = "STK-101";
        inStock.Model = "Galaxy S26";
        inStock.Imei = "IMEI-AAA-111";
        inStock.PartyName = "Vendor One";
        inStock.Status = "Available";
        inStock.Id = await Create("/api/StockItem", inStock);

        var outStock = TestData.Stock("OUT", 950m);
        outStock.No = "STK-202";
        outStock.Model = "iPhone 18";
        outStock.Imei = "IMEI-BBB-222";
        outStock.PartyName = "Vendor One";
        outStock.SoldTo = "Customer Alpha";
        outStock.Status = "Sold";
        outStock.Id = await Create("/api/StockItem", outStock);

        var createdItem = Result(await Send(HttpMethod.Get, $"/api/StockItem/{inStock.Id}"));
        Assert.Equal("Pending", createdItem["paymentStatus"]!.GetValue<string>());

        var paymentId = Items(await Send(HttpMethod.Get, $"/api/StockPaymentInfo/stock/{inStock.Id}"))[0]!["id"]!.GetValue<int>();
        await Send(HttpMethod.Patch, $"/api/StockPaymentInfo/{paymentId}/settle", TestData.Settlement(700m));

        var afterSettle = Result(await Send(HttpMethod.Get, $"/api/StockItem/{inStock.Id}"));
        Assert.Equal("Completed", afterSettle["paymentStatus"]!.GetValue<string>());

        var filtered = Items(await Send(HttpMethod.Get, "/api/StockItem?search=customer%20alpha&status=sold&inOut=out"));
        Assert.Single(filtered);
        Assert.Equal(outStock.Id, filtered[0]!["id"]!.GetValue<int>());
        Assert.Equal("Pending", filtered[0]!["paymentStatus"]!.GetValue<string>());

        var sortedByAmountDesc = Items(await Send(HttpMethod.Get, "/api/StockItem?sortBy=amount&sortDir=desc"));
        Assert.Equal(new[] { outStock.Id, inStock.Id }, sortedByAmountDesc.Select(x => x!["id"]!.GetValue<int>()));

        var sortedByPaymentStatusAsc = Items(await Send(HttpMethod.Get, "/api/StockItem?sortBy=paymentStatus&sortDir=asc"));
        Assert.Equal(new[] { inStock.Id, outStock.Id }, sortedByPaymentStatusAsc.Select(x => x!["id"]!.GetValue<int>()));

        await Send(HttpMethod.Get, "/api/StockItem?status=Archived", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/StockItem?inOut=BOTH", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/StockItem?sortBy=invalid", status: HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CashLedger_BankAccount_AndBankTransaction_FiltersSortingAndStatusSummary_Work()
    {
        var cash1 = TestData.Cash("OPENING", 1000m);
        cash1.Name = "Opening Vault";
        cash1.Remarks = "Initial cash";
        await Create("/api/CashLedger", cash1);

        var cash2 = TestData.Cash("OUT", 150m);
        cash2.Name = "Courier Charge";
        cash2.Remarks = "BlueDart parcel";
        await Create("/api/CashLedger", cash2);

        var filteredCash = Items(await Send(HttpMethod.Get, "/api/CashLedger?search=bluedart&transactionType=out"));
        Assert.Single(filteredCash);
        Assert.Equal("Courier Charge", filteredCash[0]!["name"]!.GetValue<string>());

        var cashSortedAsc = Items(await Send(HttpMethod.Get, "/api/CashLedger?sortBy=amount&sortDir=asc"));
        Assert.Equal(150m, Money(cashSortedAsc[0]!, "amount"));

        await Send(HttpMethod.Get, "/api/CashLedger?transactionType=TRANSFER", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/CashLedger?sortBy=unknown", status: HttpStatusCode.BadRequest);

        var accActive = TestData.Account("HDFC Primary");
        accActive.BankName = "HDFC Bank";
        accActive.AccountNo = "11112222";
        accActive.IsActive = true;
        accActive.Id = await Create("/api/BankAccount", accActive);

        var accInactive = TestData.Account("Axis Dormant");
        accInactive.BankName = "Axis Bank";
        accInactive.AccountNo = "99998888";
        accInactive.IsActive = false;
        accInactive.Id = await Create("/api/BankAccount", accInactive);

        var statusSummary = Result(await Send(HttpMethod.Get, "/api/BankAccount/summary/status"));
        Assert.Equal(2, statusSummary["total"]!.GetValue<int>());
        Assert.Equal(1, statusSummary["active"]!.GetValue<int>());
        Assert.Equal(1, statusSummary["inactive"]!.GetValue<int>());

        var inactiveFiltered = Items(await Send(HttpMethod.Get, "/api/BankAccount?search=9999&isActive=false"));
        Assert.Single(inactiveFiltered);
        Assert.Equal(accInactive.Id, inactiveFiltered[0]!["id"]!.GetValue<int>());

        await Send(HttpMethod.Get, "/api/BankAccount?sortBy=balance", status: HttpStatusCode.BadRequest);

        var openingTxn = TestData.Transaction(accActive.Id, "OPENING", 5000m);
        openingTxn.ReferenceNo = "REF-OPEN-1";
        openingTxn.Remarks = "Seed balance";
        await Create("/api/BankTransaction", openingTxn);

        var inTxn = TestData.Transaction(accActive.Id, "IN", 1200m);
        inTxn.ReferenceNo = "REF-IN-2";
        inTxn.Remarks = "Customer NEFT";
        await Create("/api/BankTransaction", inTxn);

        await Send(HttpMethod.Post, "/api/BankTransaction/transfer", new
        {
            fromAccountId = accActive.Id,
            toAccountId = accInactive.Id,
            amount = 800m,
            transactionDate = DateTime.UtcNow,
            referenceNo = "TRF-99",
            remarks = "Move to Axis"
        });

        var moneyIn = Items(await Send(HttpMethod.Get, "/api/BankTransaction?transactionType=IN,OPENING&sortBy=amount&sortDir=asc"));
        Assert.Equal(2, moneyIn.Count);
        Assert.Equal(1200m, Money(moneyIn[0]!, "amount"));
        Assert.Equal(5000m, Money(moneyIn[1]!, "amount"));

        var transferSearch = Items(await Send(HttpMethod.Get, $"/api/BankTransaction/account/{accActive.Id}?search=Axis&transactionType=TRANSFER_IN,TRANSFER_OUT"));
        Assert.Single(transferSearch);
        Assert.Equal("TRANSFER_OUT", transferSearch[0]!["transactionType"]!.GetValue<string>());

        await Send(HttpMethod.Get, "/api/BankTransaction?transactionType=IN,INVALID", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, $"/api/BankTransaction/account/{accActive.Id}?sortBy=invalidField", status: HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DateFilters_WorkAcrossAllCoreAndMasterGrids_WithInclusiveEndOfDayPresetsAndDateFields()
    {
        // 1. CardInfo + PaymentInfo (including end-of-day 23:45:00 inclusion, next-day exclusion, null Date exclusion, settledAt/lastPaidAt)
        var cardJan = TestData.Card(party: "Jan Party", amount: 100m, profit: 10m);
        cardJan.Date = new DateTime(2026, 1, 15, 23, 45, 0);
        cardJan.Id = await Create("/api/CardInfo", cardJan);

        var cardFeb = TestData.Card(party: "Feb Party", amount: 200m, profit: 20m);
        cardFeb.Date = new DateTime(2026, 2, 10, 12, 0, 0);
        cardFeb.Id = await Create("/api/CardInfo", cardFeb);

        var cardNullDate = TestData.Card(party: "NoDate Party", amount: 300m, profit: 30m);
        cardNullDate.Date = null;
        cardNullDate.Id = await Create("/api/CardInfo", cardNullDate);

        var janPayId = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Jan%20Party"))[0]!["id"]!.GetValue<int>();
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{janPayId}/mark-paid");

        // Single-day date-only filter includes 23:45:00 and excludes Feb & null
        var cardsJanOnly = Items(await Send(HttpMethod.Get, "/api/CardInfo?fromDate=2026-01-15&toDate=2026-01-15"));
        Assert.Equal(new[] { cardJan.Id }, cardsJanOnly.Select(x => x!["id"]!.GetValue<int>()));

        // Open-ended fromDate includes Feb only
        var cardsFromFeb = Items(await Send(HttpMethod.Get, "/api/CardInfo?fromDate=2026-02-01"));
        Assert.Equal(new[] { cardFeb.Id }, cardsFromFeb.Select(x => x!["id"]!.GetValue<int>()));

        // dateField=settledAt with datePreset=today matches only settled Jan card
        var settledToday = Items(await Send(HttpMethod.Get, "/api/CardInfo?datePreset=today&dateField=settledAt"));
        Assert.Equal(new[] { cardJan.Id }, settledToday.Select(x => x!["id"]!.GetValue<int>()));

        // PaymentInfo filtered by business date & by lastPaidAt
        var payJan = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?fromDate=2026-01-01&toDate=2026-01-31"));
        Assert.Equal(new[] { "Jan Party" }, payJan.Select(x => x!["partyName"]!.GetValue<string>()));

        var payPaidToday = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?datePreset=today&dateField=lastPaidAt"));
        Assert.Equal(new[] { "Jan Party" }, payPaidToday.Select(x => x!["partyName"]!.GetValue<string>()));

        // 2. StockItem + StockPaymentInfo (smart effective default: InDate for IN, OutDate for OUT; explicit inDate/outDate)
        var stockIn = TestData.Stock("IN", 500m);
        stockIn.No = "STK-JAN-IN";
        stockIn.InDate = new DateTime(2026, 1, 20, 18, 30, 0);
        stockIn.OutDate = null;
        stockIn.Id = await Create("/api/StockItem", stockIn);

        var stockOut = TestData.Stock("OUT", 800m);
        stockOut.No = "STK-MAR-OUT";
        stockOut.InDate = new DateTime(2026, 1, 5, 9, 0, 0);
        stockOut.OutDate = new DateTime(2026, 3, 12, 22, 15, 0);
        stockOut.SoldTo = "March Buyer";
        stockOut.Id = await Create("/api/StockItem", stockOut);

        var stockPayInId = Items(await Send(HttpMethod.Get, $"/api/StockPaymentInfo/stock/{stockIn.Id}"))[0]!["id"]!.GetValue<int>();
        await Send(HttpMethod.Patch, $"/api/StockPaymentInfo/{stockPayInId}/settle", TestData.Settlement(500m));

        // Default effective date: stockOut uses OutDate (Mar 12), stockIn uses InDate (Jan 20)
        var stockMarchEffective = Items(await Send(HttpMethod.Get, "/api/StockItem?fromDate=2026-03-01&toDate=2026-03-31"));
        Assert.Equal(new[] { stockOut.Id }, stockMarchEffective.Select(x => x!["id"]!.GetValue<int>()));

        // Explicit dateField=inDate finds BOTH (Jan 5 and Jan 20)
        var stockJanInDate = Items(await Send(HttpMethod.Get, "/api/StockItem?fromDate=2026-01-01&toDate=2026-01-31&dateField=inDate"));
        Assert.Equal(2, stockJanInDate.Count);

        // Explicit dateField=outDate for March 12 single day finds stockOut (at 22:15:00)
        var stockOutDate = Items(await Send(HttpMethod.Get, "/api/StockItem?fromDate=2026-03-12&toDate=2026-03-12&dateField=outDate"));
        Assert.Equal(new[] { stockOut.Id }, stockOutDate.Select(x => x!["id"]!.GetValue<int>()));

        // StockPaymentInfo dateField=completedAt with preset=today finds settled stockIn obligation
        var stockPayCompleted = Items(await Send(HttpMethod.Get, "/api/StockPaymentInfo?datePreset=today&dateField=completedAt"));
        Assert.Equal(new[] { stockPayInId }, stockPayCompleted.Select(x => x!["id"]!.GetValue<int>()));

        var stockPayJan = Items(await Send(HttpMethod.Get, "/api/StockPaymentInfo?fromDate=2026-01-15&toDate=2026-01-25"));
        Assert.Equal(new[] { stockPayInId }, stockPayJan.Select(x => x!["id"]!.GetValue<int>()));

        // 3. CashLedger
        var cashJan = TestData.Cash("IN", 1000m);
        cashJan.Name = "Jan Cash";
        cashJan.TransactionDate = new DateTime(2026, 1, 10, 23, 59, 0);
        await Create("/api/CashLedger", cashJan);

        var cashApr = TestData.Cash("OUT", 250m);
        cashApr.Name = "Apr Cash";
        cashApr.TransactionDate = new DateTime(2026, 4, 5, 8, 0, 0);
        await Create("/api/CashLedger", cashApr);

        var cashJanOnly = Items(await Send(HttpMethod.Get, "/api/CashLedger?fromDate=2026-01-10&toDate=2026-01-10"));
        Assert.Equal(new[] { "Jan Cash" }, cashJanOnly.Select(x => x!["name"]!.GetValue<string>()));

        var cashCreatedToday = Items(await Send(HttpMethod.Get, "/api/CashLedger?datePreset=today&dateField=createdOn"));
        Assert.Equal(2, cashCreatedToday.Count);

        // 4. BankAccount + BankTransaction (all & by-account)
        var bankAcc = TestData.Account("DateFilter Bank");
        bankAcc.Id = await Create("/api/BankAccount", bankAcc);

        var bankAccountsToday = Items(await Send(HttpMethod.Get, "/api/BankAccount?datePreset=today"));
        Assert.Single(bankAccountsToday);
        var bankAccountsPast = Items(await Send(HttpMethod.Get, "/api/BankAccount?toDate=2020-01-01"));
        Assert.Empty(bankAccountsPast);

        var txnJan = TestData.Transaction(bankAcc.Id, "IN", 4000m);
        txnJan.ReferenceNo = "TXN-JAN";
        txnJan.TransactionDate = new DateTime(2026, 1, 18, 21, 0, 0);
        await Create("/api/BankTransaction", txnJan);

        var txnMay = TestData.Transaction(bankAcc.Id, "OUT", 500m);
        txnMay.ReferenceNo = "TXN-MAY";
        txnMay.TransactionDate = new DateTime(2026, 5, 2, 10, 0, 0);
        await Create("/api/BankTransaction", txnMay);

        var allTxnsJan = Items(await Send(HttpMethod.Get, "/api/BankTransaction?fromDate=2026-01-01&toDate=2026-01-31"));
        Assert.Equal(new[] { "TXN-JAN" }, allTxnsJan.Select(x => x!["referenceNo"]!.GetValue<string>()));

        var accTxnsMay = Items(await Send(HttpMethod.Get, $"/api/BankTransaction/account/{bankAcc.Id}?fromDate=2026-05-01&toDate=2026-05-31"));
        Assert.Equal(new[] { "TXN-MAY" }, accTxnsMay.Select(x => x!["referenceNo"]!.GetValue<string>()));

        // 5. Users (createdAt)
        var usersToday = Items(await Send(HttpMethod.Get, "/api/Users?datePreset=today"));
        Assert.NotEmpty(usersToday);
        var usersPast = Items(await Send(HttpMethod.Get, "/api/Users?toDate=2020-01-01"));
        Assert.Empty(usersPast);

        // 6. Invalid date filters return 400 across endpoints
        await Send(HttpMethod.Get, "/api/CardInfo?fromDate=2026-05-10&toDate=2026-05-01", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/CardInfo?datePreset=today&fromDate=2026-05-01", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/StockItem?dateField=badField&fromDate=2026-01-01", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/BankTransaction?datePreset=badPreset", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/CashLedger?fromDate=not-a-date", status: HttpStatusCode.BadRequest);
    }
}
