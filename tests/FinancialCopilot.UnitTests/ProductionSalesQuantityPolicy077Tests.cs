using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ProductionSales;

namespace FinancialCopilot.UnitTests;

/// <summary>Change 077 «production-sales-quantity-chart», AC-01 to AC-05: unit choice, sums, window, changes and notes.</summary>
public sealed class ProductionSalesQuantityPolicy077Tests
{
    private static readonly JalaliPeriod Mehr1405 = new(1405, 7);

    [Fact]
    public void Bakabl_AddsOnlyTheTonRows_AndComparesTheSameMonths()
    {
        var result = Available(ProductionSalesFixtures.Bakabl());

        Assert.Equal("تن", result.Unit);
        Assert.Equal((1405, 7), (result.LatestYear, result.LatestMonth));
        Assert.Equal(19, result.Months.Count);
        Assert.Equal(new ProductionSalesMonth(1404, 1, 416m, 378m), result.Months[0]);
        Assert.Equal(new ProductionSalesMonth(1405, 7, 1106m, 937m), result.Months[^1]);

        Assert.Equal(12, result.Pairs.Count);
        Assert.Equal(new ProductionSalesMonth(1404, 7, 1554m, 1586m), result.Pairs[6].Previous);
        Assert.Equal(7, result.Pairs.Count(pair => pair.CurrentReported));
        Assert.Equal(new ProductionSalesMonth(1405, 8, null, null), result.Pairs[7].Current);

        Assert.Equal(6827m, result.Cumulative.Production.Current);
        Assert.Equal(8800m, result.Cumulative.Production.Previous);
        Assert.Equal(-22.4m, Round(result.Cumulative.Production.ChangePercent));
        Assert.Equal(-10.3m, Round(result.Cumulative.Sales.ChangePercent));
        Assert.Equal(99.6m, Round(result.Cumulative.CurrentSalesToProductionPercent));
        Assert.Equal(86.2m, Round(result.Cumulative.PreviousSalesToProductionPercent));

        var excluded = Assert.Single(result.ExcludedUnits);
        Assert.Equal("تعداد", excluded.Unit);
        Assert.InRange(excluded.SharePercent, 0.17m, 0.19m);
        Assert.Null(result.Notice);
        Assert.Contains(result.Notes, note => note.Contains("«تعداد»", StringComparison.Ordinal) && note.Contains("۰٫۱۹٪", StringComparison.Ordinal));
    }

    [Fact]
    public void Kegol_Aban1405_TotalsOfTheOwnersExample()
    {
        var result = Available(ProductionSalesFixtures.Source("کگل", new(1405, 8),
            Row(1405, 8, "concentrate", "تن", 978_602m, 94_000m, 10_000m),
            Row(1405, 8, "pellet", "تن", 1_051_890m, 1_371_732m, 150_000m),
            Row(1405, 8, "fine pellet", "تن", 109_028m, 0m, 0m),
            Row(1405, 8, "sample", "کیلوگرم", 500m, 500m, 10m)));

        Assert.Equal(2_139_520m, result.LatestProduction.Value);
        Assert.Equal(1_465_732m, result.LatestSales.Value);
        Assert.Contains(result.Notes, note => note.StartsWith("تولید، جمع همهٔ محصولات", StringComparison.Ordinal));
    }

    [Fact]
    public void TheUnitIsChosenPerCompany_AndNothingIsConverted()
    {
        var result = Available(ProductionSalesFixtures.Source("دارو", Mehr1405,
            Row(1405, 7, "a", "کیلوگرم", 700m, 600m, 5_000m),
            Row(1405, 7, "b", "كيلو گرم", 100m, 50m, 400m),
            Row(1405, 7, "c", " کیلو", 10m, 5m, 40m),
            Row(1405, 7, "d", "KG", 1m, 1m, 10m),
            Row(1405, 7, "e", "تن", 3m, 2m, 900m)));

        Assert.Equal("کیلوگرم", result.Unit);
        Assert.Equal(811m, result.LatestProduction.Value);
        Assert.Equal(656m, result.LatestSales.Value);
        Assert.Equal("تن", Assert.Single(result.ExcludedUnits).Unit);
    }

    [Theory]
    [InlineData("تن", "تن ")]
    [InlineData("کیلو‌گرم", "کیلو گرم")]
    [InlineData("كيلوگرم", "kg")]
    [InlineData("رأس", "راس")]
    [InlineData("متر مربع", "مترمربع")]
    [InlineData("عــدد", "عدد")]
    public void SpellingsOfOneUnitAreOneUnit(string left, string right) =>
        Assert.Equal(ProductionSalesUnit.Parse(left)!.Key, ProductionSalesUnit.Parse(right)!.Key);

    [Theory]
    [InlineData("تن", "کیلوگرم")]
    [InlineData("عدد", "هزار عدد")]
    public void DifferentUnitsStayDifferent(string left, string right) =>
        Assert.NotEqual(ProductionSalesUnit.Parse(left)!.Key, ProductionSalesUnit.Parse(right)!.Key);

    [Theory]
    [InlineData("ریال")]
    [InlineData("میلیون ریال")]
    [InlineData("میلیون ريال")]
    [InlineData("م ریال")]
    [InlineData("سایر")]
    [InlineData("--")]
    [InlineData("0000")]
    public void MonetaryAndPlaceholderUnitsCannotBeChosen(string unit)
    {
        Assert.False(ProductionSalesUnit.Parse(unit)!.IsSelectable);
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", unit, 900m, 900m, 10_000m),
            Row(1405, 7, "b", "تن", 5m, 4m, 100m)));

        Assert.Equal("تن", result.Unit);
        Assert.Equal(5m, result.LatestProduction.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ‌ ")]
    public void RowsWithoutAUnitAreDropped(string? unit)
    {
        Assert.Null(ProductionSalesUnit.Parse(unit));
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", unit, 900m, 900m, 10_000m),
            Row(1405, 7, "b", "تن", 5m, 4m, 100m)));

        Assert.Equal(5m, result.LatestProduction.Value);
        Assert.Empty(result.ExcludedUnits);
    }

    [Fact]
    public void NullsAreNotAdded_AndAllNullIsMissingNotZero()
    {
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", "تن", 10m, null, 100m),
            Row(1405, 7, "b", "تن", null, null, 100m),
            Row(1405, 6, "a", "تن", 0m, 0m, 0m)));

        Assert.Equal(10m, result.LatestProduction.Value);
        Assert.Null(result.LatestSales.Value);
        var shahrivar = result.Months.Single(month => month.Month == 6 && month.Year == 1405);
        Assert.Equal(0m, shahrivar.Production);
        // A zero base gives no percentage.
        Assert.Null(result.LatestProduction.PreviousMonthChangePercent);
        // Missing months are named, at most four of them.
        Assert.Contains(result.Notes, note => note.Contains("فروردین ۱۴۰۴", StringComparison.Ordinal) && note.Contains("مورد دیگر", StringComparison.Ordinal));
    }

    [Fact]
    public void ReturnsReduceSales_AndZeroRowsNeverDecideTheUnit()
    {
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", "تن", 10m, 8m, 100m),
            Row(1405, 7, "return", "تن", 0m, -3m, -30m),
            Row(1405, 7, "service", "دستگاه", 0m, 0m, 90_000m)));

        Assert.Equal("تن", result.Unit);
        Assert.Equal(5m, result.LatestSales.Value);
        Assert.NotNull(result.Notice);
    }

    [Theory]
    [InlineData(25, true)]
    [InlineData(19, false)]
    public void AMaterialLeftOutShareIsANoticeAndASmallOneANote(int otherAmount, bool notice)
    {
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", "تن", 10m, 8m, 100m - otherAmount),
            Row(1405, 7, "b", "دستگاه", 2m, 2m, otherAmount)));

        Assert.Equal(notice, result.Notice is not null);
        Assert.Equal(!notice, result.Notes.Any(note => note.Contains("«دستگاه»", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheUnitWithTheLargestSalesWins_ButOnlyAmongUnitsWithProduction()
    {
        var result = Available(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "resale", "دستگاه", 0m, 50m, 9_000m),
            Row(1405, 7, "a", "تن", 10m, 8m, 100m),
            Row(1405, 7, "b", "عدد", 900m, 900m, 99m)));

        Assert.Equal("تن", result.Unit);
    }

    [Fact]
    public void NonAnswers()
    {
        Assert.Equal(ProductionSalesStatus.NoProductReport,
            ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Source("x", null)).Status);
        Assert.Equal(ProductionSalesStatus.NoUsableUnit, ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", "میلیون ریال", 5m, 5m, 100m))).Status);
        Assert.Equal(ProductionSalesStatus.NoProductionQuantity, ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1405, 7, "a", "تن", 0m, 5m, 100m))).Status);
    }

    [Fact]
    public void LastMonths_PairsEachMonthWithTheSameMonthOneYearBefore()
    {
        var outcome = ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Bakabl(), lastMonths: 3);
        var result = outcome.Result!;

        Assert.Equal([5, 6, 7], result.Pairs.Select(pair => pair.Current.Month));
        Assert.Equal([1440m, 1443m, 1554m], result.Pairs.Select(pair => pair.Previous.Production!.Value));
        Assert.Equal(3005m, result.Cumulative.Production.Current);
        Assert.Equal([887m, 1012m, 1106m], result.Months.Select(month => month.Production!.Value));
    }

    [Fact]
    public void TheWindowCoversTwoYearsAndTwelveMonthsWithTheirBaseMonths()
    {
        Assert.Equal(new JalaliPeriod(1403, 8), ProductionSalesQuantityPolicy.WindowStart(Mehr1405));
        Assert.Equal(new JalaliPeriod(1404, 1), ProductionSalesQuantityPolicy.WindowStart(new(1405, 12)));
    }

    [Fact]
    public void LastMonths_KeepTheUnitOfTheTwoYearWindow()
    {
        var source = ProductionSalesFixtures.Source("x", Mehr1405,
            Row(1404, 3, "a", "تن", 10m, 8m, 9_000m),
            Row(1405, 7, "a", "تن", 1m, 1m, 10m),
            Row(1405, 7, "b", "عدد", 900m, 900m, 99m));

        Assert.Equal("تن", ProductionSalesQuantityPolicy.Compute(source, lastMonths: 1).Result!.Unit);
    }

    [Fact]
    public void AGapMonthGivesNoCumulativePercentAndIsNamed()
    {
        var result = Available(ProductionSalesFixtures.Source("x", new(1405, 2),
            Row(1404, 1, "a", "تن", 10m, 10m, 10m),
            Row(1404, 2, "a", "تن", 10m, 10m, 10m),
            Row(1405, 1, "a", "عدد", 1m, 1m, 1m),
            Row(1405, 2, "a", "تن", 12m, 9m, 10m)));

        Assert.Equal(12m, result.Cumulative.Production.Current);
        Assert.Equal(20m, result.Cumulative.Production.Previous);
        Assert.Null(result.Cumulative.Production.ChangePercent);
        Assert.Null(result.Cumulative.CurrentSalesToProductionPercent);
        Assert.Equal(100m, result.Cumulative.PreviousSalesToProductionPercent);
        Assert.Contains(result.Notes, note => note.Contains("فروردین ۱۴۰۵", StringComparison.Ordinal));
        Assert.Equal(20m, result.LatestProduction.SameMonthPreviousYearChangePercent);
    }

    [Fact]
    public void Text_NamesTheFiguresAndStatesNothingAboutInventoryOrAdvice()
    {
        var text = ProductionSalesTrendTextComposer.Compose(Available(ProductionSalesFixtures.Bakabl()));

        Assert.Contains("تولید و فروش ماهانهٔ بکابل (تن)", text, StringComparison.Ordinal);
        Assert.Contains("مهر ۱۴۰۵", text, StringComparison.Ordinal);
        Assert.Contains("تولید: ۱٬۱۰۶، ۲۸٫۸٪ کاهش نسبت به ماه مشابه سال قبل، ۹٫۳٪ افزایش نسبت به ماه قبل", text, StringComparison.Ordinal);
        Assert.Contains("فروردین تا مهر ۱۴۰۵", text, StringComparison.Ordinal);
        Assert.Contains("۲۲٫۴٪ کاهش نسبت به دورهٔ مشابه سال قبل", text, StringComparison.Ordinal);
        Assert.Contains("نسبت فروش به تولید: ۹۹٫۶٪ (دورهٔ مشابه سال قبل: ۸۶٫۲٪)", text, StringComparison.Ordinal);
        Assert.DoesNotContain(text, character => char.IsAsciiDigit(character));
        foreach (var word in new[] { "موجودی", "انبار", "خرید", "توصیه", "بهترین", "پیشنهاد" })
            Assert.DoesNotContain(word, text, StringComparison.Ordinal);
    }

    [Fact]
    public void ARequestForTooManyMonthsIsSaid()
    {
        var result = ProductionSalesQuantityPolicy.Compute(ProductionSalesFixtures.Bakabl(), null, requestedMonthsNotSupported: true).Result!;

        Assert.Equal(12, result.Pairs.Count);
        Assert.Contains("۱۲ ماه", result.Notes[0], StringComparison.Ordinal);
    }

    private static ProductionSalesTrendResult Available(ProductionSalesSource source)
    {
        var outcome = ProductionSalesQuantityPolicy.Compute(source);
        Assert.Equal(ProductionSalesStatus.Available, outcome.Status);
        return outcome.Result!;
    }

    private static decimal? Round(decimal? value) =>
        value is { } number ? Math.Round(number, 1, MidpointRounding.AwayFromZero) : null;

    private static ProductionSalesRow Row(int year, int month, string product, string? unit, decimal? production, decimal? sales, decimal? amount) =>
        new(new JalaliPeriod(year, month), product, unit, production, sales, amount);
}

internal static class ProductionSalesFixtures
{
    // Accepted ProductSales, OutputType 0, unit تن of بکابل per month (local development database, 2026-11-30):
    // production, sales, sales amount (million rial), and the sales amount of the «تعداد» row.
    private static readonly (int Year, int Month, decimal Production, decimal Sales, decimal Amount, decimal CountAmount)[] BakablMonths =
    [
        (1404, 1, 416, 378, 1567772, 9371), (1404, 2, 1192, 961, 4711919, 0), (1404, 3, 1312, 600, 3166732, 0),
        (1404, 4, 1443, 1588, 6385182, 143), (1404, 5, 1440, 1069, 5881499, 0), (1404, 6, 1443, 1400, 6378687, 0),
        (1404, 7, 1554, 1586, 7082878, 66165), (1404, 8, 1567, 1457, 6573030, 1800), (1404, 9, 1556, 1523, 6791165, 49932),
        (1404, 10, 1583, 1439, 8792465, 0), (1404, 11, 1493, 1573, 10513534, 13252), (1404, 12, 1037, 1288, 9758541, 12893),
        (1405, 1, 397, 358, 6707752, 0), (1405, 2, 1216, 1405, 11986792, 0), (1405, 3, 1241, 1194, 10917724, 0),
        (1405, 4, 968, 1057, 10635806, 0), (1405, 5, 887, 741, 9363782, 0), (1405, 6, 1012, 1106, 10887928, 122568),
        (1405, 7, 1106, 937, 11973667, 4271)
    ];

    public static ProductionSalesSource Bakabl() => Source("بکابل", new(1405, 7), BakablMonths
        .SelectMany(month => new[]
        {
            new ProductionSalesRow(new(month.Year, month.Month), "cable", "تن", month.Production - 1, month.Sales, month.Amount),
            new ProductionSalesRow(new(month.Year, month.Month), "wire", "تن ", 1, 0, 0),
            new ProductionSalesRow(new(month.Year, month.Month), "other", "تعداد", 0, month.CountAmount > 0 ? 1 : 0, month.CountAmount),
            new ProductionSalesRow(new(month.Year, month.Month), "discount", null, 0, 0, 0)
        }).ToArray());

    public static ProductionSalesSource Source(string symbol, JalaliPeriod? latest, params ProductionSalesRow[] rows) =>
        new("14878", symbol, symbol, latest, rows, HasServiceReports: false);
}
