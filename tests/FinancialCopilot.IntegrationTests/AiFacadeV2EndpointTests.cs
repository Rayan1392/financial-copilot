using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.AI.ReportDiscussion;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Billing;
using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Domain.Financial.Entities;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

public sealed class V2CooldownDenialEndpointTests : IClassFixture<V2CooldownDenialApiFactory>
{
    private readonly V2CooldownDenialApiFactory _factory;

    public V2CooldownDenialEndpointTests(V2CooldownDenialApiFactory factory)
    {
        _factory = factory;
        factory.EnsureBillingSeeded();
    }

    [Fact]
    public async Task V2AiQuery_BillingCooldownDenial_ReturnsTyped402InsteadOfGeneric500()
    {
        var cooldownUntil = DateTimeOffset.UtcNow.AddDays(1);
        using var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICreditReservationService>();
            services.AddSingleton<ICreditReservationService>(new CooldownDenialReservationService(cooldownUntil));
        })).CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message = "P/E below 6" });
        var responseBody = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(responseBody);

        Assert.True(response.StatusCode == HttpStatusCode.PaymentRequired, $"{response.StatusCode}: {responseBody}");
        Assert.Equal("SUBSCRIPTION_COOLDOWN_ACTIVE", document.RootElement.GetProperty("code").GetString());
        Assert.Equal(cooldownUntil, document.RootElement.GetProperty("cooldownUntilUtc").GetDateTimeOffset());
        Assert.Equal(25m, document.RootElement.GetProperty("freePlanCredits").GetDecimal());
    }
}

public sealed class V2CooldownDenialApiFactory : AiFacadeApiFactory
{
    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
        }));
    }
}

// â”€â”€â”€ V2 Scanner tests â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

public sealed class V2ScannerEndpointTests : IClassFixture<V2ScannerApiFactory>
{
    private readonly V2ScannerApiFactory _factory;

    public V2ScannerEndpointTests(V2ScannerApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Fact]
    public async Task V2AiQuery_ScannerTool_ReturnsScannerTableWithMatchingSymbols()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Scanner", document.RootElement.GetProperty("intent").GetString());
        Assert.False(document.RootElement.GetProperty("clarificationRequired").GetBoolean());

        var table = document.RootElement.GetProperty("scannerTable");
        Assert.NotEqual(Guid.Empty, table.GetProperty("planId").GetGuid());

        var rows = table.GetProperty("rows").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        var symbols = rows.Select(r => r.GetProperty("symbolCode").GetString()!).ToHashSet();
        Assert.Contains("LIVE", symbols);
        Assert.Contains("FALLBACK", symbols);
    }

    [Fact]
    public async Task V2AiQuery_ScannerTool_ReturnsConversationId()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(Guid.Empty, document.RootElement.GetProperty("conversationId").GetGuid());
        Assert.True(document.RootElement.GetProperty("usage").GetProperty("creditsCharged").GetDecimal() >= 0);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

// â”€â”€â”€ V2 Symbol Lookup tests â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

public sealed class V2SymbolLookupEndpointTests : IClassFixture<V2SymbolLookupApiFactory>
{
    private readonly V2SymbolLookupApiFactory _factory;

    public V2SymbolLookupEndpointTests(V2SymbolLookupApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
        factory.Fake.Reset();
    }

    [Fact]
    public async Task V2AiQuery_LookupTool_ReturnsSymbolLookupTable()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "PE Ø­ÙØ§Ø±ÛŒ Ú†Ù‚Ø¯Ø± Ø§Ø³ØªØŸ" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SymbolLookup", document.RootElement.GetProperty("intent").GetString());
        Assert.False(document.RootElement.GetProperty("clarificationRequired").GetBoolean());

        var table = document.RootElement.GetProperty("symbolLookupTable");
        Assert.NotEqual(JsonValueKind.Null, table.ValueKind);
        Assert.NotEqual(Guid.Empty, table.GetProperty("planId").GetGuid());

        var rows = table.GetProperty("rows").EnumerateArray().ToList();
        Assert.Single(rows);
        Assert.Equal("HAF_TSE", rows[0].GetProperty("symbolCode").GetString());

        var confidence = document.RootElement.GetProperty("confidenceScore");
        Assert.True(confidence.GetProperty("score").GetDouble() >= 0.95);
        Assert.Equal("v1", confidence.GetProperty("policyVersion").GetString());
    }

    [Theory]
    [InlineData("آخرین قیمت کگل؟", "کگل", "2,110", "LatestDailyFallback")]
    [InlineData("آخرین قیمت کچاد؟", "کچاد", "26,350", "IntradayToday")]
    [InlineData("قیمت امروز کگل؟", "کگل", "2,110", "LatestDailyFallback")]
    [InlineData("قیمت پایانی کچاد؟", "کچاد", "26,350", "IntradayToday")]
    public async Task V2AiQuery_DirectPriceQuestion_UsesDirectSymbolLookupRoute(
        string message,
        string expectedSymbol,
        string expectedFormattedValue,
        string expectedSourceLabel)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal(expectedSymbol, row.GetProperty("symbolCode").GetString());
        var priceCell = row.GetProperty("cells").GetProperty("LATEST_PRICE");
        Assert.Equal(expectedFormattedValue, priceCell.GetProperty("formattedValue").GetString());
        Assert.NotEqual("Missing", priceCell.GetProperty("freshnessStatus").GetString());
        Assert.Equal(expectedSourceLabel, priceCell.GetProperty("sourceLabel").GetString());
        Assert.Equal(FormatJalaliDate(ParseTradingDate(priceCell.GetProperty("tradingDate").GetString()!)),
            priceCell.GetProperty("tradingDatePersian").GetString());
        Assert.Contains(expectedFormattedValue, root.GetProperty("textAnswer").GetString());
    }

    [Theory]
    [InlineData("تغییر قیمت کگل؟", "کگل", "+5.5%", "LatestDailyFallback")]
    [InlineData("درصد تغییر قیمت کگل؟", "کگل", "+5.5%", "LatestDailyFallback")]
    [InlineData("درصد تغییر روزانه کگل؟", "کگل", "+5.5%", "LatestDailyFallback")]
    public async Task V2AiQuery_DirectDailyChangeQuestion_UsesDirectSymbolLookupRoute(
        string message,
        string expectedSymbol,
        string expectedFormattedValue,
        string expectedSourceLabel)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal(expectedSymbol, row.GetProperty("symbolCode").GetString());
        var changeCell = row.GetProperty("cells").GetProperty("DAILY_CHANGE_PCT");
        Assert.Equal(expectedFormattedValue, changeCell.GetProperty("formattedValue").GetString());
        Assert.NotEqual("Missing", changeCell.GetProperty("freshnessStatus").GetString());
        Assert.Equal(expectedSourceLabel, changeCell.GetProperty("sourceLabel").GetString());
        Assert.Equal(FormatJalaliDate(ParseTradingDate(changeCell.GetProperty("tradingDate").GetString()!)),
            changeCell.GetProperty("tradingDatePersian").GetString());
        Assert.Contains(expectedFormattedValue, root.GetProperty("textAnswer").GetString());
    }

    [Fact]
    public async Task V2AiQuery_PeLookup_UsesQuoteFallbackContext()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "pe کگل؟" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var row = Assert.Single(document.RootElement.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal("4.12", row.GetProperty("cells").GetProperty("PE_TTM").GetProperty("formattedValue").GetString());

        var priceCell = row.GetProperty("cells").GetProperty("LATEST_PRICE");
        Assert.Equal("2,110", priceCell.GetProperty("formattedValue").GetString());
        Assert.Equal("LatestDailyFallback", priceCell.GetProperty("sourceLabel").GetString());

        var changeCell = row.GetProperty("cells").GetProperty("DAILY_CHANGE_PCT");
        Assert.Equal("+5.5%", changeCell.GetProperty("formattedValue").GetString());
        Assert.Equal("LatestDailyFallback", changeCell.GetProperty("sourceLabel").GetString());
    }

    [Fact]
    public async Task V2AiQuery_DirectYtdFollowup_UsesPreviousConversationSymbol()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var firstResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647 \u06a9\u0686\u0627\u062f\u061f" },
            CancellationToken.None);
        using var firstDocument = await ReadJsonAsync(firstResponse);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var conversationId = firstDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var followupResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0641\u0631\u0648\u0634 YTD \u0686\u0642\u062f\u0631 \u0628\u0648\u062f\u0647\u061f", conversationId },
            CancellationToken.None);
        using var followupDocument = await ReadJsonAsync(followupResponse);

        Assert.Equal(HttpStatusCode.OK, followupResponse.StatusCode);
        var root = followupDocument.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains("787,016,400", textAnswer);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        var cells = row.GetProperty("cells");
        Assert.Equal("787,016,400", cells.GetProperty("MONTHLY_SALES_YTD").GetProperty("formattedValue").GetString());
        Assert.True(root.GetProperty("confidenceScore").GetProperty("score").GetDouble() > 0);
    }

    [Fact]
    public async Task V2AiQuery_PendingYtdMetricThenCompanyName_UsesStructuredLookup()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var firstResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0641\u0631\u0648\u0634 YTD \u0686\u0642\u062f\u0631 \u0628\u0648\u062f\u0647\u061f" },
            CancellationToken.None);
        using var firstDocument = await ReadJsonAsync(firstResponse);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var conversationId = firstDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var followupResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0686\u0627\u062f\u0631\u0645\u0644\u0648", conversationId },
            CancellationToken.None);
        using var followupDocument = await ReadJsonAsync(followupResponse);

        Assert.Equal(HttpStatusCode.OK, followupResponse.StatusCode);
        var root = followupDocument.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains("787,016,400", textAnswer);
        Assert.DoesNotContain("415,830,370", textAnswer);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        var cells = row.GetProperty("cells");
        Assert.Equal("787,016,400", cells.GetProperty("MONTHLY_SALES_YTD").GetProperty("formattedValue").GetString());
        Assert.True(root.GetProperty("confidenceScore").GetProperty("score").GetDouble() > 0);
    }

    [Theory]
    [InlineData("\u067e\u06cc \u0628\u0647 \u0627\u06cc \u06af\u0644 \u06af\u0647\u0631", "\u06a9\u06af\u0644", "4.12")]
    [InlineData("\u067e\u06cc \u0628\u0647 \u0627\u06cc \u06af\u0644\u06af\u0647\u0631", "\u06a9\u06af\u0644", "4.12")]
    public async Task V2AiQuery_PeCompanyNameSpacingVariant_ResolvesToKgol(
        string message,
        string expectedSymbol,
        string expectedFormattedValue)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal(expectedSymbol, row.GetProperty("symbolCode").GetString());
        Assert.Equal(expectedFormattedValue, row.GetProperty("cells").GetProperty("PE_TTM").GetProperty("formattedValue").GetString());
    }

    [Fact]
    public async Task V2AiQuery_ExplicitPeFollowup_BypassesLegacyParserAndUsesSemanticFrame()
    {
        _factory.Fake.Reset();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var firstResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f" },
            CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

        var conversationId = (await ReadJsonAsync(firstResponse)).RootElement.GetProperty("conversationId").GetGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "pe \u06a9\u0686\u0627\u062f", conversationId },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_factory.Fake.LastParserUserMessage);
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var row = Assert.Single(document.RootElement.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal("\u06a9\u0686\u0627\u062f", row.GetProperty("symbolCode").GetString());
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }

    private static DateOnly ParseTradingDate(string value) => DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static string FormatJalaliDate(DateOnly date)
    {
        var calendar = new System.Globalization.PersianCalendar();
        var dateTime = date.ToDateTime(TimeOnly.MinValue);
        return $"{calendar.GetYear(dateTime):0000}/{calendar.GetMonth(dateTime):00}/{calendar.GetDayOfMonth(dateTime):00}";
    }
}

public sealed class V2MonthlySalesRoutingEndpointTests : IClassFixture<V2MonthlySalesRoutingApiFactory>
{
    private readonly V2MonthlySalesRoutingApiFactory _factory;

    public V2MonthlySalesRoutingEndpointTests(V2MonthlySalesRoutingApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Theory]
    [InlineData("\u0645\u062a\u0648\u0633\u0637 \u0641\u0631\u0648\u0634 12 \u0645\u0627\u0647\u0647 \u06a9\u0686\u0627\u062f \u0686\u0642\u062f\u0631 \u0628\u0648\u062f\u0647 \u0627\u0633\u062a", "AVG_12M_MONTHLY_SALES", "57,549,287")]
    [InlineData("\u0641\u0631\u0648\u0634 YTD \u06a9\u0686\u0627\u062f\u061f", "MONTHLY_SALES_YTD", "787,016,400")]
    [InlineData("\u0641\u0631\u0648\u0634 YTD \u062a\u0627 \u0645\u0627\u0647 \u0642\u0628\u0644 \u06a9\u0686\u0627\u062f\u061f", "MONTHLY_SALES_YTD_PREVIOUS_MONTH", "605,344,668")]
    public async Task V2AiQuery_DirectMonthlySalesCompanionMetric_UsesRequestedMetricInProse(
        string message,
        string expectedMetricCode,
        string expectedFormattedValue)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains(expectedFormattedValue, textAnswer);
        Assert.DoesNotContain("90,879,722", textAnswer);

        var table = root.GetProperty("symbolLookupTable");
        var row = Assert.Single(table.GetProperty("rows").EnumerateArray());
        var cells = row.GetProperty("cells");
        Assert.Equal(expectedFormattedValue, cells.GetProperty(expectedMetricCode).GetProperty("formattedValue").GetString());

        var columns = table.GetProperty("columns").EnumerateArray()
            .Select(c => c.GetProperty("identifier").GetString())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("LATEST_PRICE", columns);
        Assert.DoesNotContain("DAILY_CHANGE_PCT", columns);
        Assert.True(root.GetProperty("confidenceScore").GetProperty("score").GetDouble() > 0);
    }

    [Theory]
    [InlineData("\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f", "MONTHLY_SALES", "90,879,722")]
    [InlineData("\u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647 \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f", "MONTHLY_SALES", "90,879,722")]
    [InlineData("\u0645\u062a\u0648\u0633\u0637 \u0641\u0631\u0648\u0634 12 \u0645\u0627\u0647\u0647 \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f", "AVG_12M_MONTHLY_SALES", "57,549,287")]
    [InlineData("\u0641\u0631\u0648\u0634 YTD \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f", "MONTHLY_SALES_YTD", "787,016,400")]
    public async Task V2AiQuery_DirectMonthlySalesCompanyName_ResolvesThroughCompaniesTable(
        string message,
        string expectedMetricCode,
        string expectedFormattedValue)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal("\u06a9\u0686\u0627\u062f", row.GetProperty("symbolCode").GetString());
        Assert.Equal("\u0645\u0639\u062f\u0646\u06cc \u0648 \u0635\u0646\u0639\u062a\u06cc \u0686\u0627\u062f\u0631\u0645\u0644\u0648", row.GetProperty("companyName").GetString());
        Assert.Equal(
            expectedFormattedValue,
            row.GetProperty("cells").GetProperty(expectedMetricCode).GetProperty("formattedValue").GetString());

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains(expectedFormattedValue, textAnswer);
        Assert.DoesNotContain("Found metric data for 0 symbol(s). 1 unresolved.", textAnswer);
    }

    [Theory]
    [InlineData("\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u06af\u0644 \u06af\u0647\u0631\u061f")]
    [InlineData("\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u06af\u0644\u06af\u0647\u0631\u061f")]
    public async Task V2AiQuery_DirectMonthlySalesKgolCompanyName_ResolvesToKgol(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal("\u06a9\u06af\u0644", row.GetProperty("symbolCode").GetString());
        Assert.Equal("\u0645\u0639\u062f\u0646\u06cc \u0648 \u0635\u0646\u0639\u062a\u06cc \u06af\u0644 \u06af\u0647\u0631", row.GetProperty("companyName").GetString());
        Assert.Equal("61,234,567", row.GetProperty("cells").GetProperty("MONTHLY_SALES").GetProperty("formattedValue").GetString());
    }

    [Fact]
    public async Task V2AiQuery_DirectMonthlySalesCompanyName_MatchesDirectSymbolResult()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var symbolResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u06a9\u0686\u0627\u062f\u061f" },
            CancellationToken.None);
        using var symbolDocument = await ReadJsonAsync(symbolResponse);

        using var companyResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u0686\u0627\u062f\u0631\u0645\u0644\u0648\u061f" },
            CancellationToken.None);
        using var companyDocument = await ReadJsonAsync(companyResponse);

        var symbolRow = Assert.Single(symbolDocument.RootElement.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        var companyRow = Assert.Single(companyDocument.RootElement.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());

        Assert.Equal(
            symbolRow.GetProperty("cells").GetProperty("MONTHLY_SALES").GetProperty("formattedValue").GetString(),
            companyRow.GetProperty("cells").GetProperty("MONTHLY_SALES").GetProperty("formattedValue").GetString());
        Assert.Equal("\u06a9\u0686\u0627\u062f", companyRow.GetProperty("symbolCode").GetString());
    }

    [Fact]
    public async Task V2AiQuery_UnresolvedMonthlySalesQuery_ReturnsDeterministicPersianMessage()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0622\u062e\u0631\u06cc\u0646 \u0641\u0631\u0648\u0634 \u0646\u0627\u0645\u0648\u062c\u0648\u062f\u061f" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("symbolLookupTable").ValueKind);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        // Semantic route (bba705a7, 1b08986a / Feature 141): an unknown company is a ClarificationNeeded
        // entity_not_found turn answered with the company-catalog message.
        Assert.Equal("ClarificationNeeded", root.GetProperty("outcome").GetString());
        Assert.Equal("entity_not_found", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal("\u0646\u0645\u0627\u062f \u06cc\u0627 \u0634\u0631\u06a9\u062a \u062f\u0631\u062e\u0648\u0627\u0633\u062a\u200c\u0634\u062f\u0647 \u062f\u0631 \u0641\u0647\u0631\u0633\u062a \u0634\u0631\u06a9\u062a\u200c\u0647\u0627\u06cc \u0645\u0639\u062a\u0628\u0631 \u067e\u06cc\u062f\u0627 \u0646\u0634\u062f.", textAnswer);
        Assert.DoesNotContain("Found metric data for 0 symbol(s). 1 unresolved.", textAnswer);
        Assert.DoesNotContain("Clarification needed", textAnswer);
    }

    [Theory]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644", "\u06a9\u06af\u0644", "\u06af\u0646\u062f\u0644\u0647")]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u0622\u0647\u0646 \u0627\u0633\u0641\u0646\u062c\u06cc \u06a9\u0686\u0627\u062f", "\u06a9\u0686\u0627\u062f", "\u0622\u0647\u0646 \u0627\u0633\u0641\u0646\u062c\u06cc")]
    public async Task V2AiQuery_ExactProductTrendQueries_SelectTypedProductUseCase(
        string message, string expectedCompany, string expectedProduct)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyProductTrend", root.GetProperty("intent").GetString());
        Assert.Equal("product_sales_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var result = root.GetProperty("monthlyProductTrendResult");
        Assert.Equal("monthly_product_trend", result.GetProperty("resultDiscriminator").GetString());
        Assert.Equal("Resolved", result.GetProperty("resolutionState").GetString());
        Assert.Equal(expectedCompany, result.GetProperty("companySymbol").GetString());
        Assert.Equal(expectedProduct, result.GetProperty("productTitle").GetString());
        Assert.NotEmpty(result.GetProperty("points").EnumerateArray());
    }

    [Theory]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644 \u062f\u0631 12 \u0645\u0627\u0647\u0647 \u0627\u062e\u06cc\u0631 \u0686\u0637\u0648\u0631 \u0628\u0648\u062f\u0647\u061f")]
    [InlineData("\u062f\u0631 \u06f1\u06f2 \u0645\u0627\u0647 \u0627\u062e\u06cc\u0631 \u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644")]
    public async Task V2AiQuery_ExplicitDefaultProductTrendWindowMatchesImplicitDefault(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        async Task<JsonDocument> Query(string query)
        {
            using var response = await client.PostAsJsonAsync(
                "/api/ai/v1/query", new { message = query }, CancellationToken.None);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return await ReadJsonAsync(response);
        }

        using var baseline = await Query("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644");
        using var explicitWindow = await Query(message);

        var expectedRoot = baseline.RootElement;
        var actualRoot = explicitWindow.RootElement;
        Assert.Equal("MonthlyProductTrend", actualRoot.GetProperty("intent").GetString());
        Assert.Equal("product_sales_trend", actualRoot.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(expectedRoot.GetProperty("intent").GetString(), actualRoot.GetProperty("intent").GetString());
        Assert.Equal(expectedRoot.GetProperty("semanticCapabilityCode").GetString(), actualRoot.GetProperty("semanticCapabilityCode").GetString());

        var expected = expectedRoot.GetProperty("monthlyProductTrendResult");
        var actual = actualRoot.GetProperty("monthlyProductTrendResult");
        Assert.Equal(expected.GetProperty("resolutionState").GetString(), actual.GetProperty("resolutionState").GetString());
        Assert.Equal(expected.GetProperty("externalCompanyId").GetString(), actual.GetProperty("externalCompanyId").GetString());
        Assert.Equal(expected.GetProperty("companySymbol").GetString(), actual.GetProperty("companySymbol").GetString());
        Assert.Equal(expected.GetProperty("productKey").GetString(), actual.GetProperty("productKey").GetString());
        Assert.Equal(expected.GetProperty("productTitle").GetString(), actual.GetProperty("productTitle").GetString());
        Assert.Equal(expected.GetProperty("points").GetRawText(), actual.GetProperty("points").GetRawText());
        Assert.Equal(12, actual.GetProperty("points").GetArrayLength());
    }

    [Theory]
    [InlineData("روند فروش گندله کگل")]
    [InlineData("روند فروش گندله کگل در ۱۲ ماهه اخیر چطور بوده؟")]
    public async Task V2AiQuery_ProductTrend_ReturnsFeature138DeterministicCompanyContextActions(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyProductTrend", root.GetProperty("intent").GetString());
        var actions = root.GetProperty("suggestedActions").EnumerateArray().ToArray();
        Assert.Equal(
            ["product_revenue_mix", "monthly_activity_trend"],
            actions.Select(action => action.GetProperty("capabilityCode").GetString()));
        Assert.Equal(
            ["ترکیب فروش محصولات کگل", "روند فروش ماهانه کگل"],
            actions.Select(action => action.GetProperty("message").GetString()));
        Assert.All(actions, action => Assert.StartsWith("feature138:", action.GetProperty("id").GetString()));
    }

    [Theory]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644 \u062f\u0631 6 \u0645\u0627\u0647 \u0627\u062e\u06cc\u0631")]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644 \u062f\u0631 \u06f3 \u0645\u0627\u0647 \u0627\u062e\u06cc\u0631")]
    public async Task V2AiQuery_DifferentProductTrendWindowsReturnTypedClarification(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.True(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal("unsupported_time_window", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal("monthly_product_trend", root.GetProperty("monthlyProductTrendResult").GetProperty("resultDiscriminator").GetString());
        Assert.Equal("NotFound", root.GetProperty("monthlyProductTrendResult").GetProperty("resolutionState").GetString());
        Assert.Equal("unsupported_time_window", root.GetProperty("monthlyProductTrendResult").GetProperty("blockingReason").GetString());
    }

    [Theory]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06a9\u06af\u0644", "\u06a9\u06af\u0644")]
    [InlineData("\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647 \u06a9\u0686\u0627\u062f", "\u06a9\u0686\u0627\u062f")]
    public async Task V2AiQuery_ExactCompanyTrendQueries_DoNotEnterProductUseCase(
        string message, string expectedCompany)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyActivityTrend", root.GetProperty("intent").GetString());
        Assert.Equal("monthly_activity_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("monthlyProductTrendResult").ValueKind);
        Assert.Equal(expectedCompany, root.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
    }

    [Fact]
    public async Task V2AiQuery_ProductTrend_PersistsTypedResultForConversationReplay()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var billingOperationId = Guid.NewGuid();
        var usageBefore = _factory.ReadUsageEntries().Count;

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u06af\u0646\u062f\u0644\u0647 \u06a9\u06af\u0644", idempotencyKey = billingOperationId },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var conversationId = document.RootElement.GetProperty("conversationId").GetGuid();
        using var history = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages", CancellationToken.None);
        using var historyDocument = await ReadJsonAsync(history);
        var messages = historyDocument.RootElement.GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("monthlyProductTrendResult");

        Assert.Equal("monthly_product_trend", replayed.GetProperty("resultDiscriminator").GetString());
        Assert.Equal("Resolved", replayed.GetProperty("resolutionState").GetString());
        Assert.Equal("\u06af\u0646\u062f\u0644\u0647", replayed.GetProperty("productTitle").GetString());
        Assert.NotEmpty(replayed.GetProperty("points").EnumerateArray());

        var charge = Assert.Single(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge");
        Assert.Equal("AiQuery.MonthlySalesTrend", charge.OperationCode);
        Assert.Equal(2m, charge.CreditsCharged);
        Assert.Equal(usageBefore + 1, _factory.ReadUsageEntries().Count);
    }

    [Fact]
    public async Task V2AiQuery_ProductSalesValue_UsesCompanyScopedSemanticRoute()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0641\u0648\u0644\u0627\u062f \u0645\u062d\u0635\u0648\u0644\u0627\u062a \u06af\u0631\u0645\u0634 \u0686\u0642\u062f\u0631 \u0641\u0631\u0648\u062e\u062a\u0647\u061f" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("product_sales_value", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        var textAnswer = root.GetProperty("textAnswer").GetString()!;
        Assert.Contains("فروش", textAnswer);
        Assert.Contains("محصولات گرم", textAnswer);
        Assert.Contains("فولاد", textAnswer);
        // Commit 7c28937e (Feature 141) names the month: «در خرداد ۱۴۰۵», not «۱۴۰۵/۰۳».
        Assert.Contains("خرداد ۱۴۰۵", textAnswer);
        Assert.Contains("میلیارد تومان", textAnswer);
        Assert.DoesNotContain("Product sales", textAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("million rial", textAnswer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("250", textAnswer, StringComparison.Ordinal);
        Assert.DoesNotContain("product_revenue_mix", root.GetProperty("textAnswer").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
    }

    [Fact]
    public async Task V2AiQuery_ProductSalesTrend_UsesCompanyScopedSemanticRoute()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "\u0631\u0648\u0646\u062f \u0641\u0631\u0648\u0634 \u0645\u062d\u0635\u0648\u0644\u0627\u062a \u06af\u0631\u0645 \u0641\u0648\u0644\u0627\u062f\u061f" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("product_sales_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        var trend = root.GetProperty("monthlyProductTrendResult");
        Assert.Equal("Resolved", trend.GetProperty("resolutionState").GetString());
        Assert.Equal("\u0641\u0648\u0644\u0627\u062f", trend.GetProperty("companySymbol").GetString());
        Assert.Equal("\u0645\u062d\u0635\u0648\u0644\u0627\u062a \u06af\u0631\u0645", trend.GetProperty("productTitle").GetString());
        Assert.NotEmpty(trend.GetProperty("points").EnumerateArray());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
    }

    [Theory]
    [InlineData("\u0641\u0648\u0644\u0627\u062f \u0645\u062d\u0635\u0648\u0644\u0627\u062a \u0646\u0627\u0634\u0646\u0627\u062e\u062a\u0647 \u0686\u0642\u062f\u0631 \u0641\u0631\u0648\u062e\u062a\u0647\u061f")]
    [InlineData("\u0634\u0631\u06a9\u062a \u0646\u0627\u0634\u0646\u0627\u062e\u062a\u0647 \u0645\u062d\u0635\u0648\u0644\u0627\u062a \u06af\u0631\u0645 \u0686\u0642\u062f\u0631 \u0641\u0631\u0648\u062e\u062a\u0647\u061f")]
    public async Task V2AiQuery_UnknownProductOrCompany_DoesNotFallbackToCompanyWideMix(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("product_sales_value", root.GetProperty("semanticCapabilityCode").GetString());
        var outcome = root.GetProperty("outcome").GetString();
        Assert.Contains(outcome, new[] { "ClarificationNeeded", "DisambiguationNeeded", "NoData", "EntityNotFound" });
        Assert.DoesNotContain("product_revenue_mix", root.GetProperty("textAnswer").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class V2ShgolDirectPriceRegressionEndpointTests : IClassFixture<V2ShgolDirectPriceRegressionApiFactory>
{
    private readonly V2ShgolDirectPriceRegressionApiFactory _factory;

    public V2ShgolDirectPriceRegressionEndpointTests(V2ShgolDirectPriceRegressionApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
        factory.Fake.Reset();
    }

    [Fact]
    public async Task V2AiQuery_DirectPriceQuestion_Shgol_ShouldReturnLatestDailyFallbackQuote()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "آخرین قیمت شگل" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("SymbolLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var row = Assert.Single(root.GetProperty("symbolLookupTable").GetProperty("rows").EnumerateArray());
        Assert.Equal("شگل", row.GetProperty("symbolCode").GetString());
        Assert.Equal("گلتاش", row.GetProperty("companyName").GetString());

        var priceCell = row.GetProperty("cells").GetProperty("LATEST_PRICE");
        Assert.Equal("3,934", priceCell.GetProperty("formattedValue").GetString());
        Assert.Equal("PreviousTradingDay", priceCell.GetProperty("freshnessStatus").GetString());
        Assert.Equal("LatestDailyFallback", priceCell.GetProperty("sourceLabel").GetString());
        Assert.Equal(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2).ToString("yyyy-MM-dd"), priceCell.GetProperty("tradingDate").GetString());
        Assert.Equal(FormatJalaliDate(ParseTradingDate(priceCell.GetProperty("tradingDate").GetString()!)),
            priceCell.GetProperty("tradingDatePersian").GetString());

        var changeCell = row.GetProperty("cells").GetProperty("DAILY_CHANGE_PCT");
        Assert.Equal("+2.98%", changeCell.GetProperty("formattedValue").GetString());
        Assert.Equal("LatestDailyFallback", changeCell.GetProperty("sourceLabel").GetString());
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }

    private static DateOnly ParseTradingDate(string value) => DateOnly.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    private static string FormatJalaliDate(DateOnly date)
    {
        var calendar = new System.Globalization.PersianCalendar();
        var dateTime = date.ToDateTime(TimeOnly.MinValue);
        return $"{calendar.GetYear(dateTime):0000}/{calendar.GetMonth(dateTime):00}/{calendar.GetDayOfMonth(dateTime):00}";
    }
}

public class V2MonthlySalesRoutingApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-monthly-sales-routing-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();

    public V2MonthlySalesRoutingFakeAiModelClient Fake { get; } = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Fake);
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;
        lock (_seedLock)
        {
            if (_seeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedLookupData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedLookupData(FinancialIngestionDbContext db)
    {
        var now = DateTimeOffset.Parse("2026-06-10T08:00:00Z");
        // Feature 158: the V2 monthly path reads the company from the Noavaran current-API eligible universe.
        db.Companies.AddRange(
            NoavaranCompany("52000000-0000-0000-0000-000000000001", "معدنی و صنعتی چادرملو", "3", "کچاد", now),
            NoavaranCompany("52000000-0000-0000-0000-000000000002", "معدنی و صنعتی گل گهر", "5", "کگل", now),
            NoavaranCompany("52000000-0000-0000-0000-000000000003", "فولاد مبارکه ایران", "7", "فولاد", now));

        db.DerivedMetrics.AddRange(
            MonthlyMetric("MONTHLY_SALES", "monthly-sales-source-v1", 90_879_722_000_000m, now),
            MonthlyMetric("AVG_12M_MONTHLY_SALES", "avg-12m-monthly-sales-source-v1", 57_549_287_000_000m, now),
            MonthlyMetric("MONTHLY_SALES_YTD", "monthly-sales-ytd-source-v1", 787_016_400_000_000m, now),
            MonthlyMetric("MONTHLY_SALES_YTD_PREVIOUS_MONTH", "monthly-sales-ytd-previous-month-source-v1", 605_344_668_000_000m, now),
            MonthlyMetric("MONTHLY_SALES", "monthly-sales-source-v1", 61_234_567_000_000m, now, externalCompanyId: "5"),
            MonthlyMetric("AVG_12M_MONTHLY_SALES", "avg-12m-monthly-sales-source-v1", 48_765_432_000_000m, now, externalCompanyId: "5"),
            MonthlyMetric("MONTHLY_SALES_YTD", "monthly-sales-ytd-source-v1", 512_345_678_000_000m, now, externalCompanyId: "5"),
            MonthlyMetric("MONTHLY_SALES_YTD_PREVIOUS_MONTH", "monthly-sales-ytd-previous-month-source-v1", 430_123_456_000_000m, now, externalCompanyId: "5"));

        SeedProductTrendData(db, "3", "\u06a9\u0686\u0627\u062f", "\u0622\u0647\u0646 \u0627\u0633\u0641\u0646\u062c\u06cc", now);
        SeedProductTrendData(db, "5", "\u06a9\u06af\u0644", "\u06af\u0646\u062f\u0644\u0647", now);
        SeedProductTrendData(db, "7", "\u0641\u0648\u0644\u0627\u062f", "\u0645\u062d\u0635\u0648\u0644\u0627\u062a \u06af\u0631\u0645", now);
    }

    private static NormalizedCompanyRow NoavaranCompany(string id, string name, string externalCompanyId, string symbol, DateTimeOffset now) =>
        new()
        {
            Id = Guid.Parse(id),
            Name = name,
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = externalCompanyId,
            Ticker = symbol,
            CompanySymbol = symbol,
            TseSymbol = symbol,
            MarketId = FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi.NoavaranCompanyScope.BourseMarketId,
            PrecedencyRight = 0,
            LastSynchronizedAt = now
        };

    private static void SeedProductTrendData(
        FinancialIngestionDbContext db,
        string externalCompanyId,
        string symbol,
        string productTitle,
        DateTimeOffset now)
    {
        var calendar = new System.Globalization.PersianCalendar();
        var start = DateOnly.FromDateTime(calendar.ToDateTime(1405, 3, 1, 0, 0, 0, 0));
        var end = DateOnly.FromDateTime(calendar.ToDateTime(1405, 3, 31, 0, 0, 0, 0));
        var reportId = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = reportId,
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = externalCompanyId,
            ExternalReportId = $"feature136-{externalCompanyId}",
            ReportType = "ProductSales",
            OutputType = 0,
            PeriodStart = start,
            PeriodEnd = end,
            LogicalReportKey = $"feature136-{externalCompanyId}-1405-03",
            RevisionFingerprint = $"feature136-{externalCompanyId}-revision-1",
            SourcePayloadChecksum = $"feature136-{externalCompanyId}-checksum",
            LastSynchronizedAt = now,
            IsAccepted = true,
            RevisionStatus = "Accepted"
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(),
            MonthlyReportId = reportId,
            ProductCode = $"PRODUCT:NATURAL:period-{externalCompanyId}",
            ProviderProductCode = null,
            ProviderProductId = null,
            Title = productTitle,
            Unit = "ton",
            SalesQuantity = 100m,
            SalesAmount = 250m,
            SourceRowKey = $"feature136-row-{externalCompanyId}",
            SourceRowFingerprint = $"feature136-fingerprint-{externalCompanyId}",
            SourcePayloadChecksum = $"feature136-{externalCompanyId}-checksum"
        });

        db.CompanyMonthlyActivityTrendSnapshots.Add(new CompanyMonthlyActivityTrendSnapshotRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = externalCompanyId,
            CompanySymbol = symbol,
            CompanyName = symbol,
            ReportYear = 1405,
            ReportMonth = 3,
            FiscalYear = 1405,
            FiscalMonthIndex = 3,
            FiscalMonthNameFa = "\u062e\u0631\u062f\u0627\u062f",
            MonthlySalesAmount = 250m,
            Average12MonthSalesAmount = 250m,
            Average12MonthPeriodCount = 1,
            YtdSalesAmount = 250m,
            SourceProviderName = "NoavaranCurrentApi",
            IsComparablePreviousYearAvailable = false,
            IsAverage12MonthComplete = false,
            DataCompletenessScore = 1m,
            CalculatedAtUtc = now
        });
    }

    private static DerivedMetricRow MonthlyMetric(
        string metricCode,
        string policyVersion,
        decimal value,
        DateTimeOffset now,
        string externalCompanyId = "3") =>
        new()
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = externalCompanyId,
            MetricCode = metricCode,
            MetricVersion = "v1",
            CalculationPolicyVersion = policyVersion,
            PeriodType = "Monthly",
            PeriodStart = new DateOnly(2026, 5, 1),
            PeriodEnd = new DateOnly(2026, 5, 31),
            Value = value,
            Unit = "Amount",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[{\"source\":\"CyclicalWaves\"}]",
            DependencyEvidenceJson = "[]"
        };
}

public sealed class Feature128CanaryEndpointTests : IClassFixture<V2Feature128CanaryApiFactory>
{
    private readonly V2Feature128CanaryApiFactory _factory;

    public Feature128CanaryEndpointTests(V2Feature128CanaryApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Theory]
    [InlineData("فولاد محصولات گرمش چقدر فروخته؟", "product_sales_value")]
    [InlineData("روند فروش محصولات گرم فولاد؟", "product_sales_trend")]
    public async Task Feature128_Canary_ExecutesTheResolvedFrameWithoutLegacyReparse(
        string message,
        string expectedCapability)
    {
        _factory.ExecutorProbe.Reset();
        _factory.DiagnosticSink.Reset();
        var usageEntriesBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadUsageReservationCount();

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "Authorization", $"Bearer {_factory.CreateWebAppToken(includeTenant: true)}");

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal(expectedCapability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
        Assert.DoesNotContain("نام نماد یا شرکت", root.GetProperty("textAnswer").GetString());

        var invocation = _factory.ExecutorProbe.LastInvocation
            ?? throw new Xunit.Sdk.XunitException("No governed product-sales executor invocation was observed.");
        Assert.Equal(expectedCapability, invocation.CapabilityCode);
        var companySlot = invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol);
        var productSlot = invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.Product);
        Assert.Equal(QuerySlotValidationState.Valid, companySlot.ValidationState);
        Assert.Equal(QuerySlotValidationState.Valid, productSlot.ValidationState);
        Assert.Equal("فولاد", companySlot.Value);
        Assert.Equal("محصولات گرم", productSlot.Value);
        Assert.NotNull(companySlot.CanonicalEntity);
        Assert.NotNull(productSlot.CanonicalProduct);

        var diagnostic = _factory.DiagnosticSink.LastDiagnostic
            ?? throw new Xunit.Sdk.XunitException("No Feature 128 routing diagnostic was recorded.");
        Assert.Equal(expectedCapability, diagnostic.FinalFrameCapability);
        Assert.Equal("Resolved", diagnostic.FinalFrameCompanyState);
        Assert.Equal("Resolved", diagnostic.FinalFrameProductState);
        Assert.Equal(expectedCapability, diagnostic.ExecutorCapability);
        Assert.Equal("فولاد", diagnostic.ExecutorCompany);
        Assert.Equal("محصولات گرم", diagnostic.ExecutorProduct);
        Assert.Equal(companySlot.CanonicalEntity!.CanonicalId, diagnostic.FinalFrameCompanyId);
        Assert.Equal(productSlot.CanonicalProduct!.ProductKey, diagnostic.FinalFrameProductKey);
        Assert.Equal(diagnostic.FinalFrameCompanyId, diagnostic.ExecutorCompanyId);
        Assert.Equal(diagnostic.FinalFrameProductKey, diagnostic.ExecutorProductKey);

        var usageEntries = _factory.ReadUsageEntries();
        Assert.Equal(usageEntriesBefore + 1, usageEntries.Count);
        Assert.Equal("Completed", usageEntries.OrderBy(item => item.OccurredAt).Last().CompletionStatus);
        var reservations = _factory.ReadBillingReservations();
        Assert.Equal(reservationsBefore + 1, reservations.Count);
        Assert.Equal("Committed", reservations.OrderBy(item => item.ExpiresAt).Last().Status);

        if (expectedCapability == "product_sales_value")
        {
            Assert.Contains("محصولات گرم", root.GetProperty("textAnswer").GetString());
            Assert.DoesNotContain("بیش از یک محصول", root.GetProperty("textAnswer").GetString());
        }
        else
        {
            var trend = root.GetProperty("monthlyProductTrendResult");
            Assert.Equal("Resolved", trend.GetProperty("resolutionState").GetString());
            Assert.Equal("فولاد", trend.GetProperty("companySymbol").GetString());
            Assert.Equal("محصولات گرم", trend.GetProperty("productTitle").GetString());
        }
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public class V2Feature128CanaryApiFactory : V2MonthlySalesRoutingApiFactory
{
    public Feature128ExecutorProbe ExecutorProbe { get; } = new();
    public Feature128DiagnosticSink DiagnosticSink { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Test-only override: production remains at the configured 10%.
                ["SemanticRouting:CanaryPercentage"] = "100"
            }));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISemanticCapabilityExecutionObserver>();
            services.AddSingleton<ISemanticCapabilityExecutionObserver>(ExecutorProbe);
            services.RemoveAll<ISemanticRoutingDiagnosticSink>();
            services.AddSingleton<ISemanticRoutingDiagnosticSink>(DiagnosticSink);
        });
    }

    public int ReadUsageReservationCount()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider
            .GetRequiredService<FinancialCopilot.Infrastructure.Billing.Persistence.BillingDbContext>();
        return db.UsageReservations.Count();
    }
}

public sealed class Feature128ShadowLegacyEndpointTests : IClassFixture<V2Feature128ShadowApiFactory>
{
    private readonly V2Feature128ShadowApiFactory _factory;

    public Feature128ShadowLegacyEndpointTests(V2Feature128ShadowApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Fact]
    public async Task Feature128_Shadow_ExecutesProductTrendWithCanonicalIdentity()
    {
        _factory.ExecutorProbe.Reset();
        _factory.DiagnosticSink.Reset();
        var usageBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadUsageReservationCount();

        using (var scope = _factory.Services.CreateScope())
        {
            var trendUseCase = scope.ServiceProvider.GetRequiredService<IMonthlyProductTrendQueryUseCase>();
            var titleOnlyResult = await trendUseCase.ExecuteAsync(new MonthlyProductTrendQuery("فولاد", "محصولات گرم"));
            Assert.Equal(MonthlyProductTrendResolutionState.Ambiguous, titleOnlyResult.ResolutionState);
            Assert.Equal(2, titleOnlyResult.Candidates.Count);
            Assert.Equal(2, titleOnlyResult.Candidates.Select(candidate => candidate.ProductKey).Distinct().Count());
            Assert.Contains(titleOnlyResult.Candidates, candidate => candidate.Unit == "ton");
            Assert.Contains(titleOnlyResult.Candidates, candidate => candidate.Unit == "هزار تن");
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "Authorization", $"Bearer {_factory.CreateWebAppToken(includeTenant: true)}");
        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "روند فروش محصولات گرم فولاد؟" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        var root = document.RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.DoesNotContain("بیش از یک محصول", root.GetProperty("textAnswer").GetString());
        Assert.Equal("Resolved", root.GetProperty("monthlyProductTrendResult").GetProperty("resolutionState").GetString());

        var invocation = _factory.ExecutorProbe.LastInvocation
            ?? throw new Xunit.Sdk.XunitException("No legacy product executor invocation was observed.");
        Assert.Equal("product_sales_trend", invocation.CapabilityCode);
        AssertCanonicalProductFrame(invocation.Frame);
        Assert.Equal(invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.Product).CanonicalProduct!.ProductKey,
            root.GetProperty("monthlyProductTrendResult").GetProperty("productKey").GetString());

        var diagnostic = _factory.DiagnosticSink.LastDiagnostic
            ?? throw new Xunit.Sdk.XunitException("No legacy routing diagnostic was recorded.");
        Assert.Equal(SemanticRoutingMode.Shadow, diagnostic.RolloutMode);
        Assert.Equal("product_sales_trend", diagnostic.LegacyCapability);
        Assert.Equal("product_sales_trend", diagnostic.ActualExecutedCapability);
        // Since Feature 141 (1b08986a) every rollout mode except Legacy/Rollback executes the semantic frame;
        // Shadow and canary only add the legacy comparison.
        Assert.Equal("Semantic", diagnostic.ExecutionSource);
        Assert.Equal("product_sales_trend", diagnostic.ExecutorCapability);
        Assert.Equal("فولاد", diagnostic.ExecutorCompany);
        Assert.Equal("محصولات گرم", diagnostic.ExecutorProduct);
        Assert.Equal(invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol).CanonicalEntity!.CanonicalId, diagnostic.ExecutorCompanyId);
        Assert.Equal(invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.Product).CanonicalProduct!.ProductKey, diagnostic.ExecutorProductKey);

        Assert.Equal(usageBefore + 1, _factory.ReadUsageEntries().Count);
        var reservations = _factory.ReadBillingReservations();
        Assert.Equal(reservationsBefore + 1, reservations.Count);
        Assert.Equal("Committed", reservations.OrderBy(item => item.ExpiresAt).Last().Status);
    }

    [Fact]
    public async Task Feature128_Shadow_KeepsWorkingProductSalesValueCanonicalHandoff()
    {
        _factory.ExecutorProbe.Reset();
        _factory.DiagnosticSink.Reset();

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "Authorization", $"Bearer {_factory.CreateWebAppToken(includeTenant: true)}");
        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message = "فولاد محصولات گرمش چقدر فروخته؟" }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        var root = document.RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("۰٫۰۲۵ میلیارد تومان", root.GetProperty("textAnswer").GetString());
        var invocation = Assert.IsType<Feature128ExecutorInvocation>(_factory.ExecutorProbe.LastInvocation);
        Assert.Equal("product_sales_value", invocation.CapabilityCode);
        AssertCanonicalProductFrame(invocation.Frame);
        var diagnostic = Assert.IsType<SemanticRoutingDiagnostic>(_factory.DiagnosticSink.LastDiagnostic);
        Assert.Equal(SemanticRoutingMode.Shadow, diagnostic.RolloutMode);
        // Since Feature 141 (1b08986a) every rollout mode except Legacy/Rollback executes the semantic frame;
        // Shadow and canary only add the legacy comparison.
        Assert.Equal("Semantic", diagnostic.ExecutionSource);
        Assert.Equal(invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol).CanonicalEntity!.CanonicalId,
            diagnostic.ExecutorCompanyId);
        Assert.Equal(invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.Product).CanonicalProduct!.ProductKey,
            diagnostic.ExecutorProductKey);
    }

    private static void AssertCanonicalProductFrame(ValidatedQueryFrame frame)
    {
        var company = frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol);
        var product = frame.Slots.Single(slot => slot.Type == QuerySlotType.Product);
        Assert.Equal(QuerySlotValidationState.Valid, company.ValidationState);
        Assert.Equal(QuerySlotValidationState.Valid, product.ValidationState);
        Assert.Equal("فولاد", company.Value);
        Assert.Equal("محصولات گرم", product.Value);
        Assert.NotNull(company.CanonicalEntity);
        Assert.NotNull(product.CanonicalProduct);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class Feature128TimeoutFallbackEndpointTests : IClassFixture<V2Feature128TimeoutApiFactory>
{
    private readonly V2Feature128TimeoutApiFactory _factory;

    public Feature128TimeoutFallbackEndpointTests(V2Feature128TimeoutApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Fact]
    public async Task Feature128_CanarySemanticTimeout_FallsBackToLegacyProductValue()
    {
        _factory.ExecutorProbe.Reset();
        _factory.DiagnosticSink.Reset();
        var usageBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadUsageReservationCount();

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation(
            "Authorization", $"Bearer {_factory.CreateWebAppToken(includeTenant: true)}");
        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "فولاد محصولات گرمش چقدر فروخته؟" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        var root = document.RootElement;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Contains("محصولات گرم", root.GetProperty("textAnswer").GetString());
        Assert.DoesNotContain("بیش از یک محصول", root.GetProperty("textAnswer").GetString());
        Assert.DoesNotContain("نام نماد یا شرکت", root.GetProperty("textAnswer").GetString());

        var invocation = _factory.ExecutorProbe.LastInvocation
            ?? throw new Xunit.Sdk.XunitException("No timeout-fallback product executor invocation was observed.");
        Assert.Equal("product_sales_value", invocation.CapabilityCode);
        Assert.Equal(QuerySlotValidationState.Valid, invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.CompanyOrSymbol).ValidationState);
        Assert.Equal(QuerySlotValidationState.Valid, invocation.Frame.Slots.Single(slot => slot.Type == QuerySlotType.Product).ValidationState);

        var diagnostic = _factory.DiagnosticSink.LastDiagnostic
            ?? throw new Xunit.Sdk.XunitException("No timeout-fallback routing diagnostic was recorded.");
        Assert.Equal("product_sales_value", diagnostic.ActualExecutedCapability);
        // Since Feature 141 (1b08986a) every rollout mode except Legacy/Rollback executes the semantic frame;
        // Shadow and canary only add the legacy comparison.
        Assert.Equal("Semantic", diagnostic.ExecutionSource);
        Assert.Equal("Timeout", diagnostic.SemanticStatus);
        Assert.Equal("product_sales_value", diagnostic.ExecutorCapability);
        Assert.NotNull(diagnostic.ExecutorCompanyId);
        Assert.NotNull(diagnostic.ExecutorProductKey);

        Assert.Equal(usageBefore + 1, _factory.ReadUsageEntries().Count);
        var reservations = _factory.ReadBillingReservations();
        Assert.Equal(reservationsBefore + 1, reservations.Count);
        Assert.Equal("Committed", reservations.OrderBy(item => item.ExpiresAt).Last().Status);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class V2Feature128ShadowApiFactory : V2Feature128CanaryApiFactory
{
    private bool _collisionSeeded;
    private readonly object _collisionSeedLock = new();

    public new void EnsureSeeded()
    {
        base.EnsureSeeded();
        lock (_collisionSeedLock)
        {
            if (_collisionSeeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            var reportId = db.MonthlyReports.Single(report => report.ExternalCompanyId == "7" && report.ReportType == "ProductSales").Id;
            db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
            {
                Id = Guid.NewGuid(),
                MonthlyReportId = reportId,
                ProductCode = "PRODUCT:NATURAL:second-hot-products",
                Title = "محصولات گرم",
                Unit = "هزار تن",
                SalesQuantity = 10m,
                SalesAmount = 50m,
                SourceRowKey = "feature128-shadow-collision",
                SourceRowFingerprint = "feature128-shadow-collision",
                SourcePayloadChecksum = "feature128-shadow-collision"
            });
            db.SaveChanges();
            _collisionSeeded = true;
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SemanticRouting:Capabilities:product_sales_value"] = "Shadow",
                ["SemanticRouting:Capabilities:product_sales_trend"] = "Shadow"
            }));
    }
}

public sealed class V2Feature128TimeoutApiFactory : V2Feature128CanaryApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IQueryInterpretationProposalProvider>();
            services.AddSingleton<IQueryInterpretationProposalProvider, Feature128TimeoutProposalProvider>();
        });
    }
}

internal sealed class Feature128TimeoutProposalProvider : IQueryInterpretationProposalProvider
{
    public Task<QueryInterpretationProposal?> ProposeAsync(
        string originalText,
        Guid tenantId,
        string correlationId,
        CancellationToken cancellationToken) =>
        Task.FromException<QueryInterpretationProposal?>(new AiModelProviderException(
            AiExecutionStatus.TimedOut,
            "feature128_test_timeout",
            "Feature 128 semantic timeout test."));
}

public sealed class Feature128ExecutorProbe : ISemanticCapabilityExecutionObserver
{
    public Feature128ExecutorInvocation? LastInvocation { get; private set; }

    public void BeforeExecute(string capabilityCode, ValidatedQueryFrame frame, QueryExecutionContext context) =>
        LastInvocation = new Feature128ExecutorInvocation(capabilityCode, frame);

    public void Reset() => LastInvocation = null;
}

public sealed record Feature128ExecutorInvocation(
    string CapabilityCode,
    ValidatedQueryFrame Frame);

public sealed class Feature128DiagnosticSink : ISemanticRoutingDiagnosticSink
{
    public SemanticRoutingDiagnostic? LastDiagnostic { get; private set; }

    public void Record(SemanticRoutingDiagnostic diagnostic) => LastDiagnostic = diagnostic;

    public void Reset() => LastDiagnostic = null;
}

public sealed class V2ProductRevenueMixEndpointTests : IClassFixture<V2ProductRevenueMixApiFactory>
{
    private readonly V2ProductRevenueMixApiFactory _factory;

    public V2ProductRevenueMixEndpointTests(V2ProductRevenueMixApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Theory]
    [InlineData("پرفروش‌ترین محصول کچاد؟", "کچاد")]
    [InlineData("پرفروش ترین محصول کچاد؟", "کچاد")]
    [InlineData("پرفروشترین محصول کچاد؟", "کچاد")]
    [InlineData("پرفروش‌ترین محصولات کچاد؟", "کچاد")]
    [InlineData("مهم‌ترین محصول کچاد چیست؟", "کچاد")]
    [InlineData("کگل بیشتر از چه محصولی درآمد دارد؟", "کگل")]
    [InlineData("ترکیب فروش محصولات کچاد", "کچاد")]
    [InlineData("ترکیب درآمد محصولات کچاد", "کچاد")]
    [InlineData("ترکیب فروش محصولات فملی را نشان بده", "فملی")]
    public async Task V2AiQuery_ProductRevenueMixQueries_ReturnProductRevenueMixAndChargeCredits(
        string message,
        string expectedSymbol)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("ProductRevenueMix", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
        Assert.True(root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal() > 0m);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains(expectedSymbol, textAnswer);
        Assert.Contains("ترکیب درآمد محصولات", textAnswer);
    }

    [Fact]
    public async Task V2AiQuery_TypoProductRevenueMixQuery_ReturnsDeterministicUnsupportedWithoutPayload()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "رکیب فروش محصولات کچاد؟" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.NotEqual(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("Unknown", root.GetProperty("intent").GetString());
        Assert.Equal("Unsupported", root.GetProperty("outcome").GetString());
        Assert.Equal("capability_not_recognized", root.GetProperty("outcomeReasonCode").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.False(root.TryGetProperty("productRevenueMixResult", out _));
        Assert.True(!root.TryGetProperty("suggestedActions", out var actions) ||
                    actions.ValueKind == JsonValueKind.Null ||
                    actions.ValueKind == JsonValueKind.Array && !actions.EnumerateArray().Any(),
            root.GetRawText());
        Assert.DoesNotContain("کچاد", root.GetProperty("textAnswer").GetString());
    }

    [Fact]
    public async Task V2AiQuery_ProductRevenueMixSuggestedActions_RoundTripThroughNormalApi()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var mixResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "ترکیب فروش محصولات کچاد" },
            CancellationToken.None);
        using var mixDocument = await ReadJsonAsync(mixResponse);

        Assert.Equal(HttpStatusCode.OK, mixResponse.StatusCode);
        var mixRoot = mixDocument.RootElement;
        Assert.Equal("ProductRevenueMix", mixRoot.GetProperty("intent").GetString());
        var actions = mixRoot.GetProperty("suggestedActions").EnumerateArray().ToArray();
        Assert.Equal(3, actions.Length);
        Assert.Equal(
            ["روند نرخ فروش گندله سنگ آهن کچاد", "روند نرخ فروش کنسانتره سنگ آهن کچاد", "روند فروش ماهانه کچاد"],
            actions.Select(action => action.GetProperty("message").GetString()));

        using var productResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = actions[0].GetProperty("message").GetString() },
            CancellationToken.None);
        using var productDocument = await ReadJsonAsync(productResponse);
        Assert.Equal(HttpStatusCode.OK, productResponse.StatusCode);
        var productRoot = productDocument.RootElement;
        Assert.Equal("MonthlyProductTrend", productRoot.GetProperty("intent").GetString());
        var productTrend = productRoot.GetProperty("monthlyProductTrendResult");
        Assert.Equal("Resolved", productTrend.GetProperty("resolutionState").GetString());
        Assert.Equal("کچاد", productTrend.GetProperty("companySymbol").GetString());
        Assert.Equal("گندله سنگ آهن", productTrend.GetProperty("productTitle").GetString());

        using var companyResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = actions[2].GetProperty("message").GetString() },
            CancellationToken.None);
        using var companyDocument = await ReadJsonAsync(companyResponse);
        Assert.Equal(HttpStatusCode.OK, companyResponse.StatusCode);
        var companyRoot = companyDocument.RootElement;
        Assert.Equal("MonthlyActivityTrend", companyRoot.GetProperty("intent").GetString());
        Assert.Equal("کچاد", companyRoot.GetProperty("monthlyActivityTrendResult").GetProperty("companySymbol").GetString());
    }

    [Theory]
    [InlineData("ترکیب فروش محصولات کچاد", false)]
    [InlineData("ترکیب فروش ماهانه فجر؟", true)]
    [InlineData("ترکیب درآمد ماهانه کچاد؟", false)]
    public async Task V2AiQuery_SalesReportsTakePrecedenceOverDeepWebDiscussion(string mixQuestion, bool useFajrFixture)
    {
        using var fajrFactory = useFajrFixture ? new V2ProductRevenueMixApiFactory() : null;
        fajrFactory?.EnsureSeeded(useFajrFixture: true);
        var factory = fajrFactory ?? _factory;
        var symbol = useFajrFixture ? "فجر" : "کچاد";
        var productTitle = useFajrFixture ? "محصول گالوانیزه" : "گندله سنگ آهن";

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        factory.AnalysisModel.Reset();
        factory.AnalysisModel.Decision = ReportDiscussionDisposition.MissingInReport;
        var callsBefore = factory.Fake.CompletionCalls;

        using var trendResponse = await client.PostAsJsonAsync("/api/ai/v1/query",
            new { message = $"روند فروش ماهانه {symbol}" });
        using var trend = await ReadJsonAsync(trendResponse);
        Assert.Equal(HttpStatusCode.OK, trendResponse.StatusCode);
        var conversationId = trend.RootElement.GetProperty("conversationId").GetGuid();
        var hint = trend.RootElement.GetProperty("groundedAnalysis");
        Assert.Equal("simple", hint.GetProperty("defaultDepth").GetString());
        Assert.False(hint.GetProperty("defaultWebSearch").GetBoolean());
        Assert.True(hint.GetProperty("useReportDefaults").GetBoolean());
        using var historyResponse = await client.GetAsync($"/api/ai/v1/conversations/{conversationId}/messages");
        using var history = await ReadJsonAsync(historyResponse);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var savedHint = history.RootElement.GetProperty("messages").EnumerateArray()
            .Last(message => message.GetProperty("role").GetString() == "Assistant")
            .GetProperty("assistantContent").GetProperty("groundedAnalysis");
        Assert.Equal("simple", savedHint.GetProperty("defaultDepth").GetString());
        Assert.False(savedHint.GetProperty("defaultWebSearch").GetBoolean());
        Assert.True(savedHint.GetProperty("useReportDefaults").GetBoolean());

        var analysisOptions = new { depth = "deep", webSearch = true };
        using var mixResponse = await client.PostAsJsonAsync("/api/ai/v1/query",
            new { message = mixQuestion, conversationId, analysisOptions });
        using var mix = await ReadJsonAsync(mixResponse);
        Assert.Equal(HttpStatusCode.OK, mixResponse.StatusCode);
        var root = mix.RootElement;
        Assert.Equal("ProductRevenueMix", root.GetProperty("intent").GetString());
        Assert.Contains(symbol, root.GetProperty("textAnswer").GetString());
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        var action = root.GetProperty("suggestedActions")[0];
        Assert.Equal($"روند فروش {productTitle}", action.GetProperty("label").GetString());

        using var rateResponse = await client.PostAsJsonAsync("/api/ai/v1/query", new
        {
            message = action.GetProperty("message").GetString(),
            suggestedActionId = action.GetProperty("id").GetString(),
            conversationId,
            analysisOptions
        });
        using var rate = await ReadJsonAsync(rateResponse);
        Assert.Equal(HttpStatusCode.OK, rateResponse.StatusCode);
        var product = rate.RootElement.GetProperty("monthlyProductTrendResult");
        Assert.Equal(productTitle, product.GetProperty("productTitle").GetString());
        Assert.Contains(product.GetProperty("points").EnumerateArray(),
            point => point.GetProperty("rateStatus").GetString() == "ValidRate");
        Assert.Equal(callsBefore, factory.Fake.CompletionCalls);
        Assert.Equal(0, factory.AnalysisModel.Decisions);
        Assert.Empty(factory.AnalysisModel.Choices);
    }

    [Fact]
    // Feature 148 decision C2: in NoavaranAmin mode comprehensive analysis is disabled; no analysis table is read.
    public async Task V2AiQuery_FundamentalAnalysis_ReturnsPersistedAnalysisWhenLiveMetricsFail()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "تحلیل بنیادی فولاژ؟" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("comprehensive_analysis", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
        Assert.Equal(
            FinancialCopilot.Application.AI.Orchestration.ChatCapabilityAvailability.ComprehensiveAnalysisUnavailableMessageFa,
            root.GetProperty("textAnswer").GetString());
        Assert.True(root.GetProperty("comprehensiveAnalysisResult").ValueKind == JsonValueKind.Null, root.ToString());
    }

    [Fact]
    public async Task V2AiQuery_ProductComparisonTakesPrecedenceOverMisclassifiedRevenueMixFrame()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "فروش محصولات کچاد بین 1403/03 و 1403/02 را مقایسه کن" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyProductComparison", root.GetProperty("intent").GetString());
        Assert.Equal("monthly_product_comparison", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(root.GetProperty("monthlyProductComparisonResult").ValueKind != JsonValueKind.Null);
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
        Assert.DoesNotContain("ترکیب درآمد محصولات", root.GetProperty("textAnswer").GetString());
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class V2MonthlyActivityTrendEndpointTests : IClassFixture<V2MonthlyActivityTrendApiFactory>
{
    private readonly V2MonthlyActivityTrendApiFactory _factory;

    public V2MonthlyActivityTrendEndpointTests(V2MonthlyActivityTrendApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Fact]
    public async Task V2AiQuery_MonthlyActivityTrendChargesExactlyTwoCredits()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var billingOperationId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "روند فروش ماهانه کهمدا", idempotencyKey = billingOperationId },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("monthly_activity_trend", document.RootElement.GetProperty("semanticCapabilityCode").GetString());
        var charge = Assert.Single(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge");
        Assert.Equal("AiQuery.MonthlySalesTrend", charge.OperationCode);
        Assert.Equal(2m, charge.CreditsCharged);
    }

    [Theory]
    [InlineData("روند فروش ماهانه کهمدا؟")]
    [InlineData("چارت فروش ماهانه کهمدا")]
    [InlineData("روند فروش کهمدا")]
    [InlineData("روند فروش ماهانه کهمدا را نشان بده")]
    [InlineData("روند تولید و فروش کهمدا")]
    [InlineData("نمودار تولید و فروش ماهانه کهمدا")]
    [InlineData("نمودار فروش کهمدا")]
    [InlineData("نمودار فروش ماهانه کهمدا")]
    [InlineData("روند فروش ماهانه کهمدا را نمایش بده")]
    [InlineData("روند فروش ماهانه کهمدا را نشون بده")]
    [InlineData("روند فروش ماهانه کهمدا را نشونم بده")]
    [InlineData("روند فروش ماهانه کهمدا را بهم نشون بده")]
    [InlineData("روند فروش ماهانه کهمدا بهم نشون بده")]
    [InlineData("روند فروش ماهانه کهمدا رو نشون بده")]
    public async Task V2AiQuery_MonthlyActivityTrendQueries_ReturnChartPayloadWithoutToolLoop(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var usageBefore = _factory.ReadUsageEntries().Count;

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyActivityTrend", root.GetProperty("intent").GetString());
        Assert.Equal("monthly_activity_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(1, root.GetProperty("semanticRegistryVersion").GetInt32());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var trend = root.GetProperty("monthlyActivityTrendResult");
        Assert.Equal("کهمدا", trend.GetProperty("companySymbol").GetString());
        Assert.Equal("هماتیت", trend.GetProperty("companyName").GetString());
        Assert.Equal("میلیارد تومان", trend.GetProperty("unitLabelFa").GetString());
        Assert.Equal("نوآوران امین", trend.GetProperty("sourceProviderName").GetString());

        var chartPoints = trend.GetProperty("chartPoints").EnumerateArray().ToList();
        Assert.Equal(12, chartPoints.Count);
        // Spec 076 bug-001 (c57c662d): the 12-month average is recomputed from the snapshots behind the chart, not
        // read from the persisted field: 1403/04-12 (840..920) + 1404/01-03 (910, 940, 1000) = 10,770 / 12 = 897.5.
        Assert.Equal(0.08975m, chartPoints[0].GetProperty("average12MonthSalesAmount").GetDecimal());
        Assert.Equal(JsonValueKind.Null, chartPoints[3].GetProperty("currentFiscalYearSalesAmount").ValueKind);

        var textAnswer = root.GetProperty("textAnswer").GetString();
        Assert.Contains("روند فروش ماهانه", textAnswer);
        Assert.Contains("منبع: نوآوران امین", textAnswer);
        Assert.Contains("محاسبه: 1405/04/03", textAnswer);
        Assert.DoesNotContain("داده نمودار ماهانه", textAnswer);
        Assert.DoesNotContain("| ماه |", textAnswer);
        Assert.DoesNotContain("NoavaranCurrentApi", textAnswer);
        Assert.DoesNotContain("محاسبه: 2026/07/07", textAnswer);
        Assert.DoesNotContain("آخرین قیمت", textAnswer);
        Assert.DoesNotContain("DAILY_CHANGE_PCT", textAnswer);

        var usageEntries = _factory.ReadUsageEntries().OrderBy(item => item.OccurredAt).ToArray();
        Assert.Equal(usageBefore + 1, usageEntries.Length);
        Assert.Equal("AiQuery.MonthlySalesTrend", usageEntries[^1].OperationCode);
        Assert.Equal(2m, usageEntries[^1].CreditsCharged);

        // Feature 162 (c6e26715) adds a «… را تفسیر کن» DiscussReport follow-up next to the product follow-up.
        var actions = root.GetProperty("suggestedActions").EnumerateArray().ToArray();
        Assert.Single(actions, item => item.GetProperty("kind").GetString() == "DiscussReport");
        var action = Assert.Single(actions, item => item.GetProperty("kind").GetString() == "RunRelatedCapability");
        Assert.Equal("monthly_product_trend", action.GetProperty("capabilityCode").GetString());
        Assert.Equal("روند نرخ فروش آهن اسفنجی کهمدا", action.GetProperty("message").GetString());
        Assert.Equal("روند فروش آهن اسفنجی", action.GetProperty("label").GetString());
        Assert.Equal("کهمدا", action.GetProperty("presetSlots").GetProperty("company").GetString());
        Assert.Equal("آهن اسفنجی", action.GetProperty("presetSlots").GetProperty("product").GetString());

        var followUpUsageBefore = _factory.ReadUsageEntries().Count;
        using var followUp = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = action.GetProperty("message").GetString() },
            CancellationToken.None);
        using var followUpDocument = await ReadJsonAsync(followUp);
        Assert.Equal(HttpStatusCode.OK, followUp.StatusCode);
        Assert.Equal("MonthlyProductTrend", followUpDocument.RootElement.GetProperty("intent").GetString());
        Assert.Equal("آهن اسفنجی", followUpDocument.RootElement.GetProperty("monthlyProductTrendResult").GetProperty("productTitle").GetString());
        var followUpUsageEntries = _factory.ReadUsageEntries().OrderBy(item => item.OccurredAt).ToArray();
        Assert.Equal(followUpUsageBefore + 1, followUpUsageEntries.Length);
        Assert.Equal("AiQuery.MonthlySalesTrend", followUpUsageEntries[^1].OperationCode);
        Assert.Equal(2m, followUpUsageEntries[^1].CreditsCharged);
    }

    [Theory]
    [InlineData("چارت فروش ماهانه کهمدا")]
    [InlineData("روند فروش کهمدا")]
    [InlineData("روند تولید و فروش کهمدا")]
    [InlineData("نمودار تولید و فروش ماهانه کهمدا")]
    [InlineData("نمودار فروش کهمدا")]
    [InlineData("نمودار فروش ماهانه کهمدا")]
    public async Task V2AiQuery_CanonicalAliases_ReturnTheSameMonthlyTrendPayload(string aliasMessage)
    {
        var canonicalPayload = await GetMonthlyTrendPayloadAsync("روند فروش ماهانه کهمدا");
        var aliasPayload = await GetMonthlyTrendPayloadAsync(aliasMessage);

        Assert.Equal(canonicalPayload, aliasPayload);
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);
    }

    private async Task<string> GetMonthlyTrendPayloadAsync(string message)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("MonthlyActivityTrend", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        return root.GetProperty("monthlyActivityTrendResult").GetRawText();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

public sealed class V2MonthlyActivityTrendApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-monthly-activity-trend-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();

    public V2MonthlySalesRoutingFakeAiModelClient Fake { get; } = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Fake);
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;

        lock (_seedLock)
        {
            if (_seeded) return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedTrendData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedTrendData(FinancialIngestionDbContext db)
    {
        var now = DateTimeOffset.Parse("2026-06-24T08:00:00Z");

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = Guid.Parse("56000000-0000-0000-0000-000000000001"),
            Name = "هماتیت",
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "EXT-001",
            CompanySymbol = "کهمدا",
            TseSymbol = "کهمدا",
            LastSynchronizedAt = now
        });

        var productReportId = Guid.NewGuid();
        var productStart = DateOnly.FromDateTime(new System.Globalization.PersianCalendar().ToDateTime(1404, 3, 1, 0, 0, 0, 0));
        var productEnd = DateOnly.FromDateTime(new System.Globalization.PersianCalendar().ToDateTime(1404, 3, 31, 0, 0, 0, 0));
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = productReportId,
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "EXT-001",
            ExternalReportId = "feature137-khemda-1404-03",
            ReportType = "ProductSales",
            OutputType = 0,
            PeriodStart = productStart,
            PeriodEnd = productEnd,
            SourcePayloadChecksum = "feature137-seed",
            LastSynchronizedAt = now,
            LogicalReportKey = "feature137-khemda-1404-03",
            RevisionFingerprint = "feature137-khemda-1404-03-r1",
            IsAccepted = true,
            RevisionStatus = "Accepted"
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(),
            MonthlyReportId = productReportId,
            ProductCode = "FEATURE137:SPONGE-IRON",
            Title = "آهن اسفنجی",
            Unit = "ton",
            SalesQuantity = 100m,
            SalesAmount = 250m,
            SourceRowKey = "feature137-khemda-row",
            SourceRowFingerprint = "feature137-khemda-row-fingerprint",
            SourcePayloadChecksum = "feature137-seed"
        });

        for (byte month = 1; month <= 12; month++)
        {
            db.CompanyMonthlyActivityTrendSnapshots.Add(new CompanyMonthlyActivityTrendSnapshotRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "EXT-001",
                CompanySymbol = "کهمدا",
                CompanyName = "هماتیت",
                ReportYear = 1403,
                ReportMonth = month,
                FiscalYear = 1403,
                FiscalMonthIndex = month,
                FiscalMonthNameFa = PersianMonthName(month),
                MonthlySalesAmount = 800m + (month * 10m),
                SameMonthPreviousYearSalesAmount = null,
                Average12MonthSalesAmount = 900m,
                Average12MonthPeriodCount = 12,
                YtdSalesAmount = 5_000m,
                YtdPreviousMonthSalesAmount = 4_100m,
                SalesAmountYoYGrowthPercent = null,
                SourceProviderName = "NoavaranCurrentApi",
                IsComparablePreviousYearAvailable = false,
                IsAverage12MonthComplete = true,
                DataCompletenessScore = 1m,
                CalculatedAtUtc = now
            });
        }

        for (byte month = 1; month <= 3; month++)
        {
            var previousAmount = 800m + (month * 10m);
            var currentAmount = month switch
            {
                1 => 910m,
                2 => 940m,
                _ => 1_000m
            };

            db.CompanyMonthlyActivityTrendSnapshots.Add(new CompanyMonthlyActivityTrendSnapshotRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "EXT-001",
                CompanySymbol = "کهمدا",
                CompanyName = "هماتیت",
                ReportYear = 1404,
                ReportMonth = month,
                FiscalYear = 1404,
                FiscalMonthIndex = month,
                FiscalMonthNameFa = PersianMonthName(month),
                MonthlySalesAmount = currentAmount,
                SameMonthPreviousYearSalesAmount = previousAmount,
                Average12MonthSalesAmount = 950m,
                Average12MonthPeriodCount = 12,
                YtdSalesAmount = 2_850m,
                YtdPreviousMonthSalesAmount = 1_850m,
                SalesAmountYoYGrowthPercent = previousAmount == 0m
                    ? null
                    : (currentAmount - previousAmount) / previousAmount * 100m,
                SourceProviderName = "NoavaranCurrentApi",
                IsComparablePreviousYearAvailable = true,
                IsAverage12MonthComplete = true,
                DataCompletenessScore = 1m,
                CalculatedAtUtc = now
            });
        }
    }

    private static string PersianMonthName(byte month) => month switch
    {
        1 => "فروردین",
        2 => "اردیبهشت",
        3 => "خرداد",
        4 => "تیر",
        5 => "مرداد",
        6 => "شهریور",
        7 => "مهر",
        8 => "آبان",
        9 => "آذر",
        10 => "دی",
        11 => "بهمن",
        12 => "اسفند",
        _ => throw new ArgumentOutOfRangeException(nameof(month))
    };
}

public sealed class V2FinancialStatementAnalysisEndpointTests : IClassFixture<V2FinancialStatementAnalysisApiFactory>
{
    private readonly V2FinancialStatementAnalysisApiFactory _factory;

    public V2FinancialStatementAnalysisEndpointTests(V2FinancialStatementAnalysisApiFactory factory)
    {
        _factory = factory;
        factory.EnsureSeeded();
    }

    [Theory]
    [InlineData("صورت مالی غالبر را تحلیل کن", false, "NonConsolidated")]
    [InlineData("صورت مالی تلفیقی غالبر را تحلیل کن", true, "Consolidated")]
    public async Task V2AiQuery_FinancialStatementQueries_SelectExpectedVariantWithoutToolLoop(
        string message,
        bool expectedComposing,
        string expectedVariant)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var billingOperationId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message, idempotencyKey = billingOperationId },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("FinancialStatementPeriodAnalysis", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var result = root.GetProperty("financialStatementAnalysisResult");
        Assert.Equal("غالبر", result.GetProperty("companySymbol").GetString());
        Assert.Equal(expectedVariant, result.GetProperty("selectedVariant").GetString());
        Assert.Equal(12, result.GetProperty("selectedPeriodMonths").GetInt32());

        var firstSource = result.GetProperty("sourceReferences").EnumerateArray().First();
        Assert.Equal(expectedComposing, firstSource.GetProperty("isComposing").GetBoolean());

        var textAnswer = root.GetProperty("textAnswer").GetString()!;
        if (expectedComposing)
            Assert.Contains("تلفیقی", textAnswer);
        else
            Assert.DoesNotContain("تلفیقی", textAnswer);

        var charge = Assert.Single(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge");
        Assert.Equal("AiQuery.FinancialStatement", charge.OperationCode);
        Assert.Equal(2m, charge.CreditsCharged);
    }

    [Fact]
    public async Task V2AiQuery_FullIncomeStatementTable_ReturnsStructuredTableWithoutToolLoop()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "آخرین صورت سود و زیان غالبر را نشان بده" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("FinancialStatementTableLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        // Feature 154 PD-21 / Feature 144: an ordinary «صورت سود و زیان X» report request opens the quarterly
        // income-statement table (quarterlyResult), not the Feature 083 single-period line-item table.
        var quarterly = root.GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal("غالبر", quarterly.GetProperty("companySymbol").GetString());
        Assert.Equal("IncomeStatement", quarterly.GetProperty("statementType").GetString());
        Assert.True(quarterly.GetProperty("rows").GetArrayLength() >= 5);
        Assert.Contains("جدول گزارش فصلی", root.GetProperty("textAnswer").GetString());
    }

    [Fact]
    public async Task V2QuarterlyTable_PersistsStructuredResult_ReplaysIt_AndChargesOnlyOnce()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var usageBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadBillingReservations().Count;

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query",
            new { message = "جدول صورت سود و زیان 5 فصل اخیر غالبر" }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("FinancialStatementTableLookup", root.GetProperty("intent").GetString());
        var conversationId = root.GetProperty("conversationId").GetGuid();
        var quarterly = root.GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal(15, quarterly.GetProperty("rows").GetArrayLength());
        Assert.Equal("IncomeStatement", quarterly.GetProperty("statementType").GetString());
        var period = quarterly.GetProperty("periodsNewestFirst")[0].GetProperty("label").GetString()!;
        var rows = quarterly.GetProperty("rows").EnumerateArray().ToArray();
        var zeroCell = rows.Single(row => row.GetProperty("sourceItemId").ValueKind == JsonValueKind.Number &&
                row.GetProperty("sourceItemId").GetInt32() == 15)
            .GetProperty("cells").GetProperty(period);
        Assert.Equal(0m, zeroCell.GetProperty("value").GetDecimal());
        Assert.Equal((int)QuarterlyCellState.Available, zeroCell.GetProperty("state").GetInt32());
        var missingCell = rows.Single(row => row.GetProperty("sourceItemId").ValueKind == JsonValueKind.Number &&
                row.GetProperty("sourceItemId").GetInt32() == 5)
            .GetProperty("cells").GetProperty(period);
        Assert.Equal(JsonValueKind.Null, missingCell.GetProperty("value").ValueKind);
        Assert.Equal((int)QuarterlyCellState.MissingObservation, missingCell.GetProperty("state").GetInt32());
        var comparableEps = rows.Single(row => row.GetProperty("sourceItemId").ValueKind == JsonValueKind.Number &&
                row.GetProperty("sourceItemId").GetInt32() == 160)
            .GetProperty("cells").GetProperty(period);
        Assert.Equal(100m, comparableEps.GetProperty("value").GetDecimal());
        Assert.Equal("سود هر سهم پس از کسر مالیات", rows.Single(row => row.GetProperty("sourceItemId").ValueKind == JsonValueKind.Number && row.GetProperty("sourceItemId").GetInt32() == 160)
            .GetProperty("labelFa").GetString());
        Assert.Equal("تعداد سهام شرکت (هزار سهم)", rows.Single(row => row.GetProperty("sourceItemId").ValueKind == JsonValueKind.Number && row.GetProperty("sourceItemId").GetInt32() == 153)
            .GetProperty("labelFa").GetString());
        Assert.Equal("latest_selected_quarter", comparableEps.GetProperty("comparableEvidence")
            .GetProperty("method").GetString());
        Assert.Equal(143, comparableEps.GetProperty("comparableEvidence")
            .GetProperty("attributableProfitSourceItemId").GetInt32());
        Assert.Equal(200_000m, comparableEps.GetProperty("comparableEvidence")
            .GetProperty("shareBasisThousand").GetDecimal());
        Assert.Contains("-", root.GetProperty("textAnswer").GetString());
        Assert.Contains("(", root.GetProperty("textAnswer").GetString());

        using var replayResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages", CancellationToken.None);
        using var replay = await ReadJsonAsync(replayResponse);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var assistant = replay.RootElement.GetProperty("messages").EnumerateArray().Last()
            .GetProperty("assistantContent").GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal(quarterly.GetRawText(), assistant.GetRawText());
        Assert.Equal(usageBefore + 1, _factory.ReadUsageEntries().Count);
        Assert.Equal(reservationsBefore + 1, _factory.ReadBillingReservations().Count);

        using var unauthorized = await _factory.CreateClient().PostAsJsonAsync("/api/ai/v1/query",
            new { message = "جدول صورت سود و زیان 5 فصل اخیر غالبر" }, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
    }

    [Fact]
    public async Task V2QuarterlyBankingTable_PersistsAndReplaysBothOperatingIncomeRows()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var companyId = Guid.Parse("57000000-0000-0000-0000-000000000006");
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyId, Name = "بانک ملت", ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "FS-BANK", Ticker = "وبملت", CompanySymbol = "وبملت", TseSymbol = "وبملت",
            LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        db.NoavaranEligibleCompanies.Add(new NoavaranEligibleCompanyRow
        {
            Id = companyId, ProviderName = "NoavaranCurrentApi", ExternalCompanyId = "FS-BANK",
            Name = "بانک ملت", CompanySymbol = "وبملت", TseSymbol = "وبملت",
            GroupId = Guid.Parse("c96520f9-1d2e-444a-ab46-5bdffd3797d2")
        });
        await db.SaveChangesAsync();

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var usageBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadBillingReservations().Count;
        var billingOperationId = Guid.NewGuid();
        using var response = await client.PostAsJsonAsync("/api/ai/v1/query",
            new { message = "گزارش فصلی وبملت", idempotencyKey = billingOperationId }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        var conversationId = root.GetProperty("conversationId").GetGuid();
        var quarterly = root.GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal("BankingIncomeStatement", quarterly.GetProperty("templateId").GetString());
        Assert.Equal(22, quarterly.GetProperty("rows").GetArrayLength());
        var rows = quarterly.GetProperty("rows").EnumerateArray().ToArray();
        Assert.Equal(new[] { "source_61", "source_27", "source_194", "banking_operating_income", "source_40" },
            rows.Skip(8).Take(5).Select(row => row.GetProperty("rowId").GetString()));
        Assert.Equal(17m, rows.Single(row => row.GetProperty("rowId").GetString() == "source_194")
            .GetProperty("cells").EnumerateObject().Single().Value.GetProperty("value").GetDecimal());
        Assert.Equal(141m, rows.Single(row => row.GetProperty("rowId").GetString() == "banking_operating_income")
            .GetProperty("cells").EnumerateObject().Single().Value.GetProperty("value").GetDecimal());

        using var replayResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages", CancellationToken.None);
        using var replay = await ReadJsonAsync(replayResponse);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var replayedQuarterly = replay.RootElement.GetProperty("messages").EnumerateArray().Last()
            .GetProperty("assistantContent").GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal(quarterly.GetRawText(), replayedQuarterly.GetRawText());
        Assert.Equal(usageBefore + 1, _factory.ReadUsageEntries().Count);
        Assert.Equal(reservationsBefore + 1, _factory.ReadBillingReservations().Count);
        var charge = Assert.Single(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge");
        Assert.Equal("AiQuery.FinancialStatement", charge.OperationCode);
        Assert.Equal(2m, charge.CreditsCharged);
    }

    [Theory]
    [InlineData("جدول گزارشات فصلی چخزر", "چخزر", "FS-CHAKHAZAR")]
    [InlineData("گزارشات فصلی چخزر؟", "چخزر", "FS-CHAKHAZAR")]
    [InlineData("گزارشات فصلی چخزر", "چخزر", "FS-CHAKHAZAR")]
    [InlineData("جدول گزارشات فصلی کگل", "کگل", "FS-KGL")]
    [InlineData("جدول گزارش‌های فصلی چخزر", "چخزر", "FS-CHAKHAZAR")]
    [InlineData("گزارشهای فصلی غبهنوش؟", "غبهنوش", "FS-GHABNOOSH")]
    [InlineData("گزارش فصلی چخزر", "چخزر", "FS-CHAKHAZAR")]
    [InlineData("صورت سود و زیان فصلی کگل", "کگل", "FS-KGL")]
    public async Task V2AiQuery_QuarterlyReportAliasesResolveCanonicalCompanyAndReturnStructuredTable(
        string message,
        string expectedSymbol,
        string expectedCompanyId)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("FinancialStatementTableLookup", root.GetProperty("intent").GetString());
        Assert.False(root.GetProperty("clarificationRequired").GetBoolean());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var quarterly = root.GetProperty("financialStatementTableResult").GetProperty("quarterlyResult");
        Assert.Equal(expectedSymbol, quarterly.GetProperty("companySymbol").GetString());
        Assert.Equal(expectedCompanyId, quarterly.GetProperty("externalCompanyId").GetString());
        Assert.Equal((int)CompanyResolutionStatus.Resolved,
            quarterly.GetProperty("companyResolutionStatus").GetInt32());
        Assert.Equal("Partial", quarterly.GetProperty("status").GetString());
        Assert.Equal((int)QuarterlyFinancialReportOutcome.PartialTable,
            quarterly.GetProperty("outcome").GetInt32());
        Assert.Equal(15, quarterly.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task V2AiQuery_UnknownQuarterlyTickerReturnsTypedCompanyNotFoundOutcome()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var billingOperationId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message = "جدول گزارشات فصلی نمادناموجود", idempotencyKey = billingOperationId }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Semantic route (bba705a7, 1b08986a / Feature 141): the dialogue gate stops an unknown company before the
        // table use case runs, as a ClarificationNeeded entity_not_found turn without a table payload.
        var root = document.RootElement;
        Assert.Equal("FinancialStatementTableLookup", root.GetProperty("intent").GetString());
        Assert.Equal("ClarificationNeeded", root.GetProperty("outcome").GetString());
        Assert.Equal("entity_not_found", root.GetProperty("outcomeReasonCode").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("financialStatementTableResult").ValueKind);
        // A non-answer may still record a zero-credit ledger entry (token accounting); it must charge nothing.
        Assert.DoesNotContain(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge" && entry.CreditsCharged > 0m);
    }

    [Fact]
    public async Task V2AiQuery_ResolvedCompanyWithoutPersistedReportsReturnsTypedUnavailableResult()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        var billingOperationId = Guid.NewGuid();

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query", new { message = "جدول گزارش فصلی بدونگزارش", idempotencyKey = billingOperationId }, CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var quarterly = document.RootElement.GetProperty("financialStatementTableResult")
            .GetProperty("quarterlyResult");
        Assert.Equal("Unavailable", quarterly.GetProperty("status").GetString());
        Assert.Equal("no_compatible_reports", quarterly.GetProperty("reason").GetString()!.Split(':')[0]);
        Assert.Equal((int)CompanyResolutionStatus.Resolved,
            quarterly.GetProperty("companyResolutionStatus").GetInt32());
        Assert.Equal((int)QuarterlyFinancialReportOutcome.CompanyFoundNoPersistedReports,
            quarterly.GetProperty("outcome").GetInt32());
        // A non-answer may still record a zero-credit ledger entry (token accounting); it must charge nothing.
        Assert.DoesNotContain(_factory.ReadUsageEntries(),
            entry => entry.IdempotencyKey == $"{billingOperationId:N}:charge" && entry.CreditsCharged > 0m);
    }

    [Theory]
    // Feature 154 serves ordinary latest balance-sheet requests; Feature 083 keeps variant and full-table requests (PD-04).
    [InlineData("ترازنامه تلفیقی غالبر", "BalanceSheet")]
    [InlineData("آخرین جریان وجه نقد غالبر را نمایش بده", "CashFlow")]
    public async Task V2AiQuery_FullStatementTables_ReturnExpectedStatementTypeWithoutToolLoop(
        string message,
        string expectedStatementType)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var root = document.RootElement;
        Assert.Equal("FinancialStatementTableLookup", root.GetProperty("intent").GetString());
        Assert.Equal(0, _factory.Fake.OuterToolSelectionCalls);

        var table = root.GetProperty("financialStatementTableResult");
        Assert.Equal(expectedStatementType, table.GetProperty("source").GetProperty("statementType").GetString());
        Assert.True(table.GetProperty("lineItems").GetArrayLength() > 0);

        if (expectedStatementType == "BalanceSheet")
            Assert.True(table.GetProperty("balanceSheetRows").GetArrayLength() > 0);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

internal sealed class QuarterlyFinancialReports144RepositoryFake : IQuarterlyFinancialReportsRepository
{
    public Task<IReadOnlyList<Guid?>> GetEligibleCompanyGroupsAsync(Guid canonicalCompanyId,
        string providerName, string externalCompanyId, CancellationToken cancellationToken = default)
    {
        var groupId = externalCompanyId == "FS-BANK"
            ? Guid.Parse("c96520f9-1d2e-444a-ab46-5bdffd3797d2")
            : Guid.Parse("11111111-2222-3333-4444-555555555555");
        return Task.FromResult<IReadOnlyList<Guid?>>([groupId]);
    }

    public Task<IReadOnlyList<QuarterlyReportObservation>> GetIncomeStatementReportsAsync(
        QuarterlyFinancialReportSelection selection, CancellationToken cancellationToken = default)
    {
        if (selection.ExternalCompanyId == "FS-NO-REPORT")
            return Task.FromResult<IReadOnlyList<QuarterlyReportObservation>>([]);

        var start = new DateOnly(2025, 3, 21);
        var end = DateOnly.FromDateTime(new System.Globalization.PersianCalendar()
            .AddMonths(start.ToDateTime(TimeOnly.MinValue), 3).AddDays(-1));
        var items = QuarterlyFinancialReportsNormalizer.RequiredMappings.Select(mapping =>
        {
            var unit = mapping.SourceItemId switch
            {
                153 => "thousand_shares",
                160 or 317 => "rial_per_share",
                _ => "million_rial"
            };
            decimal? value = mapping.SourceItemId switch
            {
                15 => 0m,
                1 => -123.456789m,
                143 => 20_000m,
                153 => 200_000m,
                160 or 317 => 100m,
                _ => null
            };
            // Since 729d5e3d (Feature 144 EPS share basis) the share row counts only when its catalog title
            // declares «هزار سهم».
            var title = mapping.SourceItemId == 153 ? "تعداد سهام شرکت (هزار سهم)" : null;
            return new QuarterlySourceObservation(Guid.NewGuid(), Guid.Parse(mapping.CatalogId),
                mapping.SourceItemId, title, unit, value);
        }).Concat(new QuarterlySourceObservation[]
        {
            new(Guid.NewGuid(), Guid.NewGuid(), 304, null, "million_rial", 100m),
            new(Guid.NewGuid(), Guid.NewGuid(), 305, null, "million_rial", -20m),
            new(Guid.NewGuid(), Guid.NewGuid(), 306, null, "million_rial", 80m),
            new(Guid.NewGuid(), Guid.NewGuid(), 26, null, "million_rial", 50m),
            new(Guid.NewGuid(), Guid.NewGuid(), 7, null, "million_rial", -5m),
            new(Guid.NewGuid(), Guid.NewGuid(), 307, null, "million_rial", 45m),
            new(Guid.NewGuid(), Guid.NewGuid(), 61, null, "million_rial", -3m),
            new(Guid.NewGuid(), Guid.NewGuid(), 27, null, "million_rial", 2m),
            new(Guid.NewGuid(), Guid.NewGuid(), 194, null, "million_rial", 17m)
        }).ToArray();
        IReadOnlyList<QuarterlyReportObservation> reports =
        [new(Guid.NewGuid(), "feature144-api-report", "NoavaranCurrentApi", selection.ExternalCompanyId, "IncomeStatement", 3,
            start, end, false, false, false, "feature144-api-checksum", DateTimeOffset.UtcNow,
            "1404/04/01", "1404/12/29", items, "MillionRials", "Rial", "IRR", "Accrual", "api-lineage")];
        return Task.FromResult(reports);
    }
}

public sealed class V2FinancialStatementAnalysisApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-financial-statement-analysis-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();

    public V2MonthlySalesRoutingFakeAiModelClient Fake { get; } = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2",
                ["NoavaranCurrentApi:ProviderName"] = "NadpcoApi",
                // Feature 081 change «period-analysis-feature-flag»: production switches 081 off; these tests cover it on.
                ["FinancialStatementPeriodAnalysis:Enabled"] = "true",
                // Feature 161 owns cash-flow reports when its switch is on (appsettings.Development.json turns it on);
                // these tests cover the Feature 083 cash-flow table that answers while it is off (appsettings.json).
                ["CashFlowReport:Enabled"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IQuarterlyFinancialReportsRepository>();
            services.AddSingleton<IQuarterlyFinancialReportsRepository, QuarterlyFinancialReports144RepositoryFake>();
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Fake);
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;

        lock (_seedLock)
        {
            if (_seeded) return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedFinancialStatementData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedFinancialStatementData(FinancialIngestionDbContext db)
    {
        var now = DateTimeOffset.Parse("2026-06-30T08:00:00Z");

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = Guid.Parse("57000000-0000-0000-0000-000000000001"),
            Name = "غالبر",
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "FS-001",
            Ticker = "غالبر",
            CompanySymbol = "غالبر",
            TseSymbol = "غالبر",
            LastSynchronizedAt = now
        });

        db.Companies.AddRange(
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("57000000-0000-0000-0000-000000000002"),
                Name = "شرکت چخزر",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "FS-CHAKHAZAR",
                Ticker = "چخزر",
                CompanySymbol = "چخزر",
                TseSymbol = "چخزر",
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("57000000-0000-0000-0000-000000000003"),
                Name = "شرکت کگل",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "FS-KGL",
                Ticker = "کگل",
                CompanySymbol = "کگل",
                TseSymbol = "کگل",
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("57000000-0000-0000-0000-000000000004"),
                Name = "شرکت بدون گزارش",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "FS-NO-REPORT",
                Ticker = "بدونگزارش",
                CompanySymbol = "بدونگزارش",
                TseSymbol = "بدونگزارش",
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("57000000-0000-0000-0000-000000000005"),
                Name = "شرکت غبهنوش",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "FS-GHABNOOSH",
                Ticker = "غبهنوش",
                CompanySymbol = "غبهنوش",
                TseSymbol = "غبهنوش",
                LastSynchronizedAt = now
            });

        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000001"), "inc-parent-1404", FinancialStatementType.IncomeStatement, false, "1404/12/29", "1405/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["REVENUE"] = 4_170_440m,
            ["GROSS_PROFIT"] = 520_000m,
            ["OPERATING_PROFIT"] = 454_967m,
            ["NET_PROFIT"] = -189_548m,
            ["EPS"] = -410m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000002"), "bs-parent-1404", FinancialStatementType.BalanceSheet, false, "1404/12/29", "1405/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["TOTAL_ASSETS"] = 7_500_000m,
            ["TOTAL_LIABILITIES"] = 4_200_000m,
            ["TOTAL_EQUITY"] = 3_300_000m,
            ["CURRENT_ASSETS"] = 2_500_000m,
            ["CURRENT_LIABILITIES"] = 1_100_000m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000003"), "inc-cons-1404", FinancialStatementType.IncomeStatement, true, "1404/12/29", "1405/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["REVENUE"] = 5_000_000m,
            ["GROSS_PROFIT"] = 650_000m,
            ["OPERATING_PROFIT"] = 600_000m,
            ["NET_PROFIT"] = 100_000m,
            ["EPS"] = 120m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000004"), "bs-cons-1404", FinancialStatementType.BalanceSheet, true, "1404/12/29", "1405/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["TOTAL_ASSETS"] = 9_000_000m,
            ["TOTAL_LIABILITIES"] = 4_800_000m,
            ["TOTAL_EQUITY"] = 4_200_000m,
            ["CURRENT_ASSETS"] = 3_000_000m,
            ["CURRENT_LIABILITIES"] = 1_400_000m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000007"), "cf-parent-1404", FinancialStatementType.CashFlow, false, "1404/12/29", "1405/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["OPERATING_CASH_FLOW"] = 350_000m,
            ["INVESTING_CASH_FLOW"] = -120_000m,
            ["FINANCING_CASH_FLOW"] = 75_000m,
            ["NET_CASH_FLOW"] = 305_000m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000005"), "inc-parent-1403", FinancialStatementType.IncomeStatement, false, "1403/12/29", "1404/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["REVENUE"] = 9_801_948m,
            ["GROSS_PROFIT"] = 610_000m,
            ["OPERATING_PROFIT"] = 346_086m,
            ["NET_PROFIT"] = -6_130m,
            ["EPS"] = -12m
        });
        AddStatement(db, Guid.Parse("57100000-0000-0000-0000-000000000006"), "bs-parent-1403", FinancialStatementType.BalanceSheet, false, "1403/12/29", "1404/04/09 09:23:24", new Dictionary<string, decimal?>
        {
            ["TOTAL_ASSETS"] = 6_800_000m,
            ["TOTAL_LIABILITIES"] = 3_900_000m,
            ["TOTAL_EQUITY"] = 2_900_000m,
            ["CURRENT_ASSETS"] = 2_200_000m,
            ["CURRENT_LIABILITIES"] = 1_000_000m
        });
    }

    private static void AddStatement(
        FinancialIngestionDbContext db,
        Guid id,
        string externalStatementId,
        FinancialStatementType statementType,
        bool isComposing,
        string jalaliPeriodEnd,
        string jalaliAnnouncementDate,
        IReadOnlyDictionary<string, decimal?> lineItems)
    {
        var row = new NormalizedFinancialStatementRow
        {
            Id = id,
            ProviderName = "NadpcoApi",
            ExternalCompanyId = "FS-001",
            ExternalStatementId = externalStatementId,
            StatementType = statementType.ToString(),
            PeriodType = "TwelveMonths",
            PeriodStart = statementType == FinancialStatementType.BalanceSheet
                ? new DateOnly(2025, 3, 21)
                : new DateOnly(2025, 3, 21),
            PeriodEnd = jalaliPeriodEnd == "1404/12/29" ? new DateOnly(2026, 3, 20) : new DateOnly(2025, 3, 20),
            SourcePayloadChecksum = externalStatementId,
            LastSynchronizedAt = DateTimeOffset.UtcNow,
            IsAudited = false,
            IsRepresented = false,
            IsComposing = isComposing,
            WarningsJson = BuildWarningsJson(jalaliPeriodEnd, jalaliAnnouncementDate, isComposing)
        };
        db.FinancialStatements.Add(row);

        foreach (var (metricCode, value) in lineItems)
        {
            db.FinancialStatementLineItems.Add(new NormalizedFinancialStatementLineItemRow
            {
                Id = Guid.NewGuid(),
                FinancialStatementId = row.Id,
                MetricCode = metricCode,
                Value = value
            });
        }
    }

    private static string BuildWarningsJson(
        string jalaliPeriodEnd,
        string jalaliAnnouncementDate,
        bool isComposing) =>
        $$"""
          [
            { "code": "JalaliFiscalYearEnd", "evidence": "{{jalaliPeriodEnd}}" },
            { "code": "JalaliPeriodEnd", "evidence": "{{jalaliPeriodEnd}}" },
            { "code": "JalaliAnouncementDate", "evidence": "{{jalaliAnnouncementDate}}" },
            { "code": "AnouncementDate", "evidence": "{{DateTimeOffset.Parse("2026-06-30T08:00:00Z"):O}}" },
            { "code": "IsAudited", "evidence": false },
            { "code": "IsRepresented", "evidence": false },
            { "code": "IsComposing", "evidence": {{isComposing.ToString().ToLowerInvariant()}} }
          ]
          """;
}

public sealed class V2ProductRevenueMixApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-product-revenue-mix-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();

    public V2MonthlySalesRoutingFakeAiModelClient Fake { get; } = new();
    public ScriptedReportDiscussionAnalysisModel AnalysisModel { get; } = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2",
                ["ReportDiscussion:Enabled"] = "true",
                ["GroundedAnalysis:Enabled"] = "true",
                ["SymbolGroundedFallback:Enabled"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(Fake);
            services.RemoveAll<IReportDiscussionAnalysisModel>();
            services.AddSingleton<IReportDiscussionAnalysisModel>(AnalysisModel);
            services.RemoveAll<ISymbolMetricLookupService>();
            services.AddSingleton<ISymbolMetricLookupService, ThrowingSymbolMetricLookupService>();
        });
    }

    public void EnsureSeeded(bool useFajrFixture = false)
    {
        EnsureBillingSeeded();
        if (_seeded) return;

        lock (_seedLock)
        {
            if (_seeded) return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedProductRevenueMixData(db, useFajrFixture);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedProductRevenueMixData(FinancialIngestionDbContext db, bool useFajrFixture)
    {
        var now = DateTimeOffset.Parse("2026-06-10T08:00:00Z");
        var symbol = useFajrFixture ? "فجر" : "کچاد";
        var companyName = useFajrFixture ? "فولاد امیر کبیر کاشان" : "معدنی و صنعتی چادرملو";
        var leadingProduct = useFajrFixture ? "محصول گالوانیزه" : "گندله سنگ آهن";

        db.Companies.AddRange(
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000003"),
                Name = companyName,
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "3",
                CompanySymbol = symbol,
                TseSymbol = symbol,
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000005"),
                Name = "معدنی و صنعتی گل گهر",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "5",
                CompanySymbol = "کگل",
                TseSymbol = "کگل",
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000001"),
                Name = "ملی صنایع مس ایران",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "1",
                CompanySymbol = "فملی",
                TseSymbol = "فملی",
                LastSynchronizedAt = now
            },
            new NormalizedCompanyRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000006"),
                Name = "فولاد آلیاژی ایران",
                ProviderName = "NoavaranCurrentApi",
                ExternalCompanyId = "6",
                CompanySymbol = "فولاژ",
                TseSymbol = "فولاژ",
                Ticker = "فولاژ",
                LastSynchronizedAt = DateTimeOffset.UtcNow
            });

        var analysisNow = DateTimeOffset.UtcNow;
        db.ComprehensiveAnalyses.Add(new ComprehensiveAnalysisRow
        {
            Id = 75001,
            Title = "تحلیل بنیادی فولاژ",
            Summary = "<p>P/E فعلی 5.4 و ارزش ذاتی 3753 تومان</p>",
            PlainTextSummary = "P/E فعلی 5.4 و ارزش ذاتی 3753 تومان",
            CreatedAt = analysisNow,
            PersianCreatedAt = "1405/05/17",
            AuthorId = 75,
            AuthorName = "تحلیلگر",
            SyncedAt = analysisNow
        });
        db.ComprehensiveAnalysisTags.Add(new ComprehensiveAnalysisTagRow
        {
            AnalysisId = 75001,
            TagId = 75001,
            TagName = "فولاژ",
            TagSlug = "folaj",
            TagTypeId = 1,
            IsAnalytic = false
        });

        db.CompanyProductRevenueMix.AddRange(
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "3",
                CompanySymbol = symbol,
                CompanyName = companyName,
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = leadingProduct,
                ProductionQuantity = 900_000m,
                SalesQuantity = 880_000m,
                SalesRate = 68_000m,
                SalesAmount = 60_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 60m,
                ProductRank = 1,
                IsDominantProduct = true,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "3",
                CompanySymbol = symbol,
                CompanyName = companyName,
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "کنسانتره سنگ آهن",
                ProductionQuantity = 450_000m,
                SalesQuantity = 430_000m,
                SalesRate = 62_000m,
                SalesAmount = 25_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 25m,
                ProductRank = 2,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "3",
                CompanySymbol = symbol,
                CompanyName = companyName,
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "سنگ آهن دانه‌بندی",
                ProductionQuantity = 250_000m,
                SalesQuantity = 240_000m,
                SalesRate = 58_000m,
                SalesAmount = 15_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 15m,
                ProductRank = 3,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "5",
                CompanySymbol = "کگل",
                CompanyName = "معدنی و صنعتی گل گهر",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "کنسانتره سنگ آهن",
                ProductionQuantity = 1_100_000m,
                SalesQuantity = 1_080_000m,
                SalesRate = 52_000m,
                SalesAmount = 55_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 55m,
                ProductRank = 1,
                IsDominantProduct = true,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "5",
                CompanySymbol = "کگل",
                CompanyName = "معدنی و صنعتی گل گهر",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "گندله",
                ProductionQuantity = 600_000m,
                SalesQuantity = 590_000m,
                SalesRate = 49_000m,
                SalesAmount = 30_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 30m,
                ProductRank = 2,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "5",
                CompanySymbol = "کگل",
                CompanyName = "معدنی و صنعتی گل گهر",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "دانه‌بندی",
                ProductionQuantity = 300_000m,
                SalesQuantity = 295_000m,
                SalesRate = 47_000m,
                SalesAmount = 15_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 15m,
                ProductRank = 3,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "1",
                CompanySymbol = "فملی",
                CompanyName = "ملی صنایع مس ایران",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "کاتد مس",
                ProductionQuantity = 2_100_000m,
                SalesQuantity = 2_080_000m,
                SalesRate = 110_000m,
                SalesAmount = 70_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 70m,
                ProductRank = 1,
                IsDominantProduct = true,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "1",
                CompanySymbol = "فملی",
                CompanyName = "ملی صنایع مس ایران",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "اسلب مس",
                ProductionQuantity = 700_000m,
                SalesQuantity = 690_000m,
                SalesRate = 102_000m,
                SalesAmount = 20_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 20m,
                ProductRank = 2,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            },
            new CompanyProductRevenueMixRow
            {
                Id = Guid.NewGuid(),
                ExternalCompanyId = "1",
                CompanySymbol = "فملی",
                CompanyName = "ملی صنایع مس ایران",
                ReportYear = 1403,
                ReportMonth = 3,
                FiscalEndDate = "1403/12/29",
                ProductName = "آند مس",
                ProductionQuantity = 300_000m,
                SalesQuantity = 290_000m,
                SalesRate = 98_000m,
                SalesAmount = 10_000_000_000_000m,
                TotalCompanySalesAmount = 100_000_000_000_000m,
                RevenueSharePercentage = 10m,
                ProductRank = 3,
                IsDominantProduct = false,
                SourceProviderName = "NoavaranCurrentApi",
                CalculatedAtUtc = now
            });

        var reportId = Guid.Parse("54000000-0000-0000-0000-000000000303");
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = reportId,
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "3",
            ExternalReportId = "product-revenue-mix-round-trip-1403-03",
            PeriodStart = new DateOnly(2024, 5, 21),
            PeriodEnd = new DateOnly(2024, 6, 20),
            SourcePayloadChecksum = "product-revenue-mix-round-trip",
            LastSynchronizedAt = now,
            LogicalReportKey = "3:ProductSales:0:1403-03",
            RevisionFingerprint = "product-revenue-mix-round-trip",
            ProviderPublishedAtUtc = now,
            IsAccepted = true,
            RevisionStatus = "Accepted",
            ReportType = "ProductSales",
            OutputType = 0
        });
        db.MonthlyReportLineItems.AddRange(
            new NormalizedMonthlyReportLineItemRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000311"),
                MonthlyReportId = reportId,
                SourceRowKey = "kchad-pellet",
                SourceRowFingerprint = "kchad-pellet",
                ProviderProductCode = "PELLET",
                ProductCode = "PELLET",
                Title = leadingProduct,
                Unit = "تن",
                SalesQuantity = 880_000m,
                SalesAmount = 60_000_000_000_000m,
                SourcePayloadChecksum = "product-revenue-mix-round-trip"
            },
            new NormalizedMonthlyReportLineItemRow
            {
                Id = Guid.Parse("54000000-0000-0000-0000-000000000312"),
                MonthlyReportId = reportId,
                SourceRowKey = "kchad-concentrate",
                SourceRowFingerprint = "kchad-concentrate",
                ProviderProductCode = "CONCENTRATE",
                ProductCode = "CONCENTRATE",
                Title = "کنسانتره سنگ آهن",
                Unit = "تن",
                SalesQuantity = 430_000m,
                SalesAmount = 25_000_000_000_000m,
                SourcePayloadChecksum = "product-revenue-mix-round-trip"
            });
        db.CompanyMonthlyActivityTrendSnapshots.Add(new CompanyMonthlyActivityTrendSnapshotRow
        {
            Id = Guid.Parse("54000000-0000-0000-0000-000000000321"),
            ExternalCompanyId = "3",
            CompanySymbol = symbol,
            CompanyName = companyName,
            ReportYear = 1403,
            ReportMonth = 3,
            FiscalYear = 1403,
            FiscalMonthIndex = 3,
            FiscalMonthNameFa = "خرداد",
            MonthlySalesAmount = 100_000_000_000_000m,
            Average12MonthSalesAmount = 90_000_000_000_000m,
            Average12MonthPeriodCount = 1,
            CurrentMonthOutputType = 0,
            SourceProviderName = "NoavaranCurrentApi",
            SourceReportId = "product-revenue-mix-round-trip-1403-03",
            DataCompletenessScore = 1m,
            CalculatedAtUtc = now
        });
    }

    private sealed class ThrowingSymbolMetricLookupService : ISymbolMetricLookupService
    {
        public Task<SymbolLookupTableResult> LookupAsync(
            SymbolLookupRequest request,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException("simulated live-metric outage");
    }
}

public sealed class V2ShgolDirectPriceRegressionApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-shgol-direct-price-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();
    internal V2SymbolLookupFakeAiModelClient Fake { get; } = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(_ => Fake);
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;
        lock (_seedLock)
        {
            if (_seeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedLookupData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedLookupData(FinancialIngestionDbContext db)
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var companyId = Guid.Parse("53000000-0000-0000-0000-000000000167");
        var instrumentId = Guid.Parse("92990a92-e853-47e3-a682-bb8794b22999");

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyId,
            Name = "گلتاش",
            ProviderName = "NoavaranCurrentApi",
            ExternalCompanyId = "167",
            Ticker = null,
            TseSymbol = "شگل",
            CompanySymbol = "شگل",
            InstrumentCode = "44153164692325703",
            LastSynchronizedAt = now
        });

        db.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = instrumentId,
            ProviderName = "TsetmcWebService",
            ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = 44153164692325703,
            Symbol = "شگل",
            Name = "گلتاش",
            NormalizedCompanyId = companyId,
            IsActive = true,
            SourceChangedAt = now,
            LastSynchronizedAt = now
        });

        db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(),
            ProviderName = "TsetmcWebService",
            ExternalTradeId = Guid.NewGuid(),
            TradingInstrumentId = instrumentId,
            TradingDate = today.AddDays(-2),
            ClosingPrice = 3911m,
            LastTradedPrice = 3934m,
            PriceChange = 91m,
            PriceYesterday = 3820m,
            SourceInsertedAt = now.AddDays(-1)
        });

        db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(),
            ProviderName = "TsetmcWebService",
            TradingInstrumentId = instrumentId,
            LatestPrice = 3934m,
            PriceChangePercentage = 2.9842931937172800m,
            SourceKind = "Intraday",
            TradingDate = today.AddDays(-2),
            AsOf = now.AddDays(-2)
        });
    }
}

public sealed class V2ScannerApiFactory : ScannerExecutionApiFactory
{
    // Let V2 orchestration stand â€” do not replace with V1.
    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        // Override V1 mode set by AiFacadeApiFactory with V2. Later ConfigureAppConfiguration
        // registrations have higher priority in Microsoft.Extensions.Configuration.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(_ => new V2ScannerFakeAiModelClient());
        });
    }
}

// â”€â”€â”€ V2 Symbol Lookup factory â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

public sealed class V2SymbolLookupApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-lookup-ingestion-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();
    internal V2SymbolLookupFakeAiModelClient Fake { get; } = new();

    // Let V2 orchestration stand â€” do not replace with V1.
    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        // Override V1 mode set by AiFacadeApiFactory with V2. Later ConfigureAppConfiguration
        // registrations have higher priority in Microsoft.Extensions.Configuration.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(_ => Fake);
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;
        lock (_seedLock)
        {
            if (_seeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedLookupData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedLookupData(FinancialIngestionDbContext db)
    {
        var companyHafariId = Guid.Parse("50000000-0000-0000-0000-100000000001");
        var companyKchadId = Guid.Parse("50000000-0000-0000-0000-100000000002");
        var companyKgolId = Guid.Parse("50000000-0000-0000-0000-100000000003");
        var companyShpnaId = Guid.Parse("50000000-0000-0000-0000-100000000004");
        var companyShbandarId = Guid.Parse("50000000-0000-0000-0000-100000000005");
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var periodStart = new DateOnly(2025, 1, 1);
        var periodEnd = new DateOnly(2025, 12, 31);

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyHafariId,
            Name = "\u062d\u0641\u0627\u0631\u06cc \u0634\u0645\u0627\u0644",
            ProviderName = "test",
            ExternalCompanyId = "hafari-v2-001",
            Ticker = "\u062d\u0641\u0627\u0631\u06cc",
            TseSymbol = "HAF_TSE",
            CompanySymbol = "HAFARI",
            LastSynchronizedAt = now
        });

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyKchadId,
            Name = "\u0645\u0639\u062f\u0646\u06cc \u0648 \u0635\u0646\u0639\u062a\u06cc \u0686\u0627\u062f\u0631\u0645\u0644\u0648",
            ProviderName = "test",
            ExternalCompanyId = "kchad-v2-001",
            Ticker = "\u06a9\u0686\u0627\u062f",
            TseSymbol = "\u06a9\u0686\u0627\u062f",
            CompanySymbol = "\u06a9\u0686\u0627\u062f",
            LastSynchronizedAt = now
        });

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyKgolId,
            Name = "\u0645\u0639\u062f\u0646\u06cc \u0648 \u0635\u0646\u0639\u062a\u06cc \u06af\u0644 \u06af\u0647\u0631",
            ProviderName = "test",
            ExternalCompanyId = "kgol-v2-001",
            Ticker = "\u06a9\u06af\u0644",
            TseSymbol = "\u06a9\u06af\u0644",
            CompanySymbol = "\u06a9\u06af\u0644",
            LastSynchronizedAt = now
        });

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyShpnaId,
            Name = "\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0627\u0635\u0641\u0647\u0627\u0646",
            ProviderName = "test",
            ExternalCompanyId = "shpna-v2-001",
            Ticker = "\u0634\u067e\u0646\u0627",
            TseSymbol = "\u0634\u067e\u0646\u0627",
            CompanySymbol = "\u0634\u067e\u0646\u0627",
            LastSynchronizedAt = now
        });

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyShbandarId,
            Name = "\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0628\u0646\u062f\u0631\u0639\u0628\u0627\u0633",
            ProviderName = "test",
            ExternalCompanyId = "shbandar-v2-001",
            Ticker = "\u0634\u0628\u0646\u062f\u0631",
            TseSymbol = "\u0634\u0628\u0646\u062f\u0631",
            CompanySymbol = "\u0634\u0628\u0646\u062f\u0631",
            LastSynchronizedAt = now
        });

        var kchadInstrumentId = Guid.Parse("51000000-0000-0000-0000-100000000002");
        var kgolInstrumentId = Guid.Parse("51000000-0000-0000-0000-100000000003");
        var shpnaInstrumentId = Guid.Parse("51000000-0000-0000-0000-100000000004");
        var shbandarInstrumentId = Guid.Parse("51000000-0000-0000-0000-100000000005");

        db.TradingInstruments.AddRange(
            new TradingInstrumentRow
            {
                Id = kchadInstrumentId,
                ProviderName = "StockMarketDb",
                ExternalInstrumentId = Guid.NewGuid(),
                InstrumentCode = 2002,
                Symbol = "KCHAD",
                Name = "KCHAD",
                NormalizedCompanyId = companyKchadId,
                IsActive = true,
                SourceChangedAt = now,
                LastSynchronizedAt = now
            },
            new TradingInstrumentRow
            {
                Id = kgolInstrumentId,
                ProviderName = "StockMarketDb",
                ExternalInstrumentId = Guid.NewGuid(),
                InstrumentCode = 2003,
                Symbol = "KGOL",
                Name = "KGOL",
                NormalizedCompanyId = companyKgolId,
                IsActive = true,
                SourceChangedAt = now,
                LastSynchronizedAt = now
            },
            new TradingInstrumentRow
            {
                Id = shpnaInstrumentId,
                ProviderName = "StockMarketDb",
                ExternalInstrumentId = Guid.NewGuid(),
                InstrumentCode = 2004,
                Symbol = "SHPNA",
                Name = "SHPNA",
                NormalizedCompanyId = companyShpnaId,
                IsActive = true,
                SourceChangedAt = now,
                LastSynchronizedAt = now
            },
            new TradingInstrumentRow
            {
                Id = shbandarInstrumentId,
                ProviderName = "StockMarketDb",
                ExternalInstrumentId = Guid.NewGuid(),
                InstrumentCode = 2005,
                Symbol = "SHBANDAR",
                Name = "SHBANDAR",
                NormalizedCompanyId = companyShbandarId,
                IsActive = true,
                SourceChangedAt = now,
                LastSynchronizedAt = now
            });

        db.IntradayTradeSnapshots.Add(new IntradayTradeSnapshotRow
        {
            Id = Guid.NewGuid(),
            ProviderName = "StockMarketDb",
            ExternalSnapshotId = Guid.NewGuid(),
            TradingInstrumentId = kchadInstrumentId,
            TradingDate = today,
            TradingTime = new TimeOnly(12, 30),
            ClosingPrice = 10_115m,
            LastTradedPrice = 26_350m,
            PriceChange = 115m,
            PriceYesterday = 10_000m,
            ReceivedAt = now
        });

        db.DailyInstrumentTrades.AddRange(
            new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(),
                ProviderName = "StockMarketDb",
                ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = kgolInstrumentId,
                TradingDate = today.AddDays(-1),
                ClosingPrice = 2_025m,
                LastTradedPrice = 2_110m,
                PriceChange = 25m,
                PriceYesterday = 2_000m,
                SourceInsertedAt = now.AddDays(-1)
            },
            new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(),
                ProviderName = "StockMarketDb",
                ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = shpnaInstrumentId,
                TradingDate = today.AddDays(-1),
                ClosingPrice = 1_0088m,
                LastTradedPrice = 8_120m,
                PriceChange = 88m,
                PriceYesterday = 10_000m,
                SourceInsertedAt = now.AddDays(-1)
            },
            new DailyInstrumentTradeRow
            {
                Id = Guid.NewGuid(),
                ProviderName = "StockMarketDb",
                ExternalTradeId = Guid.NewGuid(),
                TradingInstrumentId = shbandarInstrumentId,
                TradingDate = today.AddDays(-1),
                ClosingPrice = 10_035m,
                LastTradedPrice = 7_340m,
                PriceChange = 35m,
                PriceYesterday = 10_000m,
                SourceInsertedAt = now.AddDays(-1)
            });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "hafari-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 5.2m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kchad-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 9.73m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kchad-v2-001",
            MetricCode = "LATEST_PRICE",
            MetricVersion = "v1",
            CalculationPolicyVersion = "LATEST_PRICE_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 26350m,
            Unit = "Price",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kchad-v2-001",
            MetricCode = "DAILY_CHANGE_PCT",
            MetricVersion = "v1",
            CalculationPolicyVersion = "DAILY_CHANGE_PCT_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 1.15m,
            Unit = "Percent",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kchad-v2-001",
            MetricCode = "MONTHLY_SALES_YTD",
            MetricVersion = "v1",
            CalculationPolicyVersion = "monthly-sales-ytd-source-v1",
            PeriodType = "Monthly",
            PeriodStart = new DateOnly(2026, 5, 1),
            PeriodEnd = new DateOnly(2026, 5, 31),
            Value = 787_016_400_000_000m,
            Unit = "Amount",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kchad-v2-001",
            MetricCode = "MONTHLY_SALES_YTD_PREVIOUS_MONTH",
            MetricVersion = "v1",
            CalculationPolicyVersion = "monthly-sales-ytd-previous-month-source-v1",
            PeriodType = "Monthly",
            PeriodStart = new DateOnly(2026, 5, 1),
            PeriodEnd = new DateOnly(2026, 5, 31),
            Value = 605_344_668_000_000m,
            Unit = "Amount",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kgol-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 4.12m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kgol-v2-001",
            MetricCode = "LATEST_PRICE",
            MetricVersion = "v1",
            CalculationPolicyVersion = "LATEST_PRICE_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 2110m,
            Unit = "Price",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "kgol-v2-001",
            MetricCode = "DAILY_CHANGE_PCT",
            MetricVersion = "v1",
            CalculationPolicyVersion = "DAILY_CHANGE_PCT_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 1.25m,
            Unit = "Percent",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shpna-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 5.17m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shpna-v2-001",
            MetricCode = "LATEST_PRICE",
            MetricVersion = "v1",
            CalculationPolicyVersion = "LATEST_PRICE_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 8120m,
            Unit = "Price",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shpna-v2-001",
            MetricCode = "DAILY_CHANGE_PCT",
            MetricVersion = "v1",
            CalculationPolicyVersion = "DAILY_CHANGE_PCT_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 0.88m,
            Unit = "Percent",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shbandar-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 5.06m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shbandar-v2-001",
            MetricCode = "LATEST_PRICE",
            MetricVersion = "v1",
            CalculationPolicyVersion = "LATEST_PRICE_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 7340m,
            Unit = "Price",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shbandar-v2-001",
            MetricCode = "DAILY_CHANGE_PCT",
            MetricVersion = "v1",
            CalculationPolicyVersion = "DAILY_CHANGE_PCT_v1",
            PeriodType = "TrailingTwelveMonths",
            PeriodStart = periodStart,
            PeriodEnd = periodEnd,
            Value = 0.35m,
            Unit = "Percent",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });
    }
}

// â”€â”€â”€ V2 inconsistent-lookup factory (consistency guardrail) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

public sealed class V2InconsistentLookupApiFactory : AiFacadeApiFactory
{
    private readonly string _dbName = $"v2-inconsistent-lookup-{Guid.NewGuid():N}";
    private bool _seeded;
    private readonly object _seedLock = new();

    protected override bool ForceV1Orchestration => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["AiOrchestration:Mode"] = "MicrosoftAgentFrameworkV2"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            ReplaceIngestionDbContext(services, _dbName);
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(_ => new V2InconsistentLookupFakeAiModelClient());
        });
    }

    public void EnsureSeeded()
    {
        EnsureBillingSeeded();
        if (_seeded) return;
        lock (_seedLock)
        {
            if (_seeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            SeedLookupData(db);
            db.SaveChanges();
            _seeded = true;
        }
    }

    private static void SeedLookupData(FinancialIngestionDbContext db)
    {
        var companyId = Guid.Parse("50000000-0000-0000-0000-200000000001");
        var now = DateTimeOffset.UtcNow;

        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = companyId,
            Name = "Ù¾ØªØ±ÙˆØ´ÛŒÙ…ÛŒ Ø¨Ù†Ø¯Ø±Ø§Ù…Ø§Ù…",
            ProviderName = "test",
            ExternalCompanyId = "shabandar-v2-001",
            TseSymbol = "Ø´Ø¨Ù†Ø¯Ø±",
            CompanySymbol = "Ø´Ø¨Ù†Ø¯Ø±",
            LastSynchronizedAt = now
        });

        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(),
            ExternalCompanyId = "shabandar-v2-001",
            MetricCode = "PE_TTM",
            MetricVersion = "v1",
            CalculationPolicyVersion = "PE_TTM_v1",
            PeriodType = "ThreeMonths",
            PeriodStart = new DateOnly(2025, 1, 1),
            PeriodEnd = new DateOnly(2025, 3, 31),
            Value = 5.06m,
            Unit = "Ratio",
            ObservedAt = now,
            LastSynchronizedAt = now,
            WarningsJson = "[]",
            SourceEvidenceJson = "[]",
            DependencyEvidenceJson = "[]"
        });
    }
}

// Fake whose turn-2 prose contradicts the deterministic table (states "7.88" instead of 5.06).
internal sealed class V2InconsistentLookupFakeAiModelClient : IAiModelClient
{
    public AiModelProviderDescriptor Descriptor { get; } = new(
        "V2InconsistentLookupFake",
        "fake-v2",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        // Turn 2: continuation after tool execution â€” author CONFLICTING prose.
        if (request.PreviousResponseId is not null)
        {
            return Task.FromResult(new AiModelResult(
                Text: "Ù†Ø³Ø¨Øª P/E Ù†Ù…Ø§Ø¯ Ø´Ø¨Ù†Ø¯Ø± Ø¨Ø±Ø§Ø¨Ø± Ø§Ø³Øª Ø¨Ø§ 7.88",
                StructuredJson: null,
                ToolCalls: [],
                Usage: MakeUsage(request)));
        }

        // Turn 1: fire the lookup tool.
        if (request.Tools is { Count: > 0 })
        {
            return Task.FromResult(new AiModelResult(
                Text: null,
                StructuredJson: null,
                ToolCalls: [new AiToolCall(
                    "v2-inconsistent-call-1",
                    "lookup_symbol_metrics",
                    "{\"query\":\"pe Ø´Ø¨Ù†Ø¯Ø± Ú†Ù‚Ø¯Ø± Ø§Ø³ØªØŸ\"}")],
                Usage: MakeUsage(request, usedTools: true),
                ResponseId: $"fake-v2-resp-{request.CorrelationId}"));
        }

        var json = request.StructuredOutput?.SchemaName switch
        {
            "SymbolLookupParseOutput" =>
                """{"detectedLanguage":"fa","pairs":[{"symbolName":"Ø´Ø¨Ù†Ø¯Ø±","metricTerm":"pe"}],"clarificationRequired":false,"clarificationMessage":null}""",
            _ => "{}"
        };

        return Task.FromResult(new AiModelResult(
            Text: null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: MakeUsage(request)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey,
            Available: true, DateTimeOffset.UtcNow, "OK"));

    private AiExecutionUsageFacts MakeUsage(AiModelRequest request, bool usedTools = false) =>
        new(request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
            AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0,
            InputTokens: 10, OutputTokens: 4, UsedTools: usedTools);

}

// â”€â”€â”€ V2 composite fake for scanner â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
// Handles the three call types that occur in a V2 scanner flow:
//   1. V2 outer agent, turn 1 â€” tools present, no PreviousResponseId â†’ return screen_stocks tool call
//   2. V2 outer agent, turn 2 â€” PreviousResponseId set â†’ return final text
//   3. Internal ScannerParsing / ExplanationGeneration structured output calls
public sealed class V2MonthlySalesRoutingFakeAiModelClient : IAiModelClient
{
    private int _outerToolSelectionCalls;
    private int _completionCalls;

    public int OuterToolSelectionCalls => _outerToolSelectionCalls;
    public int CompletionCalls => _completionCalls;

    public AiModelProviderDescriptor Descriptor { get; } = new(
        "V2MonthlySalesRoutingFake",
        "fake-v2",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _completionCalls);
        if (request.Tools is { Count: > 0 })
        {
            Interlocked.Increment(ref _outerToolSelectionCalls);
            return Task.FromResult(new AiModelResult(
                Text: "Monthly sales did not return directly. If you want, I can clarify the metric.",
                StructuredJson: null,
                ToolCalls: [],
                Usage: MakeUsage(request)));
        }

        var json = request.StructuredOutput?.SchemaName switch
        {
            "QueryInterpretationProposal_v2" when IsIndustryComparison(request) => BuildIndustryComparisonProposal(request),
            "SymbolLookupParseOutput" => BuildSymbolLookupParseJson(request),
            _ => "{}"
        };

        return Task.FromResult(new AiModelResult(
            Text: null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: MakeUsage(request)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey,
            Available: true, DateTimeOffset.UtcNow, "OK"));

    private AiExecutionUsageFacts MakeUsage(AiModelRequest request) =>
        new(request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
            AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0,
            InputTokens: 10, OutputTokens: 4, UsedTools: false);

    private static string? UserMessage(AiModelRequest request) =>
        request.Messages.LastOrDefault(message => message.Role == AiMessageRole.User)?.Content;

    private static bool IsIndustryComparison(AiModelRequest request) =>
        UserMessage(request)?.Contains("\u06a9\u06af\u0647\u0631", StringComparison.Ordinal) == true;

    private static string BuildIndustryComparisonProposal(AiModelRequest request)
    {
        var message = UserMessage(request) ?? string.Empty;
        var industryMention = message.Contains("\u0634\u0631\u06a9\u062a\u200c\u0647\u0627\u06cc", StringComparison.Ordinal)
            ? message.Contains("\u0647\u0645\u200c\u06af\u0631\u0648\u0647", StringComparison.Ordinal)
                ? "\u0634\u0631\u06a9\u062a\u200c\u0647\u0627\u06cc \u0647\u0645\u200c\u06af\u0631\u0648\u0647"
                : "\u0634\u0631\u06a9\u062a\u200c\u0647\u0627\u06cc \u0635\u0646\u0639\u062a \u062e\u0648\u062f\u0634"
            : message.Contains("\u0647\u0645\u200c\u0635\u0646\u0639\u062a", StringComparison.Ordinal)
                ? "\u0647\u0645\u200c\u0635\u0646\u0639\u062a\u06cc\u200c\u0647\u0627"
                : message.Contains("\u0635\u0646\u0639\u062a\u0634", StringComparison.Ordinal)
                    ? "\u0635\u0646\u0639\u062a\u0634"
                    : message.Contains("\u0647\u0645\u200c\u06af\u0631\u0648\u0647", StringComparison.Ordinal)
                        ? "\u0647\u0645\u200c\u06af\u0631\u0648\u0647"
                        : message.Contains("\u0635\u0646\u0639\u062a \u062e\u0648\u062f\u0634", StringComparison.Ordinal)
                            ? "\u0635\u0646\u0639\u062a \u062e\u0648\u062f\u0634"
                            : "\u0635\u0646\u0639\u062a";
        return JsonSerializer.Serialize(new
        {
            capabilityCodes = new[] { "symbol_vs_industry_relative_valuation" },
            missingSlots = Array.Empty<string>(),
            presentation = "Table",
            confidence = 0.99m,
            evidence = new[] { "same-industry comparison intent" },
            intent = "industry_comparison",
            entities = new object[]
            {
                new { text = "\u06a9\u06af\u0647\u0631", entityType = "company", scope = (string?)null, confidence = 1m },
                new { text = industryMention, entityType = "industry", scope = "same_industry", confidence = 0.99m }
            },
            metricHints = Array.Empty<string>()
        });
    }

    private static string BuildSymbolLookupParseJson(AiModelRequest request)
    {
        var userMessage = request.Messages.LastOrDefault(m => m.Role == AiMessageRole.User)?.Content ?? string.Empty;
        var metricTerm =
            userMessage.Contains("YTD \u062a\u0627 \u0645\u0627\u0647 \u0642\u0628\u0644", StringComparison.OrdinalIgnoreCase)
                ? "\u0641\u0631\u0648\u0634 YTD \u062a\u0627 \u0645\u0627\u0647 \u0642\u0628\u0644"
                : userMessage.Contains("YTD", StringComparison.OrdinalIgnoreCase)
                    ? "\u0641\u0631\u0648\u0634 YTD"
                    : userMessage.Contains("\u0645\u062a\u0648\u0633\u0637 \u0641\u0631\u0648\u0634", StringComparison.OrdinalIgnoreCase)
                        ? "\u0645\u062a\u0648\u0633\u0637 \u0641\u0631\u0648\u0634 12 \u0645\u0627\u0647\u0647"
                        : "\u0641\u0631\u0648\u0634 \u0645\u0627\u0647\u0627\u0646\u0647";

        var symbolName =
            userMessage.Contains("\u0686\u0627\u062f\u0631\u0645\u0644\u0648", StringComparison.OrdinalIgnoreCase)
                ? "\u0686\u0627\u062f\u0631\u0645\u0644\u0648"
                : userMessage.Contains("\u06a9\u0686\u0627\u062f", StringComparison.OrdinalIgnoreCase)
                    ? "\u06a9\u0686\u0627\u062f"
                    : userMessage.Contains("\u06af\u0644 \u06af\u0647\u0631", StringComparison.OrdinalIgnoreCase)
                        ? "\u06af\u0644 \u06af\u0647\u0631"
                        : userMessage.Contains("\u06af\u0644\u06af\u0647\u0631", StringComparison.OrdinalIgnoreCase)
                            ? "\u06af\u0644\u06af\u0647\u0631"
                            : userMessage.Contains("\u06a9\u06af\u0644", StringComparison.OrdinalIgnoreCase)
                                ? "\u06a9\u06af\u0644"
                    : userMessage.Contains("\u0646\u0627\u0645\u0648\u062c\u0648\u062f", StringComparison.OrdinalIgnoreCase)
                        ? "\u0646\u0627\u0645\u0648\u062c\u0648\u062f"
                        : null;

        if (symbolName is null)
        {
            return JsonSerializer.Serialize(new
            {
                detectedLanguage = "fa",
                pairs = Array.Empty<object>(),
                clarificationRequired = true,
                clarificationMessage = "\u0644\u0637\u0641\u0627\u064b \u0646\u0645\u0627\u062f \u0631\u0627 \u0645\u0634\u062e\u0635 \u06a9\u0646\u06cc\u062f."
            });
        }

        return JsonSerializer.Serialize(new
        {
            detectedLanguage = "fa",
            pairs = new[] { new { symbolName, metricTerm } },
            clarificationRequired = false,
            clarificationMessage = (string?)null
        });
    }
}

internal sealed class V2ScannerFakeAiModelClient : IAiModelClient
{
    public AiModelProviderDescriptor Descriptor { get; } = new(
        "V2ScannerFake",
        "fake-v2",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        // Turn 2: continuation after tool execution via previous_response_id
        if (request.PreviousResponseId is not null)
        {
            return Task.FromResult(new AiModelResult(
                Text: "I found 2 stocks matching your P/E criteria.",
                StructuredJson: null,
                ToolCalls: [],
                Usage: MakeUsage(request)));
        }

        // Turn 1: V2 outer agent turn â€” fire the screen_stocks tool
        if (request.Tools is { Count: > 0 })
        {
            return Task.FromResult(new AiModelResult(
                Text: null,
                StructuredJson: null,
                ToolCalls: [new AiToolCall(
                    "v2-scanner-call-1",
                    "screen_stocks",
                    "{\"query\":\"P/E below 6\"}")],
                Usage: MakeUsage(request, usedTools: true),
                ResponseId: $"fake-v2-resp-{request.CorrelationId}"));
        }

        // Internal structured output calls (ScannerParsing, ExplanationGeneration)
        var json = request.StructuredOutput?.SchemaName switch
        {
            "ScannerParseOutput" =>
                """{"detectedLanguage":"en","conditions":[{"userTerminology":"P/E","language":"en","operator":"LessThan","threshold":6.0,"periodHint":null,"growthComparison":null,"inferredDefault":false,"inferredReason":null}],"requestedColumns":[],"clarificationRequired":false,"clarificationMessage":null}""",
            "ScannerExplanationOutput" =>
                """{"explanationText":"Found 2 stocks with P/E below 6.","suggestedFollowUpQuestions":["Show ROE above 15","Filter market cap above 1B"]}""",
            _ => "{}"
        };

        return Task.FromResult(new AiModelResult(
            Text: null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: MakeUsage(request)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey,
            Available: true, DateTimeOffset.UtcNow, "OK"));

    private AiExecutionUsageFacts MakeUsage(AiModelRequest request, bool usedTools = false) =>
        new(request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
            AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0,
            InputTokens: 10, OutputTokens: 4, UsedTools: usedTools);

}

// â”€â”€â”€ V2 composite fake for symbol lookup â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
// Handles the three call types that occur in a V2 symbol lookup flow:
//   1. V2 outer agent, turn 1 â€” tools present, no PreviousResponseId â†’ return lookup_symbol_metrics call
//   2. V2 outer agent, turn 2 â€” PreviousResponseId set â†’ return final text
//   3. Internal SymbolLookupParsing structured output call
internal sealed class V2SymbolLookupFakeAiModelClient : IAiModelClient
{
    private int _outerToolSelectionCalls;
    private int _forceParserClarificationForChadormalu;
    private string? _lastParserUserMessage;

    public int OuterToolSelectionCalls => _outerToolSelectionCalls;
    public string? LastParserUserMessage => Volatile.Read(ref _lastParserUserMessage);

    public AiModelProviderDescriptor Descriptor { get; } = new(
        "V2LookupFake",
        "fake-v2",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.ToolCalling |
        AiModelCapability.StructuredOutput | AiModelCapability.UsageReporting |
        AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        // Turn 2: continuation after tool execution via previous_response_id
        if (request.PreviousResponseId is not null)
        {
            return Task.FromResult(new AiModelResult(
                Text: "Here are the P/E metrics for Ø­ÙØ§Ø±ÛŒ.",
                StructuredJson: null,
                ToolCalls: [],
                Usage: MakeUsage(request)));
        }

        // Turn 1: V2 outer agent turn â€” fire the lookup_symbol_metrics tool
        if (request.Tools is { Count: > 0 })
        {
            Interlocked.Increment(ref _outerToolSelectionCalls);
            return Task.FromResult(new AiModelResult(
                Text: null,
                StructuredJson: null,
                ToolCalls: [new AiToolCall(
                    "v2-lookup-call-1",
                    "lookup_symbol_metrics",
                    "{\"query\":\"PE Ø­ÙØ§Ø±ÛŒ Ú†Ù‚Ø¯Ø± Ø§Ø³ØªØŸ\"}")],
                Usage: MakeUsage(request, usedTools: true),
                ResponseId: $"fake-v2-resp-{request.CorrelationId}"));
        }

        // Internal structured output calls (SymbolLookupParsing)
        var json = request.StructuredOutput?.SchemaName switch
        {
            "SymbolLookupParseOutput" => BuildSymbolLookupParseJson(request),
            _ => "{}"
        };

        return Task.FromResult(new AiModelResult(
            Text: null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: MakeUsage(request)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey, Descriptor.ModelKey,
            Available: true, DateTimeOffset.UtcNow, "OK"));

    private AiExecutionUsageFacts MakeUsage(AiModelRequest request, bool usedTools = false) =>
        new(request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
            AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0,
            InputTokens: 10, OutputTokens: 4, UsedTools: usedTools);

    public void Reset()
    {
        Interlocked.Exchange(ref _outerToolSelectionCalls, 0);
        Interlocked.Exchange(ref _forceParserClarificationForChadormalu, 0);
        Volatile.Write(ref _lastParserUserMessage, null);
    }

    public void ForceParserClarificationForChadormalu() =>
        Interlocked.Exchange(ref _forceParserClarificationForChadormalu, 1);

    private string BuildSymbolLookupParseJson(AiModelRequest request)
    {
        var userMessage = request.Messages.LastOrDefault(m => m.Role == AiMessageRole.User)?.Content ?? string.Empty;
        Volatile.Write(ref _lastParserUserMessage, userMessage);
        if (Volatile.Read(ref _forceParserClarificationForChadormalu) == 1 &&
            userMessage.Contains("\u0686\u0627\u062f\u0631\u0645\u0644\u0648", StringComparison.OrdinalIgnoreCase))
        {
            return JsonSerializer.Serialize(new
            {
                detectedLanguage = "fa",
                pairs = Array.Empty<object>(),
                clarificationRequired = true,
                clarificationMessage = "\u0644\u0637\u0641\u0627\u064b \u0646\u0645\u0627\u062f \u0631\u0627 \u0645\u0634\u062e\u0635 \u06a9\u0646\u06cc\u062f."
            });
        }

        var symbol = userMessage.Contains("\u0686\u0627\u062f\u0631\u0645\u0644\u0648", StringComparison.OrdinalIgnoreCase)
            ? "\u0686\u0627\u062f\u0631\u0645\u0644\u0648"
            : userMessage.Contains("\u06a9\u0686\u0627\u062f", StringComparison.OrdinalIgnoreCase)
                ? "\u06a9\u0686\u0627\u062f"
                : userMessage.Contains("\u0634\u06af\u0644", StringComparison.OrdinalIgnoreCase)
                    ? "\u0634\u06af\u0644"
                : userMessage.Contains("\u06af\u0644 \u06af\u0647\u0631", StringComparison.OrdinalIgnoreCase)
                    ? "\u06af\u0644 \u06af\u0647\u0631"
                    : userMessage.Contains("\u06af\u0644\u06af\u0647\u0631", StringComparison.OrdinalIgnoreCase)
                        ? "\u06af\u0644\u06af\u0647\u0631"
                        : userMessage.Contains("\u06a9\u06af\u0644", StringComparison.OrdinalIgnoreCase)
                            ? "\u06a9\u06af\u0644"
                            : userMessage.Contains("\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0627\u0635\u0641\u0647\u0627\u0646", StringComparison.OrdinalIgnoreCase)
                                ? "\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0627\u0635\u0641\u0647\u0627\u0646"
                                : userMessage.Contains("\u0634\u067e\u0646\u0627", StringComparison.OrdinalIgnoreCase)
                                    ? "\u0634\u067e\u0646\u0627"
                                    : userMessage.Contains("\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0628\u0646\u062f\u0631\u0639\u0628\u0627\u0633", StringComparison.OrdinalIgnoreCase)
                                        ? "\u067e\u0627\u0644\u0627\u06cc\u0634 \u0646\u0641\u062a \u0628\u0646\u062f\u0631\u0639\u0628\u0627\u0633"
                                        : userMessage.Contains("\u0634\u0628\u0646\u062f\u0631", StringComparison.OrdinalIgnoreCase)
                                            ? "\u0634\u0628\u0646\u062f\u0631"
                                            : "\u062d\u0641\u0627\u0631\u06cc";

        var metricTerm =
            userMessage.Contains("\u062f\u0631\u0635\u062f \u062a\u063a\u06cc\u06cc\u0631 \u0642\u06cc\u0645\u062a", StringComparison.OrdinalIgnoreCase)
            || userMessage.Contains("\u062f\u0631\u0635\u062f \u062a\u063a\u06cc\u06cc\u0631 \u0631\u0648\u0632\u0627\u0646\u0647", StringComparison.OrdinalIgnoreCase)
            || userMessage.Contains("\u062a\u063a\u06cc\u06cc\u0631 \u0631\u0648\u0632\u0627\u0646\u0647", StringComparison.OrdinalIgnoreCase)
            || userMessage.Contains("\u062a\u063a\u06cc\u06cc\u0631 \u0642\u06cc\u0645\u062a", StringComparison.OrdinalIgnoreCase)
                ? "\u062f\u0631\u0635\u062f \u062a\u063a\u06cc\u06cc\u0631 \u0642\u06cc\u0645\u062a"
                : userMessage.Contains("\u0622\u062e\u0631\u06cc\u0646 \u0642\u06cc\u0645\u062a", StringComparison.OrdinalIgnoreCase)
                  || userMessage.Contains("\u0642\u06cc\u0645\u062a \u0627\u0645\u0631\u0648\u0632", StringComparison.OrdinalIgnoreCase)
                  || userMessage.Contains("\u0642\u06cc\u0645\u062a \u067e\u0627\u06cc\u0627\u0646\u06cc", StringComparison.OrdinalIgnoreCase)
                  || (userMessage.Contains("\u0642\u06cc\u0645\u062a", StringComparison.OrdinalIgnoreCase)
                      && !userMessage.Contains("\u0642\u06cc\u0645\u062a \u0628\u0647 \u0633\u0648\u062f", StringComparison.OrdinalIgnoreCase)
                      && !userMessage.Contains("\u0646\u0633\u0628\u062a \u0642\u06cc\u0645\u062a \u0628\u0647 \u0633\u0648\u062f", StringComparison.OrdinalIgnoreCase))
                    ? "\u0622\u062e\u0631\u06cc\u0646 \u0642\u06cc\u0645\u062a"
                    : "\u0646\u0633\u0628\u062a \u067e\u06cc \u0628\u0647 \u0627\u06cc";

        return $$"""{"detectedLanguage":"fa","pairs":[{"symbolName":"{{symbol}}","metricTerm":"{{metricTerm}}"}],"clarificationRequired":false,"clarificationMessage":null}""";
    }
}



