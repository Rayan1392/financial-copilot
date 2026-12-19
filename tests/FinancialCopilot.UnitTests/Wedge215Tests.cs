using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Wedge215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024,1,1).AddDays(i);

    private static TriangleScan? Scan(int count, bool falling = false, double exit = 121, double next = 116,
        double last = 140, double upper = .25, double lower = .75, bool volume = true,
        string? only = null, bool early = false, bool triangles = false)
    {
        var dates = Enumerable.Range(0,count).Select(Day).ToArray();
        var close = new double[count];
        var high = new double[count];
        var low = new double[count];
        for (var i = 0; i < count; i++)
        {
            var j = i - 20;
            var price = early && i == 37 ? 125 : i == 40 ? exit : i == 41 ? next : i >= 42 ? last :
                100 + Math.Max(0,j) * (upper + lower) / 2;
            var h = j is 0 or 8 or 16 ? 110 + upper*j : price+1;
            var l = j is 4 or 12 ? 90 + lower*j : price-1;
            close[i] = falling ? 220-price : price;
            high[i] = falling ? 220-l : h;
            low[i] = falling ? 220-h : l;
        }
        var series = TechnicalSeries.FromArrays(dates,close,high,low,close,
            dates.Select((_,i)=>i==40?200d:100d).ToArray(),volume);
        if (triangles) return TriangleEngine.Scan(series,new HashSet<string>{"Ascending","Descending","Symmetrical"},default);
        return WedgeEngine.Scan(series, new HashSet<string> { only ??
            (falling ? WedgeEngine.Falling : WedgeEngine.Rising) }, default);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(false,true)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void Slope_does_not_determine_break_direction(bool falling, bool above)
    {
        Assert.Empty(Scan(39,falling)!.Events);
        var first = Assert.Single(Scan(40,falling)!.Events);
        Assert.Equal(Day(39),first.Available);
        Assert.Equal(falling ? "FallingWedge" : "RisingWedge",first.Kind);
        Assert.Equal(.4,first.Wedge!.Contraction,8);
        Assert.Equal(40d,first.ApexOffset);
        var item = Assert.Single(Scan(43,falling,above?121:99,above?116:104,above?140:80)!.Events);
        Assert.Equal(first.Id,item.Id);
        Assert.Equal(first.Wedge.Margin,item.Wedge!.Margin);
        Assert.Equal(first.Wedge.Contraction,item.Wedge.Contraction);
        Assert.Equal(19,first.Wedge.EvaluatedOffset);
        Assert.Equal(20,item.Wedge.EvaluatedOffset);
        Assert.Equal(first.Upper,item.Upper);
        Assert.Equal(first.Lower,item.Lower);
        Assert.Equal(above != falling ? "Up" : "Down",item.Direction);
        Assert.Equal(Day(40),item.Breakout!.Date);
        Assert.Equal(Day(41),item.Retest);
        Assert.Equal(above != falling ? 135d : 85d,item.Target);
        Assert.Equal(2d,item.VolumeRatio);
        Assert.Equal("Target",item.State);
        Assert.Empty(Scan(40,falling,triangles:true)!.Events);
    }

    [Fact]
    public void Rejects_non_wedges_and_early_breaks()
    {
        Assert.Null(Scan(26));
        Assert.Empty(Scan(40,only:"FallingWedge")!.Events);
        Assert.Empty(Scan(40,upper:0)!.Events);
        Assert.Empty(Scan(40,upper:-.25,lower:.25)!.Events);
        Assert.Empty(Scan(40,lower:.25)!.Events);
        Assert.Empty(Scan(40,lower:.4)!.Events);
        Assert.Empty(Scan(40,early:true)!.Events);
        Assert.Single(Scan(40,lower:.5625)!.Events);
    }

    [Fact]
    public void Strict_threshold_and_lifecycle()
    {
        var m = Assert.Single(Scan(40)!.Events).Wedge!.Margin;
        Assert.Null(Assert.Single(Scan(41,exit:115+m)!.Events).Breakout);
        Assert.Null(Assert.Single(Scan(41,exit:105-m)!.Events).Breakout);
        Assert.Equal("Confirmed",Assert.Single(Scan(41,exit:115+m+.01)!.Events).State);
        Assert.Equal("Confirmed",Assert.Single(Scan(41,exit:105-m-.01)!.Events).State);
        Assert.Null(Assert.Single(Scan(41,volume:false)!.Events).VolumeRatio);
        Assert.Equal("Invalidated",Assert.Single(Scan(42,next:110)!.Events).State);
        Assert.Equal("Expired",Assert.Single(Scan(61,last:120)!.Events).State);
    }
}
