using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.MonthlyDisclosure;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Change portfolio-accuracy (BUG-107): the card of the official «پرتو ابتکار هدف» workbook for the month ending
/// 1405/08/30 (golden dataset), and the movement rules on small synthetic reports.
/// </summary>
public sealed class FundPortfolioAccuracy107Tests
{
    private const decimal BillionToman = 10_000_000_000m;
    private static readonly FundIdentity Ebtekar = new(Guid.Parse("33333333-3333-3333-3333-333333333333"), "پرتو ابتکار هدف", null, "ابتکار", null, []);

    private static readonly Guid Shgl = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid Shglh = Guid.Parse("a0000000-0000-0000-0000-000000000002");
    private static readonly Guid Kariz = Guid.Parse("a0000000-0000-0000-0000-000000000003");
    private static readonly Guid Rpouya = Guid.Parse("a0000000-0000-0000-0000-000000000004");

    private static readonly Dictionary<Guid, FundInstrumentRef> Instruments = new()
    {
        [Shgl] = new(Shgl, "شگل", "گلتاش", "IRO1GOLG0001"),
        [Shglh] = new(Shglh, "شگلح", "ح . گلتاش", "IRR1GOLG0101"),
        [Kariz] = new(Kariz, "کاریز", "بیمه زندگی کاریزما", "IRO1KRIZ0001"),
        [Rpouya] = new(Rpouya, "رپویا", "پویا", "IRO3PUYZ0001")
    };

    // ---- Reader ----

    [Fact]
    public void Reader_ReadsTheCapitalIncreaseColumn_AndEveryRowReconciles()
    {
        var disclosure = Read();

        Assert.Equal(46, disclosure.Lines.Count);
        Assert.All(disclosure.Lines, line => Assert.Equal(0m, line.ReconciliationDifference));
        Assert.DoesNotContain(disclosure.Issues, issue => issue.Code == "ROW_NOT_RECONCILED");
        var pouya = disclosure.Lines.Single(line => line.NormalizedName == "پویا");
        Assert.Equal((4_067m, 52_871m, 0m, 0m, 56_938m),
            (pouya.BeginningQuantity, pouya.CapitalIncreaseQuantity, pouya.PurchasedQuantity, pouya.SoldQuantity, pouya.EndingQuantity));
        Assert.Equal(FundEquitySecurityType.PreemptiveRight, disclosure.Lines.Single(line => line.RawName == "گلتاش (تقدم)").Kind);
        Assert.Equal(FundEquitySecurityType.OrdinaryEquity, disclosure.Lines.Single(line => line.RawName == "گلتاش").Kind);
    }

    // ---- The golden card (AC-01 … AC-09) ----

    [Fact]
    public void ShareAndRightsOfOneIssuer_AreTwoHoldings()
    {
        var card = GoldenCard();

        var share = card.Holdings.Single(item => item.Symbol == "شگل");
        Assert.Equal((9_121_483m, 9_121_483m), (share.BeginningQuantity, share.EndingQuantity));
        Assert.Equal(3.548m, Math.Round(share.EndingValue!.Value / BillionToman, 3));
        Assert.Equal(0.01835m, Math.Round(share.EndingWeight!.Value, 5));
        Assert.Equal(nameof(FundPositionChangeCause.None), share.Cause);
        Assert.Equal(0m, share.SaleAmount);

        var rights = card.Holdings.Single(item => item.Symbol == "شگلح");
        Assert.Equal(nameof(FundEquitySecurityType.PreemptiveRight), rights.Kind);
        Assert.Equal((57_000_000m, 47_878_517m), (rights.BeginningQuantity, rights.EndingQuantity));
        Assert.Equal(13.87m, Math.Round(rights.EndingValue!.Value / BillionToman, 2));
        Assert.Equal(0.07175m, Math.Round(rights.EndingWeight!.Value, 5));
        Assert.Equal(-16.0m, Math.Round(rights.QuantityChangePercent!.Value, 1));
        Assert.Equal(10.96m, Math.Round(rights.SaleAmount / BillionToman, 2));
        Assert.Equal(nameof(FundPositionChangeCause.Trading), rights.Cause);
    }

    [Fact]
    public void EveryOpenLine_KeepsItsEndQuantityAndValue()
    {
        var disclosure = Read();
        var card = GoldenCard();

        Assert.Equal(34, card.Holdings.Count);
        foreach (var line in disclosure.Lines.Where(line => line.EndingQuantity > 0))
        {
            var holding = card.Holdings.Single(item => item.Name == line.RawName);
            Assert.Equal(line.EndingQuantity, holding.EndingQuantity);
            Assert.Equal(line.EndingValue, holding.EndingValue);
        }
    }

    [Fact]
    public void CapitalIncrease_IsNotABuy()
    {
        var pouya = GoldenCard().Holdings.Single(item => item.Symbol == "رپویا");

        Assert.Equal(52_871m, pouya.CapitalIncreaseQuantity);
        Assert.Equal((0m, 0m), (pouya.PurchasedQuantity, pouya.SoldQuantity));
        Assert.Equal(nameof(FundPositionChangeCause.CorporateAction), pouya.Cause);
        Assert.Equal(1300m, Math.Round(pouya.QuantityChangePercent!.Value));
        Assert.Equal(0m, pouya.TradeChangePercent);
        Assert.Equal(0m, pouya.PurchaseAmount);
        Assert.Contains(nameof(FundPositionEvent.CapitalIncrease), pouya.Events!);
    }

    [Fact]
    public void RoundTrips_AreClosedWithinThePeriod_AndStayInTheTotals()
    {
        var card = GoldenCard();

        var closed = card.ClosedWithinPeriod!;
        Assert.Equal(5, closed.Count);
        Assert.Equal(9.484m, Math.Round(closed.Purchases / BillionToman, 3));
        Assert.Equal(9.643m, Math.Round(closed.Sales / BillionToman, 3));
        Assert.Equal(5, card.Counts.ClosedWithinPeriod);
        Assert.DoesNotContain(card.Holdings, item => closed.Items.Any(other => other.Key == item.Key));
        Assert.Contains(closed.Items, item => item.Name == "سنگ آهن گهرزمين" && item.PurchaseAmount > 0 && item.SaleAmount > 0);
        Assert.All(closed.Items, item => Assert.Equal(nameof(FundPositionEndState.ClosedWithinPeriod), item.EndState));
    }

    [Fact]
    public void Concentration_PerInstrumentAndPerIssuer()
    {
        var card = GoldenCard();

        Assert.Equal(new FundPortfolioConcentration(34, Math.Round(card.InstrumentConcentration!.TopTenWeight, 6)), card.InstrumentConcentration);
        Assert.Equal(64.26m, Math.Round(card.InstrumentConcentration.TopTenWeight * 100m, 2));
        Assert.Equal(34, card.HoldingsCount);
        Assert.Equal(33, card.IssuerConcentration!.Count);
        Assert.Equal(66.10m, Math.Round(card.IssuerConcentration.TopTenWeight * 100m, 2));
    }

    [Fact]
    public void RetiredSymbolLine_IsATransferToTheNewLine_NotATrade()
    {
        var card = GoldenCard();

        var kariz = card.Holdings.Single(item => item.Symbol == "کاریز");
        Assert.Equal("بيمه زندگي كاريزما", kariz.Name);
        Assert.Equal(nameof(FundPositionChangeCause.Transfer), kariz.Cause);
        Assert.Equal((13_647m, 13_647m), (kariz.BeginningQuantity, kariz.EndingQuantity));
        Assert.Equal((0m, 0m), (kariz.PurchaseAmount, kariz.SaleAmount));
        Assert.NotNull(kariz.Transfer);
        Assert.Equal(13_647m, kariz.Transfer!.Quantity);
        Assert.Equal(FundPortfolioCardBuilder.RetiredSymbolEvidence, kariz.Transfer.Evidence);
        Assert.Equal(1, card.Counts.Transfers);
        Assert.DoesNotContain(card.FullExits, item => item.Name.Contains("نمادقدیمی", StringComparison.Ordinal));
        Assert.Equal(354_391_838m, card.TransferPurchases);
        Assert.Equal(354_406_048m, card.TransferSales);
    }

    [Fact]
    public void Totals_AndMix_MatchTheReport()
    {
        var card = GoldenCard();

        Assert.Equal(193.34m, Math.Round(card.TotalAssets!.Value / BillionToman, 2));
        Assert.Equal(79.86m, Math.Round(card.Purchases / BillionToman, 2));
        Assert.Equal(124.04m, Math.Round(card.Sales / BillionToman, 2));
        Assert.Equal(89.61m, Math.Round(card.Mix.Equity * 100m, 2));
        Assert.Equal(1.11m, Math.Round(card.Mix.Deposits * 100m, 2));
        Assert.Equal(9.28m, Math.Round(card.Mix.Other * 100m, 2));
        Assert.True(card.Mix.EquityIncludesRights);
        Assert.Empty(card.DataQuality!);
    }

    [Fact]
    public void WhenTheMatcherPutsTheRightsLineOnTheShare_TheCardStillKeepsThemApart()
    {
        // Stored rows written before this change: «گلتاش (تقدم)» carries the share's instrument.
        var card = GoldenCard(rightsOnShare: true);

        var lines = card.Holdings.Where(item => item.Key.StartsWith($"i:{Shgl:N}", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.Contains(card.DataQuality!, item => item.Code == "KIND_COLLISION");
        Assert.Equal(34, card.HoldingsCount);
    }

    [Fact]
    public void Text_SaysWhatMovedEachHolding_InTheSameFiguresAsTheCard()
    {
        var card = GoldenCard();
        var text = FundPortfolioTextComposer.Compose(card);

        Assert.Contains("کل دارایی‌ها: ۱۹۳ میلیارد تومان", text);
        Assert.Contains("۳۴ نماد در پایان ماه؛ وزن ده نماد اول ۶۴٫۳٪", text);
        Assert.Contains("بر اساس شرکت ناشر: ۳۳ ناشر؛ وزن ده ناشر اول ۶۶٫۱٪", text);
        Assert.Contains("رپویا — افزایش ۱۳۰۰ درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره", text);
        Assert.Contains("معاملات بسته‌شده طی دوره: ۵ نماد؛ خرید ۹٫۴۸ میلیارد تومان و فروش ۹٫۶۴ میلیارد تومان", text);
        Assert.Contains("خرید ماه ۷۹٫۹ میلیارد تومان و فروش ماه ۱۲۴ میلیارد تومان", text);
        Assert.Contains("جابه‌جایی نماد", text);
        Assert.Contains("کاریز — انتقال از نماد قدیمی", text);
        Assert.DoesNotContain("۰ میلیارد", text);
    }

    // ---- Shared amount wording (AC-09; the frontend reads the same fixture) ----

    [Fact]
    public void AmountsAndWeights_FollowTheSharedFixture()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Shared", "fund-amount-format.json")));
        foreach (var item in fixture.RootElement.GetProperty("amounts").EnumerateArray())
            Assert.Equal((item.GetProperty("value").GetString()!, item.GetProperty("unit").GetString()!),
                FundAmountFormat.Amount(item.GetProperty("rial").GetDecimal()));
        foreach (var item in fixture.RootElement.GetProperty("weights").EnumerateArray())
            Assert.Equal(item.GetProperty("text").GetString(), FundAmountFormat.Weight((decimal)item.GetProperty("fraction").GetDouble()));
    }

    [Fact]
    public void ANonZeroAmount_IsNeverZero()
    {
        foreach (var rial in new[] { 1m, 9m, 10m, 9_999m, 10_000m, 9_999_999m, 10_000_000m, 1_000_000_000m, 9_999_999_999m })
            Assert.NotEqual("۰", FundAmountFormat.Amount(rial).Value);
    }

    // ---- Movement rules (synthetic) ----

    [Fact]
    public void TradesAndCapitalIncreaseTogether_AreMixed_WithBothParts()
    {
        var line = Line("فولاد", beginning: 1_000, ending: 2_500, purchased: 500, purchaseCost: 50, capitalIncrease: 1_000);

        var holding = Assert.Single(Build(line).Holdings);

        Assert.Equal(nameof(FundPositionChangeCause.Mixed), holding.Cause);
        Assert.Equal(150m, holding.QuantityChangePercent);
        Assert.Equal(50m, holding.TradeChangePercent);
        Assert.Equal(["Purchase", "CapitalIncrease"], holding.Events);
    }

    [Fact]
    public void AnUnexplainedDifference_IsUnknown_AndADataQualityItem()
    {
        var line = Line("فولاد", beginning: 1_000, ending: 1_700, purchased: 500, purchaseCost: 50);

        var card = Build(line);

        var holding = Assert.Single(card.Holdings);
        Assert.Equal(nameof(FundPositionChangeCause.Unknown), holding.Cause);
        Assert.Equal(200m, holding.UnexplainedQuantity);
        Assert.Equal(1, card.Counts.Unclear);
        Assert.Contains(card.DataQuality!, item => item.Code == "QUANTITY_NOT_RECONCILED" && item.Difference == 200m);
    }

    [Fact]
    public void SameNameAndQuantity_WithoutEvidence_AreNotMerged()
    {
        var exit = Line("بیمه نمونه (قدیم)", beginning: 100, ending: 0, sold: 100, proceeds: 10);
        var entry = Line("بیمه نمونه", beginning: 0, ending: 100, purchased: 100, purchaseCost: 10);

        var card = Build(exit, entry);

        Assert.Single(card.Holdings);
        Assert.Single(card.FullExits);
        Assert.All(card.FullExits.Concat(card.Holdings), item => Assert.True(item.PossibleTransfer));
        Assert.Equal(0, card.Counts.Transfers);
        Assert.Equal(10m, card.Purchases);
    }

    [Theory]
    [InlineData("ح . فولاد مبارکه")]
    [InlineData("فولاد مبارکه (تقدم)")]
    [InlineData("فولاد مبارکه (حق تقدم)")]
    [InlineData("حق تقدم فولاد مبارکه")]
    public void RightsSpellings_AreRights_AndNotAddedToTheShare(string rightsName)
    {
        var instrument = Guid.NewGuid();
        var share = Line("فولاد مبارکه", beginning: 100, ending: 100, instrumentId: instrument);
        var rights = Line(rightsName, beginning: 50, ending: 50, instrumentId: instrument,
            kind: FundInstrumentKindRule.Classify(FundDisclosureSection.Equity, FundSecurityName.Normalize(rightsName)));

        var card = Build(share, rights);

        Assert.Equal(FundEquitySecurityType.PreemptiveRight, rights.Kind);
        Assert.Equal(2, card.Holdings.Count);
    }

    [Fact]
    public void IssuerKey_ComesFromTheIsinIssuerCode()
    {
        Assert.Equal(FundIssuerKey.Of("IRO1GOLG0001", null, "a"), FundIssuerKey.Of("IRR1GOLG0101", null, "b"));
        Assert.NotEqual(FundIssuerKey.Of(null, null, "a"), FundIssuerKey.Of(null, null, "b"));
    }

    // ---- helpers ----

    private static FundMonthlyDisclosure Read() =>
        new MonthlyDisclosureWorkbookReader().Read(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FundPortfolio", "ebtekar-1405-08.xlsx")), "ebtekar.xlsx");

    /// <summary>The golden card with the instruments the resolver gives the four names under test.</summary>
    private static FundPortfolioCard GoldenCard(bool rightsOnShare = false)
    {
        var disclosure = Read();
        Guid? InstrumentOf(FundDisclosureLine line) => line.RawName switch
        {
            "گلتاش" => Shgl,
            "گلتاش (تقدم)" => rightsOnShare ? Shgl : Shglh,
            "بيمه زندگي كاريزما" => Kariz,
            "پويا" => Rpouya,
            _ => null
        };
        var source = new FundPortfolioCardSource(
            Guid.NewGuid(), disclosure.PeriodEndDate!.Value, disclosure.PeriodEndJalali, disclosure.PeriodStartJalali,
            DateTimeOffset.UnixEpoch, disclosure.TotalAssets,
            disclosure.Lines.Select(line => new FundPortfolioStoredLine(
                line.RawName, line.NormalizedName, line.Kind, InstrumentOf(line), line.BeginningQuantity, line.PurchasedQuantity,
                line.PurchaseCost, line.SoldQuantity, line.SaleProceeds, line.EndingQuantity, line.EndingValue, line.EndingWeight,
                line.CapitalIncreaseQuantity)).ToArray(),
            disclosure.Deposits.Select(deposit => deposit.EndingWeight).ToArray(),
            0);
        return FundPortfolioCardBuilder.Build(Ebtekar, source, [new FundPortfolioMonthRef(source.ReportId, source.PeriodEndDate, source.PeriodEndJalali)],
            new Dictionary<string, FundSecurityMapping>(), Instruments);
    }

    private static FundPortfolioStoredLine Line(
        string name, decimal beginning, decimal ending, decimal purchased = 0, decimal? purchaseCost = null, decimal sold = 0,
        decimal? proceeds = null, decimal capitalIncrease = 0, Guid? instrumentId = null,
        FundEquitySecurityType kind = FundEquitySecurityType.OrdinaryEquity) =>
        new(name, FundSecurityName.Normalize(name), kind, instrumentId, beginning, purchased, purchaseCost, sold, proceeds, ending,
            ending * 10m, ending > 0 ? 0.01m : 0m, capitalIncrease);

    private static FundPortfolioCard Build(params FundPortfolioStoredLine[] lines)
    {
        var source = new FundPortfolioCardSource(Guid.NewGuid(), new DateOnly(2026, 11, 21), "1405/08/30", "1405/07/30",
            DateTimeOffset.UnixEpoch, 1_000_000m, lines, [], 0);
        return FundPortfolioCardBuilder.Build(Ebtekar, source, [new FundPortfolioMonthRef(source.ReportId, source.PeriodEndDate, source.PeriodEndJalali)],
            new Dictionary<string, FundSecurityMapping>(), new Dictionary<Guid, FundInstrumentRef>());
    }
}
