using System.Text.Json;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Structure215Tests
{
    private static AdjustedDailyBar Bar(int i, decimal price)
    {
        var date = new DateOnly(2025, 1, 1).AddDays(i);
        var raw = new RawDailyBar(date, price, price + 1, price - 1, price, price, null, 1000);
        return new(raw, 1m, price, price + 1, price - 1, price, price, 1m, 1000,
            BarFactFlags.None, BarDefectFlags.None);
    }

    private static AdjustedDailyBar[] Wave(decimal slope) =>
        Enumerable.Range(0, 84).Select(i => Bar(i, 100 + slope * i + 3 * Math.Abs(i % 12 - 6))).ToArray();

    private static StructureResult Analyze(IEnumerable<AdjustedDailyBar> bars) =>
        StructureEngine.Evaluate(TechnicalSeries.Daily(bars.ToArray(), PriceBasis.Close));

    [Theory]
    [InlineData(-0.25)]
    [InlineData(0)]
    [InlineData(0.25)]
    public void Confirmed_geometry_survives_every_replay_cutoff(double slope)
    {
        var bars = Wave((decimal)slope);
        var full = Analyze(bars);
        var channel = full.Shapes.First(x => x.Kind == ShapeKind.Channel);
        Assert.Equal(slope, channel.Slope, 8);
        Assert.True(channel.Upper > channel.Lower);
        Assert.True(channel.Touches.Count >= 5);
        Assert.All(full.Swings, s => Assert.Equal(bars[s.Index + 3].TradingDate, s.Confirmed));
        foreach (var bar in bars)
        {
            var cutoff = bar.TradingDate;
            var prefix = Analyze(bars.TakeWhile(b => b.TradingDate <= cutoff));
            Assert.Equal(full.Swings.Where(p => p.Confirmed <= cutoff), prefix.Swings);
            var expected = full.Shapes.Where(x => x.Confirmed <= cutoff)
                .Select(x => x with { Events = x.Events.Where(e => e.Date <= cutoff).ToArray() });
            Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(prefix.Shapes));
        }
    }

    [Fact]
    public void Equal_high_uses_first_date_and_invalid_windows_are_skipped()
    {
        var bars = Wave(0);
        bars[25] = Bar(25, 118);
        Assert.Contains(Analyze(bars).Swings, x => x.Index == 24);
        Assert.DoesNotContain(Analyze(bars).Swings, x => x.Index == 25);
        bars[25] = bars[25] with { Facts = BarFactFlags.PostHalt };
        Assert.DoesNotContain(Analyze(bars).Swings, x => x.Index == 24);
        bars[25] = bars[25] with { Facts = BarFactFlags.None, Defects = BarDefectFlags.MissingOhlc };
        Assert.DoesNotContain(Analyze(bars).Swings, x => x.Index == 24);
        Assert.Empty(Analyze(bars.Take(12)).Swings);
    }

    [Fact]
    public void Resistance_break_requires_close_then_later_retest()
    {
        var bars = Wave(0).Take(41).ToList();
        bars.Add(Bar(41, 119) with { High = 124m });
        bars.Add(Bar(42, 123));
        bars.Add(Bar(43, 121));
        var zone = Analyze(bars).Shapes.First(x => x.Kind == ShapeKind.Zone && x.Resistance);
        Assert.True(bars[41].High > (decimal)zone.Upper);
        Assert.True(bars[41].Close < (decimal)zone.Upper);
        var series = TechnicalSeries.Daily(bars, PriceBasis.Close);
        var flipped = Assert.Single(ZoneSummary.ActiveZones(Analyze(bars), series), x => x.Zone.Confirmed == zone.Confirmed);
        Assert.False(flipped.Resistance);
        Assert.True(flipped.Strength > 0);
        Assert.Collection(zone.Events,
            e => Assert.Equal(new StructureEvent(bars[42].TradingDate, EventKind.BreakUp), e),
            e => Assert.Equal(new StructureEvent(bars[43].TradingDate, EventKind.Retest), e),
            e => Assert.Equal(new StructureEvent(bars[43].TradingDate, EventKind.RoleChange), e));
    }

    [Fact]
    public void Two_anchors_are_hidden_until_third_confirmation()
    {
        var bars = Wave(0);
        var firstLine = Analyze(bars).Shapes.First(x => x.Kind == ShapeKind.Line);
        Assert.Equal(3, firstLine.Touches.Count);
        Assert.DoesNotContain(Analyze(bars.Where(b => b.TradingDate < firstLine.Confirmed))
            .Shapes, x => x.Kind == ShapeKind.Line);
        Assert.Equal(firstLine.Touches[^1].Confirmed, firstLine.Confirmed);
    }

    [Fact]
    public void Downward_break_confirms_a_support_to_resistance_flip()
    {
        var bars = Wave(0).Take(41).ToList();
        bars.Add(Bar(41, 96));
        bars.Add(Bar(42, 97));
        var zone = Analyze(bars).Shapes.First(x => x.Kind == ShapeKind.Zone && !x.Resistance);
        Assert.Equal(new[] { EventKind.BreakDown, EventKind.Retest, EventKind.RoleChange },
            zone.Events.Select(x => x.Kind));
        Assert.Equal(0d, zone.Distance(42, 99d));
    }

    [Fact]
    public void Incomplete_or_unsupported_series_never_produce_a_trend()
    {
        var bars = Wave(0);
        Assert.Equal(TrendState.Unknown, Analyze(bars).Trend);
        Assert.Throws<ArgumentException>(() => StructureEngine.Evaluate(
            TechnicalSeries.Daily(bars, PriceBasis.Last)));
        Assert.Throws<ArgumentException>(() => StructureEngine.Evaluate(
            TechnicalSeries.Daily(bars, PriceBasis.Close).ToMonthly()));
    }
}
