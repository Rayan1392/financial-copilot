using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;

namespace FinancialCopilot.Application.FinancialData.Technical.Bars;

public sealed record AdjustmentBoundaryView(
    DateOnly ExDate,
    decimal Factor,
    string Source,
    decimal? PreviousClose,
    decimal? PriceYesterday,
    bool AdjustsVolume);

public sealed record UnsupportedAdjustmentView(DateOnly SourceDate, DateOnly ExDate, decimal Factor, string Status, string Reason);

/// <summary>One factor boundary of today's rule (AdjPrice events plus the 10-day provisional rule).</summary>
public sealed record CurrentRuleBoundaryView(DateOnly ExDate, decimal Factor, bool Provisional);

/// <summary>
/// BUG-158: one instrument's adjustment under today's rule and under the base-price chain, computed from the same inputs
/// whatever the switch. <c>ChangedBars</c>: bars whose factor differs by more than 0.1%.
/// </summary>
public sealed record InstrumentAdjustmentComparison(
    long InsCode,
    DateOnly AsOf,
    int Bars,
    int BarsWithoutYesterday,
    int ChangedBars,
    decimal LargestChangePercent,
    DateOnly? LargestChangeDate,
    IReadOnlyList<AdjustmentBoundaryView> BaseGapBoundaries,
    IReadOnlyList<UnsupportedAdjustmentView> Unsupported,
    IReadOnlyList<CurrentRuleBoundaryView> CurrentRule);

public static class AdjustmentComparison
{
    public const decimal ChangeTolerance = 0.001m;

    public static InstrumentAdjustmentComparison Compare(AdjustedBarInputs input, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(input);
        var days = input.Bars.Where(bar => bar.TradingDate <= asOf).OrderBy(bar => bar.TradingDate).ToArray();
        var points = days.Select(bar => new DailyPricePoint(bar.TradingDate, bar.Close, bar.Yesterday)).ToArray();

        var current = BackwardAdjustment.Adjust(points, input.Events, asOf);
        var missed = AdjustedBarRefresher.MissedMarketDays(days.Select(bar => bar.TradingDate).ToArray(), input.MarketTradingDays);
        var resolved = BaseGapAdjustment.Resolve(points, input.Events, asOf, date => missed.GetValueOrDefault(date));
        var derived = resolved.FactorsFor(days.Select(bar => bar.TradingDate));

        var changed = 0;
        var largest = 0m;
        DateOnly? largestDate = null;
        foreach (var point in current.Points)
        {
            var change = Math.Abs(derived[point.TradingDate] / point.Factor - 1m);
            if (change <= ChangeTolerance)
                continue;
            changed++;
            if (change > largest)
            {
                largest = change;
                largestDate = point.TradingDate;
            }
        }

        return new InstrumentAdjustmentComparison(
            input.InsCode,
            asOf,
            days.Length,
            days.Count(bar => bar.Yesterday is not > 0),
            changed,
            Math.Round(largest * 100m, 2),
            largestDate,
            resolved.Boundaries.Select(item => new AdjustmentBoundaryView(
                item.ExDate, item.Factor, item.Source.ToString(), item.PreviousClose, item.PriceYesterday,
                item.ChangesShareCount || input.ShareCountChangedExDates.Contains(item.ExDate))).ToArray(),
            resolved.Unsupported.Select(item => new UnsupportedAdjustmentView(
                item.Event.SourceDate, item.Event.ExDate, item.Event.Factor, item.Event.Status.ToString(), item.Reason)).ToArray(),
            current.EventsApplied.Select(item => new CurrentRuleBoundaryView(item.ExDate, item.Factor, false))
                .Concat(current.ProvisionalAdjustments.Select(item => new CurrentRuleBoundaryView(item.ExDate, item.Factor, true)))
                .OrderBy(item => item.ExDate)
                .ToArray());
    }
}

/// <summary>Per universe class and market code: what turning the switch on would change.</summary>
public sealed record AdjustmentComparisonGroup(
    string UniverseClass,
    string MarketCode,
    int Instruments,
    int InstrumentsChanged,
    int DerivedBoundaries,
    int ConfirmedBoundaries,
    int PublishedBoundaries,
    int ProvisionalBoundaries,
    int RaisedBoundaries,
    int UnsupportedPublished,
    long Bars,
    long BarsWithoutYesterday);

public sealed record AdjustmentComparisonInstrument(
    long InsCode,
    string Symbol,
    string UniverseClass,
    int ChangedBars,
    decimal LargestChangePercent,
    DateOnly? LargestChangeDate,
    int BaseGapBoundaries,
    int Unsupported);

/// <summary>BUG-158 dry run in the coverage report: the effect of <c>TechnicalBars:DerivedAdjustments</c> before it is on.</summary>
public sealed record AdjustmentComparisonReport(
    int Instruments,
    int InstrumentsChanged,
    int Failed,
    IReadOnlyList<AdjustmentComparisonGroup> Groups,
    IReadOnlyList<AdjustmentComparisonInstrument> LargestChanges);

/// <summary>Accumulates instrument comparisons into <see cref="AdjustmentComparisonReport"/>.</summary>
public sealed class AdjustmentComparisonBuilder
{
    public const int LargestChangesListed = 100;

    private sealed class Totals
    {
        public int Instruments, Changed, Derived, Confirmed, Published, Provisional, Raised, Unsupported;
        public long Bars, WithoutYesterday;
    }

    private readonly Dictionary<(string Class, string Market), Totals> _groups = [];
    private readonly List<AdjustmentComparisonInstrument> _instruments = [];
    private int _failed;

    public void Add(string universeClass, string marketCode, string symbol, InstrumentAdjustmentComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        if (!_groups.TryGetValue((universeClass, marketCode), out var totals))
            _groups[(universeClass, marketCode)] = totals = new Totals();
        totals.Instruments++;
        totals.Bars += comparison.Bars;
        totals.WithoutYesterday += comparison.BarsWithoutYesterday;
        totals.Unsupported += comparison.Unsupported.Count;
        foreach (var boundary in comparison.BaseGapBoundaries)
        {
            if (boundary.Factor > 1)
                totals.Raised++;
            switch (boundary.Source)
            {
                case nameof(AdjustmentBoundarySource.Derived): totals.Derived++; break;
                case nameof(AdjustmentBoundarySource.Confirmed): totals.Confirmed++; break;
                case nameof(AdjustmentBoundarySource.Published): totals.Published++; break;
                default: totals.Provisional++; break;
            }
        }

        if (comparison.ChangedBars == 0)
            return;
        totals.Changed++;
        _instruments.Add(new AdjustmentComparisonInstrument(
            comparison.InsCode, symbol, universeClass, comparison.ChangedBars, comparison.LargestChangePercent,
            comparison.LargestChangeDate, comparison.BaseGapBoundaries.Count, comparison.Unsupported.Count));
    }

    public void Fail() => _failed++;

    public AdjustmentComparisonReport Build() =>
        new(
            _groups.Values.Sum(item => item.Instruments),
            _groups.Values.Sum(item => item.Changed),
            _failed,
            _groups
                .OrderBy(item => item.Key.Class, StringComparer.Ordinal)
                .ThenBy(item => item.Key.Market, StringComparer.Ordinal)
                .Select(item => new AdjustmentComparisonGroup(
                    item.Key.Class, item.Key.Market, item.Value.Instruments, item.Value.Changed, item.Value.Derived,
                    item.Value.Confirmed, item.Value.Published, item.Value.Provisional, item.Value.Raised, item.Value.Unsupported,
                    item.Value.Bars, item.Value.WithoutYesterday))
                .ToArray(),
            _instruments
                .OrderByDescending(item => item.LargestChangePercent)
                .ThenBy(item => item.Symbol, StringComparer.Ordinal)
                .Take(LargestChangesListed)
                .ToArray());
}
