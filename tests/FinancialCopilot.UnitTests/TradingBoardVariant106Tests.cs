using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.UnitTests;

/// <summary>BUG-106: other trading boards of one share (شستا۲, ذوب۴) are left out of the holdings answer.</summary>
public sealed class TradingBoardVariant106Tests
{
    private static readonly Guid Shasta = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    [Theory]
    [InlineData("شستا2", "IRO1TAMN0001", true)]
    [InlineData("شستا۴", "IRO1TAMN0001", true)]
    [InlineData("شستا٣", "IRO1TAMN0003", true)]
    [InlineData("شستا 2", "IRO1TAMN0001", true)]
    [InlineData("شستا", "IRO1TAMN0001", false)]
    [InlineData("شستاب", "IRO1TAMN0001", false)]
    [InlineData("شستا2ب", "IRO1TAMN0001", false)]
    [InlineData("شستا2", "IRO1XXXX0001", false)]
    public void IsVariantOf_NeedsTheMainSymbolPlusDigits_AndTheSameIssuer(string symbol, string isin, bool expected) =>
        Assert.Equal(expected, TradingBoardVariant.IsVariantOf(
            new TradingBoardIdentity(symbol, isin, Other),
            new TradingBoardIdentity("شستا", "IRO1TAMN0001", Shasta)));

    [Fact]
    public void IsVariantOf_AcceptsTheSameCatalogCompany_WhenTheIsinDiffers() =>
        Assert.True(TradingBoardVariant.IsVariantOf(
            new TradingBoardIdentity("شستا2", "IRO1ABCD0001", Shasta),
            new TradingBoardIdentity("شستا", "IRO1TAMN0001", Shasta)));

    [Fact]
    public void IsVariantOf_FoldsArabicLetters() =>
        Assert.True(TradingBoardVariant.IsVariantOf(
            new TradingBoardIdentity("فملي2", "IRO1MSMI0001", null),
            new TradingBoardIdentity("فملی", "IRO1MSMI0001", null)));

    [Fact]
    public void MainBoardOnly_KeepsTheMainSymbol_AndAVariantWithoutItsMain()
    {
        TradingBoardIdentity[] items =
        [
            new("شستا", "IRO1TAMN0001", Shasta),
            new("شستا2", "IRO1TAMN0001", Shasta),
            new("شستا4", "IRO1TAMN0001", Shasta),
            new("ذوب2", "IRO1ZOBZ0001", Other),
            new("زپارس", "IRO1ZPRS0001", null),
            new("زپارس3", "IRO1OTHR0001", null),
        ];

        var kept = TradingBoardVariant.MainBoardOnly(items, item => item);

        Assert.Equal(["شستا", "ذوب2", "زپارس", "زپارس3"], kept.Select(item => item.Symbol));
    }
}
