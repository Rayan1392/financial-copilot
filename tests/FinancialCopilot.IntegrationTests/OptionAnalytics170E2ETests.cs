using FinancialCopilot.Application.FinancialData.Options.Analytics;
using System.Net;
using System.Text.Json;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 170 end to end on the V2 path: a contract or volatility question is routed by the dialogue gate,
/// answered from stored option data and stored daily prices, charged one credit, persisted and replayed.
/// No provider or model call is made on this path.
/// </summary>
public sealed class OptionAnalytics170E2ETests : IClassFixture<OptionAnalyticsApiFactory>
{
    private readonly OptionAnalyticsApiFactory _factory;

    public OptionAnalytics170E2ETests(OptionAnalyticsApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task AContractQuestion_IsAnsweredWithItsFigures_ForOneCredit_AndReplayedFromHistory()
    {
        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, "تحلیل ضشارا2", key);

        Assert.Equal("option_contract_analysis", root.GetProperty("semanticCapabilityCode").GetString());
        var analytics = root.GetProperty("optionAnalytics");
        // Version 4 since Feature 172; older rows still read.
        Assert.Equal(OptionAnalytics.CurrentVersion, analytics.GetProperty("version").GetInt32());
        var contract = analytics.GetProperty("contract");
        Assert.Equal("ضشارا2", contract.GetProperty("contractSymbol").GetString());
        Assert.Equal("شاراک", contract.GetProperty("underlyingSymbol").GetString());
        Assert.Equal(1489m, contract.GetProperty("underlyingPrice").GetDecimal());
        // bid 170, ask 178 → mid 174, spread 4.6%
        var basis = contract.GetProperty("priceBasis");
        Assert.Equal("mid", basis.GetProperty("kind").GetString());
        Assert.Equal(174m, basis.GetProperty("price").GetDecimal());
        Assert.Equal(89m, contract.GetProperty("intrinsicValue").GetDecimal());
        Assert.Equal("in_the_money", contract.GetProperty("moneyness").GetString());
        Assert.True(contract.GetProperty("theoreticalValue").GetProperty("value").GetDecimal() > 89m);
        Assert.True(contract.GetProperty("impliedVolatility").GetProperty("value").GetDecimal() > 0m);
        Assert.Equal(90, contract.GetProperty("inputs").GetProperty("modelVolatilityWindow").GetInt32());
        Assert.Equal(0.415m, contract.GetProperty("inputs").GetProperty("riskFreeAnnualRate").GetDecimal());
        var delta = contract.GetProperty("greeks").GetProperty("perShare").GetProperty("delta").GetDecimal();
        Assert.InRange(delta, 0.5m, 1m);
        Assert.Contains("underlying_status_unknown", contract.GetProperty("flags").EnumerateArray().Select(flag => flag.GetString()));

        var text = ValuationGaugeChat.Text(root);
        Assert.StartsWith("تحلیل قرارداد ضشارا2 (اختیار خرید شاراک", text);
        Assert.Contains("ارزش نظری", text);

        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var charge = Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Equal("OptionContractAnalysisAnswered", charge.CompletionStatus);
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var conversationId = root.GetProperty("conversationId").GetGuid();
        var messages = (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("optionAnalytics");
        Assert.Equal(analytics.GetRawText(), replayed.GetRawText());
    }

    [Fact]
    public async Task TheQuantityOfTheQuestion_ScalesThePosition()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "تحلیل ضشارا2 برای ۳ قرارداد");

        var contract = root.GetProperty("optionAnalytics").GetProperty("contract");
        Assert.Equal(3, contract.GetProperty("quantity").GetInt32());
        // 174 × 1,000 shares × 3 contracts
        Assert.Equal(522_000m, contract.GetProperty("positionValue").GetProperty("value").GetDecimal());
    }

    [Fact]
    public async Task AVolatilityQuestion_IsAnsweredWithHistoricalAndAtTheMoneyVolatility_ForOneCredit()
    {
        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, "نوسان شاراک", key);

        Assert.Equal("option_volatility", root.GetProperty("semanticCapabilityCode").GetString());
        var volatility = root.GetProperty("optionAnalytics").GetProperty("volatility");
        Assert.Equal("شاراک", volatility.GetProperty("underlyingSymbol").GetString());
        var windows = volatility.GetProperty("historicalVolatility").EnumerateArray().ToArray();
        Assert.Equal([30, 60, 90], windows.Select(window => window.GetProperty("windowReturns").GetInt32()));
        Assert.All(windows, window => Assert.True(window.GetProperty("volatility").GetDecimal() > 0m));
        // Two expiries; the nearer one has a call and a put, the later one a call only.
        var atTheMoney = volatility.GetProperty("atTheMoney").EnumerateArray().ToArray();
        Assert.Equal(["ضشارا2", "طشارا1", "ضشارا3"], atTheMoney.Select(row => row.GetProperty("contractSymbol").GetString()));

        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var charge = Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Equal("OptionVolatilityAnswered", charge.CompletionStatus);
    }

    [Fact]
    public async Task AFollowUp_UsesTheContractOfTheActiveTask()
    {
        var first = await Feature148Chat.AskAsync(_factory, "تحلیل ضشارا1");
        var conversationId = first.GetProperty("conversationId").GetGuid();
        Assert.Equal("option_contract_analysis", first.GetProperty("semanticCapabilityCode").GetString());

        var followUp = await Feature148Chat.AskAsync(_factory, "دلتاش چقدره؟", conversationId);

        Assert.Equal("option_contract_analysis", followUp.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("ضشارا1", followUp.GetProperty("optionAnalytics").GetProperty("contract").GetProperty("contractSymbol").GetString());

        var volatility = await Feature148Chat.AskAsync(_factory, "نوسانش؟", conversationId);
        Assert.Equal("option_volatility", volatility.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("شاراک", volatility.GetProperty("optionAnalytics").GetProperty("volatility").GetProperty("underlyingSymbol").GetString());
    }

    [Fact]
    public async Task AnOptionComparisonTurn_CanBeFollowedByAContractFigure()
    {
        var first = await Feature148Chat.AskAsync(_factory, "اختیار خرید ضشارا3");
        Assert.Equal("option_comparison", first.GetProperty("semanticCapabilityCode").GetString());

        var followUp = await Feature148Chat.AskAsync(_factory, "یونانی‌هاش؟", first.GetProperty("conversationId").GetGuid());

        Assert.Equal("option_contract_analysis", followUp.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("ضشارا3", followUp.GetProperty("optionAnalytics").GetProperty("contract").GetProperty("contractSymbol").GetString());
    }

    [Fact]
    public async Task AnUnknownContract_KeepsTheExistingRoute_AndIsNotCharged()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "تحلیل ضشارا99");

        Assert.NotEqual("option_contract_analysis", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(!root.TryGetProperty("optionAnalytics", out var payload) || payload.ValueKind == JsonValueKind.Null);
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Theory]
    [InlineData("اختیار خرید شاراک", "option_comparison")]
    [InlineData("اختیار خرید ضشارا3", "option_comparison")]
    public async Task Feature168Questions_KeepTheirRoute(string question, string capability)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.Equal(capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(!root.TryGetProperty("optionAnalytics", out var payload) || payload.ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task AvailabilityEndpoint_ReportsBothCapabilities()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);
        Assert.True(availability.GetProperty("optionContractAnalysis").GetBoolean());
        Assert.True(availability.GetProperty("optionVolatility").GetBoolean());
    }

    [Fact]
    public async Task ContractAnalyticsEndpoint_ReturnsTheSameFiguresAsTheAnswer()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "تحلیل ضشارا2");
        var (status, body) = await OptionAnalyticsApi.GetAsync(_factory, "/api/v1/market/options/contracts/ضشارا2/analytics");

        Assert.Equal(HttpStatusCode.OK, status);
        var fromChat = answer.GetProperty("optionAnalytics").GetProperty("contract");
        Assert.Equal(fromChat.GetProperty("theoreticalValue").GetRawText(), body.GetProperty("theoreticalValue").GetRawText());
        Assert.Equal(fromChat.GetProperty("greeks").GetRawText(), body.GetProperty("greeks").GetRawText());
    }

    [Theory]
    [InlineData("/api/v1/market/options/contracts/ضشارا2/analytics?quantity=0", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/v1/market/options/contracts/ضشارا2/analytics?quantity=100001", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/v1/market/options/contracts/ضشارا99/analytics", HttpStatusCode.NotFound)]
    [InlineData("/api/v1/market/options/analytics", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/v1/market/options/analytics?underlying=شاراک&side=straddle", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/v1/market/options/analytics?underlying=فولاد", HttpStatusCode.NotFound)]
    [InlineData("/api/v1/market/options/volatility", HttpStatusCode.UnprocessableEntity)]
    [InlineData("/api/v1/market/options/volatility?underlying=فولاد", HttpStatusCode.NotFound)]
    public async Task Endpoints_RejectBadInputAndUnknownSymbols(string path, HttpStatusCode expected) =>
        Assert.Equal(expected, (await OptionAnalyticsApi.GetAsync(_factory, path)).Status);

    [Fact]
    public async Task ChainAnalyticsEndpoint_ListsTheNearestExpiryOfOneSide()
    {
        var (status, body) = await OptionAnalyticsApi.GetAsync(_factory, "/api/v1/market/options/analytics?underlying=شاراک&side=put");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Put", body.GetProperty("side").GetString());
        Assert.Equal(2, body.GetProperty("availableExpiryDates").GetArrayLength());
        Assert.Equal(["طشارا1"], body.GetProperty("rows").EnumerateArray().Select(row => row.GetProperty("contractSymbol").GetString()));
    }

    [Fact]
    public async Task VolatilityEndpoint_ReturnsTheWindows()
    {
        var (status, body) = await OptionAnalyticsApi.GetAsync(_factory, "/api/v1/market/options/volatility?underlying=شاراک");

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(3, body.GetProperty("historicalVolatility").GetArrayLength());
    }
}

/// <summary>With both switches off, analytics questions keep today's routing and the endpoints answer 503.</summary>
public sealed class OptionAnalytics170FlagOffE2ETests : IClassFixture<OptionAnswersApiFactory>
{
    private readonly OptionAnswersApiFactory _factory;

    public OptionAnalytics170FlagOffE2ETests(OptionAnswersApiFactory factory)
    {
        _factory = factory;
        factory.EnsureOptionsSeeded();
        factory.ResetRecorders();
    }

    [Theory]
    [InlineData("تحلیل ضشارا2")]
    [InlineData("نوسان شاراک")]
    public async Task AnalyticsQuestions_KeepTodaysRoute(string question)
    {
        // Today's route answers (and charges) by its own rules; only the new capabilities must stay out.
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        var capability = root.GetProperty("semanticCapabilityCode").GetString();
        Assert.NotEqual("option_contract_analysis", capability);
        Assert.NotEqual("option_volatility", capability);
        Assert.True(!root.TryGetProperty("optionAnalytics", out var payload) || payload.ValueKind == JsonValueKind.Null);
    }

    [Fact]
    public async Task AvailabilityEndpoint_HidesBothCapabilities()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);
        Assert.False(availability.GetProperty("optionContractAnalysis").GetBoolean());
        Assert.False(availability.GetProperty("optionVolatility").GetBoolean());
    }

    [Theory]
    [InlineData("/api/v1/market/options/contracts/ضشارا2/analytics")]
    [InlineData("/api/v1/market/options/analytics?underlying=شاراک")]
    [InlineData("/api/v1/market/options/volatility?underlying=شاراک")]
    public async Task Endpoints_AreTurnedOff(string path) =>
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await OptionAnalyticsApi.GetAsync(_factory, path)).Status);
}

/// <summary>Feature 168's option answers plus both Feature 170 switches, with 95 trading days of شاراک closes.</summary>
public class OptionAnalyticsApiFactory : OptionAnswersApiFactory
{
    private readonly object _historySeedLock = new();
    private bool _historySeeded;

    /// <summary>Feature 171's switch; off here, so Feature 170's tests run with today's scenario setting.</summary>
    protected virtual bool ScenarioEnabled => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // Read while services are composed, so they must be host settings.
        builder.UseSetting("OptionAnalytics:ContractAnalysisEnabled", "true");
        builder.UseSetting("OptionAnalytics:VolatilityEnabled", "true");
        builder.UseSetting("OptionAnalytics:ScenarioEnabled", ScenarioEnabled ? "true" : "false");
    }

    public void EnsureAnalyticsSeeded()
    {
        EnsureOptionsSeeded();
        if (_historySeeded) return;
        lock (_historySeedLock)
        {
            if (_historySeeded) return;
            using var scope = Services.CreateScope();
            OptionHistorySeed.Seed(scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>());
            _historySeeded = true;
        }

        ResetRecorders();
    }
}

/// <summary>95 trading days (Saturday to Wednesday) of شاراک closes before today, oscillating about 2% around 1,489.</summary>
internal static class OptionHistorySeed
{
    public static void Seed(FinancialIngestionDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(3.5)).DateTime);
        var instrumentId = db.TradingInstruments.Single(row => row.InstrumentCode == 910001).Id;

        var days = new List<DateOnly>();
        for (var day = today.AddDays(-1); days.Count < 95; day = day.AddDays(-1))
            if (day.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday))
                days.Add(day);
        days.Reverse();

        decimal? previous = null;
        for (var i = 0; i < days.Count; i++)
        {
            var close = Math.Round(1489m * (1m + 0.02m * (decimal)Math.Sin(i * 1.7)), 0);
            db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(), ProviderName = "TsetmcWebService", ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = instrumentId, TradingDate = days[i], ClosingPrice = close, LastTradedPrice = close,
                PriceChange = previous is null ? 0m : close - previous.Value, PriceYesterday = previous ?? close,
                SourceInsertedAt = now
            });
            previous = close;
        }

        db.SaveChanges();
    }
}

internal static class OptionAnalyticsApi
{
    public static async Task<(HttpStatusCode Status, JsonElement Body)> GetAsync(WebApplicationFactory<Program> factory, string path)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var response = await client.GetAsync(path, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return (response.StatusCode,
            body.Length > 0 && body.TrimStart().StartsWith('{') ? JsonDocument.Parse(body).RootElement.Clone() : default);
    }
}
