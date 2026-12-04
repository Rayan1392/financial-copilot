using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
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
/// Feature 182 end to end on the V2 path (AC-03, AC-04, AC-09): the fixed rules or the model's proposal (a fake) route
/// the question; the card is computed from the stored lists, charged one credit, stored and replayed; an answer without
/// a card is free; with the switch off nothing is answered. No provider call is made.
/// </summary>
public sealed class MajorShareholders182E2ETests : IClassFixture<MajorShareholdersApiFactory>
{
    private const string Capability = "major_shareholders";
    private readonly MajorShareholdersApiFactory _factory;

    public MajorShareholders182E2ETests(MajorShareholdersApiFactory factory)
    {
        _factory = factory;
        factory.EnsureListsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheFixedRules_GiveTheCard_ForOneCredit_AndItIsReplayedFromHistory()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "سهامداران عمده فولاد");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var card = root.GetProperty("majorShareholdersCard");
        Assert.Equal(("list", "latest", 2),
            (card.GetProperty("view").GetString(), card.GetProperty("window").GetString(), card.GetProperty("schemaVersion").GetInt32()));
        Assert.Equal(3, card.GetProperty("holders").GetArrayLength());
        Assert.Equal("سازمان توسعه معادن", card.GetProperty("holders")[0].GetProperty("name").GetString());
        // The newest list was stored by a run that recorded the session it follows.
        Assert.Equal(("2026-12-02", true), (card.GetProperty("asOf").GetProperty("date").GetString(), card.GetProperty("asOf").GetProperty("afterSession").GetBoolean()));
        Assert.Equal(["latest", "d7", "d30", "d90"], card.GetProperty("changeSets").EnumerateArray().Select(set => set.GetProperty("window").GetString()));
        Assert.Contains("سهامداران عمدهٔ فولاد — پس از معاملات ۱۴۰۵/۰۹/۱۱", ValuationGaugeChat.Text(root));
        Assert.Contains(MajorShareholdersTextComposer.SourceLine, ValuationGaugeChat.Text(root));
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);

        var messages = (await Feature148Chat.MessagesAsync(_factory, root.GetProperty("conversationId").GetGuid()))
            .GetProperty("messages").EnumerateArray().ToArray();
        Assert.Equal(card.GetRawText(), messages[^1].GetProperty("assistantContent").GetProperty("majorShareholdersCard").GetRawText());
    }

    [Fact]
    public async Task AChangeQuestion_OpensTheChanges_WithWhoBoughtAndSold()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "خرید و فروش سهامداران عمده فولاد");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        var card = root.GetProperty("majorShareholdersCard");
        Assert.Equal("changes", card.GetProperty("view").GetString());
        var latest = card.GetProperty("changeSets")[0];
        Assert.Equal([("صندوق بازنشستگی", "increased"), ("سرمایه گذاری صدرتامین", "decreased")],
            latest.GetProperty("items").EnumerateArray().Select(item => (item.GetProperty("name").GetString(), item.GetProperty("kind").GetString())));
        Assert.Equal(50m, latest.GetProperty("bought").GetProperty("shares").GetDecimal());
        Assert.False(latest.GetProperty("capitalChanged").GetBoolean());
        Assert.Contains("• خرید: صندوق بازنشستگی — ۵۰ سهم", ValuationGaugeChat.Text(root));
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task AShareTheLatestSessionLeftUnchanged_ShowsNoChange_DatedByThatSession()
    {
        // Change 181 «latest-session-date» (BUG-102, AC-06): the list of 2 December was read the same after 3 December.
        await _factory.SetConfirmedThroughAsync(new DateOnly(2026, 12, 3));
        try
        {
            var root = await ValuationGaugeChat.AskAsync(_factory, "خرید و فروش سهامداران عمده فولاد");

            var card = root.GetProperty("majorShareholdersCard");
            Assert.Equal((2, "changes", "latest"),
                (card.GetProperty("schemaVersion").GetInt32(), card.GetProperty("view").GetString(), card.GetProperty("window").GetString()));
            Assert.Equal(("2026-12-03", true), (card.GetProperty("asOf").GetProperty("date").GetString(), card.GetProperty("asOf").GetProperty("afterSession").GetBoolean()));
            Assert.Equal("2026-12-02", card.GetProperty("lastChange").GetProperty("date").GetString());
            var latest = card.GetProperty("changeSets")[0];
            Assert.Equal(0, latest.GetProperty("items").GetArrayLength());
            Assert.Equal("2026-12-03", latest.GetProperty("base").GetProperty("date").GetString());
            var text = ValuationGaugeChat.Text(root);
            Assert.Contains("سهامداران عمدهٔ فولاد — پس از معاملات ۱۴۰۵/۰۹/۱۲ · بدون تغییر از ۱۴۰۵/۰۹/۱۱", text);
            Assert.Contains("در آخرین روز معاملاتی (۱۴۰۵/۰۹/۱۲) فهرست تغییری نکرد؛ آخرین تغییر در ۱۴۰۵/۰۹/۱۱ بود.", text);
            Assert.DoesNotContain("• خرید:", text);
        }
        finally
        {
            await _factory.SetConfirmedThroughAsync(null);
        }
    }

    [Fact]
    public async Task AFreeWording_GoesThroughTheModelsProposal()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, MajorShareholdersScriptedModel.SellersQuestion);

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.Equal("changes", root.GetProperty("majorShareholdersCard").GetProperty("view").GetString());
        Assert.Equal(1m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task AShareWithoutAStoredList_IsOneSentence_AndFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "سهامداران عمده فملی");

        Assert.Equal(Capability, root.GetProperty("semanticCapabilityCode").GetString());
        Assert.True(Missing(root));
        Assert.Contains("برای فملی هنوز فهرست سهامداران عمده ثبت نشده است.", ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task TheAvailabilityEndpoint_SaysTheAnswerIsOn()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);

        Assert.True(availability.GetProperty("majorShareholders").GetBoolean());
    }

    internal static bool Missing(JsonElement root) =>
        !root.TryGetProperty("majorShareholdersCard", out var card) || card.ValueKind == JsonValueKind.Null;
}

/// <summary>With the switch off neither the fixed rules nor the model's route give the answer (AC-03).</summary>
public sealed class MajorShareholders182SwitchOffE2ETests : IClassFixture<MajorShareholdersOffApiFactory>
{
    private readonly MajorShareholdersOffApiFactory _factory;

    public MajorShareholders182SwitchOffE2ETests(MajorShareholdersOffApiFactory factory)
    {
        _factory = factory;
        factory.EnsureListsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheFixedRules_DoNotMatch()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, "تغییرات سهامداران درصدی فولاد");

        Assert.True(MajorShareholders182E2ETests.Missing(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task TheModelsRoute_SaysTheAnswerIsNotEnabled_AndIsFree()
    {
        var root = await ValuationGaugeChat.AskAsync(_factory, MajorShareholdersScriptedModel.SellersQuestion);

        Assert.True(MajorShareholders182E2ETests.Missing(root));
        Assert.Contains(ChatCapabilityAvailability.MajorShareholdersUnavailableMessageFa, ValuationGaugeChat.Text(root));
        Assert.Equal(0m, root.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
    }

    [Fact]
    public async Task TheAvailabilityEndpoint_SaysTheAnswerIsOff()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);

        Assert.False(availability.GetProperty("majorShareholders").GetBoolean());
    }
}

public class MajorShareholdersApiFactory : Feature148CyclicalWavesChatApiFactory
{
    private readonly string _providerDbName = $"feature182-funds-{Guid.NewGuid():N}";
    private readonly object _seedLock = new();
    private bool _seeded;

    protected virtual bool AnswersEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // Read while services are composed, so it must be a host setting.
        builder.UseSetting("MajorShareholdersAnswers:Enabled", AnswersEnabled ? "true" : "false");
        builder.ConfigureTestServices(services =>
        {
            // The fixed rules ask the fund alias catalog whether the named share is a fund; it reads this context.
            services.RemoveAll<FinancialProviderDbContext>();
            services.RemoveAll<DbContextOptions<FinancialProviderDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FinancialProviderDbContext>>();
            services.AddDbContext<FinancialProviderDbContext>(options => options
                .UseInMemoryDatabase(_providerDbName)
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
            // The Feature 148 script answers the other questions; this one adds the major shareholders proposal.
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(new MajorShareholdersScriptedModel(Fake));
        });
    }

    /// <summary>فولاد has two stored lists (1 and 2 December 2026); فملی is a listed share without a list.</summary>
    public void EnsureListsSeeded()
    {
        EnsureSeeded();
        if (_seeded) return;
        lock (_seedLock)
        {
            if (_seeded) return;
            SeedAsync().GetAwaiter().GetResult();
            _seeded = true;
        }

        ResetRecorders();
    }

    private async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var resolver = scope.ServiceProvider.GetRequiredService<ICanonicalQueryEntityResolver>();
        var instruments = new Dictionary<string, TradingInstrumentRow>();
        foreach (var (symbol, isin, code) in new[] { ("فولاد", "IRO1FOLD0001", 46348559193224090L), ("فملی", "IRO1MSMI0001", 35425587644337450L) })
        {
            var entity = Assert.IsType<EntityResolutionResult.Resolved>(await resolver.ResolveMentionAsync(symbol)).Entity;
            var row = new TradingInstrumentRow
            {
                Id = Guid.NewGuid(), ProviderName = "test-182", ExternalInstrumentId = Guid.NewGuid(), InstrumentCode = code,
                InstrumentIsin = isin, Symbol = symbol, Name = symbol, MarketCode = "1", InstrumentKind = "Share",
                NormalizedCompanyId = entity.CanonicalId, IsActive = true, LastSynchronizedAt = DateTimeOffset.UtcNow
            };
            db.TradingInstruments.Add(row);
            instruments[symbol] = row;
        }

        var run = new MajorShareholderSyncRunRow
        {
            Id = Guid.NewGuid(), Trigger = nameof(ShareholderSyncTrigger.Scheduled), Scope = nameof(ShareholderSyncScope.AllSymbols),
            RequestedBy = "schedule", Status = nameof(ShareholderSyncStatus.Completed), RequestedAt = DateTimeOffset.UtcNow,
            PublishedFor = new DateOnly(2026, 12, 5), AfterSession = new DateOnly(2026, 12, 2)
        };
        db.MajorShareholderSyncRuns.Add(run);
        var foolad = instruments["فولاد"];
        db.MajorShareholderSnapshots.Add(Snapshot(foolad, new DateOnly(2026, 12, 1), Guid.NewGuid(),
            ("سازمان توسعه معادن", 1_000, 10m), ("سرمايه گذاري صدرتامين", 600, 6m), ("صندوق بازنشستگي", 300, 3m)));
        db.MajorShareholderSnapshots.Add(Snapshot(foolad, new DateOnly(2026, 12, 2), run.Id,
            ("سازمان توسعه معادن", 1_000, 10m), ("سرمايه گذاري صدرتامين", 550, 5.5m), ("صندوق بازنشستگي", 350, 3.5m)));
        await db.SaveChangesAsync();
    }

    /// <summary>Sets the confirmed session of فولاد's newest list (2 December); null restores the seeded state.</summary>
    public async Task SetConfirmedThroughAsync(DateOnly? session)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var newest = await db.MajorShareholderSnapshots.SingleAsync(row => row.ObservedOn == new DateOnly(2026, 12, 2));
        newest.ConfirmedThrough = session;
        await db.SaveChangesAsync();
    }

    private static MajorShareholderSnapshotRow Snapshot(
        TradingInstrumentRow instrument, DateOnly day, Guid runId, params (string Name, decimal Shares, decimal Percent)[] holders)
    {
        var list = ShareholderList.From(holders.Select(holder => new ShareholderSourceRow(holder.Name, holder.Shares, holder.Percent)));
        var id = Guid.NewGuid();
        return new MajorShareholderSnapshotRow
        {
            Id = id, TradingInstrumentId = instrument.Id, InstrumentCode = instrument.InstrumentCode, ObservedOn = day,
            FetchedAt = DateTimeOffset.UtcNow, Fingerprint = list.Fingerprint, HolderCount = list.Holdings.Count,
            TotalPercent = list.TotalPercent, SyncRunId = runId,
            Holdings = list.Holdings.Select(holding => new MajorShareholderHoldingRow
            {
                Id = Guid.NewGuid(), SnapshotId = id, HolderName = holding.Name.Display, HolderNameKey = holding.Name.Key,
                NumberOfShares = holding.Shares, Percent = holding.Percent
            }).ToList()
        };
    }
}

public sealed class MajorShareholdersOffApiFactory : MajorShareholdersApiFactory
{
    protected override bool AnswersEnabled => false;
}

/// <summary>The proposal a production model returns for one wording the fixed rules do not read; otherwise the Feature 148 script.</summary>
public sealed class MajorShareholdersScriptedModel(IAiModelClient inner) : IAiModelClient
{
    public const string SellersQuestion = "کی داره فولاد می‌فروشه؟";

    private static readonly string Proposal = JsonSerializer.Serialize(new
    {
        capabilityCodes = new[] { "major_shareholders" },
        missingSlots = Array.Empty<string>(),
        presentation = (string?)null,
        confidence = 0.92m,
        evidence = Array.Empty<string>(),
        intent = "major_shareholders",
        entities = new[] { new { text = "فولاد", entityType = "company", scope = (string?)null, confidence = 0.95m } },
        metricHints = Array.Empty<string>(),
        period = (string?)null,
        comparison = (string?)null,
        periodCount = (int?)null,
        operations = new[] { "sellers" },
        unsupportedParts = Array.Empty<string>()
    });

    public AiModelProviderDescriptor Descriptor => inner.Descriptor;

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        var schema = request.StructuredOutput?.SchemaName;
        var text = string.Join("\n", request.Messages.Where(message => message.Role == AiMessageRole.User).Select(message => message.Content));
        if (schema is "QueryInterpretationProposal_v2" or "QueryInterpretationProposal_v3" &&
            text.Replace('‌', ' ').Contains(SellersQuestion.Replace('‌', ' '), StringComparison.Ordinal))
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
