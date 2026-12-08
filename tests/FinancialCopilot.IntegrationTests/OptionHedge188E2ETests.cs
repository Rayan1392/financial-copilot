using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 188 part B end to end (T8): <c>POST /api/v1/market/options/{underlying}/hedge-plan</c>, the log rule (no
/// request value in any log event), and the chat path with its credit rule. The seed is Feature 168's: شاراک at 1,489
/// with one put (طشارا1, strike 1,400, ask 20 for 30 contracts of 1,000 shares, 11 days to expiry).
/// </summary>
public sealed class OptionHedge188E2ETests : IClassFixture<OptionHedgeApiFactory>
{
    private readonly OptionHedgeApiFactory _factory;

    public OptionHedge188E2ETests(OptionHedgeApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task HedgePlan_ForTenThousandShares_BuysTenPuts_AndCoversTheWholeHolding()
    {
        var (status, body) = await OptionHedgeApi.PostAsync(_factory, "شاراک", new { holding = new { shares = 10_000 } });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(OptionHedgeAnalysis.CurrentVersion, body.GetProperty("version").GetInt32());
        Assert.Equal("شاراک", body.GetProperty("underlyingSymbol").GetString());
        Assert.Equal(1489m, body.GetProperty("underlyingPrice").GetDecimal());
        Assert.Equal("none", body.GetProperty("emptiness").GetString());
        var expiry = Assert.Single(body.GetProperty("expiries").EnumerateArray());
        var maximum = expiry.GetProperty("maximumProtection");
        Assert.Equal("optimal", maximum.GetProperty("status").GetString());
        var leg = Assert.Single(maximum.GetProperty("legs").EnumerateArray());
        Assert.Equal("طشارا1", leg.GetProperty("contractSymbol").GetString());
        // floor(10,000 / 1,000) = 10 contracts; never more than the holding (no over-hedge).
        Assert.Equal(10, leg.GetProperty("contracts").GetInt64());
        Assert.Equal(20, leg.GetProperty("priceRial").GetInt64());
        Assert.Equal(10_000, maximum.GetProperty("coveredShares").GetInt64());
        // Floor 1,400 below today's 1,489: the hedged holding still loses at least 89 a share plus the premium.
        var current = Assert.Single(maximum.GetProperty("outcomes").EnumerateArray(),
            outcome => outcome.GetProperty("baseline").GetString() == "current");
        Assert.Equal("loss", current.GetProperty("outcome").GetString());
        Assert.True(current.GetProperty("maxNetLossRial").GetDecimal() > 10_000m * 89m + 10m * 1000m * 20m);
        Assert.True(maximum.GetProperty("requiredBudgetRial").GetDecimal() >= 200_000m);
        // The contract table lists the put once, results before it.
        Assert.Contains(body.GetProperty("contracts").EnumerateArray(), row => row.GetProperty("contractSymbol").GetString() == "طشارا1");
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);
    }

    [Theory]
    [InlineData("{}", "holding.required")]
    [InlineData("{\"holding\":{\"shares\":10,\"amountRial\":10}}", "holding.shares_or_amount")]
    [InlineData("{\"holding\":{\"amountRial\":98765431}}", "holding.reading_required")]
    [InlineData("{\"holding\":{\"shares\":-5}}", "holding.out_of_range")]
    [InlineData("{\"holding\":{\"shares\":10},\"maxLoss\":{\"percent\":10,\"baseline\":\"entry\"}}", "maxLoss.entry_price_required")]
    public async Task InvalidBodies_AreRefusedWithAFieldCode_AndNeverEchoed(string json, string code)
    {
        var (status, raw) = await OptionHedgeApi.PostRawAsync(_factory, "شاراک", json);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains(code, raw);
        Assert.DoesNotContain("98765431", raw);
    }

    [Fact]
    public async Task AnUnderlyingWithoutOptions_Answers404()
    {
        var (status, _) = await OptionHedgeApi.PostAsync(_factory, "نمادناموجود", new { holding = new { shares = 10_000 } });
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task HedgePlan_IsPostOnly()
    {
        using var client = OptionHedgeApi.Client(_factory);
        using var response = await client.GetAsync("/api/v1/market/options/شاراک/hedge-plan?shares=10000");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    [Fact]
    public async Task NoRequestValue_AppearsInAnyLogEvent()
    {
        // Distinct values that no count, duration or id in the log could match by chance.
        const long shares = 123_457, entryPrice = 1_777, budget = 98_765_431, lossAmount = 4_321_987;
        var before = _factory.LogCapture.Messages.Count;

        var (status, _) = await OptionHedgeApi.PostAsync(_factory, "شاراک", new
        {
            holding = new { shares },
            entryPriceRial = entryPrice,
            budgetRial = budget,
            maxLoss = new { amountRial = lossAmount, baseline = "entry" }
        });

        Assert.Equal(HttpStatusCode.OK, status);
        var messages = _factory.LogCapture.Messages.Skip(before).ToArray();
        Assert.Contains(messages, message => message.Contains("Hedge plan computed", StringComparison.Ordinal));
        foreach (var value in new[] { shares, entryPrice, budget, lossAmount })
        {
            var plain = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var grouped = value.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            var leaked = messages.Where(message => message.Contains(plain, StringComparison.Ordinal) || message.Contains(grouped, StringComparison.Ordinal)).ToArray();
            Assert.True(leaked.Length == 0, string.Join(Environment.NewLine, leaked));
        }
    }

    [Fact]
    public async Task AHedgeQuestionWithItsHolding_IsAnswered_ForThreeCredits_AndReplayedFromHistory()
    {
        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, "۱۰ هزار سهم شاراک دارم؛ با اختیار فروش جلوی ضرر را بگیرم", key);

        Assert.True(root.GetProperty("optionAnalytics").ValueKind == JsonValueKind.Object, root.GetRawText());
        Assert.Equal("option_hedge", root.GetProperty("semanticCapabilityCode").GetString());
        var analytics = root.GetProperty("optionAnalytics");
        Assert.Equal(OptionAnalytics.CurrentVersion, analytics.GetProperty("version").GetInt32());
        Assert.Equal("Hedge", analytics.GetProperty("kind").GetString());
        var hedge = analytics.GetProperty("hedge");
        Assert.Equal(10_000, hedge.GetProperty("holding").GetProperty("shares").GetInt64());
        Assert.Contains("شاراک", ValuationGaugeChat.Text(root));

        // Change hedge-beta-launch: three credits per hedge answer with contracts.
        Assert.Equal(3m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var charge = Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Equal("OptionHedgeAnswered", charge.CompletionStatus);
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var conversationId = root.GetProperty("conversationId").GetGuid();
        var messages = (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("optionAnalytics");
        Assert.Equal(analytics.GetRawText(), replayed.GetRawText());
    }

    [Theory]
    [InlineData("پوشش ریسک شاراک")]
    [InlineData("پوشش ریسک سهام شاراک با اختیار فروش")] // the catalog question's text (change hedge-beta-launch)
    [InlineData("برای شاراک چه اختیار فروشی بخرم")] // owner, 2026-12-08
    [InlineData("پوشش ریسک نماد شاراک رو بررسی کن")] // owner, 2026-12-08
    public async Task AHedgeQuestionWithoutItsHolding_AsksForIt_ForFree(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.Equal("option_hedge", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        // The chat shows clarificationMessage first: it must be the hedge's own question, not the generic sentence.
        Assert.Contains("چند سهم شاراک دارید", root.GetProperty("clarificationMessage").GetString());
        Assert.Empty(_factory.Fake.ToolCalls);
    }

    [Fact] // owner, 2026-12-08: «پوشش ریسک» alone says how to ask, for free.
    public async Task AHedgeWordAlone_SaysHowToAsk_ForFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "پوشش ریسک");

        Assert.Equal("option_hedge", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Contains("پوشش ریسک ۲۰۰ هزار سهم وبملت", root.GetProperty("clarificationMessage").GetString());
    }

    [Fact]
    public async Task AvailabilityEndpoint_ShowsTheHedge()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);
        Assert.True(availability.GetProperty("optionHedge").GetBoolean());
    }
}

/// <summary>With <c>OptionAnalytics:HedgeEnabled</c> off, the route answers 503 and hedge questions keep today's route.</summary>
public sealed class OptionHedge188FlagOffE2ETests : IClassFixture<OptionAnalyticsApiFactory>
{
    private readonly OptionAnalyticsApiFactory _factory;

    public OptionHedge188FlagOffE2ETests(OptionAnalyticsApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task HedgePlan_IsTurnedOff()
    {
        var (status, _) = await OptionHedgeApi.PostAsync(_factory, "شاراک", new { holding = new { shares = 10_000 } });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
    }

    [Theory]
    [InlineData("پوشش ریسک شاراک")]
    [InlineData("۱۰ هزار سهم شاراک دارم؛ با اختیار فروش جلوی ضرر را بگیرم")]
    public async Task HedgeQuestions_KeepTodaysRoute(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.NotEqual("option_hedge", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(!root.TryGetProperty("optionAnalytics", out var payload) || payload.ValueKind == JsonValueKind.Null
            || payload.GetProperty("kind").GetString() != "Hedge");
    }

    [Fact]
    public async Task AvailabilityEndpoint_HidesTheHedge()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);
        Assert.False(availability.GetProperty("optionHedge").GetBoolean());
    }
}

/// <summary>Feature 170's analytics factory with the hedge switch on and a log capture.</summary>
public sealed class OptionHedgeApiFactory : OptionAnalyticsApiFactory
{
    public TahlilAppLogCaptureProvider LogCapture { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OptionAnalytics:HedgeEnabled", "true");
        // Program.cs routes ILogger<T> through Serilog without writeToProviders: send this host's loggers to the capture.
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory>(_ => LoggerFactory.Create(logging =>
                logging.SetMinimumLevel(LogLevel.Trace).AddProvider(LogCapture)));
        });
    }
}

internal static class OptionHedgeApi
{
    public static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        return client;
    }

    public static async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(WebApplicationFactory<Program> factory, string underlying, object body)
    {
        using var client = Client(factory);
        using var response = await client.PostAsJsonAsync(Path(underlying), body, CancellationToken.None);
        var raw = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return (response.StatusCode, raw.TrimStart().StartsWith('{') ? JsonDocument.Parse(raw).RootElement.Clone() : default);
    }

    public static async Task<(HttpStatusCode Status, string Raw)> PostRawAsync(WebApplicationFactory<Program> factory, string underlying, string json)
    {
        using var client = Client(factory);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Path(underlying), content, CancellationToken.None);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(CancellationToken.None));
    }

    private static string Path(string underlying) => $"/api/v1/market/options/{Uri.EscapeDataString(underlying)}/hedge-plan";
}
