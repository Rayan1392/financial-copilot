using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

public sealed record ScreenZone(long InsCode, Shape Shape, bool? Resistance, double? Distance);

public sealed record ZoneCondition(bool Resistance, EventKind? Event, int WithinBars = 1, double Percent = 2)
    : TechnicalScreenCondition(TechnicalTimeframe.Daily)
{
    public override string Code => $"ZONE_{(Resistance ? "R" : "S")}_{Event?.ToString() ?? "NEAR"}";
    public string Title => (Event switch
    {
        null => $"فاصله حداکثر {Percent}% از ",
        EventKind.Retest => "پولبک به ",
        _ => "شکست "
    }) + (Resistance ? "مقاومت" : "حمایت") + (Event is null ? "" : $" در {WithinBars} روز معاملاتی");
    public override string? Validate() =>
        WithinBars is < 1 or > 60 || !double.IsFinite(Percent) || Percent is < 0 or > 100
            ? "Invalid zone window or distance" : null;

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        var dates = calendar.Dates(Timeframe);
        var zones = instrument.Zones.Where(z => z.Shape.Kind == ShapeKind.Zone &&
            dates.Count > 0 && z.Shape.Confirmed <= dates[0]);
        if (Event is null)
        {
            var near = zones.Where(z => z.Resistance == Resistance && z.Distance >= 0 && z.Distance <= Percent)
                .OrderBy(z => z.Distance).FirstOrDefault();
            return near is null ? null : new($"{Title} ({near.Shape.Lower:N0} تا {near.Shape.Upper:N0}، فاصله {near.Distance:0.##}٪)");
        }
        foreach (var (date, age) in dates.Take(WithinBars).Select((d, n) => (d, n)))
        {
            var zone = zones.FirstOrDefault(z => z.Shape.Resistance == Resistance && z.Shape.Confirmed <= date &&
                z.Shape.Events.Any(e => e.Kind == Event && e.Date == date));
            if (zone != null) return new($"{Title} ({zone.Shape.Lower:N0} تا {zone.Shape.Upper:N0}، {date:yyyy-MM-dd})", age);
        }
        return null;
    }
}
