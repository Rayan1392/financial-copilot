using System.Text.Json;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.NadpcoApi;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 077 «production-sales-quantity-chart» end to end on the V2 path (AC-07, AC-08, AC-14): a production question is
/// answered from stored line items for two credits, persisted and replayed. No provider or model call is made.
/// </summary>
public sealed class ProductionSalesTrend077E2ETests : IClassFixture<ProductionSalesTrendApiFactory>
{
    private const string Capability = "production_sales_trend";
    private readonly ProductionSalesTrendApiFactory _factory;

    public ProductionSalesTrend077E2ETests(ProductionSalesTrendApiFactory factory)
    {
        _factory = factory;
        factory.EnsureProductionSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task AProductionQuestion_IsAnswered_ForTwoCredits_AndReplayedFromHistory()
    {
        var key = Guid.NewGuid();
        var root = await ValuationGaugeChat.AskAsync(_factory, "روند تولید و فروش فولاد", key);

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var result = root.GetProperty("productionSalesTrendResult");
        Assert.Equal("فولاد", result.GetProperty("companySymbol").GetString());
        Assert.Equal("تن", result.GetProperty("unit").GetString());
        Assert.Equal(6, result.GetProperty("latestMonth").GetInt32());
        Assert.Equal(112m, result.GetProperty("latestProduction").GetProperty("value").GetDecimal());
        Assert.Equal(90m, result.GetProperty("latestSales").GetProperty("value").GetDecimal());
        Assert.Equal(12, result.GetProperty("pairs").GetArrayLength());
        Assert.Contains("فولاد", ValuationGaugeChat.Text(root));
        Assert.True(!root.TryGetProperty("monthlyActivityTrendResult", out var sales) || sales.ValueKind == JsonValueKind.Null);

        Assert.Equal(2m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Single(_factory.ReadUsageEntries(), entry => entry.IdempotencyKey == $"{key:N}:charge");
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        Assert.Contains("روند فروش ماهانه فولاد", Suggestions(root));
        Assert.DoesNotContain(Suggestions(root), message => message.Contains("تولید", StringComparison.Ordinal));

        var messages = (await Feature148Chat.MessagesAsync(_factory, root.GetProperty("conversationId").GetGuid()))
            .GetProperty("messages").EnumerateArray().ToArray();
        var replayed = messages[^1].GetProperty("assistantContent").GetProperty("productionSalesTrendResult");
        Assert.Equal(result.GetRawText(), replayed.GetRawText());
    }

    [Theory]
    [InlineData("نمودار تولید فولاد", 12)]
    [InlineData("تولید فولاد", 12)]
    [InlineData("تولید ماهانه فولاد", 12)]
    [InlineData("روند تولید فولاد در ۶ ماه اخیر", 6)]
    public async Task ProductionWordings_GetTheProductionAnswer(string question, int pairs)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal(pairs, root.GetProperty("productionSalesTrendResult").GetProperty("pairs").GetArrayLength());
    }

    [Theory]
    [InlineData("روند فروش ماهانه فولاد")]
    [InlineData("چارت فروش فولاد")]
    [InlineData("کیفیت فروش فولاد")]
    [InlineData("تفسیر روند تولید فولاد")]
    public async Task OtherQuestions_KeepTheirRoute(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.NotEqual(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(Missing(root));
    }

    [Fact]
    public async Task ACompanyWithoutProductQuantities_GetsOneSentence_TheSalesButton_AndNoCharge()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "روند تولید و فروش فملی");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(Missing(root));
        Assert.Contains("خدمات", ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Contains("روند فروش ماهانه فملی", Suggestions(root));
    }

    [Fact]
    public async Task AnUnknownSymbol_IsNotCharged()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "روند تولید و فروش ناشناسنماد");

        Assert.True(Missing(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task AvailabilityEndpoint_ReportsTheCapability() =>
        Assert.True((await ValuationGaugeChat.AvailabilityAsync(_factory)).GetProperty("productionSalesTrend").GetBoolean());

    internal static bool Missing(JsonElement root) =>
        !root.TryGetProperty("productionSalesTrendResult", out var payload) || payload.ValueKind == JsonValueKind.Null;

    private static string[] Suggestions(JsonElement root) =>
        root.TryGetProperty("suggestedActions", out var actions) && actions.ValueKind == JsonValueKind.Array
            ? actions.EnumerateArray().Select(action => action.GetProperty("message").GetString()!).ToArray()
            : [];
}

/// <summary>With the switch off every wording has the route it had before this answer existed (AC-07).</summary>
public sealed class ProductionSalesTrend077SwitchOffE2ETests : IClassFixture<ProductionSalesTrendOffApiFactory>
{
    private readonly ProductionSalesTrendOffApiFactory _factory;

    public ProductionSalesTrend077SwitchOffE2ETests(ProductionSalesTrendOffApiFactory factory)
    {
        _factory = factory;
        factory.EnsureProductionSeeded();
        factory.ResetRecorders();
    }

    [Theory]
    [InlineData("روند تولید و فروش فولاد")]
    [InlineData("نمودار تولید فولاد")]
    public async Task ProductionWordings_KeepTheExistingRoute(string question)
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, question);

        Assert.NotEqual("production_sales_trend", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(ProductionSalesTrend077E2ETests.Missing(root));
    }

    [Fact]
    public async Task AvailabilityEndpoint_HidesTheCapability() =>
        Assert.False((await ValuationGaugeChat.AvailabilityAsync(_factory)).GetProperty("productionSalesTrend").GetBoolean());
}

public class ProductionSalesTrendApiFactory : ValuationGaugeCardsApiFactory
{
    private readonly object _productionSeedLock = new();
    private bool _productionSeeded;

    protected override string ChatProvider => "NoavaranAmin";
    protected override string? GaugeSource => "CyclicalWaves";
    protected virtual bool ProductionEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // Read while services are composed, so it must be a host setting.
        builder.UseSetting("ProductionSalesTrend:Enabled", ProductionEnabled ? "true" : "false");
    }

    public void EnsureProductionSeeded()
    {
        EnsureGaugeSeeded();
        if (_productionSeeded) return;
        lock (_productionSeedLock)
        {
            if (_productionSeeded) return;
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            for (byte month = 1; month <= 12; month++)
            {
                Report(db, 1404, month, 100m + month, 80m);
                if (month <= 6) Report(db, 1405, month, 106m + month, 90m);
            }

            Report(db, 1405, 6, 0m, 0m, Feature148ChatFixtures.FameliNoavaranExternalId, "ServiceSales");
            db.SaveChanges();
            _productionSeeded = true;
        }

        ResetRecorders();
    }

    private static void Report(FinancialIngestionDbContext db, int year, byte month, decimal production, decimal sales,
        string company = Feature148ChatFixtures.FoladNoavaranExternalId, string reportType = "ProductSales")
    {
        var (start, end) = JalaliDateResolver.ResolveMonth(year, month);
        var id = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = id, ProviderName = NadpcoApiCompanyNormalizer.NadpcoApiProviderName,
            ExternalCompanyId = company, ExternalReportId = id.ToString("N"),
            PeriodStart = start, PeriodEnd = end, SourcePayloadChecksum = id.ToString("N"), LastSynchronizedAt = DateTimeOffset.UtcNow,
            LogicalReportKey = id.ToString("N"), RevisionFingerprint = id.ToString("N"), IsAccepted = true,
            RevisionStatus = "Accepted", ReportType = reportType, OutputType = reportType == "ProductSales" ? 0 : null
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(), MonthlyReportId = id, SourceRowFingerprint = id.ToString("N"), ProductCode = "P", Title = "محصول",
            Unit = "تن", ProductionQuantity = production, SalesQuantity = sales, SalesAmount = 1_000m
        });
    }
}

public sealed class ProductionSalesTrendOffApiFactory : ProductionSalesTrendApiFactory
{
    protected override bool ProductionEnabled => false;
}
