using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.Metrics;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

/// <summary>One technical metric value of one instrument on the newest market date of its timeframe.</summary>
public sealed record TechnicalMetricValue(long InsCode, string Code, decimal Value, DateOnly TradingDate);

/// <param name="AsOf">Newest market date per timeframe that was read (null when that timeframe has no snapshots).</param>
public sealed record TechnicalMetricReading(
    IReadOnlyDictionary<TechnicalTimeframe, DateOnly> AsOf,
    IReadOnlyList<TechnicalMetricValue> Values);

/// <summary>
/// Feature 199 slice F4: the technical metric source of the general scanner. It reads the current snapshots of the
/// newest market date (the same date rule as the technical screen) and turns each requested <c>TA_*</c> code into a
/// number. Ineligible instruments, gauges without a needle (OQ-487) and missing values give no value, never 0.
/// </summary>
public sealed class TechnicalMetricSource(ITechnicalScreenReader reader)
{
    public async Task<TechnicalMetricReading> ReadAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var entries = codes.Select(TechnicalMetricCatalog.Find).OfType<TechnicalMetricCatalog.Entry>()
            .DistinctBy(entry => entry.Code).ToList();
        var asOf = new Dictionary<TechnicalTimeframe, DateOnly>();
        var values = new List<TechnicalMetricValue>();
        foreach (var group in entries.GroupBy(entry => entry.Weekly ? TechnicalTimeframe.Weekly : TechnicalTimeframe.Daily))
        {
            var dates = await reader.ListDatesAsync(group.Key, 1, cancellationToken);
            if (dates.Count == 0)
                continue;
            asOf[group.Key] = dates[0];
            var snapshots = await reader.ListSnapshotsAsync(group.Key, [dates[0]], cancellationToken);
            foreach (var snapshot in snapshots.Where(item => item.Eligible))
                foreach (var entry in group)
                    if (Read(entry.Field, snapshot.Payload) is { } value && double.IsFinite(value))
                        values.Add(new TechnicalMetricValue(snapshot.InsCode, entry.Code, (decimal)Math.Round(value, 4), snapshot.TradingDate));
        }

        return new TechnicalMetricReading(asOf, values);
    }

    /// <summary>The snapshot field of a technical metric; null when it has no usable value.</summary>
    public static double? Read(TechnicalMetricCatalog.Field field, TechnicalSnapshotPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return field switch
        {
            TechnicalMetricCatalog.Field.Rsi14 => Vote(payload, RsiCondition.VoteName),
            TechnicalMetricCatalog.Field.SummaryRating => Gauge(payload.Rating.Summary),
            TechnicalMetricCatalog.Field.OscillatorsRating => Gauge(payload.Rating.Oscillators),
            TechnicalMetricCatalog.Field.MovingAveragesRating => Gauge(payload.Rating.MovingAverages),
            TechnicalMetricCatalog.Field.Sma20DistancePercent => Distance(payload, "SMA20"),
            TechnicalMetricCatalog.Field.Sma50DistancePercent => Distance(payload, "SMA50"),
            TechnicalMetricCatalog.Field.Sma200DistancePercent => Distance(payload, "SMA200"),
            TechnicalMetricCatalog.Field.Mfi14 => Indicator(payload.Indicators.Mfi),
            TechnicalMetricCatalog.Field.AtrPercent => Indicator(payload.Indicators.AtrPercent),
            TechnicalMetricCatalog.Field.RelativeVolume => Indicator(payload.Indicators.Rvol),
            _ => null
        };
    }

    private static double? Vote(TechnicalSnapshotPayload payload, string name) =>
        payload.Rating.Votes.FirstOrDefault(item => item.Name == name) is { HasSignal: true, Value: { } value } ? value : null;

    // OQ-487: a gauge without enough votes shows no needle, so it has no value for a filter either.
    private static double? Gauge(GroupRating group) => group.ShowNeedle ? group.Value : null;

    private static double? Distance(TechnicalSnapshotPayload payload, string average) =>
        payload.MaDistancePercent.TryGetValue(average, out var value) ? value : null;

    private static double? Indicator(IndicatorValue? indicator) => indicator is { HasValue: true } ? indicator.Value : null;
}
