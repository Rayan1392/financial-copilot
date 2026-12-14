namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

/// <summary>A vote's signal: TradingView's −1 / 0 / +1 («منفی / خنثی / مثبت»).</summary>
public enum VoteSignal
{
    Negative = -1,
    Neutral = 0,
    Positive = 1
}

/// <summary>Why a vote has or has no value on the evaluated bar.</summary>
public enum VoteState
{
    Ok,

    /// <summary>Computed, but its window has a few defective bars within the B7 tolerance.</summary>
    Degraded,

    /// <summary>Computed; an EMA-type value still converging (fewer than 2 × period bars).</summary>
    Converging,

    /// <summary>Not enough bars yet.</summary>
    WarmUp,

    /// <summary>Too many defective bars in the window (B7): no value.</summary>
    Unreliable,

    /// <summary>The instrument has no data this vote needs (volume for an index).</summary>
    NotApplicable
}

/// <param name="Value">The indicator value the rule read (for MA votes the average; for oscillators the main line).</param>
public sealed record VoteResult(string Name, RatingVoteGroup Group, VoteSignal? Signal, double? Value, VoteState State)
{
    public bool HasSignal => Signal is not null;
    public bool IsApplicable => State != VoteState.NotApplicable;
}

/// <summary>Rating labels with TradingView thresholds; Persian labels are «منفی قوی … مثبت قوی».</summary>
public enum RatingLabel
{
    StrongNegative,
    Negative,
    Neutral,
    Positive,
    StrongPositive
}

/// <param name="Value">Mean of the present votes (−1…+1); null when no vote has a value.</param>
/// <param name="Present">Votes with a value («n»).</param>
/// <param name="Applicable">Votes applicable to the instrument («m»).</param>
/// <param name="ShowNeedle">Coverage rule met (OQ-487): at least the configured share of applicable votes present.</param>
public sealed record GroupRating(double? Value, RatingLabel? Label, int Present, int Applicable, int NegativeVotes, int NeutralVotes, int PositiveVotes, bool ShowNeedle);

public sealed record TechnicalRating(
    DateOnly AsOf,
    TechnicalTimeframe Timeframe,
    PriceBasis Basis,
    GroupRating Oscillators,
    GroupRating MovingAverages,
    GroupRating Summary,
    IReadOnlyList<VoteResult> Votes);

/// <summary>Configurable rating parameters (OQ-487 and the trend filter of two oscillator rules).</summary>
/// <param name="GaugeCoverageShare">A group shows its needle with at least this share of its applicable votes (OQ-487: 0.8).</param>
/// <param name="TrendMaLength">
/// Uptrend/downtrend for the Stochastic RSI and Bull Bear Power rules: close above/below the SMA of this length. TradingView
/// does not publish its trend test; to be checked against the owner's TradingView screenshots (A7).
/// </param>
public sealed record RatingSettings(double GaugeCoverageShare = 0.8, int TrendMaLength = 50, DefectTolerance? Tolerance = null)
{
    public static readonly RatingSettings Default = new();
    public DefectTolerance DefectTolerance => Tolerance ?? DefectTolerance.Default;
}

/// <summary>
/// Feature 199 phase 1 A2/A4: TradingView's 26 rating votes with its parameters and rules (design §1, §5.1), and the
/// group/summary rating with the coverage rule (§5.3). Missing votes are never counted as neutral.
/// </summary>
public static class RatingEngine
{
    private static readonly int[] MaLengths = [10, 20, 30, 50, 100, 200];

    public static RatingLabel LabelOf(double value) =>
        value < -0.5 ? RatingLabel.StrongNegative
        : value < -0.1 ? RatingLabel.Negative
        : value <= 0.1 ? RatingLabel.Neutral
        : value <= 0.5 ? RatingLabel.Positive
        : RatingLabel.StrongPositive;

    /// <summary>Rating of the bar at <paramref name="index"/> (default: newest).</summary>
    public static TechnicalRating Evaluate(TechnicalSeries series, RatingSettings? settings = null, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        if (series.Count == 0)
            throw new ArgumentException("The series has no bars.", nameof(series));
        settings ??= RatingSettings.Default;
        var at = index ?? series.Count - 1;
        if (at < 0 || at >= series.Count)
            throw new ArgumentOutOfRangeException(nameof(index));

        var context = new VoteContext(series, settings, at);
        var votes = new List<VoteResult>(26);
        foreach (var length in MaLengths)
            votes.Add(context.MaVote($"SMA{length}", Ta.Sma(context.Close, length), length, IndicatorFamily.CloseBased, converging: false));
        foreach (var length in MaLengths)
            votes.Add(context.MaVote($"EMA{length}", Ta.Ema(context.Close, length), length, IndicatorFamily.CloseBased, converging: true));
        votes.Add(context.MaVote("Hull9", Ta.Hma(context.Close, 9), 9, IndicatorFamily.CloseBased, converging: false));
        votes.Add(series.HasVolume
            ? context.MaVote("VWMA20", Ta.Vwma(context.Close, context.Volume, 20), 20, IndicatorFamily.Volume, converging: false)
            : new VoteResult("VWMA20", RatingVoteGroup.MovingAverage, null, null, VoteState.NotApplicable));
        votes.Add(context.Ichimoku());

        votes.Add(context.Rsi());
        votes.Add(context.Stochastic());
        votes.Add(context.Cci());
        votes.Add(context.Adx());
        votes.Add(context.AwesomeOscillator());
        votes.Add(context.Momentum());
        votes.Add(context.Macd());
        votes.Add(context.StochRsi());
        votes.Add(context.WilliamsR());
        votes.Add(context.BullBearPower());
        votes.Add(context.UltimateOscillator());

        var oscillators = Group(votes.Where(vote => vote.Group == RatingVoteGroup.Oscillator).ToList(), settings);
        var averages = Group(votes.Where(vote => vote.Group == RatingVoteGroup.MovingAverage).ToList(), settings);
        double? summaryValue = oscillators.Value is { } osc && averages.Value is { } ma ? (osc + ma) / 2 : null;
        var summary = new GroupRating(
            summaryValue,
            summaryValue is { } value ? LabelOf(value) : null,
            oscillators.Present + averages.Present,
            oscillators.Applicable + averages.Applicable,
            oscillators.NegativeVotes + averages.NegativeVotes,
            oscillators.NeutralVotes + averages.NeutralVotes,
            oscillators.PositiveVotes + averages.PositiveVotes,
            oscillators.ShowNeedle && averages.ShowNeedle && summaryValue is not null);

        return new TechnicalRating(series.Dates[at], series.Timeframe, series.Basis, oscillators, averages, summary, votes);
    }

    private static GroupRating Group(IReadOnlyList<VoteResult> votes, RatingSettings settings)
    {
        var applicable = votes.Count(vote => vote.IsApplicable);
        var present = votes.Where(vote => vote.HasSignal).ToList();
        double? value = present.Count == 0 ? null : present.Average(vote => (int)vote.Signal!.Value);
        var needle = applicable > 0 && present.Count >= Math.Ceiling(settings.GaugeCoverageShare * applicable - 1e-9);
        return new GroupRating(
            value,
            value is { } mean ? LabelOf(mean) : null,
            present.Count,
            applicable,
            present.Count(vote => vote.Signal == VoteSignal.Negative),
            present.Count(vote => vote.Signal == VoteSignal.Neutral),
            present.Count(vote => vote.Signal == VoteSignal.Positive),
            needle && value is not null);
    }

    /// <summary>Holds the series as Pine-style nullable arrays and evaluates the rules at one bar.</summary>
    private sealed class VoteContext(TechnicalSeries series, RatingSettings settings, int at)
    {
        public readonly double?[] Close = Ta.Of(series.Close);
        public readonly double?[] High = Ta.Of(series.High);
        public readonly double?[] Low = Ta.Of(series.Low);
        public readonly double?[] Volume = Ta.Of(series.Volume);
        private double?[]? _trend;

        public VoteResult MaVote(string name, double?[] average, int length, IndicatorFamily family, bool converging)
        {
            var state = State(family, length, average[at] is not null, converging ? 2 * length : 0);
            if (average[at] is not { } ma || !HasValue(state))
                return new VoteResult(name, RatingVoteGroup.MovingAverage, null, average[at], state);
            var price = Close[at]!.Value;
            return new VoteResult(name, RatingVoteGroup.MovingAverage, Sign(price - ma), ma, state);
        }

        /// <summary>Ichimoku 9/26/52, values as of the bar (not displaced): Span A > Span B, Base > Span A, Conversion > Base, price > Conversion.</summary>
        public VoteResult Ichimoku()
        {
            var conversion = Donchian(9);
            var baseLine = Donchian(26);
            var spanB = Donchian(52);
            var state = State(IndicatorFamily.HighLowClose, 52, spanB[at] is not null, 0);
            if (!HasValue(state))
                return new VoteResult("Ichimoku9-26-52", RatingVoteGroup.MovingAverage, null, null, state);
            var conv = conversion[at]!.Value;
            var bas = baseLine[at]!.Value;
            var spanA = (conv + bas) / 2;
            var b = spanB[at]!.Value;
            var price = Close[at]!.Value;
            var signal = spanA > b && bas > spanA && conv > bas && price > conv ? VoteSignal.Positive
                : spanA < b && bas < spanA && conv < bas && price < conv ? VoteSignal.Negative
                : VoteSignal.Neutral;
            return new VoteResult("Ichimoku9-26-52", RatingVoteGroup.MovingAverage, signal, bas, state);
        }

        /// <summary>RSI 14: positive below 30 and rising; negative above 70 and falling.</summary>
        public VoteResult Rsi() => Oscillator("RSI14", Ta.Rsi(Close, 14), 15, IndicatorFamily.CloseBased, (now, before) =>
            now < 30 && now > before ? VoteSignal.Positive : now > 70 && now < before ? VoteSignal.Negative : VoteSignal.Neutral);

        /// <summary>Stochastic 14,3,3: positive when %K and %D are below 20 and %K above %D; negative mirror above 80.</summary>
        public VoteResult Stochastic()
        {
            var k = Ta.Sma(Ta.Stoch(Close, High, Low, 14), 3);
            var d = Ta.Sma(k, 3);
            return KdVote("Stochastic14-3-3", k, d, 18, IndicatorFamily.HighLowClose, trend: null);
        }

        /// <summary>CCI 20 on the typical price: positive below −100 and rising; negative above 100 and falling.</summary>
        public VoteResult Cci()
        {
            var typical = Enumerable.Range(0, series.Count).Select(i => (double?)((series.High[i] + series.Low[i] + series.Close[i]) / 3)).ToArray();
            var mean = Ta.Sma(typical, 20);
            var dev = Ta.Dev(typical, 20);
            var cci = new double?[series.Count];
            for (var i = 0; i < series.Count; i++)
                if (mean[i] is { } m && dev[i] is { } d && d != 0)
                    cci[i] = (typical[i]!.Value - m) / (0.015 * d);
            return Oscillator("CCI20", cci, 21, IndicatorFamily.HighLowClose, (now, before) =>
                now < -100 && now > before ? VoteSignal.Positive : now > 100 && now < before ? VoteSignal.Negative : VoteSignal.Neutral);
        }

        /// <summary>ADX 14 (DI 14, smoothing 14): positive when +DI > −DI, ADX > 20 and rising; negative when +DI &lt; −DI, ADX > 20 and falling.</summary>
        public VoteResult Adx()
        {
            var (plus, minus, adx) = Dmi(14, 14);
            const string name = "ADX14";
            var state = State(IndicatorFamily.HighLowClose, 28, adx[at] is not null && at > 0 && adx[at - 1] is not null, 0);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, adx[at], state);
            var now = adx[at]!.Value;
            var before = adx[at - 1]!.Value;
            var signal = plus[at] > minus[at] && now > 20 && now > before ? VoteSignal.Positive
                : plus[at] < minus[at] && now > 20 && now < before ? VoteSignal.Negative
                : VoteSignal.Neutral;
            return new VoteResult(name, RatingVoteGroup.Oscillator, signal, now, state);
        }

        /// <summary>Awesome Oscillator: positive on a cross above zero or, above zero for two bars, a turn up (saucer); negative mirror.</summary>
        public VoteResult AwesomeOscillator()
        {
            var median = Enumerable.Range(0, series.Count).Select(i => (double?)((series.High[i] + series.Low[i]) / 2)).ToArray();
            var ao = Ta.Combine(Ta.Sma(median, 5), Ta.Sma(median, 34), (fast, slow) => fast - slow);
            const string name = "AwesomeOscillator";
            var state = State(IndicatorFamily.HighLowClose, 36, at >= 2 && ao[at - 2] is not null, 0);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, ao[at], state);
            double now = ao[at]!.Value, before = ao[at - 1]!.Value, earlier = ao[at - 2]!.Value;
            var positive = (now > 0 && before < 0) || (now > 0 && before > 0 && now > before && earlier > before);
            var negative = (now < 0 && before > 0) || (now < 0 && before < 0 && now < before && earlier < before);
            return new VoteResult(name, RatingVoteGroup.Oscillator, positive ? VoteSignal.Positive : negative ? VoteSignal.Negative : VoteSignal.Neutral, now, state);
        }

        /// <summary>Momentum 10: positive when rising, negative when falling.</summary>
        public VoteResult Momentum() => Oscillator("Momentum10", Ta.Change(Close, 10), 12, IndicatorFamily.CloseBased,
            (now, before) => Sign(now - before));

        /// <summary>MACD 12,26,9: positive when MACD is above its signal line, negative below.</summary>
        public VoteResult Macd()
        {
            var macd = Ta.Combine(Ta.Ema(Close, 12), Ta.Ema(Close, 26), (fast, slow) => fast - slow);
            var signal = Ta.Ema(macd, 9);
            const string name = "MACD12-26-9";
            // MACD converges with its slow EMA (2 × 26) plus the signal's own seed.
            var state = State(IndicatorFamily.CloseBased, 34, signal[at] is not null, 2 * 26 + 9);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, macd[at], state);
            return new VoteResult(name, RatingVoteGroup.Oscillator, Sign(macd[at]!.Value - signal[at]!.Value), macd[at], state);
        }

        /// <summary>Stochastic RSI 3,3,14,14: positive in a downtrend with K and D below 20 and K above D; negative in an uptrend above 80 with K below D.</summary>
        public VoteResult StochRsi()
        {
            var rsi = Ta.Rsi(Close, 14);
            var k = Ta.Sma(Ta.Stoch(rsi, rsi, rsi, 14), 3);
            var d = Ta.Sma(k, 3);
            return KdVote("StochRSI3-3-14-14", k, d, 32, IndicatorFamily.CloseBased, Trend());
        }

        /// <summary>Williams %R 14: positive below −80 and rising; negative above −20 and falling.</summary>
        public VoteResult WilliamsR()
        {
            var highest = Ta.Highest(High, 14);
            var lowest = Ta.Lowest(Low, 14);
            var wr = new double?[series.Count];
            for (var i = 0; i < series.Count; i++)
                if (highest[i] is { } top && lowest[i] is { } bottom && top != bottom)
                    wr[i] = -100 * (top - series.Close[i]) / (top - bottom);
            return Oscillator("WilliamsR14", wr, 15, IndicatorFamily.HighLowClose, (now, before) =>
                now < -80 && now > before ? VoteSignal.Positive : now > -20 && now < before ? VoteSignal.Negative : VoteSignal.Neutral);
        }

        /// <summary>
        /// Bull Bear Power 13 (bull = high − EMA13, bear = low − EMA13): positive in an uptrend when bear power is below zero
        /// and rising; negative in a downtrend when bull power is above zero and falling. Value = bull + bear.
        /// </summary>
        public VoteResult BullBearPower()
        {
            var ema = Ta.Ema(Close, 13);
            var bull = Ta.Combine(High, ema, (high, average) => high - average);
            var bear = Ta.Combine(Low, ema, (low, average) => low - average);
            var trend = Trend();
            const string name = "BullBearPower13";
            var state = State(IndicatorFamily.HighLowClose, 14, at > 0 && bear[at - 1] is not null && trend[at] is not null, 26);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, null, state);
            var signal = trend[at] > 0 && bear[at] < 0 && bear[at] > bear[at - 1] ? VoteSignal.Positive
                : trend[at] < 0 && bull[at] > 0 && bull[at] < bull[at - 1] ? VoteSignal.Negative
                : VoteSignal.Neutral;
            return new VoteResult(name, RatingVoteGroup.Oscillator, signal, bull[at] + bear[at], state);
        }

        /// <summary>Ultimate Oscillator 7,14,28: positive above 70, negative below 30.</summary>
        public VoteResult UltimateOscillator()
        {
            var buying = new double?[series.Count];
            var range = new double?[series.Count];
            for (var i = 1; i < series.Count; i++)
            {
                var low = Math.Min(series.Low[i], series.Close[i - 1]);
                var high = Math.Max(series.High[i], series.Close[i - 1]);
                buying[i] = series.Close[i] - low;
                range[i] = high - low;
            }

            double?[] Average(int length) => Ta.Combine(Sum(buying, length), Sum(range, length), (b, r) => r == 0 ? 0 : b / r);
            var uo = new double?[series.Count];
            var a7 = Average(7);
            var a14 = Average(14);
            var a28 = Average(28);
            for (var i = 0; i < series.Count; i++)
                if (a7[i] is { } x && a14[i] is { } y && a28[i] is { } z)
                    uo[i] = 100 * (4 * x + 2 * y + z) / 7;
            const string name = "UltimateOscillator7-14-28";
            var state = State(IndicatorFamily.HighLowClose, 29, uo[at] is not null, 0);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, uo[at], state);
            var value = uo[at]!.Value;
            return new VoteResult(name, RatingVoteGroup.Oscillator, value > 70 ? VoteSignal.Positive : value < 30 ? VoteSignal.Negative : VoteSignal.Neutral, value, state);
        }

        /// <summary>+DI, −DI and ADX (Pine <c>ta.dmi</c>).</summary>
        public (double?[] Plus, double?[] Minus, double?[] Adx) Dmi(int diLength, int adxSmoothing)
        {
            var count = series.Count;
            var plusDm = new double?[count];
            var minusDm = new double?[count];
            for (var i = 1; i < count; i++)
            {
                var up = series.High[i] - series.High[i - 1];
                var down = series.Low[i - 1] - series.Low[i];
                plusDm[i] = up > down && up > 0 ? up : 0;
                minusDm[i] = down > up && down > 0 ? down : 0;
            }

            var trueRange = Ta.TrueRange(series.High, series.Low, series.Close);
            trueRange[0] = null; // Pine's ta.dmi starts its smoothing from the second bar, like the directional moves.
            var atr = Ta.Rma(trueRange, diLength);
            var plus = Ta.Combine(Ta.Rma(plusDm, diLength), atr, (dm, range) => range == 0 ? 0 : 100 * dm / range);
            var minus = Ta.Combine(Ta.Rma(minusDm, diLength), atr, (dm, range) => range == 0 ? 0 : 100 * dm / range);
            var dx = Ta.Combine(plus, minus, (p, m) => p + m == 0 ? 0 : Math.Abs(p - m) / (p + m));
            var adx = Ta.Map(Ta.Rma(dx, adxSmoothing), value => 100 * value);
            return (plus, minus, adx);
        }

        private VoteResult KdVote(string name, double?[] k, double?[] d, int window, IndicatorFamily family, double?[]? trend)
        {
            var state = State(family, window, d[at] is not null && (trend is null || trend[at] is not null), 0);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, k[at], state);
            double kNow = k[at]!.Value, dNow = d[at]!.Value;
            var up = trend is null || trend[at] < 0; // Stoch RSI buys in a downtrend
            var down = trend is null || trend[at] > 0;
            var signal = up && kNow < 20 && dNow < 20 && kNow > dNow ? VoteSignal.Positive
                : down && kNow > 80 && dNow > 80 && kNow < dNow ? VoteSignal.Negative
                : VoteSignal.Neutral;
            return new VoteResult(name, RatingVoteGroup.Oscillator, signal, kNow, state);
        }

        private VoteResult Oscillator(string name, double?[] values, int window, IndicatorFamily family, Func<double, double, VoteSignal> rule)
        {
            var state = State(family, window, at > 0 && values[at] is not null && values[at - 1] is not null, 0);
            if (!HasValue(state))
                return new VoteResult(name, RatingVoteGroup.Oscillator, null, values[at], state);
            return new VoteResult(name, RatingVoteGroup.Oscillator, rule(values[at]!.Value, values[at - 1]!.Value), values[at], state);
        }

        /// <summary>+1 when the close is above its trend SMA, −1 below, 0 equal; null before the SMA exists.</summary>
        private double?[] Trend() => _trend ??= Ta.Combine(Close, Ta.Sma(Close, settings.TrendMaLength), (price, average) => Math.Sign(price - average));

        private double?[] Donchian(int length) => Ta.Combine(Ta.Highest(High, length), Ta.Lowest(Low, length), (top, bottom) => (top + bottom) / 2);

        private VoteState State(IndicatorFamily family, int window, bool hasValue, int convergedAfter)
        {
            if (family is IndicatorFamily.Volume or IndicatorFamily.MoneyFlow && !series.HasVolume)
                return VoteState.NotApplicable;
            if (!hasValue)
                return VoteState.WarmUp;
            var first = Math.Max(0, at - window + 1);
            var defects = Enumerable.Range(first, at - first + 1).Select(i => series.Defects[i]).ToList();
            var validity = IndicatorDataRequirements.Evaluate(family, defects, settings.DefectTolerance).Validity;
            return validity switch
            {
                DataValidity.Unreliable => VoteState.Unreliable,
                DataValidity.Degraded => VoteState.Degraded,
                _ => convergedAfter > 0 && at + 1 < convergedAfter ? VoteState.Converging : VoteState.Ok
            };
        }

        private static bool HasValue(VoteState state) => state is VoteState.Ok or VoteState.Degraded or VoteState.Converging;

        private static VoteSignal Sign(double difference) =>
            difference > 0 ? VoteSignal.Positive : difference < 0 ? VoteSignal.Negative : VoteSignal.Neutral;

        private static double?[] Sum(double?[] source, int length) => Ta.Map(Ta.Sma(source, length), mean => mean * length);
    }
}
