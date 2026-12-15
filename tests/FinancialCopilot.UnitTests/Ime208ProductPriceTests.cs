using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 208 Slice A: price calculator (AC-1..AC-3, AC-5) and goods-name rules (AC-4).</summary>
public sealed class Ime208ProductPriceTests
{
    private static readonly DateOnly Day1 = new(2026, 11, 22); // 1405/09/01
    private static readonly DateOnly Day2 = new(2026, 11, 29);

    private static ImePriceTrade Trade(
        DateOnly day, decimal quantity, decimal price, decimal basePrice, ImePriceBucket bucket = ImePriceBucket.Cash,
        string unit = "تن", decimal offered = 0, decimal demand = 0, string goods = "گندله", string? currency = null) =>
        // Physical floor: Price in rial per kg = thousand rial per ton, so value (thousand rial) = price × tons.
        new(day, goods, unit, bucket, quantity, price * quantity, price * quantity, currency, price, basePrice,
            price * 0.98m, price * 1.02m, offered, demand);

    private static int YearMonth(DateOnly day) => ImeShamsiDate.YearMonthOf(day);

    [Fact]
    public void CashLine_IsVolumeWeighted_InTomanPerTon_WithCompetitionAndDemand()
    {
        var series = ImeProductPriceCalculator.Series(
        [
            Trade(Day1, 10_000, 50_000, 40_000, offered: 20_000, demand: 30_000),
            Trade(Day1, 30_000, 60_000, 50_000, offered: 30_000, demand: 60_000),
            Trade(Day1, 0, 0, 45_000, offered: 10_000, demand: 0) // unsold offer: supply only
        ], YearMonth);

        var cash = Assert.Single(series);
        Assert.Equal(ImePriceBucket.Cash, cash.Bucket);
        Assert.Equal("تومان بر تن", cash.PriceUnit);
        var day = Assert.Single(cash.Days);
        // (10k×50k + 30k×60k) ÷ 40k = 57,500 thousand rial per ton = 5,750,000 toman per ton.
        Assert.Equal(5_750_000m, day.Price);
        // Competition: (25% × 10k + 20% × 30k) ÷ 40k = 21.25%.
        Assert.Equal(21.25m, day.CompetitionPercent);
        // Base: (40k×10k + 50k×30k) ÷ 40k = 47,500 → 4,750,000 toman.
        Assert.Equal(4_750_000m, day.BasePrice);
        Assert.Equal(40_000m, day.SoldQuantity);
        Assert.Equal(60_000m, day.OfferedQuantity);
        Assert.Equal(1.5m, day.DemandToSupply);
        Assert.Equal(2, day.Trades);
    }

    [Fact]
    public void CreditForwardAndExport_AreSeparateLines()
    {
        var series = ImeProductPriceCalculator.Series(
        [
            Trade(Day1, 1_000, 50_000, 40_000),
            Trade(Day1, 1_000, 70_000, 40_000, ImePriceBucket.Credit),
            Trade(Day1, 1_000, 45_000, 40_000, ImePriceBucket.Forward),
            Trade(Day1, 1_000, 120, 100, ImePriceBucket.Export, currency: "دلار")
        ], YearMonth);

        Assert.Equal([ImePriceBucket.Cash, ImePriceBucket.Credit, ImePriceBucket.Forward, ImePriceBucket.Export], series.Select(line => line.Bucket));
        Assert.Equal(5_000_000m, series[0].Days[0].Price);
        var export = series[3];
        Assert.Equal("دلار بر تن", export.PriceUnit);
        Assert.Equal(120m, export.Days[0].Price);
    }

    [Fact]
    public void Units_AreNeverMixed_AndKilogramsBecomeTons()
    {
        var series = ImeProductPriceCalculator.Series(
        [
            Trade(Day1, 1_000, 50_000, 40_000),
            new ImePriceTrade(Day1, "گندله", "کيلوگرم", ImePriceBucket.Cash, 2_000_000, 100_000, 100_000, null, 50, 40, null, null, 0, 0)
        ], YearMonth);

        Assert.Equal(2, series.Count);
        var kilo = series.Single(line => line.SourceUnit == "کیلوگرم");
        // 100,000 thousand rial ÷ 2,000,000 kg = 0.05 thousand rial per kg = 5,000 toman per ton.
        Assert.Equal(5_000m, kilo.Days[0].Price);
        Assert.Equal(2_000m, kilo.Days[0].SoldQuantity);
        Assert.Equal("تن", kilo.QuantityUnit);
    }

    [Fact]
    public void Months_SumTheirDays()
    {
        var series = ImeProductPriceCalculator.Series([Trade(Day1, 1_000, 50_000, 40_000), Trade(Day2, 3_000, 60_000, 50_000)], YearMonth);
        var month = Assert.Single(Assert.Single(series).Months);
        Assert.Equal(140509, month.YearMonth);
        Assert.Equal(5_750_000m, month.Price);
        Assert.Equal(Day1, month.From);
        Assert.Equal(Day2, month.To);
        Assert.Equal(2, series[0].Days.Count);
    }

    [Fact]
    public void OnlyUnsoldOffers_GiveNoSeries()
    {
        Assert.Empty(ImeProductPriceCalculator.Series([Trade(Day1, 0, 0, 40_000, offered: 1_000)], YearMonth));
    }

    [Theory]
    [InlineData("گندله", new[] { "گندله", "گندله اکسیدی" })]
    [InlineData("گندله اکسیدی", new[] { "گندله اکسیدی" })]
    [InlineData("شمش", new[] { "شمش فولادی 3SP", "شمش فولادی 5SP" })]
    [InlineData("كنسانتره", new[] { "کنسانتره سنگ آهن" })]
    [InlineData("سنگ آهن دانه بندی", new[] { "کنسانتره سنگ آهن" })]
    [InlineData("کاتد", new string[0])]
    public void Match_FindsTheCompanysGoods(string text, string[] expected)
    {
        string[] goods = ["گندله", "گندله اکسیدی", "کنسانتره سنگ آهن", "شمش فولادی 5SP", "شمش فولادی 3SP"];
        Assert.Equal(expected, ImeGoodsNameRules.Match(text, goods));
    }

    [Fact]
    public void Groups_UseTheHeadWord()
    {
        var groups = ImeGoodsNameRules.Groups(["گندله", "گندله اکسیدی", "شمش فولادی 5SP", "شمش فولادی 3SP"]);
        Assert.Equal(["شمش", "گندله"], groups.Select(group => group.Key));
        Assert.Equal(["شمش فولادی 3SP", "شمش فولادی 5SP"], groups[0].Names);
        Assert.Equal("گندله", groups[1].Label);
    }
}
