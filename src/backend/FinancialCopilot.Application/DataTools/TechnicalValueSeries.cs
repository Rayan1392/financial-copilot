using FinancialCopilot.Domain.Financial.MarketFilters;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Application.DataTools;

/// <summary>
/// Feature 199 F1 / Feature 204 phase 3 task 4: a bar series that also answers <c>ta.*</c> fields from stored technical
/// snapshots. Bars come from the wrapped series unchanged (raw or adjusted). A daily value needs a snapshot dated on that
/// market day; a weekly value is the newest weekly snapshot on or before it, at most
/// <see cref="WeeklyStalenessDays"/> calendar days old. Anything else is missing data, never 0.
/// </summary>
public sealed class TechnicalValueSeries : IInstrumentBarSeries, ITechnicalValueSeries
{
    /// <summary>A weekly snapshot older than this (calendar days) is not used: the nightly run stopped for that symbol.</summary>
    public const int WeeklyStalenessDays = 14;

    private readonly IInstrumentBarSeries inner;
    private readonly IReadOnlyList<DateOnly> tradingDaysNewestFirst;
    private readonly IReadOnlyDictionary<string, SortedList<DateOnly, double>> valuesByCode;

    public TechnicalValueSeries(
        IInstrumentBarSeries inner,
        IReadOnlyList<DateOnly> tradingDaysNewestFirst,
        IReadOnlyDictionary<string, SortedList<DateOnly, double>>? valuesByCode)
    {
        this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
        this.tradingDaysNewestFirst = tradingDaysNewestFirst ?? throw new ArgumentNullException(nameof(tradingDaysNewestFirst));
        this.valuesByCode = valuesByCode ?? new Dictionary<string, SortedList<DateOnly, double>>();
    }

    public int Length => inner.Length;

    public double? Get(BarField field, int offset) => inner.Get(field, offset);

    public double? GetTechnical(string code, int offset)
    {
        if (offset < 0 || offset >= tradingDaysNewestFirst.Count || !valuesByCode.TryGetValue(code, out var values))
            return null;
        var day = tradingDaysNewestFirst[offset];
        if (TechnicalMetricCatalog.Find(code) is not { Weekly: true })
            return values.TryGetValue(day, out var daily) ? daily : null;

        // Newest weekly snapshot on or before the day (values are few per instrument, so a backwards scan is enough).
        for (var i = values.Count - 1; i >= 0; i--)
        {
            var date = values.Keys[i];
            if (date > day)
                continue;
            return day.DayNumber - date.DayNumber <= WeeklyStalenessDays ? values.Values[i] : null;
        }

        return null;
    }

    /// <summary>
    /// Reads the snapshot values an expression needs: only the market days its <c>ta.*</c> lags point at, only the given
    /// instruments. Returns values grouped by InsCode, then code; empty when the expression reads no <c>ta.*</c> field.
    /// </summary>
    public static async Task<IReadOnlyDictionary<long, IReadOnlyDictionary<string, SortedList<DateOnly, double>>>> LoadAsync(
        IMarketDataReader reader,
        IEnumerable<FilterExpression> expressions,
        IReadOnlyList<DateOnly> tradingDaysNewestFirst,
        IReadOnlyCollection<long>? insCodes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var reads = expressions.SelectMany(expression => expression.TechnicalReads).ToList();
        if (reads.Count == 0 || tradingDaysNewestFirst.Count == 0)
            return new Dictionary<long, IReadOnlyDictionary<string, SortedList<DateOnly, double>>>();

        var codes = reads.Select(pair => pair.Key).Distinct(StringComparer.Ordinal).ToArray();
        var days = reads.SelectMany(pair => pair.Value)
            .Where(offset => offset < tradingDaysNewestFirst.Count)
            .Select(offset => tradingDaysNewestFirst[offset])
            .Distinct()
            .ToArray();
        var marks = await reader.GetTechnicalValuesAsync(days, insCodes, codes, cancellationToken);
        return marks
            .GroupBy(mark => mark.InsCode)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyDictionary<string, SortedList<DateOnly, double>>)group
                    .GroupBy(mark => mark.Code, StringComparer.Ordinal)
                    .ToDictionary(
                        byCode => byCode.Key,
                        byCode =>
                        {
                            var list = new SortedList<DateOnly, double>();
                            foreach (var mark in byCode)
                                list[mark.Date] = mark.Value;
                            return list;
                        },
                        StringComparer.Ordinal));
    }
}
