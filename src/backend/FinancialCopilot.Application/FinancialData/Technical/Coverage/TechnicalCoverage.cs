using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.Universe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Coverage;

/// <summary>
/// An instrument with a current adjusted-bar generation, with its raw catalogue codes and, once classified, its B11
/// universe class and today's eligibility.
/// </summary>
public sealed record CoverageInstrumentInfo(
    long InsCode,
    string Symbol,
    string MarketCode,
    string InstrumentKind,
    string IsinPrefix,
    bool IsActive,
    TechnicalUniverseClass UniverseClass = TechnicalUniverseClass.Excluded,
    bool Eligible = false);

public readonly record struct CoverageBarRow(DateOnly TradingDate, BarFactFlags Facts, BarDefectFlags Defects);

/// <param name="LongClosures">Runs of at least <see cref="CalendarClosures.LongClosureWeekdays"/> consecutive Saturday–Wednesday
/// market days marked as holidays (for example the 1404–1405 war closure), so the owner can check them against the real calendar.</param>
/// <param name="MissingWeekdays">Saturday–Wednesday dates between the first and last day that have no calendar row at all.</param>
public sealed record CalendarCoverage(
    int WeekdaysRead,
    int TradingDays,
    int Holidays,
    DateOnly? FirstDay,
    DateOnly? LastDay,
    IReadOnlyList<CalendarClosure>? LongClosures = null,
    int MissingWeekdays = 0);

public sealed record CalendarClosure(DateOnly From, DateOnly To, int Weekdays);

/// <summary>Feature 199 C3: long closures and gaps in the market calendar (read-only check).</summary>
public static class CalendarClosures
{
    public const int LongClosureWeekdays = 5;

    /// <summary>Tehran market weekdays: Saturday to Wednesday.</summary>
    public static bool IsMarketWeekday(DateOnly date) => date.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday);

    public static (IReadOnlyList<CalendarClosure> Closures, int MissingWeekdays) Find(IReadOnlyDictionary<DateOnly, bool> hasTradesByDay)
    {
        ArgumentNullException.ThrowIfNull(hasTradesByDay);
        if (hasTradesByDay.Count == 0)
            return ([], 0);

        var closures = new List<CalendarClosure>();
        var missing = 0;
        DateOnly? runStart = null;
        DateOnly runEnd = default;
        var runLength = 0;
        var last = hasTradesByDay.Keys.Max();
        for (var day = hasTradesByDay.Keys.Min(); day <= last; day = day.AddDays(1))
        {
            if (!IsMarketWeekday(day))
                continue;
            if (!hasTradesByDay.TryGetValue(day, out var traded))
            {
                missing++;
                continue;
            }

            if (!traded)
            {
                runStart ??= day;
                runEnd = day;
                runLength++;
                continue;
            }

            Close();
        }

        Close();
        return (closures, missing);

        void Close()
        {
            if (runStart is { } start && runLength >= LongClosureWeekdays)
                closures.Add(new CalendarClosure(start, runEnd, runLength));
            runStart = null;
            runLength = 0;
        }
    }
}

/// <summary>Feature 199 C1 inputs. Read-only.</summary>
public interface ITechnicalCoverageSource
{
    Task<IReadOnlyList<CoverageInstrumentInfo>> ListBuiltInstrumentsAsync(CancellationToken cancellationToken);

    /// <summary>Current-generation bars of the given codes, oldest first per code.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlyList<CoverageBarRow>>> ReadBarsAsync(IReadOnlyCollection<long> insCodes, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, int>> AdjustmentEventStatusCountsAsync(CancellationToken cancellationToken);

    Task<CalendarCoverage> CalendarAsync(CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<string, int>> InsCodeLinkStatusCountsAsync(CancellationToken cancellationToken);
}

public sealed record InstrumentCoverage(
    long InsCode,
    string Symbol,
    string GroupKey,
    TechnicalUniverseClass UniverseClass,
    bool IsActive,
    bool Eligible,
    DateOnly FirstDate,
    DateOnly LastDate,
    int Bars,
    decimal Years,
    int MissingOhlcBars,
    int DailyVotes,
    int WeeklyVotes,
    bool DailyGaugeRuleMet,
    bool WeeklyGaugeRuleMet,
    IReadOnlyList<string> DailyMissingVotes,
    IReadOnlyList<string> WeeklyMissingVotes);

/// <summary>
/// One universe class and raw code group. Year buckets count instruments whose stored bars span at least that many years.
/// <c>…GaugeRuleMet</c>: each vote group (oscillators, moving averages) has at least
/// <see cref="TechnicalCoverageBuilder.GaugeRuleShare"/> of its votes on the newest bar (OQ-487 hypothesis).
/// Rates are percentages of the group's bars.
/// </summary>
public sealed record CoverageGroup(
    TechnicalUniverseClass UniverseClass,
    string MarketCode,
    string InstrumentKind,
    string IsinPrefix,
    int Instruments,
    int Active,
    int Eligible,
    int AtLeast1Year,
    int AtLeast2Years,
    int AtLeast4Years,
    int AtLeast5Years,
    long Bars,
    decimal OhlcCompletePercent,
    IReadOnlyDictionary<string, decimal> DefectPercent,
    IReadOnlyDictionary<string, decimal> FactPercent,
    int DailyAllVotes,
    int DailyGaugeRuleMet,
    int WeeklyAllVotes,
    int WeeklyGaugeRuleMet,
    int MedianDailyVotes,
    int MedianWeeklyVotes);

/// <summary>How many built instruments have the vote on their newest bar, daily and weekly.</summary>
public sealed record VoteAvailability(string Vote, RatingVoteGroup Group, int MinimumBars, int DailyInstruments, int WeeklyInstruments);

public sealed record TechnicalCoverageReport(
    DateTimeOffset GeneratedAt,
    int InstrumentsBuilt,
    int Votes,
    IReadOnlyList<CoverageGroup> Groups,
    IReadOnlyList<VoteAvailability> VoteAvailability,
    IReadOnlyDictionary<string, int> AdjustmentEvents,
    CalendarCoverage Calendar,
    IReadOnlyDictionary<string, int> InsCodeLinks,
    IReadOnlyList<HistoricalBackfillRunView> RecentBackfillRuns,
    IReadOnlyList<InstrumentCoverage> Instruments,
    AdjustmentComparisonReport? DerivedAdjustments = null);

/// <summary>Accumulates instruments one batch at a time, so the whole bar table is never in memory.</summary>
public sealed class TechnicalCoverageBuilder
{
    /// <summary>Share of each vote group needed for a gauge needle (OQ-487 hypothesis, design §5.3).</summary>
    public const decimal GaugeRuleShare = 0.8m;

    private readonly List<InstrumentCoverage> _instruments = [];
    private readonly Dictionary<string, (CoverageInstrumentInfo Info, GroupTotals Totals)> _groups = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Daily, int Weekly)> _votes =
        TechnicalRatingVotes.All.ToDictionary(vote => vote.Name, _ => (0, 0), StringComparer.Ordinal);

    private sealed class GroupTotals
    {
        public int Instruments, Active, Eligible, Y1, Y2, Y4, Y5, DailyAll, DailyRule, WeeklyAll, WeeklyRule;
        public long Bars, OhlcBars;
        public readonly Dictionary<string, long> Defects = new(StringComparer.Ordinal);
        public readonly Dictionary<string, long> Facts = new(StringComparer.Ordinal);
        public readonly List<int> DailyVotes = [];
        public readonly List<int> WeeklyVotes = [];
    }

    public static string GroupKey(CoverageInstrumentInfo info) => $"{info.UniverseClass}|{info.MarketCode}|{info.InstrumentKind}|{info.IsinPrefix}";

    public void Add(CoverageInstrumentInfo info, IReadOnlyList<CoverageBarRow> bars)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(bars);
        if (bars.Count == 0)
            return;

        var coverage = TechnicalRatingVotes.Count(
            bars.Select(bar => new CoverageBar(bar.TradingDate, !bar.Defects.HasFlag(BarDefectFlags.MissingOhlc))).ToList(),
            hasVolume: true);
        var first = bars[0].TradingDate;
        var last = bars[^1].TradingDate;
        var years = Math.Round((last.DayNumber - first.DayNumber) / 365.25m, 2);
        var missingOhlc = bars.Count(bar => bar.Defects.HasFlag(BarDefectFlags.MissingOhlc));
        var dailyRule = GaugeRuleMet(coverage.DailyMissing);
        var weeklyRule = GaugeRuleMet(coverage.WeeklyMissing);
        var key = GroupKey(info);

        _instruments.Add(new InstrumentCoverage(
            info.InsCode, info.Symbol, key, info.UniverseClass, info.IsActive, info.Eligible, first, last, bars.Count, years, missingOhlc,
            coverage.Daily, coverage.Weekly, dailyRule, weeklyRule, coverage.DailyMissing, coverage.WeeklyMissing));

        if (!_groups.TryGetValue(key, out var group))
            _groups[key] = group = (info, new GroupTotals());
        var totals = group.Totals;
        totals.Instruments++;
        if (info.IsActive) totals.Active++;
        if (info.Eligible) totals.Eligible++;
        if (years >= 1) totals.Y1++;
        if (years >= 2) totals.Y2++;
        if (years >= 4) totals.Y4++;
        if (years >= 5) totals.Y5++;
        totals.Bars += bars.Count;
        totals.OhlcBars += bars.Count - missingOhlc;
        foreach (var bar in bars)
        {
            Count(totals.Defects, bar.Defects);
            Count(totals.Facts, bar.Facts);
        }

        var all = TechnicalRatingVotes.All.Count;
        if (coverage.Daily == all) totals.DailyAll++;
        if (coverage.Weekly == all) totals.WeeklyAll++;
        if (dailyRule) totals.DailyRule++;
        if (weeklyRule) totals.WeeklyRule++;
        totals.DailyVotes.Add(coverage.Daily);
        totals.WeeklyVotes.Add(coverage.Weekly);

        foreach (var vote in TechnicalRatingVotes.All)
        {
            var (daily, weekly) = _votes[vote.Name];
            _votes[vote.Name] = (
                daily + (coverage.DailyMissing.Contains(vote.Name) ? 0 : 1),
                weekly + (coverage.WeeklyMissing.Contains(vote.Name) ? 0 : 1));
        }
    }

    public TechnicalCoverageReport Build(
        DateTimeOffset generatedAt,
        IReadOnlyDictionary<string, int> adjustmentEvents,
        CalendarCoverage calendar,
        IReadOnlyDictionary<string, int> insCodeLinks,
        IReadOnlyList<HistoricalBackfillRunView> recentRuns,
        bool includeInstruments,
        AdjustmentComparisonReport? derivedAdjustments = null)
    {
        var groups = _groups.Values
            .Select(entry =>
            {
                var totals = entry.Totals;
                return new CoverageGroup(
                    entry.Info.UniverseClass, entry.Info.MarketCode, entry.Info.InstrumentKind, entry.Info.IsinPrefix,
                    totals.Instruments, totals.Active, totals.Eligible, totals.Y1, totals.Y2, totals.Y4, totals.Y5, totals.Bars,
                    Percent(totals.OhlcBars, totals.Bars),
                    totals.Defects.OrderBy(item => item.Key, StringComparer.Ordinal).ToDictionary(item => item.Key, item => Percent(item.Value, totals.Bars)),
                    totals.Facts.OrderBy(item => item.Key, StringComparer.Ordinal).ToDictionary(item => item.Key, item => Percent(item.Value, totals.Bars)),
                    totals.DailyAll, totals.DailyRule, totals.WeeklyAll, totals.WeeklyRule,
                    Median(totals.DailyVotes), Median(totals.WeeklyVotes));
            })
            .OrderBy(group => group.UniverseClass == TechnicalUniverseClass.Excluded)
            .ThenBy(group => group.UniverseClass)
            .ThenByDescending(group => group.Instruments)
            .ThenBy(group => group.MarketCode, StringComparer.Ordinal)
            .ThenBy(group => group.InstrumentKind, StringComparer.Ordinal)
            .ThenBy(group => group.IsinPrefix, StringComparer.Ordinal)
            .ToList();

        var votes = TechnicalRatingVotes.All
            .Select(vote => new VoteAvailability(vote.Name, vote.Group, vote.MinimumBars, _votes[vote.Name].Daily, _votes[vote.Name].Weekly))
            .ToList();

        return new TechnicalCoverageReport(
            generatedAt, _instruments.Count, TechnicalRatingVotes.All.Count, groups, votes, adjustmentEvents, calendar,
            insCodeLinks, recentRuns,
            includeInstruments ? _instruments.OrderBy(item => item.Symbol, StringComparer.Ordinal).ToList() : [],
            derivedAdjustments);
    }

    /// <summary>True when every vote group has at least <see cref="GaugeRuleShare"/> of its votes.</summary>
    public static bool GaugeRuleMet(IReadOnlyCollection<string> missing) =>
        TechnicalRatingVotes.All
            .GroupBy(vote => vote.Group)
            .All(group =>
            {
                var available = group.Count(vote => !missing.Contains(vote.Name));
                return available >= Math.Ceiling(group.Count() * GaugeRuleShare);
            });

    private static void Count<TFlags>(Dictionary<string, long> counts, TFlags flags) where TFlags : struct, Enum
    {
        foreach (var flag in Enum.GetValues<TFlags>())
        {
            var value = Convert.ToInt64(flag);
            if (value == 0 || !flags.HasFlag(flag))
                continue;
            var name = flag.ToString();
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }
    }

    private static decimal Percent(long part, long whole) => whole == 0 ? 0 : Math.Round(part * 100m / whole, 2);

    private static int Median(List<int> values)
    {
        if (values.Count == 0)
            return 0;
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }
}

/// <param name="AnalysedOnly">Skip instruments outside the B11 universe (odd-lot boards, rights, bonds, options…).</param>
/// <param name="CompareAdjustments">BUG-158 dry run: compare today's adjustment rule with the base-price chain per instrument.</param>
public sealed record TechnicalCoverageRequest(
    bool IncludeInstruments = true,
    int BatchSize = 200,
    bool AnalysedOnly = true,
    bool CompareAdjustments = true)
{
    public string? Validate() => BatchSize is < 10 or > 2000 ? "batchSize must be between 10 and 2000." : null;
}

public sealed record TechnicalCoverageProgress(int InstrumentsDone, int InstrumentsTotal);

/// <summary>
/// Feature 199 C1: builds the coverage report in batches. Read-only. With the B11 universe service, every instrument
/// carries its universe class and today's eligibility, and excluded ones are skipped unless asked.
/// </summary>
public sealed class TechnicalCoverageReporter(
    ITechnicalCoverageSource source,
    IHistoricalBackfillRuns backfillRuns,
    TimeProvider timeProvider,
    TechnicalUniverseService? universe = null,
    IAdjustedBarInputs? barInputs = null)
{
    public async Task<TechnicalCoverageReport> RunAsync(
        TechnicalCoverageRequest request,
        Action<TechnicalCoverageProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (request.Validate() is { } error)
            throw new ArgumentException(error, nameof(request));

        var instruments = await source.ListBuiltInstrumentsAsync(cancellationToken);
        if (universe is not null)
        {
            var today = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
            var classified = (await universe.EvaluateAsync(today, cancellationToken)).ToDictionary(item => item.InsCode);
            instruments = instruments
                .Select(info => classified.TryGetValue(info.InsCode, out var item) ? info with { UniverseClass = item.Class, Eligible = item.IsEligible } : info)
                .Where(info => !request.AnalysedOnly || info.UniverseClass != TechnicalUniverseClass.Excluded)
                .ToList();
        }

        var builder = new TechnicalCoverageBuilder();
        var comparisons = request.CompareAdjustments && barInputs is not null ? new AdjustmentComparisonBuilder() : null;
        var asOf = HistoricalBackfillPolicy.TehranDate(timeProvider.GetUtcNow());
        var done = 0;
        foreach (var batch in instruments.Chunk(request.BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bars = await source.ReadBarsAsync(batch.Select(item => item.InsCode).ToArray(), cancellationToken);
            foreach (var info in batch)
                builder.Add(info, bars.GetValueOrDefault(info.InsCode) ?? []);
            if (comparisons is not null)
                await CompareAsync(comparisons, batch, asOf, cancellationToken);
            done += batch.Length;
            progress?.Invoke(new TechnicalCoverageProgress(done, instruments.Count));
        }

        return builder.Build(
            timeProvider.GetUtcNow(),
            await source.AdjustmentEventStatusCountsAsync(cancellationToken),
            await source.CalendarAsync(cancellationToken),
            await source.InsCodeLinkStatusCountsAsync(cancellationToken),
            await backfillRuns.ListAsync(5, cancellationToken),
            request.IncludeInstruments,
            comparisons?.Build());
    }

    private async Task CompareAsync(
        AdjustmentComparisonBuilder comparisons,
        IEnumerable<CoverageInstrumentInfo> batch,
        DateOnly asOf,
        CancellationToken cancellationToken)
    {
        foreach (var info in batch.Where(item => item.UniverseClass != TechnicalUniverseClass.Index))
        {
            try
            {
                var input = await barInputs!.LoadAsync(info.InsCode, asOf, cancellationToken);
                if (input.Bars.Count == 0 || input.Source is not null)
                    continue;
                comparisons.Add(info.UniverseClass.ToString(), info.MarketCode, info.Symbol, AdjustmentComparison.Compare(input, asOf));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One instrument's bad data must not stop the report; the count is shown.
                comparisons.Fail();
            }
        }
    }
}

public sealed record TechnicalCoverageStatus(bool Running, TechnicalCoverageProgress? Progress, TechnicalCoverageReport? Report, string? Error);

public enum TechnicalCoverageStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid
}

/// <summary>One coverage build at a time in the background of the API process; the latest report stays in memory.</summary>
public interface ITechnicalCoverageRunner
{
    TechnicalCoverageStatus Status { get; }

    (TechnicalCoverageStartOutcome Outcome, string? Reason) Start(TechnicalCoverageRequest request, string actor);
}
