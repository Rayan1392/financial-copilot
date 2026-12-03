using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-095: names the preview left without a symbol although the picker found them. The second fund writes the symbol
/// after the company name («ملی صنایع مس ایران (فملی)»), and many companies have share rows without an ISIN.
/// </summary>
public sealed class FundSecurityMatch095Tests
{
    private static readonly Guid Mes = Guid.NewGuid();
    private static readonly Guid Folad = Guid.NewGuid();
    private static readonly Guid Pars = Guid.NewGuid();
    private static readonly Guid Ghadir = Guid.NewGuid();
    private static readonly Guid PostBank = Guid.NewGuid();
    private static readonly Guid PostBankRights = Guid.NewGuid();
    private static readonly Guid Darupakhsh = Guid.NewGuid();
    private static readonly Guid DarupakhshFactory = Guid.NewGuid();

    private static FundCatalogEntry Row(
        string symbol, string name, string isin, bool active, string? company, Guid? companyId, string market = "NO") =>
        new(new FundInstrumentRef(Guid.NewGuid(), symbol, name, isin), company, market, active, companyId);

    /// <summary>Rows shaped like the local catalog: TSETMC names with Arabic letters, Codal company names, share rows without an ISIN.</summary>
    private static readonly FundCatalogEntry[] Catalog =
    [
        Row("فملي", "ملي صنايع مس ايران", "IRO1MSMI0001", true, "ملی صنایع مس ایران", Mes),
        Row("فملي", "ملي صنايع مس ايران", "IRO3MSMI0001", false, null, null),
        Row("فولاد", "فولاد مباركه اصفهان", "IRO1FOLD0001", true, "فولاد مبارکه اصفهان", Folad),
        Row("پارس", "پتروشيمي پارس", "IRO1PRDS0001", true, "پتروشیمی پارس", Pars),
        Row("وغدير", "سرمايه گذاري غدير", "IRO1GDIR0001", true, "سرمایه گذاری غدیر", Ghadir),
        Row("وپست", "", "", false, "پست بانک ایران", PostBank),
        Row("17403065366457237", "", "", true, "پست بانک ایران", PostBank),
        Row("وپستح", "ح . پست بانک ایران", "IRR1PBAN0101", true, "ح. پست بانک ایران", PostBankRights),
        Row("وپخش", "", "", false, "داروپخش", Darupakhsh),
        Row("دارو", "", "", false, "کارخانجات داروپخش", DarupakhshFactory)
    ];

    private static string? SymbolOf(IEnumerable<FundCatalogEntry> catalog, string reportName) =>
        new FundSecurityMatchIndex(catalog).Match([FundSecurityName.Normalize(reportName)])
            .Values.SingleOrDefault()?.Symbol;

    // ---- Requirement 1: name parts ----

    [Theory]
    [InlineData("ملی صنایع مس ایران (فملی)", "ملی صنایع مس ایران")]
    [InlineData("داروپخش (هلدینگ", "داروپخش")]
    [InlineData("گروه مپنا (سهامی عام)", "گروه مپنا")]
    [InlineData("سر. غدیر (وغدیر)", "سر.غدیر")]
    [InlineData("فولاد مبارکه اصفهان", "فولاد مبارکه اصفهان")]
    public void BaseName_DropsEveryParenthesizedPart(string name, string expected) =>
        Assert.Equal(expected, FundSecurityName.BaseName(name));

    [Theory]
    [InlineData("ملی صنایع مس ایران (فملی)", new[] { "فملی" })]
    [InlineData("داروپخش (هلدینگ", new[] { "هلدینگ" })]
    [InlineData("گروه مپنا (سهامی عام)", new[] { "سهامی عام" })]
    [InlineData("الف (ب) ج (د)", new[] { "ب", "د" })]
    [InlineData("فولاد مبارکه اصفهان", new string[0])]
    public void ParenthesizedWords_AreTheTextsInsideTheParentheses(string name, string[] expected) =>
        Assert.Equal(expected, FundSecurityName.ParenthesizedWords(name));

    [Theory]
    [InlineData("17403065366457237", true)]
    [InlineData("۱۲۳۴", true)]
    [InlineData("فملی", false)]
    [InlineData("غزر2", false)]
    [InlineData("", false)]
    public void IsCodeSymbol_IsTrueForDigitsOnly(string symbol, bool expected) =>
        Assert.Equal(expected, FundSecurityName.IsCodeSymbol(symbol));

    // ---- AC-01: the symbol in parentheses ----

    [Theory]
    [InlineData("ملی صنایع مس ایران (فملی)", "فملي")]
    [InlineData("فولاد مبارکه اصفهان (فولاد)", "فولاد")]
    [InlineData("پتروشیمی پارس (پارس)", "پارس")]
    [InlineData("سر. غدیر (وغدیر)", "وغدير")]
    public void ASymbolInParentheses_IsMatched(string reportName, string symbol) =>
        Assert.Equal(symbol, SymbolOf(Catalog, reportName));

    [Fact]
    public void ASymbolInParentheses_UsesTheActiveRowOfTheShare()
    {
        var matched = new FundSecurityMatchIndex(Catalog).Match([FundSecurityName.Normalize("ملی صنایع مس ایران (فملی)")]);

        Assert.Equal("IRO1MSMI0001", Assert.Single(matched).Value.Isin);
    }

    [Fact]
    public void AWordInParenthesesThatIsNoSymbol_FallsBackToTheName() =>
        Assert.Equal("فملي", SymbolOf(Catalog, "ملی صنایع مس ایران (سهامی عام)"));

    // ---- AC-03: share rows without an ISIN ----

    [Theory]
    [InlineData("پست بانک ایران", "وپست")]
    [InlineData("داروپخش (هلدینگ", "وپخش")]
    [InlineData("کارخانجات‌داروپخش", "دارو")]
    public void ACompanyWhoseShareRowsHaveNoIsin_IsMatched(string reportName, string symbol) =>
        Assert.Equal(symbol, SymbolOf(Catalog, reportName));

    [Fact]
    public void ANumericSymbol_IsNeverMatchedOrOffered()
    {
        var code = Catalog.Single(row => row.Instrument.Symbol == "17403065366457237");

        Assert.False(FundSecurityMatchIndex.IsMatchableRow(code));
        Assert.Null(SymbolOf(Catalog, "(17403065366457237)"));
    }

    [Fact]
    public void TheRightsOfACompany_AreNotItsShare()
    {
        Assert.Equal("وپست", SymbolOf(Catalog, "پست بانک ایران"));
        Assert.Equal("وپستح", SymbolOf(Catalog, "ح . پست بانک ایران"));
    }

    // ---- AC-04: ambiguity is left to the admin ----

    [Fact]
    public void TwoCompaniesWithOneName_AreLeftToTheAdmin()
    {
        var catalog = new[]
        {
            Row("الف", "", "", false, "صنایع پارس", Guid.NewGuid()),
            Row("ب", "", "", false, "صنایع پارس", Guid.NewGuid())
        };

        Assert.Null(SymbolOf(catalog, "صنایع پارس"));
    }

    [Fact]
    public void ASymbolOfTwoSecurities_IsLeftToTheAdmin_AndTheNameIsNotTried()
    {
        var catalog = new[]
        {
            Row("پارس", "پتروشيمي پارس", "IRO1PRDS0001", true, "پتروشیمی پارس", Pars),
            Row("پارس", "", "", false, "پارس قدیم", Guid.NewGuid())
        };

        Assert.Null(SymbolOf(catalog, "پتروشیمی پارس (پارس)"));
    }

    [Fact]
    public void ARowWithoutCompanyOrIsin_JoinsTheOneSecurityWithItsSymbol()
    {
        var catalog = new[]
        {
            Row("فملي", "ملي صنايع مس ايران", "IRO1MSMI0001", true, "ملی صنایع مس ایران", Mes),
            Row("فملي", "", "", false, null, null)
        };

        Assert.Equal("IRO1MSMI0001", new FundSecurityMatchIndex(catalog).Match([FundSecurityName.Normalize("(فملی)")]).Values.Single().Isin);
    }

    // ---- Requirement 5: rows the picker offers are rows the matcher uses ----

    [Fact]
    public void MatchableRows_AreActiveRows_CompanyShareRows_AndInactiveIroRows()
    {
        Assert.True(FundSecurityMatchIndex.IsMatchableRow(Row("وپست", "", "", false, "پست بانک ایران", PostBank)));
        Assert.True(FundSecurityMatchIndex.IsMatchableRow(Row("قدیم", "کارخانه قدیم", "IRO1QDIM0001", false, null, null)));
        Assert.True(FundSecurityMatchIndex.IsMatchableRow(Row("اخزا", "اسناد خزانه", "IRB3XXXX0001", true, null, null)));
        Assert.False(FundSecurityMatchIndex.IsMatchableRow(Row("اوراق", "اوراق قدیم", "IRB3QDIM0001", false, null, null)));
        Assert.False(FundSecurityMatchIndex.IsMatchableRow(Row("بی", "", "", false, null, null)));
        Assert.False(FundSecurityMatchIndex.IsMatchableRow(Row("وپستح", "ح . پست بانک ایران", "IRR1PBAN0101", false, "ح. پست بانک ایران", PostBankRights)));
    }
}
