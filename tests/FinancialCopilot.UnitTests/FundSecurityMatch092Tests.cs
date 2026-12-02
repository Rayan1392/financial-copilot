using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-092: the fund import matched almost none of the 112 equity names of the Ahrom workbook in production. The rows
/// below are the production catalog rows the owner sent on 2026-12-02 (TSETMC names with Arabic letters, Codal company
/// names with Persian letters); the names are the ones the preview left to the admin.
/// </summary>
public sealed class FundSecurityMatch092Tests
{
    private static FundCatalogEntry Row(string symbol, string name, string isin, bool active, string? company, string market = "NO") =>
        new(new FundInstrumentRef(Guid.NewGuid(), symbol, name, isin), company, market, active);

    private static readonly FundCatalogEntry[] Production =
    [
        Row("ارفع", "شركت آهن و فولاد ارفع", "IRO3ARFZ0001", true, "آهن و فولاد ارفع"),
        Row("تيپيكو", "سرمايه گذاري دارويي تامين", "IRO1DTIP0001", true, "سرمایه گذاری داروئی تامین"),
        Row("جم", "پتروشيمي جم", "IRO1PJMZ0001", true, "پتروشیمی جم"),
        Row("جم", "پتروشيمي جم", "IRO3PJMZ0001", false, null),
        Row("حسينا", "توسعه خدمات دريايي وبندري سينا", "IRO3SMBZ0001", true, "توسعه خدمات دریایی و بندری سینا"),
        Row("دالبر", "البرزدارو", "IRO1DALZ0001", true, "البرز دارو"),
        Row("شرانل", "نفت ايرانول", "IRO3NOLZ0001", true, "نفت ایرانول"),
        Row("شپديس", "پتروشيمي پرديس", "IRO1PRDZ0001", true, "پتروشیمی پردیس"),
        Row("شپديس", "پتروشيمي پرديس", "IRO3PRDZ0001", false, null),
        Row("غزر", "صنعتي زر ماكارون", "IRO1ZARM0001", true, "صنعتی زر ماکارون")
    ];

    private static string? SymbolOf(IEnumerable<FundCatalogEntry> catalog, string reportName) =>
        new FundSecurityMatchIndex(catalog).Match([FundSecurityName.Normalize(reportName)])
            .Values.SingleOrDefault()?.Symbol;

    [Theory]
    [InlineData("صنعتی زر ماکارون", "غزر")]
    [InlineData("البرزدارو", "دالبر")]
    [InlineData("پتروشیمی جم", "جم")]
    [InlineData("پتروشیمی پردیس", "شپديس")]
    [InlineData("شرکت آهن و فولاد ارفع", "ارفع")]
    [InlineData("آهن و فولاد ارفع", "ارفع")]
    [InlineData("توسعه خدمات دریایی وبندری سینا", "حسينا")]
    [InlineData("نفت ایرانول", "شرانل")]
    [InlineData("سرمایه‌گذاری دارویی تامین", "تيپيكو")]
    [InlineData("البرز دارو", "دالبر")]
    public void ProductionRows_MatchTheNamesOfTheReport(string reportName, string symbol) =>
        Assert.Equal(symbol, SymbolOf(Production, reportName));

    [Fact]
    public void TheShareOnOtherBoards_IsStillOneSecurity_AndTheNormalBoardRowIsUsed()
    {
        var main = Row("غزر", "صنعتي زر ماكارون", "IRO1ZARM0001", true, "صنعتی زر ماکارون");
        var catalog = new[]
        {
            Row("غزر2", "صنعتي زر ماكارون", "IRO1ZARM0002", true, null, "BK"),
            main,
            Row("غزر3", "صنعتي زر ماكارون", "IRO1ZARM0003", true, null, "OL")
        };

        var matched = new FundSecurityMatchIndex(catalog).Match([FundSecurityName.Normalize("صنعتی زر ماکارون")]);

        Assert.Equal(main.Instrument, Assert.Single(matched).Value);
    }

    [Fact]
    public void TwoSecuritiesWithOneName_AreLeftToTheAdmin()
    {
        var catalog = new[]
        {
            Row("الف", "پارس", "IRO1PARS0001", true, null),
            Row("ب", "پارس", "IRO1PRSB0001", true, null)
        };

        Assert.Null(SymbolOf(catalog, "پارس"));
    }

    [Fact]
    public void AnAmbiguousExactName_IsNotMatchedByTheLooserKey()
    {
        // «پارس» fits two securities exactly; «پار س» on a third row must not win through the compact key.
        var catalog = new[]
        {
            Row("الف", "پارس", "IRO1PARS0001", true, null),
            Row("ب", "پارس", "IRO1PRSB0001", true, null),
            Row("ج", "پار س", "IRO1PRSC0001", true, null)
        };

        Assert.Null(SymbolOf(catalog, "پارس"));
    }

    [Fact]
    public void AnInactiveShare_IsMatchedOnlyWhenNoActiveRowFits_AndInactiveOtherLinesNever()
    {
        var catalog = new[]
        {
            Row("قدیم", "کارخانه قدیم", "IRO1QDIM0001", false, null),
            Row("اوراق", "اوراق قدیم", "IRB3QDIM0001", false, null)
        };

        Assert.Equal("قدیم", SymbolOf(catalog, "کارخانه قدیم"));
        Assert.Null(SymbolOf(catalog, "اوراق قدیم"));
    }

    [Fact]
    public void ACompanyName_StandsForTheOrdinaryShareOnly()
    {
        var catalog = new[]
        {
            Row("غزر", "صنعتي زر ماكارون", "IRO1ZARM0001", true, "صنعتی زر ماکارون"),
            Row("غزرح", "ح . صنعتي زر ماكارون", "IRR1ZARM0101", true, "صنعتی زر ماکارون")
        };

        Assert.Equal("غزر", SymbolOf(catalog, "صنعتی زر ماکارون"));
        Assert.Equal("غزرح", SymbolOf(catalog, "ح . صنعتی زر ماکارون"));
    }

    [Fact]
    public void TheNamesInTheAhromWorkbook_MatchTheProductionRows()
    {
        var disclosure = new FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure.MonthlyDisclosureWorkbookReader().Read(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ahrom-1405-08.xlsx")), "ahrom.xlsx");
        var names = disclosure.Lines.Select(line => line.NormalizedName).ToArray();
        var matched = new FundSecurityMatchIndex(Production).Match(names);

        Assert.Equal(
            ["ارفع", "تيپيكو", "جم", "حسينا", "دالبر", "شرانل", "شپديس", "غزر"],
            matched.Values.Select(item => item.Symbol).Distinct().Order(StringComparer.Ordinal).ToArray());
    }

    [Theory]
    [InlineData("شرکت آهن و فولاد ارفع", "آهنوفولادارفع")]
    [InlineData("گروه مپنا (سهامی عام)", "گروهمپنا")]
    [InlineData("البرز دارو", "البرزدارو")]
    [InlineData("سرمایه گذاری داروئی تامین", "سرمایهگذاریداروییتامین")]
    [InlineData("صنایع خاص", "صنایعخاص")]
    public void CompactKey_DropsSpacesAndLegalForm(string name, string key) =>
        Assert.Equal(key, FundSecurityName.CompactKey(name));
}
