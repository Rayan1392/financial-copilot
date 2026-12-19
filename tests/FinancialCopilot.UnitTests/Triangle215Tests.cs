using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Triangle215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024,1,1).AddDays(i);
    private static readonly HashSet<string> All = ["Ascending", "Descending", "Symmetrical"];

    private static TriangleScan Run(double upper=0, double lower=.5, int count=40,
        bool volume=true, Dictionary<int,double>? prices=null, HashSet<string>? enabled=null)
    {
        var dates=Enumerable.Range(0,count).Select(Day).ToArray();
        var close=Enumerable.Range(0,count).Select(i=>prices?.GetValueOrDefault(i,100) ?? 100d).ToArray();
        var series=TechnicalSeries.FromArrays(dates, close, close.Select(x=>x+1).ToArray(),
            close.Select(x=>x-1).ToArray(), close, dates.Select((_,i)=>i==40?150d:100d).ToArray(),volume);
        var swings=Enumerable.Range(0,5).Select(k=>{
            var i=20+4*k;
            var high=k%2==0;
            return new Swing(i,Day(i),Day(i+3),high,high?110+upper*(i-20):90+lower*(i-20),PivotLabel.First);
        }).ToArray();
        return TriangleEngine.Evaluate(series,swings,enabled??All);
    }

    [Theory]
    [InlineData(0,.5,"Ascending")]
    [InlineData(-.5,0,"Descending")]
    [InlineData(-.25,.25,"Symmetrical")]
    [InlineData(0,.3125,"Ascending")]
    public void Geometry_and_availability(double u,double l,string kind)
    {
        Assert.Empty(Run(u,l,39).Events);
        var e=Assert.Single(Run(u,l).Events);
        Assert.Equal(kind,e.Kind);
        Assert.Equal(Day(39),e.Available);
        Assert.Equal(5,e.Contacts.Length);
        Assert.True(e.ApexOffset>19);
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(.2,.6)]
    [InlineData(0,.31)]
    [InlineData(-1,1)]
    public void Rejects_ranges_wedges_weak_contraction_and_crossings(double u,double l) =>
        Assert.Empty(Run(u,l).Events);

    [Fact]
    public void Direction_volume_retest_target_and_prefix_replay()
    {
        var prices=new Dictionary<int,double>{{40,114},{41,111},{42,131}};
        var earlier=Assert.Single(Run(count:41,prices:prices).Events);
        var later=Assert.Single(Run(count:43,prices:prices).Events);
        Assert.Equal(earlier.Id,later.Id);
        Assert.Equal(earlier.Upper,later.Upper);
        Assert.Equal(earlier.Changes,later.Changes.Take(earlier.Changes.Count));
        Assert.Equal("Up",later.Direction);
        Assert.Equal(1.5,later.VolumeRatio);
        Assert.Equal(Day(41),later.Retest);
        Assert.Equal(130d,later.Target);
        Assert.Equal("Target",later.State);
    }

    [Fact]
    public void Opposite_breakout_missing_volume_and_invalidation()
    {
        var e=Assert.Single(Run(count:42,volume:false,prices:new(){{40,94},{41,106}}).Events);
        Assert.Equal("Down",e.Direction);
        Assert.Null(e.VolumeRatio);
        Assert.Equal("Invalidated",e.State);
    }

    [Fact]
    public void Honors_switches_and_rejects_early_crossing()
    {
        Assert.Empty(Run(enabled:["Descending"]).Events);
        Assert.Empty(Run(prices:new(){{37,118}}).Events);
    }
}
