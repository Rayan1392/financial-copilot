using System.Text.Json;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 199 phase 1 slice A. The golden test compares the engine with the independent Python reference
/// (tests/fixtures/technical-engine/reference.py → golden.json) at several bars, values at 1e-6 relative and every vote.
/// </summary>
public sealed class TechnicalEngine199Tests
{
    private static readonly Lazy<Golden> Fixture = new(Load);

    [Fact]
    public void Every_vote_value_and_signal_matches_the_reference()
    {
        var golden = Fixture.Value;
        var series = golden.Series();
        var checkedValues = 0;
        foreach (var check in golden.Checks)
        {
            var rating = RatingEngine.Evaluate(series, index: check.Index);
            foreach (var vote in rating.Votes)
            {
                var expectedSignal = check.Votes[vote.Name];
                Assert.True(
                    expectedSignal == (vote.Signal is { } signal ? (int)signal : null),
                    $"{vote.Name} at bar {check.Index}: expected {expectedSignal?.ToString() ?? "none"}, got {vote.Signal?.ToString() ?? "none"} ({vote.State})");

                if (check.Values[vote.Name] is { } expected && vote.Value is { } actual)
                {
                    AssertClose(expected, actual, $"{vote.Name} value at bar {check.Index}");
                    checkedValues++;
                }
            }
        }

        Assert.True(checkedValues > 200, $"only {checkedValues} values compared");
    }

    [Fact]
    public void Engine_indicators_match_the_reference()
    {
        var golden = Fixture.Value;
        var series = golden.Series();
        foreach (var check in golden.Checks.Where(check => check.Index >= 30))
        {
            var set = EngineIndicators.Evaluate(series, index: check.Index);
            AssertClose(check.Values["ATR14"]!.Value, set.Atr.Value!.Value, $"ATR at {check.Index}");
            AssertClose(check.Values["MFI14"]!.Value, set.Mfi.Value!.Value, $"MFI at {check.Index}");
            AssertClose(check.Values["OBV"]!.Value, set.Obv.Value!.Value, $"OBV at {check.Index}");
            AssertClose(check.Values["BB20Middle"]!.Value, set.BollingerMiddle.Value!.Value, $"BB middle at {check.Index}");
            AssertClose(check.Values["BB20Upper"]!.Value, set.BollingerUpper.Value!.Value, $"BB upper at {check.Index}");
            AssertClose(check.Values["BB20Lower"]!.Value, set.BollingerLower.Value!.Value, $"BB lower at {check.Index}");
            AssertClose(check.Values["Supertrend10-3"]!.Value, set.Supertrend.Value!.Value, $"Supertrend at {check.Index}");
        }
    }

    [Fact]
    public void Warm_up_hides_long_averages_and_the_needle_needs_the_coverage_rule()
    {
        var series = Fixture.Value.Series();

        // Bar 120: SMA/EMA 200 and SMA/EMA 100 (bar 120 has 121 bars, so 100 exists) → MA group 13 of 15.
        var early = RatingEngine.Evaluate(series, index: 120);
        Assert.Equal(VoteState.WarmUp, early.Votes.Single(vote => vote.Name == "SMA200").State);
        Assert.Null(early.Votes.Single(vote => vote.Name == "SMA200").Signal);
        Assert.Equal((13, 15), (early.MovingAverages.Present, early.MovingAverages.Applicable));
        Assert.True(early.MovingAverages.ShowNeedle); // 13 ≥ ceil(0.8 × 15) = 12

        // Bar 60: also SMA/EMA 100 missing → 11 of 15 < 12 → no needle, and the summary has no needle either.
        var earlier = RatingEngine.Evaluate(series, index: 60);
        Assert.Equal(11, earlier.MovingAverages.Present);
        Assert.False(earlier.MovingAverages.ShowNeedle);
        Assert.False(earlier.Summary.ShowNeedle);
        Assert.NotNull(earlier.MovingAverages.Value); // the value exists, the card just does not draw a needle

        // EMA 200 at bar 250 still converging (< 400 bars).
        Assert.Equal(VoteState.Converging, RatingEngine.Evaluate(series, index: 250).Votes.Single(vote => vote.Name == "EMA200").State);
    }

    [Fact]
    public void Missing_votes_are_not_counted_as_neutral()
    {
        var rating = RatingEngine.Evaluate(Fixture.Value.Series(), index: 60);
        var present = rating.Votes.Where(vote => vote.Group == RatingVoteGroup.MovingAverage && vote.Signal is not null).ToList();
        Assert.Equal(present.Average(vote => (int)vote.Signal!.Value), rating.MovingAverages.Value!.Value, 12);
        Assert.Equal(rating.MovingAverages.Present,
            rating.MovingAverages.NegativeVotes + rating.MovingAverages.NeutralVotes + rating.MovingAverages.PositiveVotes);
    }

    [Theory]
    [InlineData(-0.51, RatingLabel.StrongNegative)]
    [InlineData(-0.5, RatingLabel.Negative)]
    [InlineData(-0.1, RatingLabel.Neutral)]
    [InlineData(0.1, RatingLabel.Neutral)]
    [InlineData(0.11, RatingLabel.Positive)]
    [InlineData(0.5, RatingLabel.Positive)]
    [InlineData(0.51, RatingLabel.StrongPositive)]
    public void Labels_follow_the_tradingview_thresholds(double value, RatingLabel expected) =>
        Assert.Equal(expected, RatingEngine.LabelOf(value));

    [Fact]
    public void An_index_without_volume_has_no_vwma_vote_and_counts_14_applicable_averages()
    {
        var golden = Fixture.Value;
        var index = TechnicalSeries.FromArrays(golden.DateValues, golden.Open, golden.High, golden.Low, golden.Close, golden.Volume, hasVolume: false);
        var rating = RatingEngine.Evaluate(index);
        Assert.Equal(VoteState.NotApplicable, rating.Votes.Single(vote => vote.Name == "VWMA20").State);
        Assert.Equal(14, rating.MovingAverages.Applicable);
        Assert.Equal(VoteState.NotApplicable, EngineIndicators.Evaluate(index).Mfi.State);
    }

    [Fact]
    public void Missing_high_low_over_the_tolerance_makes_high_low_votes_unreliable_but_not_close_votes()
    {
        var golden = Fixture.Value;
        var defects = golden.Close.Select((_, i) => i >= golden.Close.Count - 5 ? BarDefectFlags.MissingOhlc : BarDefectFlags.None).ToList();
        var series = TechnicalSeries.FromArrays(golden.DateValues, golden.Open, golden.High, golden.Low, golden.Close, golden.Volume, defects: defects);
        var rating = RatingEngine.Evaluate(series);
        Assert.Equal(VoteState.Unreliable, rating.Votes.Single(vote => vote.Name == "WilliamsR14").State);
        Assert.Null(rating.Votes.Single(vote => vote.Name == "WilliamsR14").Signal);
        Assert.Equal(VoteState.Ok, rating.Votes.Single(vote => vote.Name == "RSI14").State);
        Assert.Equal(VoteState.Ok, rating.Votes.Single(vote => vote.Name == "SMA50").State);
    }

    [Fact]
    public void Weekly_series_groups_saturday_to_friday_weeks()
    {
        var series = Fixture.Value.Series();
        var weekly = series.ToWeekly();
        Assert.Equal(TechnicalTimeframe.Weekly, weekly.Timeframe);
        Assert.Equal(series.Close[^1], weekly.Close[^1]);
        Assert.Equal(series.Dates[^1], weekly.Dates[^1]);
        Assert.Equal(series.Volume.Sum(), weekly.Volume.Sum(), 6);
        Assert.InRange(weekly.Count, series.Count / 5, series.Count / 5 + 2);
        Assert.All(weekly.Dates.Zip(weekly.Dates.Skip(1)), pair => Assert.True(pair.First < pair.Second));
    }

    [Fact]
    public void Classic_and_camarilla_pivots_follow_the_formulas()
    {
        var classic = Pivots.Levels(PivotKind.Classic, PivotPeriod.Monthly, default, default, 100, 120, 90, 110, 111);
        Assert.Equal(320.0 / 3, classic.Pivot, 9);
        Assert.Equal(2 * 320.0 / 3 - 90, classic.R1, 9);
        Assert.Equal(320.0 / 3 - 30, classic.S2!.Value, 9);
        var camarilla = Pivots.Levels(PivotKind.Camarilla, PivotPeriod.Monthly, default, default, 100, 120, 90, 110, 111);
        Assert.Equal(110 + 1.1 * 30 / 4, camarilla.R3!.Value, 9);
        var woodie = Pivots.Levels(PivotKind.Woodie, PivotPeriod.Monthly, default, default, 100, 120, 90, 110, 111);
        Assert.Equal((120 + 90 + 2 * 111) / 4.0, woodie.Pivot, 9);
        var demark = Pivots.Levels(PivotKind.DeMark, PivotPeriod.Monthly, default, default, 100, 120, 90, 110, 111);
        Assert.Equal((2 * 120 + 90 + 110) / 4.0, demark.Pivot, 9); // close > open
        Assert.Null(demark.R2);

        var levels = Pivots.Evaluate(Fixture.Value.Series(), PivotPeriod.Monthly);
        Assert.Equal(5, levels.Count);
        Assert.True(levels[0].BasedOnTo < Fixture.Value.Series().Dates[^1]);

        // Shamsi months: 1404/01/01 is 2025-03-21, so a series to 2025-03-25 bases its monthly pivots on Esfand 1403.
        var days = Enumerable.Range(0, 60).Select(i => new DateOnly(2025, 1, 25).AddDays(i)).ToList();
        var flat = days.Select(_ => 100.0).ToList();
        var esfand = Pivots.Evaluate(TechnicalSeries.FromArrays(days, flat, flat, flat, flat, flat), PivotPeriod.Monthly);
        Assert.Equal((new DateOnly(2025, 2, 19), new DateOnly(2025, 3, 20)), (esfand[0].BasedOnFrom, esfand[0].BasedOnTo));

        // Daily levels come from the newest (closed) session; weekly from the newest week once its Wednesday is in,
        // otherwise from the week before. 2025-03-25 is a Tuesday: its week (Sat 03-22..) is still open.
        var daily = Pivots.Evaluate(TechnicalSeries.FromArrays(days, flat, flat, flat, flat, flat), PivotPeriod.Daily);
        Assert.Equal((days[^1], days[^1]), (daily[0].BasedOnFrom, daily[0].BasedOnTo));
        var weekly = Pivots.Evaluate(TechnicalSeries.FromArrays(days, flat, flat, flat, flat, flat), PivotPeriod.Weekly);
        Assert.Equal((new DateOnly(2025, 3, 15), new DateOnly(2025, 3, 21)), (weekly[0].BasedOnFrom, weekly[0].BasedOnTo));
        var toWednesday = days.Take(days.Count + 1).Append(new DateOnly(2025, 3, 26)).ToList();
        var flatWed = toWednesday.Select(_ => 100.0).ToList();
        var weeklyClosed = Pivots.Evaluate(TechnicalSeries.FromArrays(toWednesday, flatWed, flatWed, flatWed, flatWed, flatWed), PivotPeriod.Weekly);
        Assert.Equal((new DateOnly(2025, 3, 22), new DateOnly(2025, 3, 26)), (weeklyClosed[0].BasedOnFrom, weeklyClosed[0].BasedOnTo));
    }

    [Fact]
    public void Crossover_occurs_then_confirms_after_two_closes_or_a_one_percent_gap()
    {
        // SMA 3 of a falling then rising series: price crosses above on the bar after the low.
        double[] closes = [110, 108, 106, 104, 102, 100, 100.5, 101.6, 103, 104];
        var dates = Enumerable.Range(0, closes.Length).Select(i => new DateOnly(2026, 1, 3).AddDays(i)).ToList();
        var series = TechnicalSeries.FromArrays(dates, closes, closes, closes, closes, closes.Select(_ => 1.0).ToList());
        var events = MaCrossovers.Find(series, CrossPair.PriceOver(MaKind.Sma, 3), withinBars: 10);
        var cross = Assert.Single(events);
        Assert.Equal(CrossDirection.Up, cross.Direction);
        // SMA3 at bar 6 = 100.83 > 100.5; bar 7: SMA3 = 100.7, 101.6 is 0.9% above (< 1%) → occurred; bar 8 second close beyond → confirmed.
        Assert.Equal(dates[7], cross.OccurredOn);
        Assert.Equal(dates[8], cross.ConfirmedOn);
        Assert.False(cross.Failed);
        Assert.InRange(cross.DistancePercent, 0.8, 1.0);

        var golden = MaCrossovers.Find(Fixture.Value.Series(), CrossPair.Golden, withinBars: 400);
        Assert.All(golden, item => Assert.True(item.ConfirmedOn is null || item.ConfirmedOn >= item.OccurredOn));
        Assert.Throws<ArgumentOutOfRangeException>(() => MaCrossovers.Average(series, MaKind.Sma, 251));
    }

    [Fact]
    public void Supertrend_and_rvol_have_values_after_warm_up()
    {
        var set = EngineIndicators.Evaluate(Fixture.Value.Series());
        Assert.True(set.Supertrend.HasValue);
        Assert.Contains(set.SupertrendDirection.Value, new double?[] { 1, -1 });
        Assert.NotNull(set.SupertrendSince);
        Assert.True(set.BollingerUpper.Value > set.BollingerLower.Value);
    }

    private static void AssertClose(double expected, double actual, string what)
    {
        var tolerance = Math.Max(1e-6 * Math.Abs(expected), 1e-6);
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"{what}: expected {expected}, got {actual}");
    }

    private static Golden Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "TechnicalEngine", "golden.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var root = document.RootElement;
        static List<double> Numbers(JsonElement element) => element.EnumerateArray().Select(item => item.GetDouble()).ToList();
        static double? Number(JsonElement element) => element.ValueKind == JsonValueKind.Null ? null : element.GetDouble();
        var checks = root.GetProperty("checks").EnumerateArray().Select(check => new GoldenCheck(
            check.GetProperty("index").GetInt32(),
            check.GetProperty("votes").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.ValueKind == JsonValueKind.Null ? (int?)null : p.Value.GetInt32()),
            check.GetProperty("values").EnumerateObject().ToDictionary(p => p.Name, p => Number(p.Value)))).ToList();
        return new Golden(
            root.GetProperty("dates").EnumerateArray().Select(item => DateOnly.Parse(item.GetString()!)).ToList(),
            Numbers(root.GetProperty("open")),
            Numbers(root.GetProperty("high")),
            Numbers(root.GetProperty("low")),
            Numbers(root.GetProperty("close")),
            Numbers(root.GetProperty("volume")),
            checks);
    }

    private sealed record GoldenCheck(int Index, Dictionary<string, int?> Votes, Dictionary<string, double?> Values);

    private sealed record Golden(
        List<DateOnly> DateValues,
        List<double> Open,
        List<double> High,
        List<double> Low,
        List<double> Close,
        List<double> Volume,
        List<GoldenCheck> Checks)
    {
        public TechnicalSeries Series() => TechnicalSeries.FromArrays(DateValues, Open, High, Low, Close, Volume);
    }
}

public sealed class TechnicalEngineWarmUp199Tests
{
    /// <summary>A7: the coverage table's minimum bars (<see cref="TechnicalRatingVotes"/>) equal the engine's real warm-up.</summary>
    [Fact]
    public void Coverage_minimum_bars_equal_the_engine_warm_up()
    {
        var dates = Enumerable.Range(0, 260).Select(i => new DateOnly(2025, 1, 1).AddDays(i)).ToList();
        var random = new Random(7);
        var close = new List<double> { 1000 };
        for (var i = 1; i < dates.Count; i++)
            close.Add(Math.Round(close[^1] * (1 + (random.NextDouble() - 0.5) * 0.04)));
        var high = close.Select(price => price * 1.01).ToList();
        var low = close.Select(price => price * 0.99).ToList();
        var series = TechnicalSeries.FromArrays(dates, close, high, low, close, close.Select(_ => 1000.0).ToList());

        var mismatches = new List<string>();
        foreach (var vote in TechnicalRatingVotes.All)
        {
            var first = Enumerable.Range(0, series.Count)
                .First(index => RatingEngine.Evaluate(series, index: index).Votes.Single(item => item.Name == vote.Name).Signal is not null);
            if (first + 1 != vote.MinimumBars)
                mismatches.Add($"{vote.Name}: table {vote.MinimumBars}, engine {first + 1}");
        }

        Assert.True(mismatches.Count == 0, string.Join("; ", mismatches));
    }
}
