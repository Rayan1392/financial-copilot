using System.Globalization;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.Application.FinancialData.Technical.Bands;

/// <summary>A candidate reference instrument of a market: a normal-board instrument with many stored days.</summary>
public sealed record BandReference(long InsCode, string Symbol, int TradedDays, DateOnly FirstDay, DateOnly LastDay);

/// <summary>Feature 199 B13 inputs. Read-only.</summary>
public interface IBandSamplingSource
{
    /// <summary>Normal-board instruments of the ISIN prefix with the most stored days first, at most <paramref name="count"/>.</summary>
    Task<IReadOnlyList<BandReference>> ReferencesAsync(string isinPrefix, int count, CancellationToken cancellationToken);

    /// <summary>The market's trading days between the two days inclusive, oldest first.</summary>
    Task<IReadOnlyList<DateOnly>> MarketDaysAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>The stored base price (yesterday's close) per traded day of each code, between the two days.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>>> BasePricesAsync(
        IReadOnlyCollection<long> insCodes, DateOnly from, DateOnly to, CancellationToken cancellationToken);
}

/// <param name="Markets">ISIN prefixes of the analysed universe (default: every share and fund prefix), or ETF band groups.</param>
/// <param name="StepMarketDays">Coarse sampling step; a change between two coarse samples is then found by bisection.</param>
/// <param name="ReferenceSymbols">Instruments per market; the second confirms the first on coarse samples.</param>
public sealed record BandSamplingRequest(
    DateOnly? From = null,
    DateOnly? To = null,
    IReadOnlyList<string>? Markets = null,
    int StepMarketDays = 20,
    int ReferenceSymbols = 2,
    int MaxCalls = 3000,
    int DelayBetweenCallsMs = 300);

public sealed record BandSampleResult(
    DateOnly Date,
    long InsCode,
    string Symbol,
    bool Refinement,
    decimal? Yesterday,
    decimal? Upper,
    decimal? Lower,
    decimal? UpPercent,
    decimal? DownPercent,
    decimal? Percent,
    string? Error);

public sealed record BandPeriodView(DateOnly From, DateOnly? To, decimal Percent);

public sealed record BandMarketResult(
    string Market,
    IReadOnlyList<BandReference> References,
    IReadOnlyList<BandPeriodView> Periods,
    int Samples,
    int IrregularSamples,
    int Disagreements,
    int FailedCalls,
    IReadOnlyList<BandSampleResult> SampleRows);

public sealed record BandSamplingReport(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    DateOnly From,
    DateOnly To,
    int CallsMade,
    bool StoppedAtCallLimit,
    bool Cancelled,
    IReadOnlyList<BandMarketResult> Markets);

/// <summary>
/// Feature 199 B13 (owner's choice 2026-12-14: sample per market). For each market (ISIN prefix of the analysed
/// universe) it reads TSETMC's published limits of a reference instrument every <see cref="BandSamplingRequest.StepMarketDays"/>
/// market days, confirms coarse samples with a second instrument, finds each change day by bisection and derives the
/// band periods. Nothing is stored; an administrator applies the periods afterwards.
/// </summary>
public sealed class BandSampler(
    IBandSamplingSource source,
    IBookHistorySource limits,
    TimeProvider timeProvider,
    Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    public static readonly IReadOnlyList<string> DefaultMarkets =
        [.. TechnicalUniverseRules.SharePrefixes, .. TechnicalUniverseRules.FundPrefixes];

    /// <summary>Markets a request may name: the default markets and the ETF band groups («IRT1:LEV» …).</summary>
    public static readonly IReadOnlyList<string> AllowedMarkets = [.. DefaultMarkets, .. BandGroupRules.GroupKeys];

    /// <summary>The backfill start (OQ-476).</summary>
    public static readonly DateOnly DefaultFrom = new(2016, 3, 20);

    public const int MaxCallsLimit = 10_000;

    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public static string? Validate(BandSamplingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MaxCalls is < 1 or > MaxCallsLimit) return $"MaxCalls must be 1 to {MaxCallsLimit}.";
        if (request.DelayBetweenCallsMs is < 100 or > 10_000) return "DelayBetweenCallsMs must be 100 to 10000.";
        if (request.StepMarketDays is < 2 or > 250) return "StepMarketDays must be 2 to 250.";
        if (request.ReferenceSymbols is < 1 or > 5) return "ReferenceSymbols must be 1 to 5.";
        if (request.From is { } from && request.To is { } to && to < from) return "To must not be before From.";
        if (request.Markets is { } markets && (markets.Count == 0 || markets.Any(market => !AllowedMarkets.Contains(market))))
            return $"Markets must be some of {string.Join(", ", AllowedMarkets)}.";
        return null;
    }

    public async Task<BandSamplingReport> RunAsync(BandSamplingRequest request, Action<BandSamplingReport>? progress, CancellationToken cancellationToken)
    {
        if (Validate(request) is { } invalid)
            throw new ArgumentException(invalid, nameof(request));

        var started = timeProvider.GetUtcNow();
        var to = request.To ?? DateOnly.FromDateTime(started.ToOffset(TehranOffset).DateTime).AddDays(-1);
        var from = request.From ?? DefaultFrom;
        var days = await source.MarketDaysAsync(from, to, cancellationToken);
        var state = new RunState(request.MaxCalls);
        var results = new List<BandMarketResult>();
        var cancelled = false;

        foreach (var market in request.Markets ?? DefaultMarkets)
        {
            if (cancellationToken.IsCancellationRequested || state.LimitReached) break;
            try
            {
                results.Add(await SampleMarketAsync(market, days, request, state, cancellationToken));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                cancelled = true;
                break;
            }

            progress?.Invoke(new BandSamplingReport(started, null, from, to, state.Calls, state.LimitReached, false, results.ToList()));
        }

        cancelled |= cancellationToken.IsCancellationRequested;
        var report = new BandSamplingReport(started, timeProvider.GetUtcNow(), from, to, state.Calls, state.LimitReached, cancelled, results);
        progress?.Invoke(report);
        return report;
    }

    private sealed class RunState(int maxCalls)
    {
        public int Calls;
        public bool LimitReached => Calls >= maxCalls;
    }

    private async Task<BandMarketResult> SampleMarketAsync(
        string market, IReadOnlyList<DateOnly> days, BandSamplingRequest request, RunState state, CancellationToken cancellationToken)
    {
        var references = await source.ReferencesAsync(market, request.ReferenceSymbols, cancellationToken);
        var rows = new List<BandSampleResult>();
        if (references.Count == 0 || days.Count == 0)
            return new BandMarketResult(market, references, [], 0, 0, 0, 0, rows);

        var basePrices = await source.BasePricesAsync(references.Select(item => item.InsCode).ToArray(), days[0], days[^1], cancellationToken);
        var coarseIndexes = Enumerable.Range(0, days.Count).Where(index => index % request.StepMarketDays == 0).ToList();
        if (coarseIndexes[^1] != days.Count - 1)
            coarseIndexes.Add(days.Count - 1);

        // Coarse pass: the first reference that traded that day; the next one confirms it.
        var coarse = new List<(int Index, decimal? Percent)>();
        var disagreements = 0;
        foreach (var index in coarseIndexes)
        {
            if (state.LimitReached) break;
            var day = days[index];
            var traded = references.Where(item => basePrices.TryGetValue(item.InsCode, out var prices) && prices.ContainsKey(day)).Take(2).ToList();
            if (traded.Count == 0)
                continue;
            var first = await SampleAsync(traded[0], day, basePrices, refinement: false, state, request, cancellationToken);
            rows.Add(first);
            if (traded.Count > 1 && !state.LimitReached)
            {
                var second = await SampleAsync(traded[1], day, basePrices, refinement: false, state, request, cancellationToken);
                rows.Add(second);
                if (first.Percent is { } a && second.Percent is { } b && a != b)
                    disagreements++;
            }

            coarse.Add((index, first.Percent ?? rows[^1].Percent));
        }

        // Refinement: bisect between consecutive coarse samples whose percents differ.
        var known = coarse.Where(item => item.Percent is not null).ToList();
        var refined = new List<(DateOnly Date, decimal? Percent)>(known.Select(item => (days[item.Index], item.Percent)));
        for (var pair = 1; pair < known.Count && !state.LimitReached; pair++)
        {
            var (low, lowPercent) = known[pair - 1];
            var (high, highPercent) = known[pair];
            while (high - low > 1 && lowPercent != highPercent && !state.LimitReached)
            {
                var middle = (low + high) / 2;
                var probe = await ProbeAsync(references, days, middle, low, high, basePrices, state, request, rows, cancellationToken);
                if (probe is not { } found)
                    break;
                refined.Add((days[found.Index], found.Percent));
                if (found.Percent == highPercent) high = found.Index;
                else if (found.Percent == lowPercent) low = found.Index;
                else { low = found.Index; lowPercent = found.Percent; }
            }
        }

        var periods = BandPercentRules.Periods(refined)
            .Select(period => new BandPeriodView(period.From, period.To, period.Percent))
            .ToList();
        return new BandMarketResult(
            market, references, periods,
            rows.Count,
            rows.Count(row => row.Error is null && row.Percent is null),
            disagreements,
            rows.Count(row => row.Error is not null),
            rows.OrderBy(row => row.Date).ToList());
    }

    /// <summary>A sample at <paramref name="middle"/>, or the nearest traded day inside (low, high) when nobody traded that day.</summary>
    private async Task<(int Index, decimal Percent)?> ProbeAsync(
        IReadOnlyList<BandReference> references, IReadOnlyList<DateOnly> days, int middle, int low, int high,
        IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>> basePrices, RunState state, BandSamplingRequest request,
        List<BandSampleResult> rows, CancellationToken cancellationToken)
    {
        foreach (var offset in Enumerable.Range(0, high - low).SelectMany(step => new[] { step, -step }).Distinct())
        {
            var index = middle + offset;
            if (index <= low || index >= high) continue;
            var day = days[index];
            foreach (var reference in references)
            {
                if (state.LimitReached) return null;
                if (!basePrices.TryGetValue(reference.InsCode, out var prices) || !prices.ContainsKey(day)) continue;
                var sample = await SampleAsync(reference, day, basePrices, refinement: true, state, request, cancellationToken);
                rows.Add(sample);
                if (sample.Percent is { } percent)
                    return (index, percent);
            }
        }

        return null;
    }

    private async Task<BandSampleResult> SampleAsync(
        BandReference reference, DateOnly day, IReadOnlyDictionary<long, IReadOnlyDictionary<DateOnly, decimal>> basePrices,
        bool refinement, RunState state, BandSamplingRequest request, CancellationToken cancellationToken)
    {
        if (state.Calls > 0)
            await _delay(TimeSpan.FromMilliseconds(request.DelayBetweenCallsMs), cancellationToken);
        state.Calls++;
        var fetch = await limits.GetStaticThresholdAsync(reference.InsCode, day, cancellationToken);
        var yesterday = basePrices[reference.InsCode][day];
        if (fetch.Rows is null)
            return new BandSampleResult(day, reference.InsCode, reference.Symbol, refinement, yesterday, null, null, null, null, null, fetch.Error ?? "failed");

        var key = int.Parse(day.ToString("yyyyMMdd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        // The answer holds that day's limits and usually the day before's; take the last record of the day.
        var row = fetch.Rows.Where(item => item.Date == key && item.Upper > 0 && item.Lower > 0).OrderBy(item => item.Time).LastOrDefault();
        if (row is null)
            return new BandSampleResult(day, reference.InsCode, reference.Symbol, refinement, yesterday, null, null, null, null, null, "no limits for that day");

        var sample = new BandSample(day, yesterday, row.Upper, row.Lower);
        return new BandSampleResult(day, reference.InsCode, reference.Symbol, refinement, yesterday, row.Upper, row.Lower,
            sample.UpPercent, sample.DownPercent, BandPercentRules.NominalPercent(sample), null);
    }
}

/// <summary>A band period an administrator applied for a market (Feature 199 B13).</summary>
public sealed record AppliedBandPeriod(string Market, DateOnly From, DateOnly? To, decimal Percent, DateTimeOffset AppliedAt, string AppliedBy, string Source);

/// <summary>Stored band periods per market; applying replaces a market's current periods and keeps the old ones superseded.</summary>
public interface IBandPeriodStore
{
    Task<IReadOnlyList<AppliedBandPeriod>> ListCurrentAsync(CancellationToken cancellationToken);

    Task ReplaceAsync(string market, IReadOnlyList<PriceBandPeriod> periods, string actor, string source, CancellationToken cancellationToken);
}

public sealed record BandSamplingStatus(bool Running, BandSamplingReport? Report, string? Error);

public enum BandSamplingStartOutcome
{
    Started,
    AlreadyRunning,
    Invalid
}

/// <summary>One sampling at a time in the background of the API process; the latest report stays in memory.</summary>
public interface IBandSamplingRunner
{
    BandSamplingStatus Status { get; }

    (BandSamplingStartOutcome Outcome, string? Reason) Start(BandSamplingRequest request, string actor);

    bool Cancel();
}
