using FinancialCopilot.Application.FinancialData.Options.Analytics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 171 end to end on the V2 path: a scenario question is routed by the dialogue gate, answered from stored
/// option data and stored daily prices, charged one credit only when a grid is produced, persisted and replayed.
/// No provider or model call is made on this path.
/// </summary>
public sealed class OptionScenario171E2ETests : IClassFixture<OptionScenarioApiFactory>
{
    private readonly OptionScenarioApiFactory _factory;

    public OptionScenario171E2ETests(OptionScenarioApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task AScenarioQuestion_IsAnsweredWithItsGrid_ForOneCredit_AndReplayedFromHistory()
    {
        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, "سود و زیان ضشارا2 در سررسید", key);

        Assert.Equal("option_scenario", root.GetProperty("semanticCapabilityCode").GetString());
        var analytics = root.GetProperty("optionAnalytics");
        Assert.Equal(OptionAnalytics.CurrentVersion, analytics.GetProperty("version").GetInt32());
        Assert.Equal("Scenario", analytics.GetProperty("kind").GetString());
        var scenario = analytics.GetProperty("scenario");
        Assert.Equal("ضشارا2", scenario.GetProperty("contractSymbol").GetString());
        Assert.Equal("long_call", scenario.GetProperty("position").GetString());
        // bid 170, ask 178: a buyer enters at the ask (change 171 D1), not at the mid 174.
        Assert.Equal(178m, scenario.GetProperty("entryPrice").GetDecimal());
        Assert.Equal("ask_fill", scenario.GetProperty("entryPriceSource").GetString());
        // 11 days to expiry: the default 14-day column is past expiry, so the offsets are 0, 7 and 11.
        Assert.Equal([0, 7, 11], scenario.GetProperty("dayOffsets").EnumerateArray().Select(item => item.GetInt32()));
        Assert.Equal(13, scenario.GetProperty("moves").GetArrayLength());
        Assert.Equal(13 * 3 * 3, scenario.GetProperty("nodes").GetArrayLength());
        // No trading state is stored for شاراک.
        Assert.Equal("band_unknown", scenario.GetProperty("daysToReachMissing").GetString());
        Assert.Single(scenario.GetProperty("breakEvens").EnumerateArray());
        // 178 × 1,000 × (1 + 0.00103 trading fee) at most
        Assert.Equal(-178_184m, scenario.GetProperty("minimum").GetProperty("profitLoss").GetDecimal());
        // Version 3 members.
        Assert.Equal("unknown", scenario.GetProperty("bandStatus").GetString());
        Assert.Equal("full_loss", scenario.GetProperty("threshold").GetProperty("outcome").GetString());
        Assert.Equal("total_paid", scenario.GetProperty("capital").GetProperty("basis").GetString());
        Assert.Equal(178_183m, scenario.GetProperty("capital").GetProperty("amount").GetDecimal());
        Assert.Equal("no_change", scenario.GetProperty("headline")[0].GetProperty("kind").GetString());
        Assert.Equal(3 * 3, scenario.GetProperty("curves").GetArrayLength());
        Assert.Equal(3, scenario.GetProperty("extremes").GetArrayLength());

        var text = ValuationGaugeChat.Text(root);
        Assert.StartsWith("اگر قیمت شاراک تا سررسید تغییر نکند (", text);
        Assert.Contains("سناریوی سود و زیان ضشارا2 (خرید اختیار خرید شاراک", text);
        Assert.Contains("دامنهٔ نوسان سهم پایه ثبت نشده است", text);
        Assert.DoesNotContain("نوسان مدل", text);

        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var charge = Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Equal("OptionScenarioAnswered", charge.CompletionStatus);
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var conversationId = root.GetProperty("conversationId").GetGuid();
        var messages = (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("optionAnalytics");
        Assert.Equal(analytics.GetRawText(), replayed.GetRawText());
    }

    [Fact]
    public async Task ThePositionEntryPriceAndChange_OfTheQuestion_AreUsed()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "۲ قرارداد ضشارا2 را با قیمت ۱۵۰ فروختم، اگر شاراک ۱۰٪ بالا برود چه می‌شود؟");

        Assert.Equal("option_scenario", root.GetProperty("semanticCapabilityCode").GetString());
        var scenario = root.GetProperty("optionAnalytics").GetProperty("scenario");
        Assert.Equal("short_call", scenario.GetProperty("position").GetString());
        Assert.Equal(2, scenario.GetProperty("quantity").GetInt32());
        Assert.Equal(150m, scenario.GetProperty("entryPrice").GetDecimal());
        Assert.Equal("user", scenario.GetProperty("entryPriceSource").GetString());
        Assert.Equal([0.1m], scenario.GetProperty("requestedMoves").EnumerateArray().Select(item => item.GetDecimal()));
    }

    [Fact]
    public async Task AFollowUp_KeepsTheContractAndThePosition()
    {
        var first = await Feature148Chat.AskAsync(_factory, "ضشارا2 را با قیمت ۱۶۰ فروختم، سود و زیان در سررسید");
        var conversationId = first.GetProperty("conversationId").GetGuid();
        Assert.Equal("option_scenario", first.GetProperty("semanticCapabilityCode").GetString());

        var followUp = await Feature148Chat.AskAsync(_factory, "اگر ۵ روز بگذرد؟", conversationId);

        Assert.Equal("option_scenario", followUp.GetProperty("semanticCapabilityCode").GetString());
        var scenario = followUp.GetProperty("optionAnalytics").GetProperty("scenario");
        Assert.Equal("ضشارا2", scenario.GetProperty("contractSymbol").GetString());
        Assert.Equal("short_call", scenario.GetProperty("position").GetString());
        Assert.Equal(160m, scenario.GetProperty("entryPrice").GetDecimal());
        Assert.Equal([5], scenario.GetProperty("requestedDays").EnumerateArray().Select(item => item.GetInt32()));
    }

    [Fact]
    public async Task AContractAnalysisTurn_CanBeFollowedByAScenario()
    {
        var first = await Feature148Chat.AskAsync(_factory, "تحلیل ضشارا1");
        Assert.Equal("option_contract_analysis", first.GetProperty("semanticCapabilityCode").GetString());

        var followUp = await Feature148Chat.AskAsync(_factory, "در سررسید؟", first.GetProperty("conversationId").GetGuid());

        Assert.Equal("option_scenario", followUp.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("ضشارا1", followUp.GetProperty("optionAnalytics").GetProperty("scenario").GetProperty("contractSymbol").GetString());
    }

    [Fact]
    public async Task AChangeOverTheCap_IsExplained_AndNotCharged()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "اگر شاراک ۸۰٪ بالا برود سود ضشارا2");

        Assert.Equal("option_scenario", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(!root.TryGetProperty("optionAnalytics", out var payload) || payload.ValueKind == JsonValueKind.Null);
        Assert.Contains("سناریو در این حدود محاسبه می‌شود", ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Theory]
    [InlineData("تحلیل ضشارا2", "option_contract_analysis")]
    [InlineData("نوسان شاراک", "option_volatility")]
    [InlineData("اختیار خرید ضشارا3", "option_comparison")]
    public async Task EarlierOptionQuestions_KeepTheirRoute(string question, string capability) =>
        Assert.Equal(capability, (await ValuationGaugeChat.AskAsync(_factory, question)).GetProperty("semanticCapabilityCode").GetString());

    [Fact]
    public async Task AvailabilityEndpoint_ReportsTheScenarioCapability() =>
        Assert.True((await ValuationGaugeChat.AvailabilityAsync(_factory)).GetProperty("optionScenario").GetBoolean());

    [Fact]
    public async Task ScenarioEndpoint_ReturnsTheSameGridAsTheAnswer()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "سود و زیان ضشارا2 در سررسید");
        var (status, body) = await OptionScenarioApi.PostAsync(_factory, new { contract = "ضشارا2" });

        Assert.Equal(HttpStatusCode.OK, status);
        var fromChat = answer.GetProperty("optionAnalytics").GetProperty("scenario");
        Assert.Equal(fromChat.GetProperty("nodes").GetRawText(), body.GetProperty("nodes").GetRawText());
        Assert.Equal(fromChat.GetProperty("breakEvens").GetRawText(), body.GetProperty("breakEvens").GetRawText());
    }

    [Fact]
    public async Task ScenarioEndpoint_TakesThePositionAndAxes()
    {
        var (status, body) = await OptionScenarioApi.PostAsync(_factory, new
        {
            contract = "ضشارا2", position = "covered_call", quantity = 3, entryPrice = 180m,
            moves = new[] { 0.12m }, targetPrices = new[] { 1600m }, days = new[] { 3 }, volatilityShifts = new[] { 20m }
        });

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("covered_call", body.GetProperty("position").GetString());
        Assert.Equal(1489m, body.GetProperty("shareEntryPrice").GetDecimal());
        Assert.Equal(3, body.GetProperty("quantity").GetInt32());
        Assert.Equal([0, 3, 11], body.GetProperty("dayOffsets").EnumerateArray().Select(item => item.GetInt32()));
        Assert.Contains(20m, body.GetProperty("volatilityShifts").EnumerateArray().Select(item => item.GetDecimal()));
        Assert.Equal(2, body.GetProperty("requestedMoves").GetArrayLength());
    }

    public static TheoryData<string, HttpStatusCode> BadRequests => new()
    {
        { """{}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","quantity":0}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","quantity":100001}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","entryPrice":0}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","position":"straddle"}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","moves":[0.9]}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا2","days":[1,2,3,4]}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"طشارا1","position":"covered_call"}""", HttpStatusCode.UnprocessableEntity },
        { """{"contract":"ضشارا99"}""", HttpStatusCode.NotFound }
    };

    [Theory]
    [MemberData(nameof(BadRequests))]
    public async Task ScenarioEndpoint_RejectsBadInputAndUnknownContracts(string json, HttpStatusCode expected) =>
        Assert.Equal(expected, (await OptionScenarioApi.PostJsonAsync(_factory, json)).Status);

    [Fact]
    public async Task ScenarioEndpoint_NamesTheRejectedAxis()
    {
        var (_, body) = await OptionScenarioApi.PostJsonAsync(_factory, """{"contract":"ضشارا2","moves":[0.9]}""");

        Assert.Equal("move_out_of_range", body.GetProperty("errors").GetProperty("axes")[0].GetString());
    }
}

/// <summary>With the scenario switch off, scenario questions keep today's routing and the endpoint answers 503.</summary>
public sealed class OptionScenario171FlagOffE2ETests : IClassFixture<OptionAnalyticsApiFactory>
{
    private readonly OptionAnalyticsApiFactory _factory;

    public OptionScenario171FlagOffE2ETests(OptionAnalyticsApiFactory factory)
    {
        _factory = factory;
        factory.EnsureAnalyticsSeeded();
        factory.ResetRecorders();
    }

    [Theory]
    [InlineData("سود و زیان ضشارا2 در سررسید")]
    [InlineData("اگر شاراک ۱۰٪ بالا برود ضشارا2 چقدر سود می‌دهد؟")]
    public async Task ScenarioQuestions_KeepTodaysRoute(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.NotEqual("option_scenario", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.False(root.TryGetProperty("optionAnalytics", out var payload) && payload.ValueKind == JsonValueKind.Object &&
                     payload.TryGetProperty("scenario", out var scenario) && scenario.ValueKind == JsonValueKind.Object);
    }

    [Fact]
    public async Task AvailabilityEndpoint_HidesTheScenarioCapability() =>
        Assert.False((await ValuationGaugeChat.AvailabilityAsync(_factory)).GetProperty("optionScenario").GetBoolean());

    [Fact]
    public async Task ScenarioEndpoint_IsTurnedOff() =>
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await OptionScenarioApi.PostAsync(_factory, new { contract = "ضشارا2" })).Status);
}

/// <summary>Feature 170's factory with Feature 171's switch on.</summary>
public sealed class OptionScenarioApiFactory : OptionAnalyticsApiFactory
{
    protected override bool ScenarioEnabled => true;
}

internal static class OptionScenarioApi
{
    private const string Path = "/api/v1/market/options/scenarios";

    public static async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(WebApplicationFactory<Program> factory, object request)
    {
        using var client = Client(factory);
        using var response = await client.PostAsJsonAsync(Path, request, CancellationToken.None);
        return await ReadAsync(response);
    }

    public static async Task<(HttpStatusCode Status, JsonElement Body)> PostJsonAsync(WebApplicationFactory<Program> factory, string json)
    {
        using var client = Client(factory);
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(Path, content, CancellationToken.None);
        return await ReadAsync(response);
    }

    private static HttpClient Client(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        return client;
    }

    private static async Task<(HttpStatusCode, JsonElement)> ReadAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return (response.StatusCode,
            body.Length > 0 && body.TrimStart().StartsWith('{') ? JsonDocument.Parse(body).RootElement.Clone() : default);
    }
}
