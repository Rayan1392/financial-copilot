using System.Text.Json;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

// Stress replay and geometry only. Generated waves are never analyst labels.
public sealed class Structure215ValidationTests
{
    private static AdjustedDailyBar Candle(int index, decimal price)
    {
        var date = new DateOnly(2024, 1, 1).AddDays(index + 2 * (index / 5));
        var raw = new RawDailyBar(date, price, price + 1, price - 1, price, price, null, 1000);
        return new(raw, 1m, price, price + 1, price - 1, price, price, 1m, 1000,
            BarFactFlags.None, BarDefectFlags.None);
    }

    private static StructureResult Run(AdjustedDailyBar[] bars) =>
        StructureEngine.Evaluate(TechnicalSeries.Daily(bars, PriceBasis.Close));

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    public void Twenty_different_period_amplitude_pairs_replay_without_lookahead(int direction)
    {
        for (var period = 5; period <= 9; period++)
        for (var amplitude = 2; amplitude <= 5; amplitude++)
        {
            var slope = direction * 0.2m;
            var bars = Enumerable.Range(0, 100).Select(i =>
                Candle(i, 250 + slope * i + amplitude * Math.Abs(i % (2 * period) - period))).ToArray();
            var full = Run(bars);
            var channels = full.Shapes.Where(x => x.Kind == ShapeKind.Channel).ToArray();
            Assert.NotEmpty(channels);
            foreach (var channel in channels)
            {
                Assert.Equal((double)slope, channel.Slope, 7);
                Assert.Equal(period * amplitude + 2d, channel.Upper - channel.Lower, 7);
                Assert.True(channel.Touches.Count(t => t.High) >= 2);
                Assert.True(channel.Touches.Count(t => !t.High) >= 2);
                foreach (var touch in channel.Touches)
                    Assert.Equal(touch.Price, touch.High ? channel.Ceiling(touch.Index) : channel.Floor(touch.Index), 7);
            }
            foreach (var shape in full.Shapes)
            {
                Assert.True(shape.Confirmed >= shape.Touches.Max(t => t.Confirmed));
                Assert.All(shape.Events, e => Assert.True(e.Date > shape.Confirmed));
            }
            for (var length = 1; length <= bars.Length; length++)
            {
                var cutoff = bars[length - 1].TradingDate;
                var prefix = Run(bars[..length]);
                Assert.Equal(full.Swings.Where(x => x.Confirmed <= cutoff), prefix.Swings);
                var expected = full.Shapes.Where(x => x.Confirmed <= cutoff)
                    .Select(x => x with { Events = x.Events.Where(e => e.Date <= cutoff).ToArray() });
                Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(prefix.Shapes));
            }
        }
    }

    [Fact]
    public void Monotonic_history_has_no_structures()
    {
        foreach (var slope in new[] { -1, 0, 1 })
            Assert.Empty(Run(Enumerable.Range(0, 100).Select(i => Candle(i, 200 + slope * i)).ToArray()).Shapes);
    }
}
