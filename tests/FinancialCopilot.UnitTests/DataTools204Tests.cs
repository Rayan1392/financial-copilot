using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Domain.Financial.MarketFilters;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 204 phase 1: Market Filter Expression, as-of resolver, universe and screen_market.</summary>
public sealed class DataTools204ParserTests
{
    private const string OwnersQuestion = "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9";

    [Fact]
    public void OwnersQuestion_ParsesAndNormalizes()
    {
        var result = FilterExpression.Parse(OwnersQuestion);

        Assert.True(result.Succeeded, result.Error?.Message);
        var expression = result.Expression!;
        Assert.Equal("volume > 2 * avg(volume, 20) and close_pct[1] > 1 and close_pct > 0 and value > 5000000000", expression.Normalized);
        Assert.Equal(21, expression.LookbackBars); // today + the 20 days before it
        Assert.False(expression.ComparesPricesAcrossDays);
        Assert.Equal(["volume", "2 * avg(volume, 20)", "close_pct[1]", "close_pct", "value"],
            expression.Operands.Select(FilterPrinter.Print));
    }

    [Theory]
    [InlineData("volume > 2 * avg(volume, 20)", "volume > 2 * avg(volume, 20)")]
    [InlineData("VOLUME>1_000 && close_pct>0", "volume > 1000 and close_pct > 0")]
    [InlineData("value > ۵e۹", "value > 5000000000")]
    [InlineData("!(close_pct > 0) || last_pct < -2", "not close_pct > 0 or last_pct < -2")]
    [InlineData("close - (yclose - 1) > 0", "close - (yclose - 1) > 0")]
    [InlineData("(close_pct > 0 or last_pct > 0) and value > 1", "(close_pct > 0 or last_pct > 0) and value > 1")]
    [InlineData("avg(value, 5)[1] * 3 < value", "avg(value, 5)[1] * 3 < value")]
    [InlineData("close = last", "close == last")]
    [InlineData("count(close_pct > 0, 3) == 3", "count(close_pct > 0, 3) == 3")]
    public void Normalization_IsCanonical(string text, string normalized)
    {
        var result = FilterExpression.Parse(text);
        Assert.True(result.Succeeded, result.Error?.Message);
        Assert.Equal(normalized, result.Expression!.Normalized);
        // Printing is stable: the normalized text parses to the same text.
        Assert.Equal(normalized, FilterExpression.Parse(normalized).Expression!.Normalized);
    }

    [Theory]
    [InlineData("price > 100", "ambiguous_name", 0)]
    [InlineData("change > 1", "ambiguous_name", 0)]
    [InlineData("volumes > 1", "unknown_field", 0)]
    [InlineData("rsi(close, 14) > 70", "unknown_function", 0)]
    [InlineData("volume", "not_a_condition", 0)]
    [InlineData("volume > ", "unexpected_end", 9)]
    [InlineData("avg(volume, 300) > 1", "out_of_range", 12)]
    [InlineData("avg(volume, 2.5) > 1", "expected_integer", 12)]
    [InlineData("volume[251] > 1", "out_of_range", 7)]
    [InlineData("1 < volume < 2", "chained_comparison", 11)]
    [InlineData("(volume > 1) + 1 > 0", "type_mismatch", 13)]
    [InlineData("volume > 1 and 2", "type_mismatch", 11)]
    [InlineData("volume > 1 @ 2", "bad_character", 11)]
    [InlineData("avg(volume, 200)[100] > 1", "lookback_too_long", 0)]
    [InlineData("", "empty", 0)]
    public void Errors_CarryCodeAndPosition(string text, string code, int position)
    {
        var result = FilterExpression.Parse(text);
        Assert.False(result.Succeeded);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(position, result.Error.Position);
    }

    [Fact]
    public void AmbiguousPrice_SuggestsCloseOrLast()
    {
        var error = FilterExpression.Parse("price > 100").Error!;
        Assert.Contains("close", error.Message, StringComparison.Ordinal);
        Assert.Contains("last", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_AreEnforced()
    {
        var limits = new FilterLanguageLimits(MaxLength: 20, MaxNodes: 5);
        Assert.Equal("too_long", FilterExpression.Parse("volume > 1 and value > 2 and trades > 3", limits).Error!.Code);
        Assert.Equal("too_many_nodes", FilterExpression.Parse("volume+1+2+3>4", limits).Error!.Code);
    }

    [Theory]
    [InlineData("close > max(high, 20)", true, 0, 20)]
    [InlineData("close > max(high, 20)[1]", true, 0, 21)]
    [InlineData("close > yclose", false, 0, 0)]
    [InlineData("close_pct[1] > 1 and volume > avg(volume, 50)", false, 0, 0)]
    [InlineData("close[2] > 100", false, 2, 2)]
    [InlineData("close > close[1]", true, 0, 1)]
    public void PriceSpan_DetectsCrossDayPriceComparisons(string text, bool crossDay, int newest, int oldest)
    {
        var expression = FilterExpression.Parse(text).Expression!;
        Assert.Equal(crossDay, expression.ComparesPricesAcrossDays);
        if (expression.PriceSpan is { } span)
            Assert.Equal((newest, oldest), span);
    }

    [Fact]
    public void ParseValue_AcceptsNumbersOnly()
    {
        Assert.True(FilterExpressionParser.ParseValue("volume / avg(volume, 20)").Succeeded);
        Assert.Equal("not_a_value", FilterExpressionParser.ParseValue("volume > 1").Error!.Code);
    }
}

public sealed class DataTools204EvaluatorTests
{
    [Fact]
    public void OwnersQuestion_MatchesOnlyTheRightSeries()
    {
        var expression = FilterExpression.Parse(
            "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9").Expression!;

        // 20 days of volume 1,000; today 5,000 → avg = (19*1000+5000)/20 = 1,200; 5,000 > 2,400.
        var hit = Series.Build(21, (offset, bar) => offset switch
        {
            0 => bar with { Volume = 5_000, Value = 6e9, Close = 102, Yclose = 100 },
            1 => bar with { Close = 101.5, Yclose = 100 },
            _ => bar
        });
        Assert.Equal(FilterMatch.Match, FilterEvaluator.Evaluate(expression, hit).Match);

        // Yesterday +1% exactly is not > 1.
        var edge = Series.Build(21, (offset, bar) => offset switch
        {
            0 => bar with { Volume = 5_000, Value = 6e9, Close = 102, Yclose = 100 },
            1 => bar with { Close = 101, Yclose = 100 },
            _ => bar
        });
        Assert.Equal(FilterMatch.NoMatch, FilterEvaluator.Evaluate(expression, edge).Match);

        // Value in tomans (5e8) would not pass a rial threshold.
        var small = Series.Build(21, (offset, bar) => offset switch
        {
            0 => bar with { Volume = 5_000, Value = 5e8, Close = 102, Yclose = 100 },
            1 => bar with { Close = 102, Yclose = 100 },
            _ => bar
        });
        Assert.Equal(FilterMatch.NoMatch, FilterEvaluator.Evaluate(expression, small).Match);
    }

    [Fact]
    public void MissingDay_CountsZeroVolume_AndUnknownPrice()
    {
        var series = Series.Build(6, (offset, bar) => offset == 2 ? null : bar with { Volume = 100 });
        Assert.Equal(80, FilterEvaluator.Value(FilterExpression.Parse("avg(volume,5) > 0").Expression!.Operands[0], series));
        // Windows cover the 5 days before the evaluated day. 1 of 5 price bars unknown = 20%: still known.
        Assert.Equal(100, FilterEvaluator.Value(FilterExpressionParser.ParseValue("avg(close, 5)").Expression!.Root, series));
        // 2 of 5 unknown = 40% > 20%: unknown.
        var sparse = Series.Build(6, (offset, bar) => offset is 1 or 2 ? null : bar);
        Assert.Null(FilterEvaluator.Value(FilterExpressionParser.ParseValue("avg(close, 5)").Expression!.Root, sparse));
        Assert.Equal(FilterMatch.Unknown, FilterEvaluator.Evaluate(FilterExpression.Parse("close[1] > 0").Expression!, sparse).Match);
    }

    [Fact]
    public void ThreeValuedLogic_FalseWinsOverUnknown()
    {
        var series = Series.Build(2, (offset, bar) => offset == 1 ? null : bar);
        Assert.Equal(FilterMatch.NoMatch,
            FilterEvaluator.Evaluate(FilterExpression.Parse("close[1] > 0 and volume > 1e12").Expression!, series).Match);
        Assert.Equal(FilterMatch.Match,
            FilterEvaluator.Evaluate(FilterExpression.Parse("close[1] > 0 or volume > 0").Expression!, series).Match);
        var outcome = FilterEvaluator.Evaluate(FilterExpression.Parse("close[1] > 0 and volume > 0").Expression!, series);
        Assert.Equal((FilterMatch.Unknown, FilterUnknownReasons.MissingData), (outcome.Match, outcome.UnknownReason));
    }

    [Fact]
    public void ShortHistory_IsInsufficient_AndDivisionByZero_IsUnknown()
    {
        var series = Series.Build(3, (_, bar) => bar);
        Assert.Equal(FilterUnknownReasons.InsufficientHistory,
            FilterEvaluator.Evaluate(FilterExpression.Parse("avg(volume, 5) > 0").Expression!, series).UnknownReason);
        var zero = Series.Build(1, (_, bar) => bar with { Trades = 0 });
        Assert.Equal(FilterUnknownReasons.DivisionByZero,
            FilterEvaluator.Evaluate(FilterExpression.Parse("value / trades > 1").Expression!, zero).UnknownReason);
    }

    [Fact]
    public void WindowFunctions_AndCount()
    {
        var series = Series.Build(5, (offset, bar) => bar with { Volume = offset + 1, Close = 100 + offset, Yclose = 100 + offset - (offset == 0 ? 1 : -1) });
        double? Value(string text) => FilterEvaluator.Value(FilterExpressionParser.ParseValue(text).Expression!.Root, series);
        // Statistics exclude the evaluated day: the 4 previous days have volumes 2..5.
        Assert.Equal(14, Value("sum(volume, 4)"));
        Assert.Equal(2, Value("min(volume, 4)"));
        Assert.Equal(5, Value("max(volume, 4)"));
        Assert.Equal(3.5, Value("median(volume, 4)"));
        Assert.Equal(Math.Sqrt(5d / 3), Value("std(volume, 4)")!.Value, 10);
        Assert.Equal(4, Value("max(volume, 2)[1]"));
        Assert.Equal(3, Value("avg(volume, 3)"));
        Assert.Equal(1, Value("count(close_pct > 0, 4)"));
        Assert.Equal(5, Value("abs(-5)"));
    }

    internal sealed record Bar(double? Close, double? Yclose, double Volume, double Value, double Trades)
    {
        public static Bar Default { get; } = new(100, 100, 1_000, 1e9, 10);
    }

    internal sealed class Series(IReadOnlyList<Bar?> bars) : IInstrumentBarSeries
    {
        public int Length => bars.Count;

        public static Series Build(int length, Func<int, Bar, Bar?> shape) =>
            new(Enumerable.Range(0, length).Select(offset => shape(offset, Bar.Default)).ToList());

        public double? Get(BarField field, int offset)
        {
            var bar = bars[offset];
            if (bar is null)
                return field is BarField.Volume or BarField.Value or BarField.Trades ? 0 : null;
            return field switch
            {
                BarField.Close or BarField.Last or BarField.Open or BarField.High or BarField.Low => bar.Close,
                BarField.YesterdayClose => bar.Yclose,
                BarField.ClosePercent or BarField.LastPercent => bar.Close is { } c && bar.Yclose is { } y ? (c - y) / y * 100 : null,
                BarField.Volume => bar.Volume,
                BarField.Value => bar.Value,
                BarField.Trades => bar.Trades,
                _ => null
            };
        }
    }
}

public sealed class DataTools204ToolTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    [Fact]
    public void AsOf_SessionStates_UseTehranTime()
    {
        var latest = new DateOnly(2026, 12, 8);
        // 2026-12-09 is a Wednesday. 05:00 UTC = 08:30 Tehran.
        Assert.Equal(MarketSessionState.PreOpen, MarketAsOfResolver.SessionState(Tehran(2026, 12, 9, 5, 0), Wednesday, latest));
        Assert.Equal(MarketSessionState.Open, MarketAsOfResolver.SessionState(Tehran(2026, 12, 9, 6, 0), Wednesday, latest));
        Assert.Equal(MarketSessionState.ClosedPendingEod, MarketAsOfResolver.SessionState(Tehran(2026, 12, 9, 10, 0), Wednesday, latest));
        Assert.Equal(MarketSessionState.ClosedFinal, MarketAsOfResolver.SessionState(Tehran(2026, 12, 9, 10, 0), Wednesday, Wednesday));
        Assert.Equal(MarketSessionState.NonTradingDay,
            MarketAsOfResolver.SessionState(Tehran(2026, 12, 10, 10, 0), new DateOnly(2026, 12, 10), Wednesday));
    }

    [Theory]
    [InlineData("2026-12-09", 2026, 12, 9)]
    [InlineData("1405/09/18", 2026, 12, 9)]
    [InlineData("۱۴۰۵/۰۹/۱۸", 2026, 12, 9)]
    public void Dates_AcceptGregorianAndJalali(string text, int year, int month, int day)
    {
        Assert.True(MarketAsOfResolver.TryParseDate(text, out var date));
        Assert.Equal(new DateOnly(year, month, day), date);
        Assert.Equal("1405/09/18", MarketAsOfResolver.ToJalali(new DateOnly(2026, 12, 9)));
    }

    [Fact]
    public async Task AsOf_PreOpen_UsesTheLastStoredDay_AndSaysWhy()
    {
        var reader = new FakeReader([new DateOnly(2026, 12, 9)]);
        // Saturday 2026-12-12 08:00 Tehran = 04:30 UTC.
        var resolver = new MarketAsOfResolver(reader, new FixedTime(new DateTimeOffset(2026, 12, 12, 4, 30, 0, TimeSpan.Zero)));

        var (asOf, error) = await resolver.ResolveAsync(null, CancellationToken.None);

        Assert.Null(error);
        Assert.Equal(new DateOnly(2026, 12, 9), asOf!.TradingDate);
        Assert.Equal("pre_open", asOf.SessionStateCode);
        Assert.Contains("1405/09/18", asOf.ReasonFa, StringComparison.Ordinal);
        Assert.Contains("not opened", asOf.Reason, StringComparison.Ordinal);
        Assert.True(asOf.TradingDateFinal);
    }

    [Fact]
    public void AsOf_TodayIsFinalOnlyAfterItsBarsAreStored()
    {
        var today = new DateOnly(2026, 12, 9);
        Assert.True(MarketAsOfResolver.IsFinal(today.AddDays(-1), today, MarketSessionState.Open));
        Assert.False(MarketAsOfResolver.IsFinal(today, today, MarketSessionState.Open));
        Assert.False(MarketAsOfResolver.IsFinal(today, today, MarketSessionState.ClosedPendingEod));
        Assert.True(MarketAsOfResolver.IsFinal(today, today, MarketSessionState.ClosedFinal));
    }

    [Theory]
    [InlineData("فولاد مباركه", "فولاد مبارکه")]
    [InlineData("وكغدير", "وکغدیر")]
    [InlineData("سايپا", "سایپا")]
    [InlineData("", "")]
    public void Symbols_UsePersianLetters(string stored, string shown) =>
        Assert.Equal(shown, DataToolText.PersianLetters(stored));

    [Fact]
    public void Universe_UsesIsinRule()
    {
        var share = Instrument("IRO1FOLD0001");
        Assert.True(MarketUniversePolicy.Includes(MarketUniverse.Shares, share, null));
        Assert.False(MarketUniversePolicy.Includes(MarketUniverse.Shares, Instrument("IRR1FOLD0101"), null));
        Assert.False(MarketUniversePolicy.Includes(MarketUniverse.Shares, Instrument("IRO1FOLD0001") with { IsOptionContract = true }, null));
        Assert.False(MarketUniversePolicy.Includes(MarketUniverse.Shares, Instrument("IRO1FOLD0001") with { IsActive = false }, null));
        Assert.True(MarketUniversePolicy.Includes(MarketUniverse.Etfs, Instrument("IRT1AGAH0001"), null));
        Assert.False(MarketUniversePolicy.Includes(MarketUniverse.Shares, share, ["IFB"]));
        Assert.Equal("right", MarketUniversePolicy.KindOf(Instrument("IRR1FOLD0101")));
        Assert.False(MarketUniversePolicy.TryParse("gold", out _, out var error));
        Assert.Equal("bad_universe", error!.Code);
    }

    [Fact]
    public async Task Screen_FindsMatches_ExcludesAdjustedPriceSpans_AndIsDeterministic()
    {
        var days = Enumerable.Range(0, 25).Select(i => Wednesday.AddDays(-i)).ToList();
        var a = Instrument("IRO1AAAA0001", "الف");
        var b = Instrument("IRO1BBBB0001", "ب");
        var c = Instrument("IRO1CCCC0001", "ج");
        var etf = Instrument("IRT1ETFX0001", "صندوق");
        var bars = new List<DailyBar>();
        foreach (var (instrument, todayValue) in new[] { (a, 9e9m), (b, 7e9m), (c, 8e9m), (etf, 9e9m) })
        {
            for (var i = 0; i < days.Count; i++)
            {
                var close = i == 1 ? 102m : 100m;
                bars.Add(new DailyBar(instrument.Id, days[i], i == 0 ? 103 : close, i == 0 ? 103 : close, 100, 100, 104, 99,
                    i == 0 ? 5_000 : 1_000, i == 0 ? todayValue : 1e9m, 50));
            }
        }

        var reader = new FakeReader(days) { Instruments = [a, b, c, etf], Bars = bars, Adjustments = [new PriceAdjustmentMark(c.Id, days[3], 0.9m)] };
        var tool = Tool(reader);
        var request = new ScreenMarketRequest("volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9");

        var first = await tool.ExecuteAsync(request, CancellationToken.None);
        var second = await tool.ExecuteAsync(request, CancellationToken.None);

        Assert.Null(first.Error);
        Assert.Equal(["الف", "ج", "ب"], first.Rows.Select(row => row.Symbol));
        Assert.Equal(first.Rows.Select(row => row.Symbol), second.Rows.Select(row => row.Symbol));
        Assert.Equal(3, first.UniverseCount);
        Assert.Equal("2026-12-09", first.AsOf!.TradingDate);
        Assert.Equal("IRR", first.Units.Money);
        Assert.True(first.Rows.Single(row => row.Symbol == "ج").AdjustmentInWindow);
        Assert.Equal(2, first.Rows[0].Explain["close_pct[1]"]);

        // A cross-day price comparison excludes the instrument with an adjustment in the span.
        var breakout = await tool.ExecuteAsync(new ScreenMarketRequest("close > max(high, 20) - 2"), CancellationToken.None);
        Assert.Equal(["الف", "ب"], breakout.Rows.Select(row => row.Symbol).Order(StringComparer.Ordinal));
        Assert.Equal(1, breakout.Excluded[FilterUnknownReasons.PriceAdjustmentInWindow]);

        var ambiguous = await tool.ExecuteAsync(new ScreenMarketRequest("price > 1"), CancellationToken.None);
        Assert.Equal("expression_ambiguous_name", ambiguous.Error!.Code);

        var sorted = await tool.ExecuteAsync(request with { Sort = "value", SortDescending = false, Limit = 2 }, CancellationToken.None);
        Assert.Equal(["ب", "ج"], sorted.Rows.Select(row => row.Symbol));
        Assert.Equal(2, sorted.NextOffset);
    }

    [Fact]
    public async Task Screen_AdjustedBasis_EvaluatesAcrossAdjustments_AndNamesMissingFactors()
    {
        var days = Enumerable.Range(0, 25).Select(i => Wednesday.AddDays(-i)).ToList();
        var a = Instrument("IRO1AAAA0001", "الف");
        var b = Instrument("IRO1BBBB0001", "ب");
        var c = Instrument("IRO1CCCC0001", "ج");
        var bars = new List<DailyBar>();
        foreach (var instrument in new[] { a, b, c })
        {
            for (var i = 0; i < days.Count; i++)
                bars.Add(new DailyBar(instrument.Id, days[i], i == 0 ? 103 : 100, i == 0 ? 103 : 100, 100, 100, 104, 99,
                    1_000, 1e9m, 50));
        }

        // ج had a 10% adjustment effective days[2]; its stored factors are 0.9 before it. ب has no adjusted bars.
        var factors = days.Select((day, i) => new AdjustmentFactorMark(a.InsCode, day, 1m))
            .Concat(days.Select((day, i) => new AdjustmentFactorMark(c.InsCode, day, i >= 3 ? 0.9m : 1m)))
            .ToList();
        var reader = new FakeReader(days)
        {
            Instruments = [a, b, c], Bars = bars, Factors = factors,
            Adjustments = [new PriceAdjustmentMark(c.Id, days[2], 0.9m)]
        };
        var tool = Tool(reader);
        var request = new ScreenMarketRequest("close > max(high, 20) - 2");

        var raw = await tool.ExecuteAsync(request, CancellationToken.None);
        Assert.Equal("raw", raw.PriceBasis);
        Assert.Equal(1, raw.Excluded[FilterUnknownReasons.PriceAdjustmentInWindow]);

        var adjusted = await tool.ExecuteAsync(request with { PriceBasis = "adjusted" }, CancellationToken.None);
        Assert.Null(adjusted.Error);
        Assert.Equal("adjusted", adjusted.PriceBasis);
        Assert.Equal(["الف", "ج"], adjusted.Rows.Select(row => row.Symbol).Order(StringComparer.Ordinal));
        Assert.False(adjusted.Excluded.ContainsKey(FilterUnknownReasons.PriceAdjustmentInWindow));
        Assert.Equal(1, adjusted.Excluded[FilterUnknownReasons.NoAdjustedBars]);
        Assert.Equal(103, adjusted.Rows.Single(row => row.Symbol == "ج").Close);
        Assert.Equal(102, adjusted.Rows.Single(row => row.Symbol == "ج").Explain["max(high, 20) - 2"]);
        Assert.Contains(ScreenMarketTool.AdjustedSource, adjusted.DataSources);

        var bad = await tool.ExecuteAsync(request with { PriceBasis = "nominal" }, CancellationToken.None);
        Assert.Equal("bad_price_basis", bad.Error!.Code);
    }

    [Fact]
    public async Task Screen_LoadsOnlyTheUniversesInstruments()
    {
        var days = Enumerable.Range(0, 5).Select(i => Wednesday.AddDays(-i)).ToList();
        var share = Instrument("IRO1AAAA0001", "الف");
        var option = new MarketInstrument(Guid.NewGuid(), 777, "IRO9AAAA0001", "ضالف", "اختیار الف", "TSE", "O", true, true);
        var bars = new[] { share, option }
            .SelectMany(instrument => days.Select(day => new DailyBar(instrument.Id, day, 100, 100, 100, 100, 101, 99, 1_000, 1e9m, 5)))
            .ToList();
        var reader = new FakeReader(days) { Instruments = [share, option], Bars = bars };

        var result = await Tool(reader).ExecuteAsync(
            new ScreenMarketRequest("close >= close[3]", PriceBasis: "adjusted"), CancellationToken.None);

        Assert.Null(result.Error);
        Assert.Equal([share.Id], reader.BarRequests.Single()!);
        Assert.Equal([share.InsCode], reader.FactorRequests.Single()!);
    }

    private static ScreenMarketTool Tool(FakeReader reader) =>
        new(reader, new MarketAsOfResolver(reader, new FixedTime(new DateTimeOffset(2026, 12, 12, 4, 30, 0, TimeSpan.Zero))), new DataToolsOptions());

    private static MarketInstrument Instrument(string isin, string symbol = "نماد") =>
        new(Guid.NewGuid(), Math.Abs(isin.GetHashCode(StringComparison.Ordinal)), isin, symbol, symbol + " نام", "TSE", "A", true, false);

    private static DateTimeOffset Tehran(int year, int month, int day, int utcHour, int utcMinute) =>
        new DateTimeOffset(year, month, day, utcHour, utcMinute, 0, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(3.5));

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader(IReadOnlyList<DateOnly> days) : IMarketDataReader
    {
        private readonly DateOnly[] calendar = days.Order().ToArray();

        public IReadOnlyList<MarketInstrument> Instruments { get; init; } = [];
        public IReadOnlyList<DailyBar> Bars { get; init; } = [];
        public IReadOnlyList<PriceAdjustmentMark> Adjustments { get; init; } = [];
        public IReadOnlyList<AdjustmentFactorMark> Factors { get; init; } = [];
        public List<IReadOnlyCollection<Guid>?> BarRequests { get; } = [];
        public List<IReadOnlyCollection<long>?> FactorRequests { get; } = [];

        public Task<IReadOnlyList<DateOnly>> GetTradingDaysAsync(DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(calendar.Where(day => day <= onOrBefore).OrderDescending().Take(count).ToList());

        public Task<IReadOnlyList<DateOnly>> GetTradingDaysBetweenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DateOnly>>(calendar.Where(day => day >= from && day <= to).ToList());

        public Task<IReadOnlyList<MarketInstrument>> GetInstrumentsAsync(CancellationToken cancellationToken) => Task.FromResult(Instruments);

        public Task<IReadOnlyList<DailyBar>> GetBarsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken)
        {
            BarRequests.Add(instrumentIds);
            return Task.FromResult<IReadOnlyList<DailyBar>>(Bars.Where(bar => bar.Date >= from && bar.Date <= to &&
                (instrumentIds is null || instrumentIds.Contains(bar.InstrumentId))).ToList());
        }

        public Task<IReadOnlyList<DailyBar>> GetLatestBarsAsync(Guid instrumentId, DateOnly onOrBefore, int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyBar>>(Bars.Where(bar => bar.InstrumentId == instrumentId && bar.Date <= onOrBefore)
                .OrderByDescending(bar => bar.Date).Take(count).ToList());

        public Task<IReadOnlyList<AdjustmentFactorMark>> GetAdjustmentFactorsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<long>? insCodes, CancellationToken cancellationToken)
        {
            FactorRequests.Add(insCodes);
            return Task.FromResult<IReadOnlyList<AdjustmentFactorMark>>(Factors.Where(mark => mark.Date >= from && mark.Date <= to &&
                (insCodes is null || insCodes.Contains(mark.InsCode))).ToList());
        }

        public Task<IReadOnlyList<PriceAdjustmentMark>> GetAdjustmentsAsync(DateOnly from, DateOnly to, IReadOnlyCollection<Guid>? instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceAdjustmentMark>>(Adjustments.Where(mark => mark.EffectiveDate >= from && mark.EffectiveDate <= to &&
                (instrumentIds is null || instrumentIds.Contains(mark.InstrumentId))).ToList());

        public Task<IReadOnlyDictionary<Guid, DateOnly>> GetLastBarDatesAsync(IReadOnlyCollection<Guid> instrumentIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, DateOnly>>(Bars.Where(bar => instrumentIds.Contains(bar.InstrumentId))
                .GroupBy(bar => bar.InstrumentId).ToDictionary(group => group.Key, group => group.Max(bar => bar.Date)));
    }
}
