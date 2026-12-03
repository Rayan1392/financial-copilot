using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 180 end to end on the V2 path (AC-01–AC-04, AC-08, AC-09): the model's proposal (a fake) or the fixed rules
/// route the question; the card is computed from stored fund reports, charged one credit, stored and replayed; no data is
/// free; with the switch off nothing is answered. No provider call is made.
/// </summary>
public sealed class FundHolders180E2ETests : IClassFixture<FundHoldersApiFactory>
{
    private const string Capability = "fund_holders";
    private readonly FundHoldersApiFactory _factory;

    public FundHolders180E2ETests(FundHoldersApiFactory factory)
    {
        _factory = factory;
        factory.EnsureFundsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheModelsRoute_GivesTheCard_ForOneCredit_AndIsReplayedFromHistory()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, FundHoldersScriptedModel.ExitsQuestion);

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var card = root.GetProperty("fundHoldersCard");
        Assert.Equal("exits", card.GetProperty("measure").GetString());
        Assert.Equal(2, card.GetProperty("months").GetArrayLength());
        Assert.Equal("صندوق بتا", card.GetProperty("exits")[0].GetProperty("fundName").GetString());
        Assert.Contains("صندوق‌ها و فولاد", ValuationGaugeChat.Text(root));
        Assert.Contains(FundHoldersTextComposer.SourceLine, ValuationGaugeChat.Text(root));
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var messages = (await Feature148Chat.MessagesAsync(_factory, root.GetProperty("conversationId").GetGuid()))
            .GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(card.GetRawText(), messages[^1].GetProperty("assistantContent").GetProperty("fundHoldersCard").GetRawText());
    }

    [Fact]
    public async Task WithoutAProposal_TheFixedRules_GiveTheHolders()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "کدام صندوق‌ها فولاد دارند؟");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var card = root.GetProperty("fundHoldersCard");
        Assert.Equal("holders", card.GetProperty("measure").GetString());
        Assert.Equal("صندوق آلفا", Assert.Single(card.GetProperty("holders").EnumerateArray().ToArray()).GetProperty("fundName").GetString());
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task AShareNoFundHeld_IsOneSentence_AndFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "کدام صندوق‌ها فملی دارند؟");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(Missing(root));
        Assert.Contains("هیچ صندوقی فملی نداشت", ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    internal static bool Missing(JsonElement root) =>
        !root.TryGetProperty("fundHoldersCard", out var card) || card.ValueKind == JsonValueKind.Null;
}

/// <summary>With the switch off neither the model's route nor the fixed rules give a fund holders answer (AC-09).</summary>
public sealed class FundHolders180SwitchOffE2ETests : IClassFixture<FundHoldersOffApiFactory>
{
    private readonly FundHoldersOffApiFactory _factory;

    public FundHolders180SwitchOffE2ETests(FundHoldersOffApiFactory factory)
    {
        _factory = factory;
        factory.EnsureFundsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheModelsRoute_SaysTheAnswerIsNotEnabled_AndIsFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, FundHoldersScriptedModel.ExitsQuestion);

        Assert.True(FundHolders180E2ETests.Missing(root));
        Assert.Contains(ChatCapabilityAvailability.FundHoldersUnavailableMessageFa, ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task TheFixedRules_DoNotMatch()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "کدام صندوق‌ها فولاد دارند؟");

        Assert.NotEqual("fund_holders", root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(FundHolders180E2ETests.Missing(root));
    }
}

public class FundHoldersApiFactory : Feature148CyclicalWavesChatApiFactory
{
    private readonly string _providerDbName = $"feature180-funds-{Guid.NewGuid():N}";
    private readonly object _fundSeedLock = new();
    private bool _fundsSeeded;

    protected virtual bool HoldersEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // Read while services are composed, so it must be a host setting.
        builder.UseSetting("FundHoldersAnswers:Enabled", HoldersEnabled ? "true" : "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<FinancialProviderDbContext>();
            services.RemoveAll<DbContextOptions<FinancialProviderDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FinancialProviderDbContext>>();
            services.AddDbContext<FinancialProviderDbContext>(options => options
                .UseInMemoryDatabase(_providerDbName)
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
            // The Feature 148 script answers the other questions; this one adds the fund holders proposal.
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(new FundHoldersScriptedModel(Fake));
        });
    }

    /// <summary>Two funds and two report months; Alpha holds فولاد, Beta left it in Aban; no fund holds فملی.</summary>
    public void EnsureFundsSeeded()
    {
        EnsureSeeded();
        if (_fundsSeeded) return;
        lock (_fundSeedLock)
        {
            if (_fundsSeeded) return;
            SeedAsync().GetAwaiter().GetResult();
            _fundsSeeded = true;
        }

        ResetRecorders();
    }

    private async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var resolver = scope.ServiceProvider.GetRequiredService<ICanonicalQueryEntityResolver>();
        var instruments = new Dictionary<string, Guid>();
        foreach (var (symbol, isin) in new[] { ("فولاد", "IRO1FOLD0001"), ("فملی", "IRO1MSMI0001") })
        {
            var entity = Assert.IsType<EntityResolutionResult.Resolved>(await resolver.ResolveMentionAsync(symbol)).Entity;
            var existing = await catalog.TradingInstruments
                .Where(row => row.NormalizedCompanyId == entity.CanonicalId && row.InstrumentIsin.StartsWith("IRO")).Select(row => row.Id).ToListAsync();
            if (existing.Count == 0)
            {
                var id = Guid.NewGuid();
                catalog.TradingInstruments.Add(new TradingInstrumentRow
                {
                    Id = id, ProviderName = "test", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = Random.Shared.NextInt64(1, long.MaxValue),
                    InstrumentIsin = isin, Symbol = symbol, Name = symbol, MarketCode = "1", InstrumentKind = "Share",
                    NormalizedCompanyId = entity.CanonicalId, IsActive = true
                });
                existing.Add(id);
            }

            instruments[symbol] = existing[0];
        }

        await catalog.SaveChangesAsync();

        var db = scope.ServiceProvider.GetRequiredService<FinancialProviderDbContext>();
        var now = DateTimeOffset.UtcNow;
        var alpha = Guid.NewGuid();
        var beta = Guid.NewGuid();
        db.InvestmentFunds.AddRange(Fund(alpha, "آلفا", now), Fund(beta, "بتا", now));
        var mehr = (new DateOnly(2026, 10, 22), "1405/07/30");
        var aban = (new DateOnly(2026, 11, 21), "1405/08/30");
        Line(db, Report(db, alpha, mehr), alpha, mehr, instruments["فولاد"], 0, 100, purchase: 1_000m);
        Line(db, Report(db, alpha, aban), alpha, aban, instruments["فولاد"], 100, 100);
        Line(db, Report(db, beta, mehr), beta, mehr, instruments["فولاد"], 300, 300);
        Line(db, Report(db, beta, aban), beta, aban, instruments["فولاد"], 300, 0, sale: 3_000m);
        await db.SaveChangesAsync();
    }

    private static InvestmentFundRow Fund(Guid id, string symbol, DateTimeOffset now) => new()
    {
        Id = id, FundName = $"صندوق {symbol}", NormalizedFundName = $"صندوق {symbol}", FundSymbol = null,
        ProviderName = FundMonthlyDisclosureProfile.ProviderName, IsActive = true, CreatedAtUtc = now, UpdatedAtUtc = now
    };

    private static Guid Report(FinancialProviderDbContext db, Guid fund, (DateOnly Date, string Jalali) month)
    {
        var id = Guid.NewGuid();
        db.FundPortfolioReports.Add(new FundPortfolioReportRow
        {
            Id = id, FundId = fund, ProviderName = FundMonthlyDisclosureProfile.ProviderName, ReportType = FundPortfolioReportType.MonthlyPortfolio,
            PeriodEndDate = month.Date, PeriodEndJalali = month.Jalali, OriginalFileName = "report.xlsx", FileSha256 = id.ToString("N"),
            RawStorageKey = id.ToString("N"), RawMimeType = "application/vnd.ms-excel", ParserProfileVersion = FundMonthlyDisclosureProfile.Version,
            ParseStatus = FundPortfolioParseStatus.Parsed, SourceRevision = 1, ImportedAtUtc = DateTimeOffset.UtcNow, IsActive = true
        });
        return id;
    }

    private static void Line(
        FinancialProviderDbContext db, Guid report, Guid fund, (DateOnly Date, string Jalali) month, Guid instrument,
        decimal beginning, decimal ending, decimal purchase = 0m, decimal sale = 0m)
    {
        var sheet = Guid.NewGuid();
        var name = FundSecurityName.Normalize("فولاد مبارکه");
        db.FundEquityPeriodActivities.Add(new FundEquityPeriodActivityRow
        {
            Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
            SecurityType = FundEquitySecurityType.OrdinaryEquity, TradingInstrumentId = instrument, RawSecurityName = name, NormalizedSecurityName = name,
            PurchasedQuantity = purchase > 0 ? ending - beginning : 0m, PurchaseCostAmount = purchase, SoldQuantity = sale > 0 ? beginning - ending : 0m,
            SaleProceedsAmount = sale, SourceLogicalRow = 1, SourceSheetId = sheet, ImportedAtUtc = DateTimeOffset.UtcNow,
            ParserProfileVersion = FundMonthlyDisclosureProfile.Version
        });
        foreach (var (state, quantity) in new[] { (FundPositionState.Beginning, beginning), (FundPositionState.Ending, ending) })
            db.FundEquityPositionSnapshots.Add(new FundEquityPositionSnapshotRow
            {
                Id = Guid.NewGuid(), ReportId = report, FundId = fund, PeriodContext = FundWorkbookPeriodContext.CurrentPeriod, PeriodEndDate = month.Date,
                PositionState = state, SecurityType = FundEquitySecurityType.OrdinaryEquity, TradingInstrumentId = instrument, RawSecurityName = name,
                NormalizedSecurityName = name, Quantity = quantity, MarketOrNetSaleValue = quantity * 10m,
                WeightOfTotalAssetsPercentage = state == FundPositionState.Ending && quantity > 0 ? 2m : null,
                ResolutionStatus = FundSecurityResolutionStatus.Resolved, SourceLogicalRow = 1, SourceSheetId = sheet,
                ImportedAtUtc = DateTimeOffset.UtcNow, ParserProfileVersion = FundMonthlyDisclosureProfile.Version
            });
    }
}

public sealed class FundHoldersOffApiFactory : FundHoldersApiFactory
{
    protected override bool HoldersEnabled => false;
}

/// <summary>The fund holders proposal a production model returns for one wording the fixed rules do not read; otherwise the Feature 148 script.</summary>
public sealed class FundHoldersScriptedModel(IAiModelClient inner) : IAiModelClient
{
    public const string ExitsQuestion = "صندوق‌ها در دو ماه اخیر با فولاد چه کردند؟";

    private static readonly string Proposal = JsonSerializer.Serialize(new
    {
        capabilityCodes = new[] { "fund_holders" },
        missingSlots = Array.Empty<string>(),
        presentation = (string?)null,
        confidence = 0.92m,
        evidence = Array.Empty<string>(),
        intent = "fund_holders",
        entities = new[] { new { text = "فولاد", entityType = "company", scope = (string?)null, confidence = 0.95m } },
        metricHints = Array.Empty<string>(),
        period = "recent_months",
        comparison = (string?)null,
        periodCount = 2,
        operations = new[] { "exits" },
        unsupportedParts = Array.Empty<string>()
    });

    public AiModelProviderDescriptor Descriptor => inner.Descriptor;

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        var schema = request.StructuredOutput?.SchemaName;
        var text = string.Join("\n", request.Messages.Where(message => message.Role == AiMessageRole.User).Select(message => message.Content));
        if (schema is "QueryInterpretationProposal_v2" or "QueryInterpretationProposal_v3" &&
            text.Replace('‌', ' ').Contains(ExitsQuestion.Replace('‌', ' '), StringComparison.Ordinal))
        {
            var usage = new AiExecutionUsageFacts(request.CorrelationId, Descriptor.ProviderKey, Descriptor.ModelKey,
                AiExecutionStatus.Completed, TimeSpan.Zero, AttemptNumber: 0, InputTokens: 10, OutputTokens: 4, UsedTools: false);
            return Task.FromResult(new AiModelResult(null, Proposal, [], usage));
        }

        return inner.CompleteAsync(request, cancellationToken);
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(AiModelRequest request, CancellationToken cancellationToken) =>
        inner.StreamAsync(request, cancellationToken);

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(AiEmbeddingRequest request, CancellationToken cancellationToken) =>
        inner.CreateEmbeddingsAsync(request, cancellationToken);

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) => inner.CheckHealthAsync(cancellationToken);
}
