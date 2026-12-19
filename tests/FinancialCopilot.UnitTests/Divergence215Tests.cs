using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.UnitTests;

public sealed class Divergence215Tests
{
    private static AdjustedDailyBar Candle(int i)
    {
        var date = new DateOnly(2024, 1, 1).AddDays(i);
        var price = 200m - i * .2m + (20 - i%72 / 6) * Math.Abs(i%12-6);
        var raw = new RawDailyBar(date, price, price+1, price-1, price, price, null, 1000);
        return new(raw,1m,price,price+1,price-1,price,price,1m,1000,BarFactFlags.None,BarDefectFlags.None);
    }

    [Theory]
    [InlineData("Weekly")]
    [InlineData("Monthly")]
    public void No_open_group_in_evidence(string tf)
    {
        var bars = Enumerable.Range(0,200).Select(Candle).ToArray();
        var series = DivergenceRequest.ClosedSeries(bars,true,tf)!;
        int Key(DateOnly date) => tf=="Weekly" ? TechnicalRatingVotes.WeekStart(date).DayNumber :
            TechnicalSeries.ShamsiMonthKey(date);
        Assert.Equal(bars.Last(x=>Key(x.TradingDate)!=Key(bars[^1].TradingDate)).TradingDate,series.Dates[^1]);
    }

    [Fact]
    public void Disabled_or_unavailable_series_do_not_yield_billable_scan()
    {
        var s = TechnicalSeries.Daily(Enumerable.Range(0,100).Select(Candle).ToArray(),PriceBasis.Close,false);
        Assert.Null(DivergenceEngine.Scan(s,new HashSet<string>{"MFI"}));
        Assert.Null(DivergenceEngine.Scan(s,new HashSet<string>()));
        Assert.Equal(new[]{"RSI"},DivergenceEngine.Scan(s,new HashSet<string>{"RSI","MFI"})!.Available);
    }

    [Fact]
    public void Confirmed_events_match_every_prefix_and_preserve_original_evidence()
    {
        var bars = Enumerable.Range(0,180).Select(Candle).ToArray();
        DivergenceScan Run(int length) => DivergenceEngine.Scan(
            TechnicalSeries.Daily(bars[..length],PriceBasis.Close), DivergenceEngine.Names.ToHashSet())!;
        var full = Run(bars.Length);
        Assert.Contains(full.Events,x=>x.Confirmed.HasValue);
        foreach (var n in Enumerable.Range(45,136))
        {
            var scan = Run(n);
            Assert.Equal(full.Events.Where(x=>x.Confirmed<=scan.AsOf).Select(x=>x.Ended>scan.AsOf ?
                x with { Status="Active", Ended=null } : x), scan.Events.Where(x=>x.Confirmed.HasValue));
            foreach (var e in scan.Events)
            {
                Assert.InRange(e.Second.Date.DayNumber-e.First.Date.DayNumber,5,60);
                Assert.True((e.Second.Price-e.First.Price)*(e.Second.Value-e.First.Value)<0);
                if (e.Confirmed.HasValue) Assert.Equal(e.Second.Date.AddDays(3),e.Confirmed);
                if (e.Status=="Expired") Assert.Equal(e.Confirmed!.Value.AddDays(20),e.Ended);
            }
        }
    }
}
