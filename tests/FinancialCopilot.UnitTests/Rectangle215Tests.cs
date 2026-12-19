using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Rectangle215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024,1,1).AddDays(i);

    private static TriangleScan? Scan(int count, double exit = 100, double last = 100,
        bool wick = false, bool volume = true, int exitIndex = 36)
    {
        var dates = Enumerable.Range(0,count).Select(Day).ToArray();
        var close = dates.Select((_,i) => i == exitIndex ? exit : i == count-1 && i > exitIndex ? last :
            wick ? 100d : i is 20 or 28 ? 103d : i is 24 or 32 ? 97d : 100d).ToArray();
        var high = close.Select((x,i) => i is 20 or 28 ? 110 : x+1).ToArray();
        var low = close.Select((x,i) => i is 24 or 32 ? 90 : x-1).ToArray();
        var volumes = dates.Select((_,i) => i == exitIndex ? 200d : 100d).ToArray();
        var series = TechnicalSeries.FromArrays(dates, close, high, low, close, volumes, volume);
        return RectangleEngine.Scan(series, default);
    }

    [Fact]
    public void Strict_boundaries()
    {
        var cases = new[] { (4899,"Down"),(4900,"Below"),(5050,"NearFloor"),(5500,"Inside"),
            (5800,"Inside"),(5950,"NearCeiling"),(6050,"Above"),(6100,"Above"),(6101,"Up") };
        foreach (var (price,state) in cases)
            Assert.Equal(state, RectangleEngine.Position(price,5000,6000,100));
    }

    [Fact]
    public void Prefix_and_wicks()
    {
        Assert.Null(Scan(26));
        Assert.Empty(Scan(35)!.Events);
        Assert.Empty(Scan(36,wick:true)!.Events);
        var first = Assert.Single(Scan(36)!.Events);
        Assert.Equal(Day(35),first.Available);
        Assert.Equal("Inside",first.State);
        var late = Assert.Single(Scan(156)!.Events);
        Assert.Equal(first.Id,late.Id);
        Assert.Equal(first.Upper,late.Upper);
        Assert.Equal(first.Lower,late.Lower);
        Assert.Equal("Expired",late.State);
        Assert.Equal("Confirmed",Assert.Single(Scan(156,120,exitIndex:155)!.Events).State);
    }

    [Theory]
    [InlineData(120,130,"Up")]
    [InlineData(80,70,"Down")]
    public void Lifecycle(double exit,double target,string direction)
    {
        var item = Assert.Single(Scan(37,exit)!.Events);
        Assert.Equal("Confirmed",item.State);
        Assert.Equal(direction,item.Direction);
        Assert.Equal(target,item.Target);
        Assert.Equal(2d,item.VolumeRatio);
        Assert.Null(Assert.Single(Scan(37,exit,volume:false)!.Events).VolumeRatio);
        Assert.Equal("Invalidated",Assert.Single(Scan(38,exit)!.Events).State);
        Assert.Equal("Target",Assert.Single(Scan(38,exit,target)!.Events).State);
        Assert.Equal(Day(37),Assert.Single(Scan(38,exit,direction=="Up"?111:89)!.Events).Retest);
    }

    [Fact]
    public void Repeated_contacts_keep_one_frozen_box_until_expiry()
    {
        const int count = 2000;
        var dates = Enumerable.Range(0,count).Select(Day).ToArray();
        var close = dates.Select((_,i) => i%8 == 0 ? 103d : i%8 == 4 ? 97d : 100d).ToArray();
        var high = close.Select((x,i) => i%8 == 0 ? 110 : x+1).ToArray();
        var low = close.Select((x,i) => i%8 == 4 ? 90 : x-1).ToArray();
        var series = TechnicalSeries.FromArrays(dates, close, high, low, close, close, true);
        var boxes = RectangleEngine.Scan(series, default)!.Events;
        Assert.True(boxes.Count > 1);
        Assert.NotEmpty(boxes[0].Range!.LaterTouches);
        for (var i = 1; i < boxes.Count; i++)
            Assert.True(boxes[i].Contacts[0].Date > boxes[i-1].End);
    }
}
