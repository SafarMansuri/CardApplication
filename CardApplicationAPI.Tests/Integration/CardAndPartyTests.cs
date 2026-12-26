using CardApplicationAPI.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace CardApplicationAPI.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class CardAndPartyTests : ApiTestBase
{
    [Fact]
    public async Task UnequalSwipes_Settle_Reopen_AndProtectSettledRows()
    {
        var first = TestData.Card(amount: 325m, profit: 35m);
        first.Id = await Create("/api/CardInfo", first);
        var second = TestData.Card(amount: 675m, profit: 65m);
        second.Id = await Create("/api/CardInfo", second);
        Assert.Equal(2, Items(await Send(HttpMethod.Get, "/api/CardInfo")).Count);
        var summary = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Test%20Party&status=pending"))[0]!;
        var summaryId = summary["id"]!.GetValue<int>();
        Assert.Equal(1000m, Money(summary, "totalAmount"));
        Assert.Equal(100m, Money(summary, "totalProfit"));
        Assert.Equal(2, summary["swipeCount"]!.GetValue<int>());
        var before = DateTime.UtcNow.AddSeconds(-1);
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{summaryId}/mark-paid");
        var paid = Result(await Send(HttpMethod.Get, $"/api/CardInfo/{first.Id}"));
        Assert.True(paid["isSettled"]!.GetValue<bool>());
        Assert.InRange(DateTime.Parse(paid["settledAt"]!.GetValue<string>(), null,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), before, DateTime.UtcNow.AddSeconds(1));
        await Send(HttpMethod.Put, $"/api/CardInfo/{first.Id}", first, HttpStatusCode.Conflict);
        await Send(HttpMethod.Delete, $"/api/CardInfo/{first.Id}", status: HttpStatusCode.Conflict);
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{summaryId}/mark-paid", status: HttpStatusCode.Conflict);
        var newSwipe = TestData.Card(amount: 225m, profit: 25m);
        await Create("/api/CardInfo", newSwipe);
        summary = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?status=Pending"))[0]!;
        Assert.Equal(summaryId, summary["id"]!.GetValue<int>());
        Assert.Equal(1225m, Money(summary, "totalAmount"));
        Assert.Equal(1000m, Money(summary, "paidAmount"));
        Assert.Equal(225m, Money(summary, "pendingAmount"));
        Assert.Equal("admin", summary["lastPaidByUsername"]!.GetValue<string>());
        using var master = await AsRole("Master");
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{summaryId}/mark-paid", client: master);
        summary = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?status=Paid"))[0]!;
        Assert.Equal(1225m, Money(summary, "paidAmount"));
        Assert.Equal(0m, Money(summary, "pendingAmount"));
        Assert.Equal("master", summary["lastPaidByUsername"]!.GetValue<string>());
        await using var db = Database.CreateContext();
        Assert.Equal(3, await db.CardInfo.CountAsync(x => x.IsSettled));
        Assert.Empty(await db.BankTransactions.ToListAsync());
        Assert.Empty(await db.CashLedger.ToListAsync());
    }

    [Fact]
    public async Task SwipeAmount_IsPersistedAndDoesNotChangePartyPaymentCalculations()
    {
        var card = TestData.Card(amount: 325m, profit: 35m);
        card.SwipeAmount = 5000m;
        card.Id = await Create("/api/CardInfo", card);

        var response = Result(await Send(HttpMethod.Get, $"/api/CardInfo/{card.Id}"));
        Assert.Equal(5000m, Money(response, "swipeAmount"));
        var cards = Items(await Send(HttpMethod.Get, "/api/CardInfo?sortBy=swipeAmount&sortDir=desc"));
        Assert.Equal(5000m, Money(cards[0]!, "swipeAmount"));

        var summary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Test%20Party")))!;
        Assert.Equal(325m, Money(summary, "pendingAmount"));
        Assert.Equal(325m, Money(summary, "totalAmount"));

        card.SwipeAmount = 6000m;
        await Send(HttpMethod.Put, $"/api/CardInfo/{card.Id}", card);
        response = Result(await Send(HttpMethod.Get, $"/api/CardInfo/{card.Id}"));
        Assert.Equal(6000m, Money(response, "swipeAmount"));

        var invalidCard = TestData.Card();
        invalidCard.SwipeAmount = -1m;
        await Send(HttpMethod.Post, "/api/CardInfo", invalidCard, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PendingCrud_ResynchronizesBothParties_AndIgnoresClientSettlement()
    {
        var card = TestData.Card("Original");
        card.IsSettled = true;
        card.SettledAt = DateTime.UtcNow;
        card.Id = await Create("/api/CardInfo", card);
        Assert.False(Result(await Send(HttpMethod.Get, $"/api/CardInfo/{card.Id}"))["isSettled"]!.GetValue<bool>());
        card.PartyName = " Changed ";
        card.Deduction = 250.25m;
        await Send(HttpMethod.Put, $"/api/CardInfo/{card.Id}", card);
        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Original")));
        var summary = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Changed"))[0]!;
        Assert.Equal(250.25m, Money(summary, "pendingAmount"));
        await Send(HttpMethod.Delete, $"/api/CardInfo/{card.Id}");
        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/PaymentInfo")));
        await Send(HttpMethod.Get, $"/api/CardInfo/{card.Id}", status: HttpStatusCode.NotFound);
        await Send(HttpMethod.Delete, $"/api/CardInfo/{card.Id}", status: HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task InvalidRequests_DoNotCreateRows()
    {
        var card = TestData.Card();
        card.BankName = null;
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);
        card.BankName = new string('b', 51);
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);
        card.BankName = "Bank";
        card.Deduction = -1;
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);
        card.Deduction = 10;
        await Send(HttpMethod.Put, "/api/CardInfo/999", card, HttpStatusCode.BadRequest);
        card.Id = 999;
        await Send(HttpMethod.Put, "/api/CardInfo/999", card, HttpStatusCode.NotFound);
        await Send(HttpMethod.Get, "/api/PaymentInfo?status=Processing", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Patch, "/api/PaymentInfo/999/mark-paid", status: HttpStatusCode.NotFound);
        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/CardInfo")));
    }

    [Fact]
    public async Task ZeroAndNullAmounts_PreserveCurrentSummarySemantics()
    {
        var card = TestData.Card(amount: 0, profit: 0);
        card.Deduction = null;
        card.Profit = null;
        card.Id = await Create("/api/CardInfo", card);
        var summary = Items(await Send(HttpMethod.Get, "/api/PaymentInfo"))[0]!;
        Assert.Equal(0m, Money(summary, "totalAmount"));
        Assert.Equal("Paid", summary["paymentStatus"]!.GetValue<string>());
        Assert.False(Result(await Send(HttpMethod.Get, $"/api/CardInfo/{card.Id}"))["isSettled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task LimitUsedFalse_IsExcludedFromPaymentInfoAndMarkPaid_ButKeptInDashboardAndEditable()
    {
        var nonBillableOnly = TestData.Card("No Pay Party", amount: 500m, profit: 40m, limitUsed: false);
        nonBillableOnly.Id = await Create("/api/CardInfo", nonBillableOnly);

        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=No%20Pay%20Party")));

        var mixedNonBillable = TestData.Card("Mixed Party", amount: 300m, profit: 30m, limitUsed: false);
        mixedNonBillable.Id = await Create("/api/CardInfo", mixedNonBillable);
        var mixedBillable = TestData.Card("Mixed Party", amount: 700m, profit: 70m, limitUsed: true);
        mixedBillable.Id = await Create("/api/CardInfo", mixedBillable);

        var mixedSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Mixed%20Party")))!;
        var mixedSummaryId = mixedSummary["id"]!.GetValue<int>();
        Assert.Equal(1, mixedSummary["swipeCount"]!.GetValue<int>());
        Assert.Equal(700m, Money(mixedSummary, "totalAmount"));
        Assert.Equal(700m, Money(mixedSummary, "pendingAmount"));
        Assert.Equal(70m, Money(mixedSummary, "totalProfit"));

        var dashboard = Result(await Send(HttpMethod.Get, "/api/Dashboard/summary"));
        Assert.Equal(3, dashboard["totalSwipes"]!.GetValue<int>());
        Assert.Equal(140m, Money(dashboard, "totalPartyProfit"));
        Assert.Equal(700m, Money(dashboard, "totalPendingPartyPayment"));

        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{mixedSummaryId}/mark-paid");

        Assert.True(Result(await Send(HttpMethod.Get, $"/api/CardInfo/{mixedBillable.Id}"))["isSettled"]!.GetValue<bool>());
        Assert.False(Result(await Send(HttpMethod.Get, $"/api/CardInfo/{mixedNonBillable.Id}"))["isSettled"]!.GetValue<bool>());

        var settledSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Mixed%20Party")))!;
        Assert.Equal(700m, Money(settledSummary, "totalAmount"));
        Assert.Equal(700m, Money(settledSummary, "paidAmount"));
        Assert.Equal(0m, Money(settledSummary, "pendingAmount"));

        mixedNonBillable.Remarks = "Still editable after party mark-paid";
        await Send(HttpMethod.Put, $"/api/CardInfo/{mixedNonBillable.Id}", mixedNonBillable);
        await Send(HttpMethod.Delete, $"/api/CardInfo/{mixedNonBillable.Id}");

        nonBillableOnly.limitUsed = true;
        await Send(HttpMethod.Put, $"/api/CardInfo/{nonBillableOnly.Id}", nonBillableOnly);
        var toggledOn = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=No%20Pay%20Party")))!;
        Assert.Equal(500m, Money(toggledOn, "pendingAmount"));

        nonBillableOnly.limitUsed = false;
        await Send(HttpMethod.Put, $"/api/CardInfo/{nonBillableOnly.Id}", nonBillableOnly);
        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=No%20Pay%20Party")));
    }

    [Fact]
    public async Task PartyDetailTransactionsAndHistory_IsolateExactParty_CountUniqueCards_AndTrackSettlementBatches()
    {
        // Two parties with overlapping prefix ("Ram" vs "Ramesh") to verify exact party isolation
        var ramCard1A = TestData.Card("Ram", amount: 1000m, profit: 100m, limitUsed: true);
        ramCard1A.CardNumber = "4111-0001";
        ramCard1A.CardName = "HDFC Regalia";
        ramCard1A.BankName = "HDFC";
        ramCard1A.Date = new DateTime(2026, 11, 10, 10, 0, 0, DateTimeKind.Utc);
        ramCard1A.Id = await Create("/api/CardInfo", ramCard1A);

        var ramCard1B = TestData.Card("Ram", amount: 500m, profit: 60m, limitUsed: true);
        ramCard1B.CardNumber = " 4111-0001 "; // same physical card with whitespace -> should deduplicate
        ramCard1B.CardName = "HDFC Regalia";
        ramCard1B.BankName = "HDFC";
        ramCard1B.Date = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc);
        ramCard1B.Id = await Create("/api/CardInfo", ramCard1B);

        var ramCard2NonLimit = TestData.Card("Ram", amount: 400m, profit: 50m, limitUsed: false);
        ramCard2NonLimit.CardNumber = "5222-0002";
        ramCard2NonLimit.CardName = "ICICI Coral";
        ramCard2NonLimit.BankName = "ICICI";
        ramCard2NonLimit.Date = new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Utc);
        ramCard2NonLimit.Id = await Create("/api/CardInfo", ramCard2NonLimit);

        var rameshCard = TestData.Card("Ramesh", amount: 900m, profit: 90m, limitUsed: true);
        rameshCard.CardNumber = "6333-0003";
        rameshCard.BankName = "SBI";
        rameshCard.Date = new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Utc);
        rameshCard.Id = await Create("/api/CardInfo", rameshCard);

        var ramSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Ram")))!;
        var ramId = ramSummary["id"]!.GetValue<int>();

        // Settle Batch #1 by admin (covers ramCard1A + ramCard1B)
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{ramId}/mark-paid");

        // Ensure distinct SettledAt timestamp for Batch #2
        await Task.Delay(25);
        var ramCard3Batch2 = TestData.Card("Ram", amount: 700m, profit: 90m, limitUsed: true);
        ramCard3Batch2.CardNumber = "7444-0004";
        ramCard3Batch2.CardName = "SBI SimplyClick";
        ramCard3Batch2.BankName = "SBI";
        ramCard3Batch2.Date = new DateTime(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);
        ramCard3Batch2.Id = await Create("/api/CardInfo", ramCard3Batch2);

        using var master = await AsRole("Master");
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{ramId}/mark-paid", client: master);

        // Add one more pending swipe so Ram has both paid and pending amounts
        var ramCard3Pending = TestData.Card("Ram", amount: 300m, profit: 30m, limitUsed: true);
        ramCard3Pending.CardNumber = "7444-0004";
        ramCard3Pending.CardName = "SBI SimplyClick";
        ramCard3Pending.BankName = "SBI";
        ramCard3Pending.Date = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);
        ramCard3Pending.Id = await Create("/api/CardInfo", ramCard3Pending);

        // 1. Click-on-party Detail: GET /api/PaymentInfo/{id}
        var detail = Result(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}"));
        Assert.Equal("Ram", detail["summary"]!["partyName"]!.GetValue<string>());
        Assert.Equal(3, detail["uniqueCardsCount"]!.GetValue<int>()); // 4111-0001, 5222-0002, 7444-0004
        Assert.Equal(5, detail["totalSwipes"]!.GetValue<int>()); // includes limitUsed=false
        Assert.Equal(4, detail["limitUsedSwipes"]!.GetValue<int>());
        Assert.Equal(1, detail["nonLimitUsedSwipes"]!.GetValue<int>());
        Assert.Equal(2900m, Money(detail, "totalAmount")); // 1000+500+400+700+300
        Assert.Equal(330m, Money(detail, "totalProfit")); // 100+60+50+90+30
        Assert.Equal(2200m, Money(detail, "paidAmount")); // 1000+500+700
        Assert.Equal(300m, Money(detail, "pendingAmount"));
        Assert.Equal(2, detail["settledBatchesCount"]!.GetValue<int>());
        // Overall profit = 330 (Ram) + 90 (Ramesh) = 420 -> Ram share = 78.57%
        Assert.Equal(78.57m, Money(detail, "profitSharePct"));
        var cards = detail["cards"]!.AsArray();
        Assert.Equal(3, cards.Count);
        Assert.Equal("4111-0001", cards[0]!["cardNumber"]!.GetValue<string>()); // highest profit: 160
        Assert.Equal(2, cards[0]!["swipeCount"]!.GetValue<int>());
        Assert.Equal(160m, Money(cards[0]!, "totalProfit"));
        Assert.Equal("7444-0004", cards[1]!["cardNumber"]!.GetValue<string>()); // second profit: 120
        Assert.Equal("5222-0002", cards[2]!["cardNumber"]!.GetValue<string>()); // third profit: 50

        // Detail with date filter (Nov 15 - Nov 30 -> only 7444-0004's 2 swipes)
        var rangedDetail = Result(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}?fromDate=2026-11-15&toDate=2026-11-30"));
        Assert.Equal(1, rangedDetail["uniqueCardsCount"]!.GetValue<int>());
        Assert.Equal(2, rangedDetail["totalSwipes"]!.GetValue<int>());
        Assert.Equal(120m, Money(rangedDetail, "totalProfit"));
        Assert.Equal(100m, Money(rangedDetail, "profitSharePct"));

        // 2. Click-on-party Transactions: GET /api/PaymentInfo/{id}/transactions
        var allRamTxns = Items(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}/transactions?pageSize=20"));
        Assert.Equal(5, allRamTxns.Count);
        Assert.All(allRamTxns, t => Assert.Equal("Ram", t!["partyName"]!.GetValue<string>())); // never leaks "Ramesh"
        // Default sort is date desc -> newest (Nov 25) first
        Assert.Equal(ramCard3Pending.Id, allRamTxns[0]!["id"]!.GetValue<int>());

        var filteredTxns = Items(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}/transactions?limitUsed=false&search=ICICI"));
        Assert.Single(filteredTxns);
        Assert.Equal(ramCard2NonLimit.Id, filteredTxns[0]!["id"]!.GetValue<int>());

        var pendingTxns = Items(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}/transactions?isSettled=false&limitUsed=true"));
        Assert.Single(pendingTxns);
        Assert.Equal(ramCard3Pending.Id, pendingTxns[0]!["id"]!.GetValue<int>());

        // 3. Click-on-party Payment History (derived from CardInfo.SettledAt): GET /api/PaymentInfo/{id}/history
        var history = Items(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}/history"));
        Assert.Equal(2, history.Count);
        // Latest batch first (Batch #2 settled by master)
        Assert.Equal(1, history[0]!["swipeCount"]!.GetValue<int>());
        Assert.Equal(700m, Money(history[0]!, "amountPaid"));
        Assert.Equal(90m, Money(history[0]!, "profitInBatch"));
        Assert.Equal("master", history[0]!["paidByUsername"]!.GetValue<string>());
        Assert.Single(history[0]!["cardInfoIds"]!.AsArray());
        // Earlier batch (Batch #1: 2 swipes on 1 unique card, paidByUsername null since derived without history table)
        Assert.Equal(2, history[1]!["swipeCount"]!.GetValue<int>());
        Assert.Equal(1, history[1]!["uniqueCardsCount"]!.GetValue<int>());
        Assert.Equal(1500m, Money(history[1]!, "amountPaid"));
        Assert.Equal(160m, Money(history[1]!, "profitInBatch"));
        Assert.Null(history[1]!["paidByUsername"]);
        Assert.Equal(2, history[1]!["cardInfoIds"]!.AsArray().Count);

        // History date filter by swipe date (dateField=date)
        var filteredHistory = Items(await Send(HttpMethod.Get, $"/api/PaymentInfo/{ramId}/history?dateField=date&fromDate=2026-11-18&toDate=2026-11-30"));
        Assert.Single(filteredHistory);
        Assert.Equal(700m, Money(filteredHistory[0]!, "amountPaid"));

        // 404 checks for missing party summary
        await Send(HttpMethod.Get, "/api/PaymentInfo/9999", status: HttpStatusCode.NotFound);
        await Send(HttpMethod.Get, "/api/PaymentInfo/9999/transactions", status: HttpStatusCode.NotFound);
        await Send(HttpMethod.Get, "/api/PaymentInfo/9999/history", status: HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task PartyAnalytics_RanksAllSwipesAcrossLimitUsedAndNonLimitUsed_AndSupportsFiltersAndSorting()
    {
        // Party A: highest profit (450), 2 unique cards, Paid
        var a1 = TestData.Card("Alpha Traders", amount: 2000m, profit: 300m, limitUsed: true);
        a1.CardNumber = "1111-1111";
        a1.BankName = "HDFC";
        a1.Date = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);
        await Create("/api/CardInfo", a1);

        var a2 = TestData.Card("Alpha Traders", amount: 1000m, profit: 150m, limitUsed: false);
        a2.CardNumber = "1111-2222";
        a2.BankName = "ICICI";
        a2.Date = new DateTime(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);
        await Create("/api/CardInfo", a2);

        var alphaSummaryId = Items(await Send(HttpMethod.Get, "/api/PaymentInfo?partyName=Alpha%20Traders"))[0]!["id"]!.GetValue<int>();
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{alphaSummaryId}/mark-paid");

        // Party B: second profit (350), ONLY limitUsed=false -> still included in analytics with PaymentInfoId=null & status="No Limit Used"
        var b1 = TestData.Card("Beta Cash Only", amount: 1500m, profit: 350m, limitUsed: false);
        b1.CardNumber = "2222-1111";
        b1.BankName = "Axis";
        b1.Date = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
        await Create("/api/CardInfo", b1);

        // Party C: third profit (200), 3 unique cards, Pending
        foreach (var (cardNo, amt, prof, day) in new[] { ("3333-1", 400m, 80m, 2), ("3333-2", 300m, 70m, 8), ("3333-3", 300m, 50m, 15) })
        {
            var c = TestData.Card("Gamma Cards", amount: amt, profit: prof, limitUsed: true);
            c.CardNumber = cardNo;
            c.BankName = "SBI";
            c.Date = new DateTime(2026, 12, day, 10, 0, 0, DateTimeKind.Utc);
            await Create("/api/CardInfo", c);
        }

        // Full analytics with topCount=2
        var analytics = Result(await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?topCount=2"));
        var overview = analytics["overview"]!;
        Assert.Equal(3, overview["totalParties"]!.GetValue<int>());
        Assert.Equal(6, overview["totalUniqueCards"]!.GetValue<int>());
        Assert.Equal(6, overview["totalSwipes"]!.GetValue<int>());
        Assert.Equal(5500m, Money(overview, "totalAmount"));
        Assert.Equal(1000m, Money(overview, "totalProfit"));
        Assert.Equal(2000m, Money(overview, "totalPaidAmount"));
        Assert.Equal(1000m, Money(overview, "totalPendingAmount"));

        var top = analytics["topParties"]!.AsArray();
        Assert.Equal(2, top.Count);
        Assert.Equal("Alpha Traders", top[0]!["partyName"]!.GetValue<string>());
        Assert.Equal(1, top[0]!["rank"]!.GetValue<int>());
        Assert.Equal(alphaSummaryId, top[0]!["paymentInfoId"]!.GetValue<int>());
        Assert.Equal(45m, Money(top[0]!, "profitSharePct"));
        Assert.Equal("Paid", top[0]!["paymentStatus"]!.GetValue<string>());

        Assert.Equal("Beta Cash Only", top[1]!["partyName"]!.GetValue<string>());
        Assert.Equal(2, top[1]!["rank"]!.GetValue<int>());
        Assert.Null(top[1]!["paymentInfoId"]);
        Assert.Equal("No Limit Used", top[1]!["paymentStatus"]!.GetValue<string>());
        Assert.Equal(35m, Money(top[1]!, "profitSharePct"));

        // Sort by uniqueCardsCount desc -> Gamma Cards (3 cards) comes first while keeping profit Rank = 3
        var byCards = Result(await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?sortBy=uniqueCardsCount&sortDir=desc"))["parties"]!["items"]!.AsArray();
        Assert.Equal("Gamma Cards", byCards[0]!["partyName"]!.GetValue<string>());
        Assert.Equal(3, byCards[0]!["uniqueCardsCount"]!.GetValue<int>());
        Assert.Equal(3, byCards[0]!["rank"]!.GetValue<int>());
        Assert.Equal("Pending", byCards[0]!["paymentStatus"]!.GetValue<string>());

        // Filter by status=NoLimitUsed and search preserves rank
        var noLimitOnly = Result(await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?status=NoLimitUsed"))["parties"]!["items"]!.AsArray();
        Assert.Single(noLimitOnly);
        Assert.Equal("Beta Cash Only", noLimitOnly[0]!["partyName"]!.GetValue<string>());
        Assert.Equal(2, noLimitOnly[0]!["rank"]!.GetValue<int>());

        // Date filter (Dec 10 - Dec 20 -> only Gamma Cards' Dec 15 swipe)
        var ranged = Result(await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?fromDate=2026-12-10&toDate=2026-12-20"));
        Assert.Equal(1, ranged["overview"]!["totalParties"]!.GetValue<int>());
        Assert.Equal(50m, Money(ranged["overview"]!, "totalProfit"));
        Assert.Single(ranged["topParties"]!.AsArray());
        Assert.Equal("Gamma Cards", ranged["topParties"]![0]!["partyName"]!.GetValue<string>());
        Assert.Equal(1, ranged["topParties"]![0]!["rank"]!.GetValue<int>());

        // Validation errors return 400
        await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?topCount=0", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?sortBy=unknown", status: HttpStatusCode.BadRequest);
        await Send(HttpMethod.Get, "/api/PaymentInfo/analytics?status=Invalid", status: HttpStatusCode.BadRequest);
    }
}
