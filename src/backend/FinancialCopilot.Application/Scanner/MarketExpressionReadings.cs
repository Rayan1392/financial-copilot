namespace FinancialCopilot.Application.Scanner;

/// <summary>One fixed reading of a vague market phrase: the words that call it, its expression and its Persian line.</summary>
/// <param name="Words">Persian words of the question that call this reading (for the prompt).</param>
/// <param name="Expression">The sub-expression the parser writes for it.</param>
/// <param name="LineFa">How the answer states it under «برداشت من از پرسش».</param>
public sealed record MarketExpressionReading(string Words, string Expression, string LineFa);

/// <summary>
/// BUG-167 (OQ-592): fixed readings of vague market phrases, the one owner of their numbers. The parser prompt teaches them
/// as the only exceptions to "never invent a threshold", and the answer states each one it finds in the expression, so the
/// user sees the numbers and can ask again with others.
/// </summary>
public static class MarketExpressionReadings
{
    /// <summary>Rise of at least 30%: the high of the last 20 days over the low of days 21–60 back.</summary>
    public static MarketExpressionReading SharpRise { get; } = new(
        "«رشد شارپ/تند/شدید/قوی» (a sharp rise before a pullback)",
        "max(close,20) > 1.3*min(close,40)[20]",
        "رشد تند: بالاترین قیمت پایانی ۲۰ روز اخیر دست‌کم ۳۰٪ بالاتر از کمترین قیمت ۴۰ روزِ پیش از آن");

    /// <summary>Pullback: today's close at least 15% under the high of the last 20 days.</summary>
    public static MarketExpressionReading Pullback { get; } = new(
        "«اصلاح/اصلاح قیمتی/پولبک/ریزش بعد از رشد» (a pullback)",
        "close < 0.85*max(close,20)",
        "اصلاح: قیمت پایانی امروز دست‌کم ۱۵٪ زیر بالاترین قیمت پایانی ۲۰ روز اخیر");

    public static MarketExpressionReading Oversold { get; } = new(
        "«اشباع فروش» (oversold)", "ta.rsi14 < 30", "اشباع فروش: RSI روزانه زیر ۳۰");

    public static MarketExpressionReading Overbought { get; } = new(
        "«اشباع خرید» (overbought)", "ta.rsi14 > 70", "اشباع خرید: RSI روزانه بالای ۷۰");

    public static IReadOnlyList<MarketExpressionReading> All { get; } = [SharpRise, Pullback, Oversold, Overbought];

    /// <summary>The readings an expression contains, in <see cref="All"/>'s order (spaces ignored).</summary>
    public static IReadOnlyList<MarketExpressionReading> FoundIn(string? expression)
    {
        if (string.IsNullOrWhiteSpace(expression))
            return [];
        var compact = Compact(expression);
        return All.Where(reading => compact.Contains(Compact(reading.Expression), StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private static string Compact(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
}
