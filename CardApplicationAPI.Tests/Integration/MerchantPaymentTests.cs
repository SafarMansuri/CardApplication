using CardApplicationAPI.Tests.Infrastructure;
using System.Net;

namespace CardApplicationAPI.Tests.Integration;

[Trait("Category", "Integration")]
public sealed class MerchantPaymentTests : ApiTestBase
{
    [Fact]
    public async Task MerchantAndPartySettlements_AreIndependentForBothPaymentRoutes()
    {
        var businessRouteCard = TestData.Card("Business Route Party", amount: 1000m);
        businessRouteCard.SwipeAmount = 5000m;
        businessRouteCard.Merchant = "Merchant One";
        businessRouteCard.MerchantPaymentRoute = "MerchantPaysBusiness";
        businessRouteCard.MerchantCommissionAmount = 50m;
        businessRouteCard.Id = await Create("/api/CardInfo", businessRouteCard);

        var directRouteCard = TestData.Card("Direct Route Party", amount: 2000m);
        directRouteCard.SwipeAmount = 5000m;
        directRouteCard.Merchant = "Merchant One";
        directRouteCard.MerchantPaymentRoute = "MerchantPaysPartyDirectly";
        directRouteCard.MerchantCommissionAmount = 75m;
        directRouteCard.Id = await Create("/api/CardInfo", directRouteCard);

        var summary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/MerchantPayment/summary")))!;
        Assert.Equal("Merchant One", summary["merchantName"]!.GetValue<string>());
        Assert.Equal(2, summary["swipeCount"]!.GetValue<int>());
        Assert.Equal(3000m, Money(summary, "totalAmountUsed"));
        Assert.Equal(125m, Money(summary, "totalCommission"));
        Assert.Equal(1050m, Money(summary, "businessRouteAmountDue"));
        Assert.Equal(75m, Money(summary, "directRouteCommissionDue"));
        Assert.Equal(1125m, Money(summary, "totalAmountDue"));
        Assert.Equal(1125m, Money(summary, "pendingAmount"));
        Assert.Equal("Pending", summary["paymentStatus"]!.GetValue<string>());

        var transactions = Items(await Send(HttpMethod.Get,
            "/api/MerchantPayment/transactions?merchantName=Merchant%20One"));
        Assert.Equal(2, transactions.Count);

        using (var regularUser = await AsRole("User"))
        {
            await Send(HttpMethod.Patch, "/api/MerchantPayment/mark-paid?merchantName=Merchant%20One",
                status: HttpStatusCode.Forbidden, client: regularUser);
            await Send(HttpMethod.Patch, $"/api/CardInfo/{directRouteCard.Id}/mark-party-paid-directly",
                status: HttpStatusCode.Forbidden, client: regularUser);
        }

        await Send(HttpMethod.Patch, "/api/MerchantPayment/mark-paid?merchantName=Merchant%20One");
        summary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/MerchantPayment/summary")))!;
        Assert.Equal(0m, Money(summary, "pendingAmount"));
        Assert.Equal(1125m, Money(summary, "paidAmount"));
        Assert.Equal(125m, Money(summary, "paidCommission"));
        Assert.Equal("Paid", summary["paymentStatus"]!.GetValue<string>());
        await Send(HttpMethod.Put, $"/api/CardInfo/{businessRouteCard.Id}", businessRouteCard,
            HttpStatusCode.Conflict);
        await Send(HttpMethod.Delete, $"/api/CardInfo/{businessRouteCard.Id}",
            status: HttpStatusCode.Conflict);

        var businessPartySummary = Assert.Single(Items(await Send(HttpMethod.Get,
            "/api/PaymentInfo?partyName=Business%20Route%20Party")))!;
        var businessPartySummaryId = businessPartySummary["id"]!.GetValue<int>();
        Assert.Equal(1000m, Money(businessPartySummary, "pendingAmount"));
        await Send(HttpMethod.Patch, $"/api/PaymentInfo/{businessPartySummaryId}/mark-paid");
        Assert.Single(Items(await Send(HttpMethod.Get,
            $"/api/PaymentInfo/{businessPartySummaryId}/history")));

        var directPartySummary = Assert.Single(Items(await Send(HttpMethod.Get,
            "/api/PaymentInfo?partyName=Direct%20Route%20Party")))!;
        var directPartySummaryId = directPartySummary["id"]!.GetValue<int>();
        Assert.Equal(2000m, Money(directPartySummary, "pendingAmount"));
        await Send(HttpMethod.Patch, $"/api/CardInfo/{directRouteCard.Id}/mark-party-paid-directly");

        var settledDirectCard = Result(await Send(HttpMethod.Get, $"/api/CardInfo/{directRouteCard.Id}"));
        Assert.True(settledDirectCard["isSettled"]!.GetValue<bool>());
        Assert.Null(settledDirectCard["settledAt"]);
        directPartySummary = Assert.Single(Items(await Send(HttpMethod.Get,
            "/api/PaymentInfo?partyName=Direct%20Route%20Party")))!;
        Assert.Equal(2000m, Money(directPartySummary, "paidAmount"));
        Assert.Equal(0m, Money(directPartySummary, "pendingAmount"));
        await Send(HttpMethod.Put, $"/api/CardInfo/{directRouteCard.Id}", directRouteCard,
            HttpStatusCode.Conflict);
        await Send(HttpMethod.Delete, $"/api/CardInfo/{directRouteCard.Id}",
            status: HttpStatusCode.Conflict);

        var directPartyHistory = Items(await Send(HttpMethod.Get,
            $"/api/PaymentInfo/{directPartySummaryId}/history"));
        Assert.Empty(directPartyHistory);

        var merchantSummary = Assert.Single(Items(await Send(HttpMethod.Get, "/api/MerchantPayment/summary")))!;
        Assert.Equal(0m, Money(merchantSummary, "pendingAmount"));
        Assert.Equal(1125m, Money(merchantSummary, "paidAmount"));
        await Send(HttpMethod.Patch, "/api/MerchantPayment/mark-paid?merchantName=Merchant%20One",
            status: HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task MerchantAccountFields_RequireCompleteValidSwipeAndCardLimit()
    {
        var card = TestData.Card(amount: 101m);
        card.SwipeAmount = 100m;
        card.Merchant = "Merchant Two";
        card.MerchantPaymentRoute = "MerchantPaysBusiness";
        card.MerchantCommissionAmount = 10m;
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);

        card.Deduction = 90m;
        card.MerchantCommissionAmount = null;
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);

        card.MerchantCommissionAmount = 10m;
        card.MerchantPaymentRoute = "UnknownRoute";
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);

        card.MerchantPaymentRoute = "MerchantPaysBusiness";
        card.Merchant = null;
        await Send(HttpMethod.Post, "/api/CardInfo", card, HttpStatusCode.BadRequest);

        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/CardInfo")));
    }

    [Fact]
    public async Task LegacyMerchantOnlyRows_AreNotIncludedInMerchantAccountSummaries()
    {
        var legacyCard = TestData.Card(amount: 100m);
        legacyCard.Merchant = "Legacy Merchant";
        await Create("/api/CardInfo", legacyCard);

        Assert.Empty(Items(await Send(HttpMethod.Get, "/api/MerchantPayment/summary")));
        await Send(HttpMethod.Get, "/api/MerchantPayment/transactions?merchantName=Legacy%20Merchant",
            status: HttpStatusCode.OK);
        await Send(HttpMethod.Patch, "/api/MerchantPayment/mark-paid?merchantName=Legacy%20Merchant",
            status: HttpStatusCode.NotFound);
    }
}
