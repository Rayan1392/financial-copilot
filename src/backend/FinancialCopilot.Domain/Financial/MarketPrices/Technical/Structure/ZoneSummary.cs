using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

public sealed record ZoneSummary(Shape Zone, bool Resistance, int Rejections, int AgeInSessions,
    double Strength, double DistancePercent)
{
    public static IReadOnlyList<ZoneSummary> ActiveZones(StructureResult result, TechnicalSeries series)
    {
        if (series.Count == 0 || series.Close[^1] <= 0) return [];
        var last = series.Count - 1;
        var price = series.Close[last];
        var zones = new List<ZoneSummary>();
        // Keep only the newest geometry for overlapping zones on the same side.
        foreach (var zone in result.Shapes.Reverse().Where(x => x.Kind == ShapeKind.Zone))
        {
            var latest = zone.Events.LastOrDefault();
            if (latest?.Kind is EventKind.BreakUp or EventKind.BreakDown) continue;
            var resistance = zone.Resistance;
            if (latest?.Kind == EventKind.RoleChange)
                resistance = zone.Events.Last(e => e.Kind is EventKind.BreakUp or EventKind.BreakDown)
                    .Kind == EventKind.BreakDown;
            if (zones.Any(x => x.Resistance == resistance && x.Zone.Lower <= zone.Upper &&
                x.Zone.Upper >= zone.Lower)) continue;

            var rejections = zone.Touches.Count(touch =>
                touch.High ? series.Close[touch.Index] < zone.Lower : series.Close[touch.Index] > zone.Upper);
            var age = last - zone.Touches[^1].Index;
            // Relative ranking only. Calibrate on independently labelled data before public release.
            var strength = (zone.Touches.Count + rejections) / (1 + age / 60d);
            zones.Add(new(zone, resistance, rejections, age, strength, zone.Distance(last, price) * 100 / price));
        }
        return zones.OrderBy(x => x.DistancePercent).ThenByDescending(x => x.Strength).ToArray();
    }
}
