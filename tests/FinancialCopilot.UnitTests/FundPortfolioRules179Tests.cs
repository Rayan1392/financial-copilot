using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 179 T1: the domain rules of the monthly fund portfolio.</summary>
public sealed class FundPortfolioRules179Tests
{
    [Theory]
    [InlineData(0, 0, FundHoldingChangeKind.NotHeld)]
    [InlineData(0, 100, FundHoldingChangeKind.NewEntry)]
    [InlineData(100, 0, FundHoldingChangeKind.FullExit)]
    [InlineData(100, 150, FundHoldingChangeKind.Increase)]
    [InlineData(150, 100, FundHoldingChangeKind.Decrease)]
    [InlineData(100, 100, FundHoldingChangeKind.Unchanged)]
    public void Classify_CoversEveryCase(decimal beginning, decimal ending, FundHoldingChangeKind expected) =>
        Assert.Equal(expected, FundHoldingChange.Classify(beginning, ending));

    [Fact]
    public void BonusShares_AreAPurchaseWithZeroCost()
    {
        Assert.True(FundHoldingChange.IsBonusShares(1_000m, 0m));
        Assert.False(FundHoldingChange.IsBonusShares(1_000m, 5m));
        Assert.False(FundHoldingChange.IsBonusShares(0m, 0m));
    }

    [Fact]
    public void Reconciliation_IsZeroWhenBeginningPlusPurchasesMinusSalesIsTheEnding()
    {
        Assert.Equal(0m, FundHoldingChange.ReconciliationDifference(100m, 50m, 30m, 120m));
        Assert.Equal(5m, FundHoldingChange.ReconciliationDifference(100m, 50m, 30m, 115m));
    }

    [Fact]
    public void QuantityChangePercent_IsNullWhenNotHeldBefore()
    {
        Assert.Null(FundHoldingChange.QuantityChangePercent(0m, 10m));
        Assert.Equal(50m, FundHoldingChange.QuantityChangePercent(100m, 150m));
    }

    [Theory]
    [InlineData("فولاد مباركه اصفهان ", "فولاد مبارکه اصفهان")]
    [InlineData("سرمايه گذاري‌غدير", "سرمایه گذاری غدیر")]
    [InlineData("ح . فولاد", "ح.فولاد")]
    [InlineData("پتروشیمی  ۱۴۰۵", "پتروشیمی 1405")]
    public void Name_IsNormalizedOneWay(string raw, string expected) =>
        Assert.Equal(expected, FundSecurityName.Normalize(raw));

    [Theory]
    [InlineData(FundDisclosureSection.Equity, "اختیارخ فولاد-1000-1405/09/01", FundEquitySecurityType.Option)]
    [InlineData(FundDisclosureSection.Equity, "ح.فولاد", FundEquitySecurityType.PreemptiveRight)]
    [InlineData(FundDisclosureSection.Equity, "شمش طلا", FundEquitySecurityType.CommodityCertificate)]
    [InlineData(FundDisclosureSection.Equity, "فولاد مبارکه اصفهان", FundEquitySecurityType.OrdinaryEquity)]
    [InlineData(FundDisclosureSection.FundUnits, "صندوق اهرم", FundEquitySecurityType.InvestmentFundUnit)]
    [InlineData(FundDisclosureSection.FixedIncome, "اسناد خزانه", FundEquitySecurityType.FixedIncomeSecurity)]
    public void Kind_FollowsSectionThenName(FundDisclosureSection section, string name, FundEquitySecurityType expected) =>
        Assert.Equal(expected, FundInstrumentKindRule.Classify(section, name));

    [Theory]
    [InlineData("اهرم", true)]
    [InlineData(" موج ", true)]
    [InlineData("1234", false)]
    [InlineData("", false)]
    [InlineData("یک نام خیلی خیلی خیلی خیلی خیلی طولانی برای صندوق", false)]
    public void Alias_IsOneToFortyCharactersAndNotOnlyDigits(string raw, bool valid) =>
        Assert.Equal(valid, FundAlias.TryCreate(raw, out _));
}
