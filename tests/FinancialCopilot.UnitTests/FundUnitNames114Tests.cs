using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-114 (2026-12-06): fund-unit holding lines written the TSETMC way («-عادی», «س.», «-م») get their fund's symbol.
/// </summary>
public sealed class FundUnitNames114Tests
{
    private static readonly Guid Ahrom = Guid.NewGuid();
    private static readonly Guid NarenjAhrom = Guid.NewGuid();

    private static FundCatalogEntry Row(string symbol, string name, string isin, Guid? id = null) =>
        new(new FundInstrumentRef(id ?? Guid.NewGuid(), symbol, name, isin), null, "NO", true);

    /// <summary>TSETMC names, with Arabic «ي/ك» and numbered board variants.</summary>
    private static readonly FundCatalogEntry[] Catalog =
    [
        Row("اهرم", "صندوق س سهامي كاريزما- اهرمي", "IRT1AHRM0001", Ahrom),
        Row("اهرم2", "صندوق س سهامي كاريزما- اهرمي", "IRT1AHRM0002"),
        Row("اهرم3", "صندوق س سهامي كاريزما- اهرمي", "IRT1AHRM0003"),
        Row("اهرم4", "صندوق س سهامي كاريزما- اهرمي", "IRT1AHRM0004"),
        Row("نارنج اهرم", "صندوق س. اهرمي نارنج-س", "IRTKNRJA0001", NarenjAhrom),
        Row("مختلط", "صندوق مختلط كاريزما", "IRTKMKHT0001"),
        Row("فولاد", "فولاد مباركه اصفهان", "IRO1FOLD0001")
    ];

    private static readonly FundIdentity[] Funds =
    [
        new(Guid.NewGuid(), "صندوق سرمایه گذاری اهرمی کاریزما", null, "اهرم", Ahrom, []),
        new(Guid.NewGuid(), "صندوق سرمایه‌گذاری اهرمی نارنج", null, "نارنج اهرم", NarenjAhrom, [])
    ];

    private static FundSecurityResolution Resolve(string name, IReadOnlyList<FundIdentity>? funds = null, IEnumerable<FundCatalogEntry>? catalog = null) =>
        new FundSecurityResolver(new FundSecurityMatchIndex(catalog ?? Catalog), funds ?? Funds)
            .Resolve(FundSecurityName.Normalize(name), FundEquitySecurityType.InvestmentFundUnit);

    [Theory]
    [InlineData("صندوق سرمایه گذاری اهرمی کاریزما -عادی", "اهرمی کاریزما")]
    [InlineData("صندوق س.اهرمی کاریزما-واحد عادی", "اهرمی کاریزما")]
    [InlineData("صندوق س سهامي كاريزما- اهرمي", "اهرمی کاریزما")]
    [InlineData("صندوق س اهرمی نارنج - واحد‌های عادی صندوق", "اهرمی نارنج")]
    [InlineData("صندوق س.مختلط کاریزما-م", "مختلط کاریزما")]
    [InlineData("صندوق س.بخشی صنایع سورنا3-ب", "بخشی صنایع سورنا3")]
    [InlineData("صندوق سرمایه گذاری مشترک", "")]
    public void Core_DropsFramingWordsAndTheUnitClassTail(string name, string expected) =>
        Assert.Equal(expected.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(), FundUnitName.Core(name).ToHashSet());

    [Fact]
    public void CoreKey_IgnoresWordOrder() =>
        Assert.Equal(FundUnitName.CoreKey("صندوق اهرمی کاریزما"), FundUnitName.CoreKey("صندوق س سهامی کاریزما- اهرمی"));

    [Theory]
    [InlineData("صندوق اهرمی موج - واحد‌های ممتاز", true)]
    [InlineData("صندوق س.اهرمی کاریزما-ممتاز", true)]
    [InlineData("صندوق س.اهرمی کاریزما-واحد عادی", false)]
    public void IsPreferredUnit_ReadsTheMomtazTail(string name, bool expected) =>
        Assert.Equal(expected, FundUnitName.IsPreferredUnit(name));

    [Theory]
    [InlineData("صندوق سرمایه گذاری اهرمی کاریزما -عادی")]
    [InlineData("صندوق س.اهرمی کاریزما-واحد عادی")]
    public void OwnersLine_IsTheRegisteredFundAhrom(string name)
    {
        var result = Resolve(name);
        Assert.Equal((FundSecurityRule.FundUnit, Ahrom), (result.Rule, result.Instrument?.TradingInstrumentId));
    }

    [Fact]
    public void NarenjUnits_AreTheRegisteredFund()
    {
        var result = Resolve("صندوق س اهرمی نارنج - واحدهای عادی صندوق");
        Assert.Equal((FundSecurityRule.FundUnit, NarenjAhrom), (result.Rule, result.Instrument?.TradingInstrumentId));
    }

    [Fact]
    public void UnregisteredFund_IsTheCatalogUnitWithTheSameCore()
    {
        var result = Resolve("صندوق س.مختلط کاریزما-م", funds: []);
        Assert.Equal((FundSecurityRule.FundUnit, "مختلط"), (result.Rule, result.Instrument?.Symbol));
    }

    [Fact]
    public void CatalogBoardVariants_AreNeverCandidates()
    {
        var result = Resolve("صندوق سرمایه گذاری اهرمی کاریزما -عادی", funds: []);
        Assert.Equal("اهرم", result.Instrument?.Symbol);
    }

    [Fact]
    public void PreferredUnit_StaysUnresolved()
    {
        var result = Resolve("صندوق س.اهرمی کاریزما-واحد ممتاز");
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.PreferredUnit, result.Reason);
    }

    [Fact]
    public void TwoRegisteredFundsWithOneCore_AreSeveralCandidates()
    {
        FundIdentity[] funds =
        [
            .. Funds,
            new(Guid.NewGuid(), "صندوق کاریزما اهرمی", null, "کاریز", Guid.NewGuid(), [])
        ];
        var result = Resolve("صندوق سرمایه گذاری اهرمی کاریزما -عادی", funds);
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.SeveralCandidates, result.Reason);
    }

    [Fact]
    public void TwoCatalogUnitsWithOneCore_AreSeveralCandidates()
    {
        FundCatalogEntry[] catalog = [.. Catalog, Row("کاریز", "صندوق س. کاريزما اهرمي-س", "IRTKKRZA0001")];
        var result = Resolve("صندوق سرمایه گذاری اهرمی کاریزما -عادی", funds: [], catalog: catalog);
        Assert.Null(result.Instrument);
        Assert.Equal(FundSecurityReviewReasons.SeveralCandidates, result.Reason);
    }

    [Fact]
    public void ShareLine_IsUnchanged()
    {
        var result = new FundSecurityResolver(new FundSecurityMatchIndex(Catalog), Funds).Resolve(FundSecurityName.Normalize("فولاد مبارکه اصفهان"));
        Assert.Equal((FundSecurityRule.ExactName, "فولاد"), (result.Rule, result.Instrument?.Symbol));
    }
}
