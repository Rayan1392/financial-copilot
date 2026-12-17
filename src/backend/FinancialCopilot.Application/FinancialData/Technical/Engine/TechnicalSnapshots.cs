using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Engine;

/// <summary>One instrument's computed technical state on one bar (design §13.1: versioned, never edited in place).</summary>
/// <param name="HaltMarketDays">Longest untraded run in the eligibility window (B11, PR 164); the card warns about it.</param>
/// <param name="MaDistancePercent">% distance of the close from each standard SMA/EMA («SMA50», «EMA200», …).</param>
public sealed record TechnicalSnapshot(
    long InsCode,
    DateOnly TradingDate,
    TechnicalTimeframe Timeframe,
    PriceBasis Basis,
    string AlgorithmVersion,
    string DataVersion,
    int Bars,
    bool Eligible,
    int HaltMarketDays,
    TechnicalRating Rating,
    EngineIndicatorSet Indicators,
    IReadOnlyList<PivotLevels> Pivots,
    IReadOnlyDictionary<string, double?> MaDistancePercent,
    IReadOnlyList<HistoryJoin> Joined);

/// <summary>A crossing as stored in <c>TechnicalSignals</c> (phase 1: MA crossovers only).</summary>
public sealed record TechnicalSignal(
    long InsCode,
    TechnicalTimeframe Timeframe,
    PriceBasis Basis,
    string SignalType,
    CrossDirection Direction,
    DateOnly OccurredOn,
    DateOnly? ConfirmedOn,
    bool Failed,
    double DistancePercent);

public sealed record TechnicalSnapshotSettings(int SignalLookbackBars = 60, RatingSettings? Rating = null, CrossConfirmation? Confirmation = null)
{
    public RatingSettings RatingSettings => Rating ?? RatingSettings.Default;
    public CrossConfirmation CrossConfirmation => Confirmation ?? CrossConfirmation.Default;
}

/// <summary>Feature 199 phase 1 C2: builds the daily and weekly snapshots and crossings of one instrument from its engine input.</summary>
public static class TechnicalSnapshotBuilder
{
    /// <summary>Bumped whenever a rule, parameter or formula of the engine changes; a new version recomputes every row.</summary>
    public const string AlgorithmVersion = "199.1.1"; // 199.1.1: daily/weekly pivots from the closed session/week (2026-12-15)

    public static (IReadOnlyList<TechnicalSnapshot> Snapshots, IReadOnlyList<TechnicalSignal> Signals) Build(
        TechnicalInput input,
        bool eligible,
        int haltMarketDays,
        TechnicalSnapshotSettings settings,
        bool hasVolume = true)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(settings);
        var dataVersion = DataVersion(input);
        var daily = TechnicalSeries.Daily(input.Bars, PriceBasis.Close, hasVolume);
        var weekly = daily.ToWeekly();
        var snapshots = new List<TechnicalSnapshot>(2);
        var signals = new List<TechnicalSignal>();
        foreach (var series in new[] { daily, weekly })
        {
            snapshots.Add(Snapshot(input, series, daily, dataVersion, eligible, haltMarketDays, settings));
            foreach (var pair in MaCrossovers.StandardPairs)
            foreach (var cross in MaCrossovers.Find(series, pair, settings.SignalLookbackBars, settings.CrossConfirmation))
                signals.Add(new TechnicalSignal(input.InsCode, series.Timeframe, series.Basis, pair.Code, cross.Direction, cross.OccurredOn,
                    cross.ConfirmedOn, cross.Failed, cross.DistancePercent));
        }

        return (snapshots, signals);
    }

    /// <summary>
    /// C2 history: the daily snapshot of each of the <paramref name="days"/> trading days before the newest bar, each
    /// computed only from the bars up to that day (no look-ahead). Weekly snapshots and crossings are not rebuilt (the
    /// crossings of the newest run already cover <see cref="TechnicalSnapshotSettings.SignalLookbackBars"/> bars).
    /// Eligibility and halt length are today's (B11 has no history yet).
    /// </summary>
    public static IEnumerable<TechnicalSnapshot> BuildDailyHistory(
        TechnicalInput input,
        int days,
        bool eligible,
        int haltMarketDays,
        TechnicalSnapshotSettings settings,
        bool hasVolume = true)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(settings);
        for (var back = 1; back <= days && input.Bars.Count - back >= 1; back++)
        {
            var past = input with { Bars = input.Bars.Take(input.Bars.Count - back).ToList() };
            var daily = TechnicalSeries.Daily(past.Bars, PriceBasis.Close, hasVolume);
            yield return Snapshot(past, daily, daily, DataVersion(past), eligible, haltMarketDays, settings);
        }
    }

    private static TechnicalSnapshot Snapshot(
        TechnicalInput input, TechnicalSeries series, TechnicalSeries daily, string dataVersion, bool eligible, int haltMarketDays,
        TechnicalSnapshotSettings settings)
    {
        var pivots = series.Timeframe == TechnicalTimeframe.Daily
            ? Pivots.Evaluate(daily, PivotPeriod.Daily).Concat(Pivots.Evaluate(daily, PivotPeriod.Weekly)).Concat(Pivots.Evaluate(daily, PivotPeriod.Monthly)).ToList()
            : [];
        var distances = MaCrossovers.StandardPeriods
            .SelectMany(period => new[] { (MaKind.Sma, period), (MaKind.Ema, period) })
            .ToDictionary(pair => $"{pair.Item1.ToString().ToUpperInvariant()}{pair.period}",
                pair => MaCrossovers.DistancePercent(series, pair.Item1, pair.period));
        return new TechnicalSnapshot(
            input.InsCode, series.Dates[^1], series.Timeframe, series.Basis, AlgorithmVersion, dataVersion, series.Count, eligible,
            haltMarketDays, RatingEngine.Evaluate(series, settings.RatingSettings), EngineIndicators.Evaluate(series, settings.RatingSettings),
            pivots, distances, input.Joined);
    }

    /// <summary>Hash of every input value the engine reads, so an unchanged input is recognised and a changed one makes a new generation.</summary>
    public static string DataVersion(TechnicalInput input)
    {
        var text = new StringBuilder();
        foreach (var join in input.Joined)
            text.Append("j:").Append(join.OldInsCode).Append(';');
        foreach (var bar in input.Bars)
            text.Append(bar.TradingDate.DayNumber).Append(':').Append(bar.Open).Append('/').Append(bar.High).Append('/').Append(bar.Low)
                .Append('/').Append(bar.Close).Append('/').Append(bar.Last).Append('/').Append(bar.Volume).Append('/')
                .Append((int)bar.Defects).Append('/').Append((int)bar.Facts).Append(';');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16].ToLowerInvariant();
    }
}

public enum SnapshotWriteOutcome
{
    Unchanged,
    Written
}

/// <summary>Versioned snapshot and signal rows. A write supersedes the current row of the same key; nothing is deleted.</summary>
public interface ITechnicalSnapshotStore
{
    Task<SnapshotWriteOutcome> SaveAsync(TechnicalSnapshot snapshot, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>Inserts new crossings and supersedes stored ones whose state changed (confirmed, failed); returns rows written.</summary>
    Task<int> SaveSignalsAsync(long insCode, IReadOnlyList<TechnicalSignal> signals, DateTimeOffset at, CancellationToken cancellationToken);

    Task<Guid> StartRunAsync(DateOnly asOf, string trigger, int instruments, DateTimeOffset at, CancellationToken cancellationToken);

    Task FinishRunAsync(Guid runId, TechnicalSnapshotRunCounts counts, string? error, DateTimeOffset at, CancellationToken cancellationToken);

    Task<IReadOnlyList<TechnicalSnapshotRunView>> ListRunsAsync(int take, CancellationToken cancellationToken);

    /// <summary>Current snapshot rows of an instrument (newest date first), as stored JSON for the admin view.</summary>
    Task<IReadOnlyList<StoredTechnicalSnapshotView>> ListCurrentAsync(long insCode, int take, CancellationToken cancellationToken);

    /// <summary>Current crossing rows of an instrument that occurred on or after <paramref name="since"/>, newest first.</summary>
    Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(long insCode, DateOnly since, CancellationToken cancellationToken);
}

public sealed record TechnicalSnapshotRunCounts(int Written, int Unchanged, int NoBars, int Failed, int SignalsWritten, IReadOnlyList<string> Failures);

public sealed record TechnicalSnapshotRunView(
    Guid Id,
    DateOnly AsOf,
    string Trigger,
    string Status,
    int Instruments,
    int Written,
    int Unchanged,
    int NoBars,
    int Failed,
    int SignalsWritten,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string? Error,
    IReadOnlyList<string> Failures);

public sealed record StoredTechnicalSnapshotView(
    DateOnly TradingDate,
    string Timeframe,
    string Basis,
    string AlgorithmVersion,
    string DataVersion,
    int Generation,
    double? Summary,
    string? SummaryLabel,
    bool SummaryNeedle,
    int OscillatorsPresent,
    int OscillatorsApplicable,
    int MovingAveragesPresent,
    int MovingAveragesApplicable,
    bool Eligible,
    int HaltMarketDays,
    DateTimeOffset CreatedAt,
    string PayloadJson);

public sealed record TechnicalSnapshotRunResult(Guid RunId, TechnicalSnapshotRunCounts Counts);

/// <summary>
/// Feature 199 phase 1 C2 use case: snapshots of the eligible universe (B11) on the newest bar of each instrument. One
/// instrument's failure is logged and counted, never stops the run. Idempotent: an unchanged input writes nothing.
/// </summary>
public sealed class TechnicalSnapshotService(
    TechnicalInputReader inputs,
    ITechnicalSnapshotStore store,
    TechnicalSnapshotSettings settings,
    TimeProvider timeProvider,
    TechnicalStructurePublisher? structure = null)
{
    /// <param name="historyDays">Also (re)build the daily snapshots of this many trading days before the newest bar (C2 history).</param>
    public async Task<(SnapshotWriteOutcome? Outcome, int Signals)> RunOneAsync(
        UniverseInstrument instrument, CancellationToken cancellationToken, int historyDays = 0)
    {
        var input = await inputs.ReadAsync(instrument.InsCode, cancellationToken);
        if (input is null)
            return (null, 0);
        var (snapshots, signals) = TechnicalSnapshotBuilder.Build(
            input, instrument.IsEligible, instrument.LongestHaltMarketDays, settings, hasVolume: instrument.Class != TechnicalUniverseClass.Index);
        var now = timeProvider.GetUtcNow();
        var outcome = SnapshotWriteOutcome.Unchanged;
        foreach (var snapshot in snapshots)
            if (await store.SaveAsync(snapshot, now, cancellationToken) == SnapshotWriteOutcome.Written)
                outcome = SnapshotWriteOutcome.Written;
        var written = await store.SaveSignalsAsync(instrument.InsCode, signals, now, cancellationToken);
        foreach (var past in TechnicalSnapshotBuilder.BuildDailyHistory(
                     input, historyDays, instrument.IsEligible, instrument.LongestHaltMarketDays, settings,
                     hasVolume: instrument.Class != TechnicalUniverseClass.Index))
            await store.SaveAsync(past, now, cancellationToken);
        if (structure is not null && instrument.IsEligible)
            await structure.PublishAsync(input, snapshots[0].DataVersion, now, cancellationToken);
        return (outcome, written);
    }
}

public enum TechnicalSnapshotStartOutcome
{
    Started,
    AlreadyRunning
}

/// <summary>
/// Feature 199 phase 1 C2: snapshots of the whole universe. The Worker runs it nightly after the adjusted-bar refresh;
/// an administrator can start it in the background of the API process. One run at a time per process; a run started by
/// the other process in the last hours makes <see cref="RunAllAsync"/> skip.
/// </summary>
public interface ITechnicalSnapshotRunner
{
    bool Running { get; }

    /// <param name="historyDays">0 = newest bar only; otherwise also the daily snapshots of that many earlier trading days.</param>
    /// <param name="refreshInputs">
    /// Admin «تازه‌سازی کامل» (owner 2026-12-15): first re-read the TSETMC daily trades, then rebuild each instrument's
    /// adjusted bars right before its snapshots, so the cards catch up without waiting for the nightly job.
    /// </param>
    TechnicalSnapshotStartOutcome Start(string trigger, int historyDays = 0, bool refreshInputs = false);

    /// <summary>Null when skipped because another run is in progress.</summary>
    Task<TechnicalSnapshotRunResult?> RunAllAsync(
        DateOnly asOf, string trigger, CancellationToken cancellationToken, int historyDays = 0, bool refreshInputs = false);
}
