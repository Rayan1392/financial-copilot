using System.Text.Json;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 168, change «option-volume-columns» (BUG-078): the order volume beside a price is that of the level where the
/// fill starts, traded volume is a figure of its own, and no label says «حجم» alone.
/// </summary>
public sealed partial class OptionVolumeColumns168Tests
{
    // 2026-12-01 10:00 IRST.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-01T06:30:00Z");
    private static readonly DateOnly Today = new(2026, 12, 1);

    // ضملت9036 on the source's site, 2026-12-01.
    private static readonly (decimal Bid, long BidVolume, decimal Ask, long AskVolume)[] Book =
        [(702, 200, 724, 281), (650, 1, 725, 70), (630, 99, 735, 26), (501, 1000, 742, 132), (0, 0, 743, 109)];

    [Fact] // AC-01
    public void TopVolume_IsTheFirstLevel_WhateverTheQuantity()
    {
        var one = Row(Build(1), OptionComparisonView.Call);
        var many = Row(Build(300), OptionComparisonView.Call);
        var tooMany = Row(Build(700), OptionComparisonView.Call);

        Assert.Equal((724m, 281L), (one.FillPrice, one.TopVolume));
        Assert.Equal(((281m * 724 + 19m * 725) / 300, 281L), (many.FillPrice, many.TopVolume));
        Assert.Equal((OptionRowState.NotFillable, 281L, 618L), (tooMany.State, tooMany.TopVolume, tooMany.AvailableVolume));
    }

    [Fact] // AC-02
    public void TopVolume_OfACoveredCall_IsTheBidSide()
    {
        var row = Row(Build(1), OptionComparisonView.CoveredCall);

        Assert.Equal((702m, 200L), (row.FillPrice, row.TopVolume));
    }

    [Fact]
    public void TopVolume_SkipsALevelWithoutAnOrderOnTheSide_AndIsNullWithoutOne()
    {
        var gap = Row(Build(1, contracts: Contract([(100, 5, 0, 0), (90, 5, 130, 7)])), OptionComparisonView.Call);
        var noAsk = Row(Build(1, contracts: Contract([(100, 5, 0, 0)])), OptionComparisonView.Call);

        Assert.Equal((130m, 7L), (gap.FillPrice, gap.TopVolume));
        Assert.Null(noAsk.TopVolume);
    }

    [Fact]
    public void TradedVolume_IsOnEveryView_AndDoesNotNeedACurrentBook()
    {
        var stale = Row(Build(1, orderBookObservedAt: Now.AddDays(-1)), OptionComparisonView.Call);

        Assert.Equal(21_375, Row(Build(1), OptionComparisonView.Call).TradedVolume);
        Assert.Equal(21_375, Row(Build(1), OptionComparisonView.CoveredCall).TradedVolume);
        Assert.Equal(21_375, stale.TradedVolume);
        Assert.Null(stale.TopVolume);
        // Version 3 since the change «option-answer-refresh»; the two volumes came with version 2.
        Assert.Equal(3, Build(1).Version);
    }

    [Theory] // AC-04, AC-05
    [InlineData(OptionComparisonView.Call, " | حجم عرضه (سطر اول) 281 | حجم معاملات 21,375")]
    [InlineData(OptionComparisonView.CoveredCall, " | حجم تقاضا (سطر اول) 200 | حجم معاملات 21,375")]
    public void Text_NamesBothVolumes(OptionComparisonView view, string expected)
    {
        var text = OptionComparisonTextComposer.Compose(Build(1, view: view));

        Assert.Contains(expected, text);
        Assert.Contains(OptionComparisonWording.VolumeNote, text);
        Assert.DoesNotMatch(BareVolume(), text);
    }

    [Fact]
    public void Text_LeavesOutAnUnknownTradedVolume_AndShowsAKnownZero()
    {
        var unknown = OptionComparisonTextComposer.Compose(Build(1, contracts: Contract(Book) with { TradedVolume = null }));
        var zero = OptionComparisonTextComposer.Compose(Build(1, contracts: Contract(Book) with { TradedVolume = 0 }));

        Assert.DoesNotContain("حجم معاملات", unknown);
        Assert.Contains("| حجم معاملات 0", zero);
    }

    [Fact] // AC-06: an answer saved before the change.
    public void SavedVersion1_KeepsItsSumUnderItsTrueName()
    {
        var saved = JsonSerializer.SerializeToNode(Build(1), JsonSerializerOptions.Web)!.AsObject();
        saved["version"] = 1;
        var rows = saved["views"]!.AsArray()
            .SelectMany(view => view!["expiries"]!.AsArray())
            .SelectMany(expiry => expiry!["rows"]!.AsArray());
        foreach (var row in rows)
        {
            Assert.True(row!.AsObject().Remove("topVolume"));
            Assert.True(row.AsObject().Remove("tradedVolume"));
        }

        var text = OptionComparisonTextComposer.Compose(saved.Deserialize<OptionComparison>(JsonSerializerOptions.Web)!);

        Assert.Contains("| جمع حجم عرضه (تا ۵ سطر) 618", text);
        Assert.Contains(OptionComparisonWording.VolumeNoteVersion1, text);
        Assert.DoesNotContain("سطر اول", text);
        Assert.DoesNotContain("حجم معاملات", text);
    }

    [Fact] // AC-08
    public void Highlights_StillBreakTiesByTheWholeFillableVolume()
    {
        var deep = Contract([(0, 0, 544, 5), (0, 0, 600, 50)]) with { Symbol = "ضب" };
        var top = Contract([(0, 0, 544, 20)]) with { Symbol = "ضالف", TradedVolume = 1_000_000 };

        var rows = Build(1, contracts: [deep, top]).Views
            .Single(view => view.View == OptionComparisonView.Call).Expiries.Single().Rows;

        Assert.Contains(OptionHighlights.LowestEffectivePurchaseCost, rows.Single(row => row.Symbol == "ضب").Highlights);
    }

    [GeneratedRegex(@"\| حجم [0-9۰-۹]")]
    private static partial Regex BareVolume();

    private static OptionMarketContract Contract((decimal Bid, long BidVolume, decimal Ask, long AskVolume)[] levels) =>
        new("ضملت9036", OptionSide.Call, 1000, Today.AddDays(8), 1000, 302_395, 711,
            levels.Select((level, index) =>
            {
                Assert.True(OptionOrderBookLevel.TryCreate(
                    index + 1, level.Bid, level.BidVolume, 1, level.Ask, level.AskVolume, 1, out var created));
                return created!;
            }).ToArray(),
            Today, null, 21_375);

    private static OptionComparison Build(
        int quantity, OptionComparisonView view = OptionComparisonView.Call, DateTimeOffset? orderBookObservedAt = null,
        params OptionMarketContract[] contracts) =>
        OptionComparisonPolicy.Build(
            new OptionMarketSnapshot(
                "وبملت", "IRO1BMLT0001", new OptionUnderlyingQuote(1734, Today, Now), [Today.AddDays(8)],
                contracts.Length == 0 ? [Contract(Book)] : contracts, orderBookObservedAt ?? Now, Now),
            new OptionComparisonQuery("وبملت", view, quantity), new OptionAnswersOptions(), null);

    private static OptionComparisonRow Row(OptionComparison comparison, OptionComparisonView view) =>
        comparison.Views.Single(item => item.View == view).Expiries.Single().Rows.Single();
}
