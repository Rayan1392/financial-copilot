using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Shoulder215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024,1,1).AddDays(i);

    private static TriangleScan? Scan(int count, bool inverse = false, double slope = 0,
        double exit = 80, double next = 89, double last = 50, bool early = false,
        bool trend = true, bool volume = true, string? only = null, double peak = 125)
    {
        var dates = Enumerable.Range(0,count).Select(Day).ToArray();
        var close = new double[count];
        var high = new double[count];
        var low = new double[count];
        for (var i = 0; i < count; i++)
        {
            var c = i < 20 && trend ? 80 + i : i == 20 ? 105 : i == 37 && early ? 80 :
                i == 40 ? exit : i == 41 ? next : i >= 42 ? last : 100;
            var h = i is 20 or 36 ? 110 : i == 28 ? peak : c+1;
            var l = i == 24 ? 90 : i == 32 ? 90 + slope * 8 : c-1;
            close[i] = inverse ? 220-c : c;
            high[i] = inverse ? 220-l : h;
            low[i] = inverse ? 220-h : l;
        }
        var series = TechnicalSeries.FromArrays(dates,close,high,low,close,
            dates.Select((_,i)=>i==40?200d:100d).ToArray(),volume);
        return ShoulderEngine.Scan(series, new HashSet<string> { only ??
            (inverse ? "InverseHeadShoulders" : "HeadShoulders") }, default);
    }

    [Theory]
    [InlineData(false,0)]
    [InlineData(true,0)]
    [InlineData(false,.125)]
    [InlineData(true,.125)]
    [InlineData(false,-.125)]
    [InlineData(true,-.125)]
    public void Mirrored_geometry(bool inverse, double slope)
    {
        Assert.Empty(Scan(39,inverse,slope)!.Events);
        var preview = Assert.Single(Scan(40,inverse,slope)!.Events);
        Assert.Equal("Forming",preview.State);
        Assert.Equal(Day(36),preview.Contacts[^1].Date);
        Assert.Equal(Day(39),preview.Available);
        var item = Assert.Single(Scan(43,inverse,slope,next:89+16*slope)!.Events);
        Assert.Equal(preview.Id,item.Id);
        Assert.Equal(inverse ? "Up" : "Down",item.Direction);
        Assert.Equal(Day(40),item.Breakout!.Date);
        Assert.Equal(2d,item.VolumeRatio);
        Assert.Equal(35 - 4*slope,item.Shoulders!.Height);
        Assert.Equal(inverse ? 130 - 16*slope : 90 + 16*slope,item.Boundary);
        Assert.Equal(inverse ? 165 - 20*slope : 55 + 20*slope,item.Target);
        Assert.Equal(Day(41),item.Retest);
        Assert.Equal("Target",item.State);
    }

    [Fact]
    public void Rejects_unsafe_history_and_non_reversals()
    {
        Assert.Null(Scan(32));
        Assert.Empty(Scan(40,early:true)!.Events);
        Assert.Empty(Scan(40,trend:false)!.Events);
        Assert.Empty(Scan(40,peak:110)!.Events);
        Assert.Empty(Scan(40,only:"InverseHeadShoulders")!.Events);
        Assert.Null(Assert.Single(Scan(41,volume:false)!.Events).VolumeRatio);
        Assert.Equal("Invalidated",Assert.Single(Scan(42,next:100)!.Events).State);
        Assert.Equal("Expired",Assert.Single(Scan(61,next:80,last:80)!.Events).State);
        Assert.Equal("Expired",Assert.Single(Scan(100,exit:100,next:100,last:100)!.Events).State);
    }

    [Fact]
    public void Strict_trigger_and_frozen_invalidation()
    {
        foreach (var inverse in new[] { false, true })
        {
            var preview = Assert.Single(Scan(40,inverse)!.Events);
            var margin = preview.Shoulders!.Margin;
            var trigger = 90 - margin;
            Assert.Equal("Near",Assert.Single(Scan(41,inverse,exit:trigger)!.Events).State);
            Assert.Equal("Confirmed",Assert.Single(Scan(41,inverse,exit:trigger-.01)!.Events).State);
            Assert.Equal("Confirmed",Assert.Single(Scan(42,inverse,next:90+margin)!.Events).State);
            Assert.Equal("Invalidated",Assert.Single(Scan(42,inverse,next:90+margin+.01)!.Events).State);
        }
    }
}
