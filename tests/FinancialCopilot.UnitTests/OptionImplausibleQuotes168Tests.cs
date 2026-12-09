using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-137 (change 168 «implausible-quotes»): an order that can never make sense (a put at or above its strike, a
/// call at or above the share) is not a result; plus the 0.103% option trade fee from the owner's fee file.
/// </summary>
public sealed class OptionImplausibleQuotes168Tests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-08T09:15:00Z");
    private static readonly DateOnly Today = new(2026, 12, 8);
    private static readonly OptionAnswersOptions Options = new();

    // ── AC-1: the owner's اخابر report ───────────────────────────────────────

    [Fact]
    public void Akhaber_PutAskedAt100000_IsAnImplausibleOrder_WithNoMeasuresAndNoHighlight()
    {
        var comparison = Build(1673, OptionComparisonView.Put, 1,
            Put("طمخا1043", 600, 36, Levels((0, 0, 100_000, 3))),
            Put("طمخا1044", 1500, 36, Levels((0, 0, 9, 465))),
            Put("طمخا1045", 1300, 36, Levels((0, 0, 1, 1164))));

        var absurd = Row(comparison, OptionComparisonView.Put, "طمخا1043");

        Assert.Equal(OptionRowState.ImplausibleOrder, absurd.State);
        Assert.Equal(100_000m, absurd.FillPrice);
        Assert.Equal(3, absurd.AvailableVolume);
        Assert.Equal(3, absurd.TopVolume);
        Assert.Null(absurd.EffectiveSalePrice);
        Assert.Null(absurd.DistanceFromMarket);
        Assert.Null(absurd.ProtectionCost);
        Assert.Null(absurd.ProtectionCostAnnualized);
        Assert.Null(absurd.ImpliedVolatility);
        Assert.Empty(absurd.Highlights);
        Assert.Contains(OptionHighlights.HighestEffectiveSalePrice, Row(comparison, OptionComparisonView.Put, "طمخا1044").Highlights);
    }

    [Fact]
    public void ImplausibleRow_IsNamedInTheText_AndNotListedAsFillable()
    {
        var comparison = Build(1673, OptionComparisonView.Put, 1, Put("طمخا1043", 600, 36, Levels((0, 0, 100_000, 3))));

        var text = OptionComparisonTextComposer.Compose(comparison);

        Assert.Contains(OptionComparisonWording.ImplausibleOrders + " طمخا1043 (عرضه 100,000)", text);
        Assert.DoesNotContain("قیمت فروش مؤثر", text);
        Assert.DoesNotContain("بدون سفارش یا با حجم ناکافی", text);
        Assert.Contains("در این سررسید سفارشی با حجم کافی", text);
    }

    // ── AC-2: implausible levels are skipped in the fill ─────────────────────

    [Fact]
    public void Fill_SkipsImplausibleLevels_AndReportsOnlyThePlausibleVolume()
    {
        var levels = Levels((0, 0, 50, 3), (0, 0, 700, 7));

        Assert.Equal(new OptionFill(OptionRowState.NotFillable, null, 3), OptionComparisonPolicy.Fill(levels, 5, askSide: true, 600m));
        Assert.Equal(new OptionFill(OptionRowState.Fillable, 50m, 3), OptionComparisonPolicy.Fill(levels, 3, askSide: true, 600m));
        Assert.Equal(3, OptionComparisonPolicy.TopVolume(levels, askSide: true, 600m));
        // Without a bound the old walk is unchanged.
        Assert.Equal(new OptionFill(OptionRowState.Fillable, (3 * 50m + 2 * 700m) / 5, 10), OptionComparisonPolicy.Fill(levels, 5, askSide: true));
    }

    [Fact]
    public void Fill_WithOnlyImplausibleLevels_KeepsTheBestQuotedPrice()
    {
        var levels = Levels((0, 0, 900, 2), (0, 0, 950, 4));

        Assert.Equal(new OptionFill(OptionRowState.ImplausibleOrder, 900m, 2), OptionComparisonPolicy.Fill(levels, 1, askSide: true, 600m));
        Assert.Null(OptionComparisonPolicy.TopVolume(levels, askSide: true, 600m));
        Assert.Equal(new OptionFill(OptionRowState.NoOrder, null, 0), OptionComparisonPolicy.Fill(levels, 1, askSide: false, 600m));
    }

    // ── AC-3 / AC-5: calls, the covered-call bid, highlights ─────────────────

    [Fact]
    public void CallAskAtOrAboveTheShare_AndCoveredCallBidAtOrAboveTheShare_AreImplausible()
    {
        var comparison = Build(1673, OptionComparisonView.Call, 1,
            Call("ضمخا1", 1000, 11, Levels((1673, 5, 1673, 5))),
            Call("ضمخا2", 1100, 11, Levels((560, 5, 570, 5))),
            Call("ضمخا3", 1200, 11, Levels((470, 5, 480, 5))));

        var call = Row(comparison, OptionComparisonView.Call, "ضمخا1");
        Assert.Equal(OptionRowState.ImplausibleOrder, call.State);
        Assert.Null(call.EffectivePurchaseCost);
        Assert.Null(call.Leverage);
        Assert.Empty(call.Highlights);
        Assert.Equal(OptionRowState.ImplausibleOrder, Row(comparison, OptionComparisonView.CoveredCall, "ضمخا1").State);
        Assert.Null(Row(comparison, OptionComparisonView.CoveredCall, "ضمخا1").PremiumIncome);
        Assert.Equal(OptionRowState.Fillable, Row(comparison, OptionComparisonView.Call, "ضمخا2").State);
        // The discount alert takes the lowest EffectivePurchaseCost; an implausible row has none.
        Assert.DoesNotContain(comparison.Views.SelectMany(view => view.Expiries).SelectMany(expiry => expiry.Rows),
            row => row.State == OptionRowState.ImplausibleOrder && (row.EffectivePurchaseCost is not null || row.Highlights.Count > 0));
    }

    // ── AC-4: the bound itself ───────────────────────────────────────────────

    [Theory]
    [InlineData(600, false)]
    [InlineData(599, true)]
    [InlineData(599.99, true)]
    public void PriceAtTheBound_IsImplausible_OneRialBelowIsPlausible(double price, bool plausible)
    {
        Assert.Equal(600m, OptionComparisonPolicy.MaxPlausiblePrice(OptionSide.Put, 600m, 1673m));
        Assert.Equal(1673m, OptionComparisonPolicy.MaxPlausiblePrice(OptionSide.Call, 600m, 1673m));
        Assert.Null(OptionComparisonPolicy.MaxPlausiblePrice(OptionSide.Call, 600m, null));
        Assert.Equal(plausible, OptionComparisonPolicy.IsPlausible((decimal)price, 600m));
    }

    // ── AC-6: the scenario entry price ───────────────────────────────────────

    [Fact]
    public void ScenarioEntry_ForALongPutWithOnlyImplausibleAsks_UsesTheMarketBasis()
    {
        var put = Put("طمخا1043", 600, 36, Levels((2, 5, 100_000, 3)));
        var basis = new OptionPriceBasis(OptionPriceBasisKind.Mid, 4m, OptionBookCondition.TwoSided, 2m, 100_000m, 1m, true);

        var (price, source) = OptionScenarioUseCase.EntryPrice(new OptionScenarioQuery("طمخا1043", OptionStance.Long), put, basis, true, 1673m);

        Assert.Equal((4m, "market_basis"), (price, source));
    }

    // ── AC-8: the trade fee from the owner's fee file ────────────────────────

    [Fact]
    public void TradeFee_IsThe0103PercentOfTheFeeFile_WithItsFixture()
    {
        Assert.Equal(0.00103m, Options.TradeFeeRate);
        // Fee file fixture: premium 2,000 rial, contract size 1,000, 10 contracts → entry fee 20,600 rial.
        var costs = new OptionTradingCosts(Options.Fees.Trade, Options.Fees.Exercise, Options.Fees.ShareTransferTax);
        Assert.Equal(20_600m, (costs.PremiumPaid(2_000m) - 2_000m) * 1_000 * 10);
    }

    [Fact]
    public void FeeLine_ShowsThreeDecimalsOnlyWhereTheRateNeedsThem()
    {
        var text = OptionComparisonTextComposer.Compose(
            Build(1673, OptionComparisonView.Put, 1, Put("طمخا1044", 1500, 36, Levels((0, 0, 9, 465)))));

        Assert.Contains("کارمزدها: معامله 0.103٪، اعمال 0.05٪، مالیات نقل‌وانتقال 0.50٪.", text);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static OptionComparison Build(decimal price, OptionComparisonView view, int quantity, params OptionMarketContract[] contracts) =>
        OptionComparisonPolicy.Build(
            new OptionMarketSnapshot("اخابر", "IRO1MKBT0001", new OptionUnderlyingQuote(price, Today, Now),
                contracts.Select(contract => contract.ExpiryDate).Distinct().Order().ToArray(), contracts, Now, Now),
            new OptionComparisonQuery("اخابر", view, quantity), Options, null);

    private static OptionComparisonRow Row(OptionComparison comparison, OptionComparisonView view, string symbol) =>
        comparison.Views.Single(item => item.View == view).Expiries.SelectMany(expiry => expiry.Rows).Single(row => row.Symbol == symbol);

    private static OptionMarketContract Call(string symbol, decimal strike, int days, IReadOnlyList<OptionOrderBookLevel> levels) =>
        new(symbol, OptionSide.Call, strike, Today.AddDays(days), 1000, 7, null, levels);

    private static OptionMarketContract Put(string symbol, decimal strike, int days, IReadOnlyList<OptionOrderBookLevel> levels) =>
        new(symbol, OptionSide.Put, strike, Today.AddDays(days), 1000, 7, null, levels);

    private static OptionOrderBookLevel[] Levels(params (decimal Bid, long BidVolume, decimal Ask, long AskVolume)[] levels) =>
        levels.Select((level, index) =>
        {
            Assert.True(OptionOrderBookLevel.TryCreate(index + 1, level.Bid, level.BidVolume, 1, level.Ask, level.AskVolume, 1, out var created));
            return created!;
        }).ToArray();
}
