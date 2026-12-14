using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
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
