using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.ValueObjects;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 phase 1 C1–C2: snapshots and crossings built from the engine input and stored by generation over SQLite.</summary>
public sealed class TechnicalSnapshot199Tests : IAsyncLifetime
{
    private const long Code = 46348559193224090;
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 18, 0, 0, TimeSpan.Zero);
    private SqliteConnection _connection = null!;
    private FinancialIngestionDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();
        _db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(_connection).Options);
        await _db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Builder_makes_a_daily_and_a_weekly_snapshot_with_a_stable_data_version()
    {
        var input = await Input(Wave(300));

        var (snapshots, signals) = TechnicalSnapshotBuilder.Build(input, eligible: true, haltMarketDays: 0, new TechnicalSnapshotSettings());

        Assert.Equal([TechnicalTimeframe.Daily, TechnicalTimeframe.Weekly], snapshots.Select(s => s.Timeframe));
        var daily = snapshots[0];
        Assert.Equal(input.Bars[^1].TradingDate, daily.TradingDate);
        Assert.Equal(300, daily.Bars);
        Assert.True(daily.Rating.Summary.ShowNeedle);
        Assert.NotNull(daily.MaDistancePercent["SMA200"]);
        Assert.Contains(daily.Pivots, pivot => pivot.Period == PivotPeriod.Monthly);
        Assert.Contains(daily.Pivots, pivot => pivot.Period == PivotPeriod.Daily && pivot.BasedOnTo == input.Bars[^1].TradingDate);
        Assert.Empty(snapshots[1].Pivots);
        Assert.NotEmpty(signals);
        Assert.All(signals, signal => Assert.True(signal.OccurredOn >= input.Bars[^60].TradingDate || signal.Timeframe == TechnicalTimeframe.Weekly));
        Assert.Equal(TechnicalSnapshotBuilder.DataVersion(input), TechnicalSnapshotBuilder.DataVersion(await Input(Wave(300))));
        Assert.NotEqual(TechnicalSnapshotBuilder.DataVersion(input), TechnicalSnapshotBuilder.DataVersion(await Input(Wave(300, lastClose: 1))));
    }

    [Fact]
    public async Task Unchanged_input_writes_nothing_and_a_changed_input_supersedes_the_current_row()
    {
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var first = TechnicalSnapshotBuilder.Build(await Input(Wave(300)), true, 0, new TechnicalSnapshotSettings());

        Assert.All(await SaveAll(store, first.Snapshots), outcome => Assert.Equal(SnapshotWriteOutcome.Written, outcome));
        Assert.All(await SaveAll(store, first.Snapshots), outcome => Assert.Equal(SnapshotWriteOutcome.Unchanged, outcome));

        var corrected = TechnicalSnapshotBuilder.Build(await Input(Wave(300, lastClose: 1)), true, 0, new TechnicalSnapshotSettings());
        Assert.All(await SaveAll(store, corrected.Snapshots), outcome => Assert.Equal(SnapshotWriteOutcome.Written, outcome));

        var rows = await _db.TechnicalDailySnapshots.AsNoTracking().Where(row => row.Timeframe == "Daily").OrderBy(row => row.Generation).ToListAsync();
        Assert.Equal([1, 2], rows.Select(row => row.Generation));
        Assert.NotNull(rows[0].SupersededAt);
        Assert.Null(rows[1].SupersededAt);

        var current = await store.ListCurrentAsync(Code, 10, CancellationToken.None);
        Assert.Equal(2, current.Count);
        Assert.All(current, row => Assert.Equal(2, row.Generation));
        using var payload = JsonDocument.Parse(current.Single(row => row.Timeframe == "Daily").PayloadJson);
        Assert.Equal(15, payload.RootElement.GetProperty("rating").GetProperty("votes").EnumerateArray()
            .Count(vote => vote.GetProperty("group").GetString() == "MovingAverage"));
        Assert.True(payload.RootElement.GetProperty("indicators").TryGetProperty("supertrendDirection", out _));
    }

    [Fact]
    public async Task Signals_are_inserted_once_and_superseded_when_their_state_changes()
    {
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var day = new DateOnly(2026, 12, 1);
        var open = new TechnicalSignal(Code, TechnicalTimeframe.Daily, PriceBasis.Close, "PRICE_X_SMA50", CrossDirection.Up, day, null, false, 0.4);

        Assert.Equal(1, await store.SaveSignalsAsync(Code, [open], Now, CancellationToken.None));
        Assert.Equal(0, await store.SaveSignalsAsync(Code, [open], Now, CancellationToken.None));
        Assert.Equal(1, await store.SaveSignalsAsync(Code, [open with { ConfirmedOn = day.AddDays(2) }], Now.AddDays(2), CancellationToken.None));

        var rows = (await _db.TechnicalSignals.AsNoTracking().ToListAsync()).OrderBy(row => row.CreatedAt).ToList();
        Assert.Equal(2, rows.Count);
        Assert.NotNull(rows[0].SupersededAt);
        Assert.Equal(day.AddDays(2), rows[1].ConfirmedOn);
        Assert.Equal(("Up", "Daily", "Close"), (rows[1].Direction, rows[1].Timeframe, rows[1].Basis));
    }

    [Fact]
    public async Task Runs_are_stored_with_their_counters_and_failures()
    {
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var id = await store.StartRunAsync(new DateOnly(2026, 12, 14), "admin:owner", 3, Now, CancellationToken.None);
        Assert.Equal("Running", (await store.ListRunsAsync(5, CancellationToken.None)).Single().Status);

        await store.FinishRunAsync(id, new TechnicalSnapshotRunCounts(1, 1, 0, 1, 4, ["7 X: Boom"]), null, Now.AddMinutes(3), CancellationToken.None);

        var run = (await store.ListRunsAsync(5, CancellationToken.None)).Single();
        Assert.Equal(("Completed", 1, 1, 1, 4), (run.Status, run.Written, run.Unchanged, run.Failed, run.SignalsWritten));
        Assert.Equal(["7 X: Boom"], run.Failures);
    }

    [Fact]
    public void Options_are_validated_and_mapped_to_the_engine_settings()
    {
        var options = new TechnicalSnapshotsOptions();
        Assert.True(options.IsValid);
        Assert.False(options.Enabled);
        Assert.Equal((0.8, 2, 1.0), (options.ToSettings().RatingSettings.GaugeCoverageShare, options.ToSettings().CrossConfirmation.ClosesBeyond,
            options.ToSettings().CrossConfirmation.MinimumGapPercent));
        Assert.False(new TechnicalSnapshotsOptions { GaugeCoverageShare = 1.5 }.IsValid);
        Assert.False(new TechnicalSnapshotsOptions { MaxBars = 100 }.IsValid);
    }

    /// <summary>C2 history: each past day is built only from bars up to that day (no look-ahead) and stored per date.</summary>
    [Fact]
    public async Task Daily_history_has_one_snapshot_per_past_day_without_look_ahead()
    {
        var bars = Wave(300);
        var input = await Input(bars);

        var history = TechnicalSnapshotBuilder.BuildDailyHistory(input, 5, true, 0, new TechnicalSnapshotSettings()).ToList();

        Assert.Equal(bars.TakeLast(6).SkipLast(1).Reverse().Select(bar => bar.TradingDate), history.Select(snapshot => snapshot.TradingDate));
        Assert.All(history, snapshot => Assert.Equal(TechnicalTimeframe.Daily, snapshot.Timeframe));
        // The day before the newest equals a run made on that day: changing the newest bar does not change it.
        var changed = TechnicalSnapshotBuilder.BuildDailyHistory(await Input(Wave(300, lastClose: 500)), 1, true, 0, new TechnicalSnapshotSettings()).Single();
        Assert.Equal(history[0].DataVersion, changed.DataVersion);
        Assert.Equal(history[0].Rating.Summary.Value, changed.Rating.Summary.Value);
        var dayBefore = TechnicalSnapshotBuilder.Build(await Input(bars.SkipLast(1).ToList()), true, 0, new TechnicalSnapshotSettings()).Snapshots[0];
        Assert.Equal(dayBefore.DataVersion, history[0].DataVersion);

        var store = new EfCoreTechnicalSnapshotStore(_db);
        await SaveAll(store, history);
        Assert.Equal(5, await _db.TechnicalDailySnapshots.CountAsync(row => row.SupersededAt == null));
    }

    /// <summary>Change "index gauges": an index card carries the no-volume note; several industry matches ask which.</summary>
    [Fact]
    public async Task Index_card_has_the_index_note_and_an_ambiguous_name_lists_the_candidates()
    {
        var bars = Wave(300);
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var (snapshots, _) = TechnicalSnapshotBuilder.Build(await Input(bars), true, 0, new TechnicalSnapshotSettings(), hasVolume: false);
        await SaveAll(store, snapshots);
        var query = new TechnicalOverviewQuery(new Lookup(), store, new OneBars(bars), new FixedTime(Now));

        var result = await query.GetIndexAsync(TechnicalIndexName.Total, CancellationToken.None);

        Assert.Equal(TechnicalOverviewStatus.Ready, result.Status);
        Assert.Equal("شاخص کل", result.Card!.Symbol);
        Assert.Contains(result.Card.Notes, note => note.Code == "index" && note.TextFa == TechnicalOverviewQuery.IndexNoteFa);
        Assert.Null(result.Card.LivePrice);

        var ambiguous = await query.GetIndexAsync(TechnicalIndexName.Industry("فلزات"), CancellationToken.None);
        Assert.Equal(TechnicalOverviewStatus.AmbiguousIndex, ambiguous.Status);
        Assert.Equal(["شاخص فلزات اساسی", "شاخص فلزات گرانبها"], ambiguous.Candidates);
        Assert.Equal(TechnicalOverviewStatus.UnknownSymbol,
            (await query.GetIndexAsync(TechnicalIndexName.Industry("ناشناخته"), CancellationToken.None)).Status);
    }

    /// <summary>Phase 1 D1: the card is assembled from stored rows only (snapshots, crossings, the last two bars).</summary>
    [Fact]
    public async Task Overview_card_reads_the_stored_snapshots_and_crossings()
    {
        var bars = Wave(300);
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var (snapshots, _) = TechnicalSnapshotBuilder.Build(await Input(bars), true, 0, new TechnicalSnapshotSettings());
        await SaveAll(store, snapshots);
        var last = bars[^1].TradingDate;
        await store.SaveSignalsAsync(Code,
        [
            new TechnicalSignal(Code, TechnicalTimeframe.Daily, PriceBasis.Close, "PRICE_X_SMA50", CrossDirection.Up, last.AddDays(-3), last, false, 1.2),
            new TechnicalSignal(Code, TechnicalTimeframe.Daily, PriceBasis.Close, "SMA50_X_SMA200", CrossDirection.Down, last.AddDays(-90), null, false, 0.1)
        ], Now, CancellationToken.None);
        var query = new TechnicalOverviewQuery(new Lookup(), store, new OneBars(bars), new FixedTime(Now));

        var result = await query.GetAsync("فولاد", CancellationToken.None);

        Assert.Equal(TechnicalOverviewStatus.Ready, result.Status);
        var card = result.Card!;
        Assert.Equal((last, "Close", bars[^1].Close), (card.TradingDate, card.Basis, card.Close));
        Assert.Equal(Math.Round((bars[^1].Close / bars[^2].Close - 1) * 100, 2), card.ChangePercent);
        Assert.Equal(["Daily", "Weekly"], card.Timeframes.Select(frame => frame.Timeframe));
        var daily = card.Timeframes[0];
        Assert.True(daily.Summary.ShowNeedle);
        Assert.Equal(daily.Summary.Present, daily.Summary.Negative + daily.Summary.Neutral + daily.Summary.Positive);
        Assert.Equal(["ATR_PERCENT", "MFI", "OBV_SLOPE20", "BB_BANDWIDTH", "RVOL", "SUPERTREND"], daily.Indicators.Select(indicator => indicator.Code));
        Assert.Equal(["Monthly", "Weekly", "Daily"], card.Pivots.Select(set => set.Period));
        Assert.All(card.Pivots, set => Assert.Equal("Classic", set.Kind));
        var pivots = card.Pivots[0];
        Assert.Equal(["S3", "S2", "S1", "P", "R1", "R2", "R3"], pivots.Levels.Select(level => level.Name));
        // Only crossings of the last 30 days; the 90-day-old one stays out.
        var crossing = Assert.Single(card.RecentCrossings);
        Assert.Equal(("PRICE_X_SMA50", "Confirmed"), (crossing.SignalType, crossing.State));
        Assert.DoesNotContain(card.Notes, note => note.Code is "ineligible" or "halt");
        Assert.Equal(TechnicalOverviewQuery.Disclaimer, card.Disclaimer);

        var text = TechnicalOverviewTextComposer.Compose(card);
        Assert.StartsWith("خلاصهٔ تکنیکال فولاد (فولاد مبارکه اصفهان) — ", text);
        Assert.Contains("نوسانگرها: ", text);
        Assert.Contains("سطوح پیوت ماهانه (کلاسیک):", text);
        Assert.Contains("سطوح پیوت هفتگی (کلاسیک):", text);
        Assert.Contains("سطوح پیوت روزانه (کلاسیک):", text);
        Assert.Contains("عبور قیمت از میانگین ساده ۵۰ به بالا (روزانه)", text);
        Assert.EndsWith(TechnicalOverviewQuery.Disclaimer, text);
    }

    [Fact]
    public async Task Overview_without_a_symbol_or_a_snapshot_says_so()
    {
        var store = new EfCoreTechnicalSnapshotStore(_db);
        var query = new TechnicalOverviewQuery(new Lookup(), store, new OneBars([]), new FixedTime(Now));

        Assert.Equal(TechnicalOverviewStatus.UnknownSymbol, (await query.GetAsync("ناشناخته", CancellationToken.None)).Status);
        Assert.Equal(TechnicalOverviewStatus.NoSnapshot, (await query.GetAsync("فولاد", CancellationToken.None)).Status);
    }

    [Fact]
    public void Overview_text_shows_no_label_without_a_needle_and_keeps_the_vote_count()
    {
        var gauge = new TechnicalOverviewGauge(null, null, false, 5, 11, 1, 2, 2);
        var frame = new TechnicalOverviewTimeframe("Weekly", new DateOnly(2026, 12, 9), gauge, gauge, gauge, [], [], null);
        var card = new TechnicalOverviewCard("فولاد", "فولاد", Code, new DateOnly(2026, 12, 9), "Close", null, null, [frame], [], [],
            [new TechnicalOverviewNote("low-coverage", "یادداشت")], true, 0, "199.1.0", "v", TechnicalOverviewQuery.Disclaimer);

        var text = TechnicalOverviewTextComposer.Compose(card);

        Assert.Contains("هفتگی:", text);
        Assert.Contains("جمع‌بندی: بدون جمع‌بندی (رأی کافی نیست) — ۲ مثبت، ۲ خنثی، ۱ منفی؛ ۵ از ۱۱ رأی", text);
        Assert.Contains("۱۴۰۵/۰۹/۱۸", text);
        Assert.Contains("⚠️ یادداشت", text);
    }

    [Fact]
    public void Live_price_is_shown_when_newer_than_the_card_day_and_kept_out_of_the_gauges()
    {
        var gauge = new TechnicalOverviewGauge(0.5, "Positive", true, 26, 26, 2, 7, 17);
        var frame = new TechnicalOverviewTimeframe("Daily", new DateOnly(2026, 12, 13), gauge, gauge, gauge, [], [], null);
        var card = new TechnicalOverviewCard("خزر", "فنرسازی زر", Code, new DateOnly(2026, 12, 13), "Close", 3390m, 1.8m, [frame], [], [],
            [], true, 0, "199.1.0", "v", TechnicalOverviewQuery.Disclaimer);
        MarketQuoteObservation Quote(decimal price, DateOnly day, MarketQuoteSource source = MarketQuoteSource.LiveQuote) =>
            new(new SymbolCode("خزر"), price, 1.4m, DateTimeOffset.UtcNow, source, null!, day);

        var live = TechnicalOverviewQuery.LivePriceFrom(Quote(3570m, new DateOnly(2026, 12, 15)), card);
        Assert.NotNull(live);
        Assert.True(live!.Live);
        Assert.Null(TechnicalOverviewQuery.LivePriceFrom(Quote(3390m, new DateOnly(2026, 12, 13)), card));
        Assert.Null(TechnicalOverviewQuery.LivePriceFrom(Quote(3300m, new DateOnly(2026, 12, 12)), card));
        Assert.Null(TechnicalOverviewQuery.LivePriceFrom(null, card));

        var text = TechnicalOverviewTextComposer.Compose(card with { LivePrice = live });
        Assert.Contains("قیمت لحظه‌ای: ۳٬۵۷۰", text);
        Assert.Contains("گیج‌ها بر پایهٔ معاملات ۱۴۰۵/۰۹/۲۲ است.", text);
    }

    /// <summary>Phase 1 D4: behind TechnicalAnalysis:OverviewEnabled (off by default), gate-routed, one credit (OQ-478).</summary>
    [Fact]
    public void Overview_capability_is_switched_gate_routed_and_billed_as_one_credit()
    {
        var off = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty);
        var on = new ChatCapabilityAvailability(FinancialDataChatProvider.NoavaranAmin, ChatCapabilitySourceMap.Empty, technicalOverviewEnabled: true);
        Assert.False(off.EvaluateForV2(CapabilityExecutionRoutes.TechnicalOverview, TechnicalOverviewCapability.Code).IsAvailable);
        Assert.True(on.EvaluateForV2(CapabilityExecutionRoutes.TechnicalOverview, TechnicalOverviewCapability.Code).IsAvailable);

        var definition = new ConversationalCapabilityRegistry(InitialConversationalCapabilityCatalog.Create()).Find(TechnicalOverviewCapability.Code)!;
        Assert.True(definition.GateRoutedOnly);
        Assert.Equal(CapabilityExecutionRoutes.TechnicalOverview, definition.ExecutionRoute);
        Assert.Equal(AiQueryBillingOperationSelector.DefaultOperationCode,
            AiQueryBillingOperationSelector.Select(TechnicalOverviewCapability.Code, "تحلیل تکنیکال فولاد"));

        var interpretation = TechnicalOverviewCapability.BuildInterpretation("تحلیل تکنیکال فولاد", "فولاد", 1);
        Assert.Equal(TechnicalOverviewCapability.Code, interpretation.CapabilityCandidates.Single().CapabilityCode);
        Assert.Equal("فولاد", interpretation.EntityMentions.Single().Text);
    }

    /// <summary>Phase 1 D3: Telegram sends the overview as the web share picture with a short caption.</summary>
    [Fact]
    public void Overview_goes_to_telegram_as_the_card_picture()
    {
        var gauge = new TechnicalOverviewGauge(0.2, "Positive", true, 10, 11, 2, 3, 5);
        var frame = new TechnicalOverviewTimeframe("Daily", new DateOnly(2026, 12, 14), gauge, gauge, gauge, [], [], null);
        var card = new TechnicalOverviewCard("فولاد", "فولاد مبارکه", Code, new DateOnly(2026, 12, 14), "Close", 6120m, 1.8m, [frame], [], [], [],
            true, 0, "199.1.0", "v", TechnicalOverviewQuery.Disclaimer);
        var response = new AiQueryResponse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), DetectedIntent.TechnicalOverview,
            null, null, null, null, null, "x", false, null, null, TechnicalOverviewCard: card);

        var picture = FinancialCopilot.Application.Telegram.AnswerPicture.Select(response)!;
        var json = JsonSerializer.Serialize(FinancialCopilot.Infrastructure.Authentication.TelegramFinancialStatementImageRenderer.BuildAnswerPictureRequest(picture));
        var caption = FinancialCopilot.Application.Telegram.TelegramAnswerPictureCaption.Compose(picture);

        Assert.Equal(FinancialCopilot.Application.Telegram.AnswerPictureKind.TechnicalOverview, picture.Kind);
        Assert.Contains("\"kind\":\"technicalOverview\"", json);
        Assert.StartsWith("📊 خلاصهٔ تکنیکال فولاد\nپس از معاملات ۱۴۰۵/۰۹/۲۳", caption);
    }

    private sealed class Lookup : ITechnicalInstrumentLookup
    {
        public Task<TechnicalInstrumentRef?> FindAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(symbol == "فولاد" ? new TechnicalInstrumentRef(Code, "فولاد", "فولاد مبارکه اصفهان") : null);

        public Task<IReadOnlyList<TechnicalInstrumentRef>> FindIndexAsync(TechnicalIndexName name, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TechnicalInstrumentRef>>(name.IndustryText switch
            {
                null => [new TechnicalInstrumentRef(Code, name.DisplayFa, name.DisplayFa, IsIndex: true)],
                "فلزات" => [new(1, "شاخص فلزات اساسی", "شاخص فلزات اساسی", true), new(2, "شاخص فلزات گرانبها", "شاخص فلزات گرانبها", true)],
                _ => []
            });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task<List<SnapshotWriteOutcome>> SaveAll(ITechnicalSnapshotStore store, IReadOnlyList<TechnicalSnapshot> snapshots)
    {
        var outcomes = new List<SnapshotWriteOutcome>();
        foreach (var snapshot in snapshots)
            outcomes.Add(await store.SaveAsync(snapshot, Now, CancellationToken.None));
        return outcomes;
    }

    /// <summary>Weekdays Saturday–Wednesday with a slow wave, so MAs cross and every vote warms up.</summary>
    private static List<AdjustedDailyBarView> Wave(int count, decimal? lastClose = null)
    {
        var bars = new List<AdjustedDailyBarView>();
        var day = new DateOnly(2025, 6, 7); // Saturday
        for (var i = 0; i < count; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Thursday or DayOfWeek.Friday)
                continue;
            var close = Math.Round(1000m + 150m * (decimal)Math.Sin(i / 12.0) + i, 0);
            if (i == count - 1 && lastClose is not null)
                close += lastClose.Value;
            bars.Add(new AdjustedDailyBarView(day, 1, close - 3, close + 8, close - 9, close, close, 10_000 + i * 10, 1m,
                close - 3, close + 8, close - 9, close, close, 10_000 + i * 10, "None", "None"));
            i++;
        }

        return bars;
    }

    private static async Task<TechnicalInput> Input(List<AdjustedDailyBarView> bars) =>
        (await new TechnicalInputReader(new OneBars(bars), new NoLinks(), new TechnicalInputSettings()).ReadAsync(Code, CancellationToken.None))!;

    private sealed class OneBars(List<AdjustedDailyBarView> bars) : IAdjustedBarStore
    {
        public Task<IReadOnlyList<AdjustedDailyBarView>> ReadCurrentAsync(long insCode, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdjustedDailyBarView>>(insCode == Code ? bars.TakeLast(days).ToList() : []);

        public Task<StoredBarGeneration?> GetCurrentAsync(long insCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AppendAsync(long insCode, int generation, DateOnly asOf, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> SaveGenerationAsync(long insCode, string dataVersion, DateOnly asOf, string? reason, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AdjustedBarStoreSummary> SummaryAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class NoLinks : IInsCodeLinkStore
    {
        public Task<IReadOnlyList<InsCodeLink>> ListAsync(InsCodeLinkStatus? status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InsCodeLink>>([]);

        public Task<InsCodeLinkDetail?> GetAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<InsCodeLinkScanSave> SaveScanAsync(IReadOnlyList<InsCodeLinkProposal> proposals, DateTimeOffset scannedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveDecisionAsync(Guid id, InsCodeLinkDecision decision, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
