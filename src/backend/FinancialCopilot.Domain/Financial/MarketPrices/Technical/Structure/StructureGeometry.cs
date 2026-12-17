using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

internal static class StructureGeometry
{
    public static void AddCandidates(List<Shape> result, List<Swing> same, List<Swing> other, double atr)
    {
        if (same.Count < 2) return;
        var last = same[^1];
        var tolerance = atr * 0.25;
        var nearby = same.Where(p => Math.Abs(p.Price - last.Price) <= tolerance).ToArray();
        if (nearby.Length >= 2)
            result.Add(new(ShapeKind.Zone, last.High, nearby[0].Index, last.Price - tolerance,
                last.Price + tolerance, 0, last.Confirmed, nearby, []));

        if (same.Count < 3) return;
        var first = same[^3];
        var second = same[^2];
        var slope = (second.Price - first.Price) / (second.Index - first.Index);
        double Offset(Swing point) => point.Price - first.Price - slope * (point.Index - first.Index);
        if (Math.Abs(Offset(last)) > tolerance) return;

        var line = new Shape(ShapeKind.Line, last.High, first.Index, first.Price, first.Price,
            slope, last.Confirmed, [first, second, last], []);
        result.Add(line);

        var opposite = other.Where(p => p.Index > first.Index && p.Index < last.Index).ToArray();
        if (opposite.Length < 2) return;
        var width = last.High ? opposite.Min(Offset) : opposite.Max(Offset);
        if ((last.High ? -width : width) <= 2 * tolerance) return;
        var contacts = opposite.Where(p => Math.Abs(Offset(p) - width) <= tolerance).ToArray();
        if (contacts.Length < 2) return;
        result.Add(line with
        {
            Kind = ShapeKind.Channel,
            Lower = first.Price + Math.Min(width, 0),
            Upper = first.Price + Math.Max(width, 0),
            Touches = line.Touches.Concat(contacts).OrderBy(p => p.Index).ToArray()
        });
    }

    public static Shape WithEvents(Shape shape, TechnicalSeries series, double?[] atr)
    {
        var events = new List<StructureEvent>();
        var resistance = shape.Resistance;
        var pendingRetest = false;
        var channel = shape.Kind == ShapeKind.Channel;
        for (var i = shape.Touches[^1].Index + 1; i < series.Count; i++)
        {
            var date = series.Dates[i];
            if (date <= shape.Confirmed || !StructureEngine.Usable(series, i)) continue;
            var top = shape.Ceiling(i);
            var bottom = shape.Floor(i);
            var close = series.Close[i];
            if (pendingRetest)
            {
                var margin = (atr[i] ?? 0) * 0.25;
                var boundary = resistance ? bottom : top;
                var touches = series.Low[i] <= boundary + margin && series.High[i] >= boundary - margin;
                if (touches && (resistance ? close < bottom : close > top))
                {
                    events.Add(new(date, EventKind.Retest));
                    pendingRetest = false;
                    if (shape.Kind != ShapeKind.Zone) break;
                    events.Add(new(date, EventKind.RoleChange));
                }
                if (shape.Kind != ShapeKind.Zone)
                {
                    if (resistance ? close > top : close < bottom) break;
                    continue;
                }
            }

            var up = (channel || resistance) && close > top;
            var down = (channel || !resistance) && close < bottom;
            if (!up && !down) continue;
            events.Add(new(date, up ? EventKind.BreakUp : EventKind.BreakDown));
            resistance = down;
            pendingRetest = true;
        }
        return shape with { Events = events };
    }
}
