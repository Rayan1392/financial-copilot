using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Flag215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024, 1, 1).AddDays(i);

    private static TriangleScan? Scan(bool pennant, bool down, int count, double after = 180,
        bool volume = true, string? only = null, double bottom = 60, double breakout = 126)
    {
        var dates = Enumerable.Range(0, count).Select(Day).ToArray();
        var close = new double[count];
        var high = new double[count];
        var low = new double[count];
        var volumes = new double[count];
        for (var i = 0; i < count; i++)
        {
            var j = i - 28;
            var price = i < 20 ? bottom + 3 : i <= 28 ? bottom + 1 + (118 - bottom) * (i - 20) / 8 :
                i < 48 ? 110 - (pennant ? 0 : .25 * j) : i == 48 ? breakout : i == 49 ? 117 : after;
            var h = j is 0 or 8 or 16 ? 120 - .25 * j : price + 1;
            var l = j is 4 or 12 ? 100 + (pennant ? .25 : -.25) * j : i == 49 ? 114 : price - 1;
            close[i] = down ? 240 - price : price;
            high[i] = down ? 240 - l : h;
            low[i] = down ? 240 - h : l;
            volumes[i] = i <= 28 ? 200 : i == 48 ? 300 : 100;
        }
        var series = TechnicalSeries.FromArrays(dates, close, high, low, close, volumes, volume);
        return FlagEngine.Scan(series, only == null ? new HashSet<string> { "Flag", "Pennant" } :
            new HashSet<string> { only }, default);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Confirmed_swings_freeze_pole_and_follow_breakout(bool pennant, bool down)
    {
        Assert.Empty(Scan(pennant, down, 47)!.Events);
        var first = Assert.Single(Scan(pennant, down, 48)!.Events);
        Assert.Equal("Forming", first.State);
        Assert.Equal(Day(47), first.Available);
        var item = Assert.Single(Scan(pennant, down, 51)!.Events);
        Assert.Equal(first.Id, item.Id);
        Assert.Equal(pennant ? "Pennant" : "Flag", item.Kind);
        Assert.Equal(down ? "Down" : "Up", item.Direction);
        Assert.Equal(Day(20), item.Pole!.Start.Date);
        Assert.Equal(.5, item.Pole.ConsolidationVolumeRatio);
        Assert.Equal(3d, item.VolumeRatio);
        Assert.Equal(Day(48), item.Breakout!.Date);
        Assert.Equal(Day(49), item.Retest);
        Assert.Equal(down ? 65d : 175d, item.Target);
        Assert.Equal("Target", item.State);
        Assert.Equal("Invalidated", Assert.Single(Scan(pennant, down, 51, 90)!.Events).State);
        Assert.Empty(Scan(pennant, down, 51, only: pennant ? "Flag" : "Pennant")!.Events);
    }

    [Fact]
    public void No_volume_short_history_and_deep_retracement()
    {
        Assert.Null(Scan(false, false, 26));
        var item = Assert.Single(Scan(false, false, 49, volume: false)!.Events);
        Assert.Null(item.VolumeRatio);
        Assert.Null(item.Pole!.ConsolidationVolumeRatio);
        Assert.Equal("Confirmed", item.State);
        Assert.Empty(Scan(false, false, 51, bottom: 80)!.Events);
        Assert.Equal("Invalidated", Assert.Single(Scan(false, false, 49, breakout: 80)!.Events).State);
        Assert.Equal("Forming", Assert.Single(Scan(false, false, 49, breakout: 115)!.Events).State);
        Assert.Equal("Expired", Assert.Single(Scan(false, false, 69, 120)!.Events).State);
    }
}
