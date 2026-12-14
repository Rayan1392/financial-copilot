using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 206: the pure rules of «نگاشت صندوق‌ها» (status, unlink, source, unmapped decision).</summary>
public sealed class FundMappingRules206Tests
{
    private static FundIdentity Fund(string name, string? symbol = "اهرم", string? codal = null, params string[] aliases) =>
        new(Guid.NewGuid(), name, null, symbol, symbol is null ? null : Guid.NewGuid(), aliases, codal);

    [Theory]
    [InlineData("صندوق سرمایه گذاری اهرمی مفید", "صندوق اهرمي مفيد", FundMappingStatus.Mapped)]
    [InlineData("صندوق سرمایه گذاری اهرمی مفید", "صندوق س. طلای کهربا", FundMappingStatus.NameDiffers)]
    [InlineData("صندوق سرمایه گذاری اهرمی مفید", null, FundMappingStatus.Mapped)]
    public void Status_ComparesTheFundUnitCores(string fundName, string? instrumentName, FundMappingStatus expected) =>
        Assert.Equal(expected, FundMappingRules.StatusOf(Fund(fundName), instrumentName));

    [Fact]
    public void Status_IsUnlisted_WithoutAnInstrument() =>
        Assert.Equal(FundMappingStatus.Unlisted, FundMappingRules.StatusOf(Fund("صندوق یاقوت", symbol: null), "هرچه"));

    [Fact]
    public void Unlink_KeepsTheSymbolAsCodalSymbol_WhenThereIsNone()
    {
        var unlinked = FundMappingRules.Unlink(Fund("صندوق اهرمی مفید"));
        Assert.Equal((null, (Guid?)null, "اهرم"), (unlinked.Symbol, unlinked.TradingInstrumentId, unlinked.CodalSymbol));
        Assert.Empty(unlinked.Aliases);
    }

    [Fact]
    public void Unlink_AddsTheSymbolAsAnAlias_WhenTheCodalSymbolDiffers()
    {
        var unlinked = FundMappingRules.Unlink(Fund("صندوق اهرمی مفید", codal: "چتر"));
        Assert.Equal("چتر", unlinked.CodalSymbol);
        Assert.Equal(["اهرم"], unlinked.Aliases);
        Assert.Equal(["اهرم"], FundMappingRules.Unlink(Fund("صندوق اهرمی مفید", "اهرم", "چتر", "اهرم")).Aliases);
    }

    [Fact]
    public void Source_ReadsTheDecision()
    {
        var instrument = new FundSecurityMapping("فولاد", Guid.NewGuid(), "فولاد", null);
        Assert.Equal(FundSecuritySource.Automatic, FundMappingRules.SourceOf(null, null, hasInstrument: true));
        Assert.Equal(FundSecuritySource.None, FundMappingRules.SourceOf(null, null, hasInstrument: false));
        Assert.Equal(FundSecuritySource.Manual, FundMappingRules.SourceOf(instrument, "abc", true));
        Assert.Equal(FundSecuritySource.Backfill, FundMappingRules.SourceOf(instrument, BackfillFundSecuritySymbolsUseCase.ActorId, true));
        Assert.Equal(FundSecuritySource.Unmapped, FundMappingRules.SourceOf(FundSecurityMapping.UnmappedOf("فولاد"), "abc", false));
        Assert.Equal(FundSecuritySource.NoListedSymbol,
            FundMappingRules.SourceOf(new FundSecurityMapping("شمش", null, null, null, NoListedSymbol: true), "abc", false));
    }

    [Fact]
    public void AnUnmappedDecision_KeepsTheNameUnresolved()
    {
        var mappings = new Dictionary<string, FundSecurityMapping> { ["فولاد"] = FundSecurityMapping.UnmappedOf("فولاد") };
        var instruments = new Dictionary<string, Guid> { ["فولاد"] = Guid.NewGuid() };
        Assert.False(FundLineResolution.IsResolved("فولاد", mappings, instruments));
        Assert.True(FundLineResolution.IsResolved("فولاد", new Dictionary<string, FundSecurityMapping>(), instruments));
        Assert.Equal("n:فولاد", FundSecurityMapping.UnmappedOf("فولاد").Key);
    }

    [Fact]
    public void Version_IsTheDecisionTime() =>
        Assert.Equal((0L, 638_700_000_000_000_000L),
            (FundMappingRules.VersionOf(null), FundMappingRules.VersionOf(new DateTimeOffset(638_700_000_000_000_000L, TimeSpan.Zero))));
}
