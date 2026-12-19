using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class DoublePattern215Tests
{
    private static DateOnly Day(int i) => new DateOnly(2024,1,1).AddDays(i);

    private static PatternScan Run(bool top=false, int gap=10, double second=102, double line=110.16,
        int length=160, Dictionary<int,double>? changes=null)
    {
        var dates=Enumerable.Range(0,length).Select(Day).ToArray();
        var close=Enumerable.Repeat(top ? 94d : 105d,length).ToArray();
        if (changes!=null) foreach (var (i,price) in changes) if (i<length) close[i]=price;
        var series=TechnicalSeries.FromArrays(dates,close,close,close,close,close);
        Swing At(int i,bool high,double price)=>new(i,Day(i),Day(i+3),high,price,PivotLabel.First);
        return DoublePatternEngine.Evaluate(series,
            [At(20,top,100),At(24,!top,line),At(25,!top,line),At(20+gap,top,second)],true,true,"test")!;
    }

    [Theory]
    [InlineData(9,102,110.16,0)]
    [InlineData(10,102,110.16,1)]
    [InlineData(120,102,110.16,1)]
    [InlineData(121,102,110.16,0)]
    [InlineData(10,103,112,1)]
    [InlineData(10,103.001,112,0)]
    [InlineData(10,102,110.159,0)]
    public void Boundaries(int gap,double second,double line,int expected) =>
        Assert.Equal(expected, Run(gap:gap,second:second,line:line).Events.Count);

    [Theory]
    [InlineData(true,98,90.16,90,103)]
    [InlineData(false,102,110.16,111,97)]
    public void Replay(bool top,double second,double line,double crossed,double invalid)
    {
        Dictionary<int,double> prices=new(){[31]=crossed,[33]=line,[35]=crossed,[55]=invalid};
        for(int n=31;n<=70;n++)
        {
            var scan=Run(top,10,second,line,n,prices);
            if(n<=33){Assert.Empty(scan.Events);continue;}
            var e=Assert.Single(scan.Events);
            Assert.Equal(Day(24),e.Neck.Date);
            Assert.Equal(Day(33),e.Available);
            Assert.Equal(n<=34?"Near":n<=35?"Forming":n<=55?"Confirmed":"Invalidated",e.State);
            Assert.Equal(n>35?Day(35):(DateOnly?)null,e.Breakout?.Date);
        }
    }

    [Fact]
    public void Last_bar_breakout_and_expiry()
    {
        Assert.Equal("Expired",Assert.Single(Run(length:94).Events).State);
        var e=Assert.Single(Run(changes:new(){[93]=111}).Events);
        Assert.Equal(Day(93),e.Breakout!.Date);
        Assert.Equal(Day(113),e.Changes[^1].Date);
        Assert.Equal("Expired",e.State);
        Assert.Empty(Run(changes:new(){[27]=99}).Events);
        Assert.Empty(Run(changes:new(){[32]=97}).Events);
    }
}
