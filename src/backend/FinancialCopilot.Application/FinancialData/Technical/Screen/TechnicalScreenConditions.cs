using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

namespace FinancialCopilot.Application.FinancialData.Technical.Screen;

/// <summary>The gauge a rating condition reads.</summary>
public enum TechnicalGauge
{
    Summary,
    Oscillators,
    MovingAverages
}

/// <summary>
/// Feature 199 phase 1 (slice F, own engine): one typed condition of a technical screen. Conditions read stored
/// snapshots and crossings only (user-story rule 4); each match carries its Persian explain-why and, for event
/// conditions, how many market days ago the event happened (the first ranking tie-breaker).
/// </summary>
public abstract record TechnicalScreenCondition(TechnicalTimeframe Timeframe)
{
    /// <summary>Codes of the stored crossing rows this condition reads; empty for value conditions.</summary>
    public virtual IReadOnlyCollection<string> SignalTypes => [];

    /// <summary>Snapshot dates of this condition's timeframe it reads (newest first); 1 for value conditions.</summary>
    public virtual int SnapshotDepth => 1;

    /// <summary>A short code for logs, the admin view and tests.</summary>
    public abstract string Code { get; }

    /// <summary>Null when the instrument does not match.</summary>
    public abstract TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar);

    /// <summary>Null when valid; otherwise the reason (English, for the caller's validation answer).</summary>
    public abstract string? Validate();

    protected static string Frame(TechnicalTimeframe timeframe) => TechnicalFa.Timeframe(timeframe.ToString());
}

/// <param name="ExplanationFa">Why this instrument matched, e.g. «RSI روزانه ۲۸٫۴ (زیر ۳۰)».</param>
/// <param name="AgeMarketDays">Market days since the event (0 = on the screen date); null for value conditions.</param>
public sealed record TechnicalScreenMatch(string ExplanationFa, int? AgeMarketDays = null);

/// <summary>Gauge label at or beyond a side: positive (or strongly positive) / negative (or strongly negative).</summary>
/// <param name="Positive">True for «مثبت»/«مثبت قوی», false for the negative side.</param>
/// <param name="StrongOnly">Only «مثبت قوی» / «منفی قوی».</param>
public sealed record RatingCondition(TechnicalTimeframe Timeframe, TechnicalGauge Gauge, bool Positive, bool StrongOnly = false)
    : TechnicalScreenCondition(Timeframe)
{
    public override string Code => $"RATING_{Gauge}_{(Positive ? "POS" : "NEG")}{(StrongOnly ? "_STRONG" : "")}_{Timeframe}".ToUpperInvariant();

    public override string? Validate() => null;

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        if (instrument.Latest(Timeframe) is not { } snapshot)
            return null;
        var group = Gauge switch
        {
            TechnicalGauge.Oscillators => snapshot.Payload.Rating.Oscillators,
            TechnicalGauge.MovingAverages => snapshot.Payload.Rating.MovingAverages,
            _ => snapshot.Payload.Rating.Summary
        };
        // OQ-487: a gauge without enough votes shows no needle, so it never answers a rating question either.
        if (!group.ShowNeedle || group.Label is not { } label)
            return null;
        var matches = Positive
            ? label == RatingLabel.StrongPositive || (!StrongOnly && label == RatingLabel.Positive)
            : label == RatingLabel.StrongNegative || (!StrongOnly && label == RatingLabel.Negative);
        if (!matches)
            return null;
        return new TechnicalScreenMatch(
            $"{GaugeFa(Gauge)} {Frame(Timeframe)}: {TechnicalFa.Label(label.ToString())} ({TechnicalFa.Integer(group.Present)} از {TechnicalFa.Integer(group.Applicable)} رأی)");
    }

    public static string GaugeFa(TechnicalGauge gauge) => gauge switch
    {
        TechnicalGauge.Oscillators => "گیج نوسانگرها",
        TechnicalGauge.MovingAverages => "گیج میانگین‌های متحرک",
        _ => "گیج خلاصه"
    };
}

/// <summary>RSI 14 below or above a level (TradingView: 30 / 70).</summary>
public sealed record RsiCondition(TechnicalTimeframe Timeframe, double Level, bool Below)
    : TechnicalScreenCondition(Timeframe)
{
    public const string VoteName = "RSI14";

    public override string Code => $"RSI14_{(Below ? "BELOW" : "ABOVE")}_{Level:0.##}_{Timeframe}".ToUpperInvariant();

    public override string? Validate() => Level is > 0 and < 100 ? null : "RSI level must be between 0 and 100.";

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        if (instrument.Latest(Timeframe) is not { } snapshot)
            return null;
        var vote = snapshot.Payload.Rating.Votes.FirstOrDefault(item => item.Name == VoteName);
        if (vote is not { HasSignal: true, Value: { } rsi } || !double.IsFinite(rsi))
            return null;
        if (Below ? rsi >= Level : rsi <= Level)
            return null;
        return new TechnicalScreenMatch(
            $"RSI {Frame(Timeframe)} {TechnicalFa.Number((decimal)Math.Round(rsi, 1), 1)} ({(Below ? "زیر" : "بالای")} {TechnicalFa.Number((decimal)Level, 1)})");
    }
}

/// <summary>
/// MACD 12,26,9 crossed its signal line within the last N snapshot dates: the MACD vote turned positive (cross up) or
/// negative (cross down) between two consecutive stored snapshots.
/// </summary>
public sealed record MacdCrossCondition(TechnicalTimeframe Timeframe, CrossDirection Direction, int WithinBars = 1)
    : TechnicalScreenCondition(Timeframe)
{
    public const string VoteName = "MACD12-26-9";
    public const int MaxWithinBars = 20;

    public override int SnapshotDepth => WithinBars + 1;

    public override string Code => $"MACD_CROSS_{Direction}_{WithinBars}_{Timeframe}".ToUpperInvariant();

    public override string? Validate() =>
        WithinBars is >= 1 and <= MaxWithinBars ? null : $"MACD cross window must be 1..{MaxWithinBars} bars.";

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        var dates = calendar.Dates(Timeframe);
        var wanted = Direction == CrossDirection.Up ? VoteSignal.Positive : VoteSignal.Negative;
        for (var age = 0; age < Math.Min(WithinBars, dates.Count - 1); age++)
        {
            var now = instrument.At(Timeframe, dates[age]);
            var before = instrument.At(Timeframe, dates[age + 1]);
            var nowSignal = Signal(now);
            var beforeSignal = Signal(before);
            if (nowSignal == wanted && beforeSignal is { } previous && previous != wanted)
                return new TechnicalScreenMatch(
                    $"تقاطع MACD با خط سیگنال {(Direction == CrossDirection.Up ? "به بالا" : "به پایین")} ({Frame(Timeframe)}، {TechnicalFa.Date(dates[age])})",
                    age);
        }

        return null;
    }

    private static VoteSignal? Signal(TechnicalScreenSnapshot? snapshot) =>
        snapshot?.Payload.Rating.Votes.FirstOrDefault(vote => vote.Name == VoteName)?.Signal;
}

/// <summary>A stored MA crossing (price × SMA/EMA, golden/death cross) that occurred within the last N market dates.</summary>
/// <param name="SignalType">A <see cref="MaCrossovers.StandardPairs"/> code, e.g. PRICE_X_SMA200, SMA50_X_SMA200.</param>
/// <param name="ConfirmedOnly">Only crossings confirmed by OQ-488's rule; otherwise pending ones count too (failed never).</param>
public sealed record MaCrossCondition(
    TechnicalTimeframe Timeframe, string SignalType, CrossDirection Direction, int WithinBars = 1, bool ConfirmedOnly = false)
    : TechnicalScreenCondition(Timeframe)
{
    public const int MaxWithinBars = 20;
    public const string GoldenCross = "SMA50_X_SMA200";

    public override IReadOnlyCollection<string> SignalTypes => [SignalType];

    public override string Code =>
        $"{SignalType}_{Direction}_{WithinBars}{(ConfirmedOnly ? "_CONFIRMED" : "")}_{Timeframe}".ToUpperInvariant();

    public override string? Validate()
    {
        if (MaCrossovers.StandardPairs.All(pair => pair.Code != SignalType))
            return $"Unknown crossing '{SignalType}'.";
        return WithinBars is >= 1 and <= MaxWithinBars ? null : $"Crossing window must be 1..{MaxWithinBars} bars.";
    }

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        var dates = calendar.Dates(Timeframe);
        if (dates.Count == 0)
            return null;
        var since = dates[Math.Min(WithinBars, dates.Count) - 1];
        var crossing = instrument.Signals
            .Where(signal => signal.Timeframe == Timeframe && signal.SignalType == SignalType && signal.Direction == Direction
                && signal.OccurredOn >= since && signal.OccurredOn <= dates[0] && !signal.Failed
                && (!ConfirmedOnly || signal.ConfirmedOn is not null))
            .OrderByDescending(signal => signal.OccurredOn)
            .FirstOrDefault();
        if (crossing is null)
            return null;
        var age = dates.TakeWhile(date => date > crossing.OccurredOn).Count();
        var state = crossing.ConfirmedOn is null ? "در انتظار تأیید" : "تأییدشده";
        return new TechnicalScreenMatch(
            $"{CrossName(SignalType, Direction)} ({Frame(Timeframe)}، {TechnicalFa.Date(crossing.OccurredOn)}، {state})", age);
    }

    public static string CrossName(string signalType, CrossDirection direction)
    {
        if (signalType == GoldenCross)
            return direction == CrossDirection.Up ? "تقاطع طلایی (میانگین ۵۰ از ۲۰۰ به بالا)" : "تقاطع مرگ (میانگین ۵۰ از ۲۰۰ به پایین)";
        return $"{TechnicalFa.SignalName(signalType)} {(direction == CrossDirection.Up ? "به بالا" : "به پایین")}";
    }
}

/// <summary>Close above or below a standard SMA/EMA on the screen date.</summary>
/// <param name="Average">E.g. SMA200, EMA50 (keys of the snapshot's MA distances).</param>
public sealed record MaPositionCondition(TechnicalTimeframe Timeframe, string Average, bool Above)
    : TechnicalScreenCondition(Timeframe)
{
    public override string Code => $"PRICE_{(Above ? "ABOVE" : "BELOW")}_{Average}_{Timeframe}".ToUpperInvariant();

    public override string? Validate() => TechnicalScreenAverages.IsKnown(Average) ? null : $"Unknown average '{Average}'.";

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        if (instrument.Latest(Timeframe)?.Distance(Average) is not { } distance)
            return null;
        if (Above ? distance <= 0 : distance >= 0)
            return null;
        return new TechnicalScreenMatch(
            $"قیمت {TechnicalFa.Percent(Math.Abs(distance))} {(Above ? "بالای" : "زیر")} {TechnicalScreenAverages.NameFa(Average)} ({Frame(Timeframe)})");
    }
}

/// <summary>Close within ±x% of a standard SMA/EMA on the screen date.</summary>
public sealed record NearMaCondition(TechnicalTimeframe Timeframe, string Average, double MaxPercent)
    : TechnicalScreenCondition(Timeframe)
{
    public const double MaxAllowedPercent = 10;

    public override string Code => $"NEAR_{Average}_{MaxPercent:0.##}_{Timeframe}".ToUpperInvariant();

    public override string? Validate()
    {
        if (!TechnicalScreenAverages.IsKnown(Average))
            return $"Unknown average '{Average}'.";
        return MaxPercent is > 0 and <= MaxAllowedPercent ? null : $"Distance must be in (0, {MaxAllowedPercent}] percent.";
    }

    public override TechnicalScreenMatch? Evaluate(TechnicalScreenInstrument instrument, TechnicalScreenCalendar calendar)
    {
        if (instrument.Latest(Timeframe)?.Distance(Average) is not { } distance || Math.Abs(distance) > MaxPercent)
            return null;
        return new TechnicalScreenMatch(
            $"فاصلهٔ قیمت از {TechnicalScreenAverages.NameFa(Average)} {TechnicalFa.SignedPercent(distance)} ({Frame(Timeframe)})");
    }
}

/// <summary>The standard averages of the snapshot (one owner: <see cref="MaCrossovers.StandardPeriods"/>).</summary>
public static class TechnicalScreenAverages
{
    public static IReadOnlyList<string> All { get; } =
        MaCrossovers.StandardPeriods.SelectMany(period => new[] { $"SMA{period}", $"EMA{period}" }).ToList();

    public static bool IsKnown(string average) => All.Contains(average, StringComparer.Ordinal);

    public static string NameFa(string average)
    {
        var kind = average.StartsWith("EMA", StringComparison.Ordinal) ? "میانگین نمایی" : "میانگین ساده";
        return $"{kind} {TechnicalFa.Digits(average[3..])}";
    }
}
