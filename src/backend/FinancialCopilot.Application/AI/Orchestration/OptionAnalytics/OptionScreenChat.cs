using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// The filters and order of a screen question (Feature 172) as they travel in the task state. <see cref="Problem"/>
/// is set when the question is a screen but asks for something the filter catalogue does not have: the answer then
/// says what can be asked instead of guessing.
/// </summary>
public sealed record OptionScreenSpec(OptionScreenRequestValues Values, string? Underlying = null, string? Problem = null)
{
    public const string UnsupportedFilterProblem = "unsupported_filter";
    public const string UnsupportedSortProblem = "unsupported_sort";
    public const string UnreadableProposalProblem = "unreadable_proposal";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>«side=call;dte=..30;delta=0.5..;spread=0.05;sort=effective_leverage:descending»; empty parts are left out.</summary>
    public string SlotParts => string.Join(';', new[]
    {
        Underlying is { Length: > 0 } underlying ? "u=" + underlying : null,
        Values.Right is { } right ? "side=" + OptionAnalyticsCodes.Of(right) : null,
        Range("dte", Values.MinimumDaysToExpiry, Values.MaximumDaysToExpiry),
        Values.Moneyness is { Count: > 0 } moneyness ? "m=" + string.Join('|', moneyness.Select(OptionAnalyticsCodes.Of)) : null,
        Range("delta", Values.MinimumAbsoluteDelta, Values.MaximumAbsoluteDelta),
        Values.MinimumOpenInterest is { } openInterest ? "oi=" + openInterest.ToString(Invariant) : null,
        Values.MinimumTradeValue is { } tradeValue ? "tv=" + tradeValue.ToString(Invariant) : null,
        Values.MaximumRelativeSpread is { } spread ? "spread=" + spread.ToString(Invariant) : null,
        Values.MinimumDepth is { } depth ? "depth=" + depth.ToString(Invariant) : null,
        Range("iv", Values.MinimumImpliedVolatility, Values.MaximumImpliedVolatility),
        Range("ivhv", Values.MinimumImpliedToHistorical, Values.MaximumImpliedToHistorical),
        Range("diff", Values.MinimumDifference, Values.MaximumDifference),
        Values.SortKey is { } key
            ? "sort=" + OptionAnalyticsCodes.Of(key) + (Values.SortDirection is { } direction ? ":" + OptionAnalyticsCodes.Of(direction) : string.Empty)
            : null,
        Problem is { Length: > 0 } problem ? "err=" + problem : null
    }.Where(part => part is not null));

    /// <summary>Reads the screen parts of a slot. Unknown keys are ignored; a malformed value makes the spec a problem.</summary>
    public static OptionScreenSpec Parse(string? slot)
    {
        var values = new OptionScreenRequestValues();
        string? underlying = null;
        string? problem = null;
        foreach (var part in (slot ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, text) = (part[..separator], part[(separator + 1)..]);
            switch (key)
            {
                case "u": underlying = text; break;
                case "err": problem = text; break;
                case "side":
                    values = values with { Right = text switch { "call" => OptionRight.Call, "put" => OptionRight.Put, _ => values.Right } };
                    break;
                case "m":
                    values = values with
                    {
                        Moneyness = text.Split('|').Select(Moneyness).OfType<OptionMoneyness>().ToArray()
                    };
                    break;
                case "dte" when Bounds(text) is { } bounds:
                    values = values with { MinimumDaysToExpiry = Whole(bounds.Low), MaximumDaysToExpiry = Whole(bounds.High) };
                    break;
                case "delta" when Bounds(text) is { } bounds:
                    values = values with { MinimumAbsoluteDelta = bounds.Low, MaximumAbsoluteDelta = bounds.High };
                    break;
                case "iv" when Bounds(text) is { } bounds:
                    values = values with { MinimumImpliedVolatility = bounds.Low, MaximumImpliedVolatility = bounds.High };
                    break;
                case "ivhv" when Bounds(text) is { } bounds:
                    values = values with { MinimumImpliedToHistorical = bounds.Low, MaximumImpliedToHistorical = bounds.High };
                    break;
                case "diff" when Bounds(text) is { } bounds:
                    values = values with { MinimumDifference = bounds.Low, MaximumDifference = bounds.High };
                    break;
                case "oi" when Decimal(text) is { } value: values = values with { MinimumOpenInterest = (long)value }; break;
                case "tv" when Decimal(text) is { } value: values = values with { MinimumTradeValue = value }; break;
                case "spread" when Decimal(text) is { } value: values = values with { MaximumRelativeSpread = value }; break;
                case "depth" when Decimal(text) is { } value: values = values with { MinimumDepth = (long)value }; break;
                case "sort":
                    var pieces = text.Split(':');
                    if (SortKey(pieces[0]) is { } sortKey)
                        values = values with
                        {
                            SortKey = sortKey,
                            SortDirection = pieces.Length > 1 ? Direction(pieces[1]) : null
                        };
                    else
                        problem ??= UnsupportedSortProblem;
                    break;
                case "dte" or "delta" or "iv" or "ivhv" or "diff" or "oi" or "tv" or "spread" or "depth":
                    problem ??= UnsupportedFilterProblem;
                    break;
            }
        }

        return new OptionScreenSpec(values, underlying, problem);
    }

    public static OptionScreenSortKey? SortKey(string code) =>
        Enum.GetValues<OptionScreenSortKey>().Cast<OptionScreenSortKey?>().FirstOrDefault(key => OptionAnalyticsCodes.Of(key!.Value) == code);

    public static OptionScreenSortDirection? Direction(string code) => code switch
    {
        "ascending" => OptionScreenSortDirection.Ascending,
        "descending" => OptionScreenSortDirection.Descending,
        _ => null
    };

    public static OptionMoneyness? Moneyness(string code) =>
        Enum.GetValues<OptionMoneyness>().Cast<OptionMoneyness?>().FirstOrDefault(item => OptionAnalyticsCodes.Of(item!.Value) == code);

    private static string? Range(string key, decimal? minimum, decimal? maximum) =>
        minimum is null && maximum is null
            ? null
            : key + "=" + minimum?.ToString(Invariant) + ".." + maximum?.ToString(Invariant);

    private static (decimal? Low, decimal? High)? Bounds(string text)
    {
        var separator = text.IndexOf("..", StringComparison.Ordinal);
        if (separator < 0) return null;
        var (low, high) = (text[..separator], text[(separator + 2)..]);
        var minimum = low.Length == 0 ? null : Decimal(low);
        var maximum = high.Length == 0 ? null : Decimal(high);
        return low.Length > 0 && minimum is null || high.Length > 0 && maximum is null ? null : (minimum, maximum);
    }

    private static decimal? Decimal(string text) =>
        decimal.TryParse(text, NumberStyles.Number, Invariant, out var value) ? value : null;

    private static int? Whole(decimal? value) => value is { } number ? (int)Math.Clamp(number, int.MinValue, int.MaxValue) : null;
}

/// <summary>
/// Recognizes screen questions (Feature 172): an option word with at least one filter or order — «اختیار خریدهای
/// اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵»، «اختیارهای فروش در سود با موقعیت باز بیشتر از ۱۰۰۰»، «اختیارهای اخابر
/// به ترتیب اهرم»، «غربال اختیار معامله با نوسان ضمنی بالای ۶۰٪». Without a filter, an order or a screen word the
/// message is not a screen, so «اختیار خرید اخابر» keeps its Feature 168 route. A contract symbol, advice wording or a
/// number the rules cannot place also make it not a screen. Spread, implied volatility and the theoretical difference
/// are read in percent; delta and the volatility ratio as plain numbers.
/// </summary>
public static class OptionScreenIntentRules
{
    public const int MaxMessageLength = 220;
    private const int MaxUnderlyingTokens = 3;

    private static readonly Regex DecimalPoint = new(@"(\d)[\.٫/](\d)", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
    private static readonly Regex Thousands = new(@"(\d)[,٬](\d{3})", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    private enum Metric
    {
        Delta, Spread, ImpliedVolatility, ImpliedToHistorical, OpenInterest, TradeValue, Depth, Difference, DaysToExpiry,
        Leverage, Theta
    }

    private static readonly HashSet<string> OptionWords = new(StringComparer.Ordinal)
    {
        "اختیار", "اختیارهای", "اختیارات", "اختیارها", "آپشن", "اپشن", "آپشنهای", "آپشنها", "option", "options",
        "قرارداد", "قراردادهای", "قراردادها"
    };

    private static readonly HashSet<string> ScreenWords = new(StringComparer.Ordinal)
    {
        "غربال", "غربالگری", "غربالگر", "فیلتر", "اسکرین", "اسکرینر", "screen", "screener", "filter"
    };

    private static readonly HashSet<string> CallWords = new(StringComparer.Ordinal) { "خرید", "خریدهای", "خریدها", "call", "calls", "کال", "کالها", "کالهای" };
    private static readonly HashSet<string> PutWords = new(StringComparer.Ordinal) { "فروش", "فروشهای", "فروشها", "put", "puts", "پوت", "پوتها", "پوتهای" };

    /// <summary>Words that judge a contract; a question with one is not a neutral screen and keeps its route.</summary>
    private static readonly HashSet<string> JudgementWords = new(StringComparer.Ordinal)
    {
        "بهترین", "مناسب", "مناسبترین", "فرصت", "فرصتهای", "ارزان", "ارزانترین", "ارزنده", "ارزندهترین", "گران", "گرانترین",
        "سودده", "پرسود", "پرسودترین", "best", "cheap", "cheapest"
    };

    private static readonly HashSet<string> LessWords = new(StringComparer.Ordinal)
    {
        "کمتر", "زیر", "پایینتر", "کوچکتر", "حداکثر", "below", "under", "less", "max", "maximum"
    };

    private static readonly HashSet<string> MoreWords = new(StringComparer.Ordinal)
    {
        "بیشتر", "بالای", "بالاتر", "بالا", "بزرگتر", "حداقل", "بیش", "above", "over", "more", "min", "minimum"
    };

    private static readonly HashSet<string> BetweenWords = new(StringComparer.Ordinal) { "بین", "between" };

    private static readonly HashSet<string> SortWords = new(StringComparer.Ordinal)
    {
        "ترتیب", "مرتب", "مرتبسازی", "اساس", "براساس", "sort", "sorted", "order"
    };

    private static readonly HashSet<string> DescendingWords = new(StringComparer.Ordinal) { "نزولی", "بیشترین", "بالاترین", "بزرگترین", "descending", "highest" };
    private static readonly HashSet<string> AscendingWords = new(StringComparer.Ordinal) { "صعودی", "کمترین", "پایینترین", "کوچکترین", "نزدیکترین", "ascending", "lowest" };

    private static readonly Dictionary<string, decimal> Multipliers = new(StringComparer.Ordinal)
    {
        ["هزار"] = 1_000m, ["میلیون"] = 1_000_000m, ["میلیارد"] = 1_000_000_000m,
        ["thousand"] = 1_000m, ["million"] = 1_000_000m, ["billion"] = 1_000_000_000m
    };

    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "با", "که", "دارای", "دارند", "دارد", "داره", "دارن", "باشد", "باشه", "باشند", "باشن", "کدام", "کدامند", "کدوم",
        "کدومند", "لیست", "فهرست", "همه", "همهی", "تمام", "کل", "بازار", "هایی", "یی", "ای", "اند", "هستند", "هستن", "پیدا",
        "بیاب", "تا", "و", "از", "درصد", "ریال", "روز", "روزه", "معاملات", "معامله", "پایه", "دارایی", "سررسید", "مانده",
        "ماندهبه", "آنها", "اونها", "آن", "اون", "شان", "شون", "میخواهم", "میخوام", "بده", "بیار", "کن", "را", "رو", "به", "در",
        "بر", "روی", "برای", "نماد", "سهم", "سهام", "نشان", "نمایش", "لطفا", "لطفاً", "ی", "های", "ها", "است", "هست", "شده",
        "شوند", "بشوند", "قدر", "مطلق", "حداقلی", "عدد", "مقدار", "بازه", "محدوده", "the", "with", "and", "of", "for", "to",
        "than", "show", "me", "all", "whose", "where", "is", "are", "by", "in", "on", "معامله", "اوراق", "نسبت", "تاریخی",
        "ضمنی", "نوسان", "باز", "موقعیت", "موقعیتهای", "ارزش", "نظری", "تئوریک", "قیمت", "مؤثر", "موثر", "زمانی", "فرسایش"
    };

    /// <summary>A screen question, or null. The request's subject is the underlying as written, or empty for the whole market.</summary>
    public static OptionAnalyticsRequest? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var prepared = DecimalPoint.Replace(Thousands.Replace(Thousands.Replace(AsciiDigits(message), "$1$2"), "$1$2"), "$1point$2")
            .Replace("٪", " درصد ", StringComparison.Ordinal)
            .Replace("%", " درصد ", StringComparison.Ordinal)
            .Replace(">", " بیشتر ", StringComparison.Ordinal)
            .Replace("<", " کمتر ", StringComparison.Ordinal)
            .Replace("iv/hv", "ivhv", StringComparison.OrdinalIgnoreCase);
        var tokens = OptionComparisonIntentRules.Tokens(prepared);
        if (tokens.Count == 0 || tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains) || tokens.Any(JudgementWords.Contains))
            return null;
        if (tokens.Any(OptionAnalyticsIntentRules.IsContractLike))
            return null;

        var consumed = new bool[tokens.Count];
        var values = new OptionScreenRequestValues();
        var moneyness = new List<OptionMoneyness>();
        string? problem = null;
        var hasOptionWord = false;
        var hasScreenWord = false;
        var filters = 0;

        Metric? metric = null;
        int? comparator = null;      // −1: at most, +1: at least
        var between = false;
        decimal? betweenLow = null;
        var sorting = false;
        int? sortDirection = null;

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;

            if (Number(token) is { } number)
            {
                consumed[index] = true;
                var percent = next is "درصد";
                var days = next is "روز" or "روزه";
                if (next is not null && Multipliers.TryGetValue(next, out var multiplier))
                {
                    number *= multiplier;
                    consumed[++index] = true;
                }

                var target = metric ?? (days ? Metric.DaysToExpiry : MetricAhead(tokens, consumed, index + (percent || days ? 2 : 1)));
                if (target is null) return null;
                if (between && betweenLow is null)
                {
                    betweenLow = number;
                    metric = target;
                    continue;
                }

                var (low, high) = between
                    ? (betweenLow, (decimal?)number)
                    : comparator switch { 1 => (number, null), -1 => (null, number), _ => ((decimal?)null, (decimal?)null) };
                if (low is null && high is null) return null;
                if (Apply(ref values, target.Value, low, high, percent) is { } rejected) problem ??= rejected;
                filters++;
                metric = null;
                comparator = null;
                between = false;
                betweenLow = null;
                continue;
            }

            if (OptionWords.Contains(token))
            {
                hasOptionWord = true;
                consumed[index] = true;
                if (next is not null && CallWords.Contains(next)) { values = values with { Right = OptionRight.Call }; consumed[++index] = true; filters++; }
                else if (next is not null && PutWords.Contains(next)) { values = values with { Right = OptionRight.Put }; consumed[++index] = true; filters++; }
                continue;
            }

            if (ScreenWords.Contains(token)) { hasScreenWord = true; consumed[index] = true; continue; }
            if (token is "کال" or "کالها" or "کالهای" or "call" or "calls") { hasOptionWord = true; values = values with { Right = OptionRight.Call }; consumed[index] = true; filters++; continue; }
            if (token is "پوت" or "پوتها" or "پوتهای" or "put" or "puts") { hasOptionWord = true; values = values with { Right = OptionRight.Put }; consumed[index] = true; filters++; continue; }

            // «در سود»، «در زیان»، «بی تفاوت» (the zero-width non-joiner of «بی‌تفاوت» is a space after normalization).
            if (MoneynessAt(tokens, index) is { } money)
            {
                if (!moneyness.Contains(money.State)) moneyness.Add(money.State);
                for (var offset = 0; offset < money.Length; offset++) consumed[index + offset] = true;
                index += money.Length - 1;
                filters++;
                continue;
            }

            if (SortWords.Contains(token)) { sorting = true; consumed[index] = true; continue; }
            if (DescendingWords.Contains(token)) { sorting = true; sortDirection = 1; consumed[index] = true; continue; }
            if (AscendingWords.Contains(token)) { sorting = true; sortDirection = -1; consumed[index] = true; continue; }
            if (BetweenWords.Contains(token)) { between = true; betweenLow = null; consumed[index] = true; continue; }
            if (LessWords.Contains(token)) { comparator = -1; consumed[index] = true; continue; }
            if (MoreWords.Contains(token)) { comparator = 1; consumed[index] = true; continue; }

            if (MetricAt(tokens, index) is { } named)
            {
                var found = named.Metric;
                for (var offset = 0; offset < named.Length; offset++) consumed[index + offset] = true;
                index += named.Length - 1;
                if (sorting && values.SortKey is null)
                {
                    if (SortKeyOf(found) is { } key) values = values with { SortKey = key };
                    else problem ??= OptionScreenSpec.UnsupportedSortProblem;
                    sorting = false;
                    continue;
                }

                metric = found;
            }
        }

        // A comparator or «بین» left without its number, or a metric named without a bound or an order.
        if (between || comparator is not null) return null;
        if (metric is not null && !sorting && filters == 0 && values.SortKey is null && !hasScreenWord) return null;
        if (sortDirection is { } direction && values.SortKey is not null)
            values = values with { SortDirection = direction > 0 ? OptionScreenSortDirection.Descending : OptionScreenSortDirection.Ascending };
        if (moneyness.Count > 0) values = values with { Moneyness = moneyness };

        var asksSomething = filters > 0 || values.SortKey is not null || problem is not null;
        if (!(hasOptionWord || hasScreenWord) || !(asksSomething || hasOptionWord && hasScreenWord))
            return null;
        // A bare side («اختیار خرید اخابر») is Feature 168's question; a screen needs more than the side.
        if (!hasScreenWord && values.SortKey is null && problem is null && filters == 1 && values.Right is not null)
            return null;

        var subject = tokens.Where((token, index) => !consumed[index] && !Fillers.Contains(token)).ToArray();
        if (subject.Length > MaxUnderlyingTokens || subject.Any(token => token.Any(char.IsAsciiDigit)))
            return null;

        var underlying = string.Join(' ', subject);
        return new OptionAnalyticsRequest(
            OptionAnalyticsKind.Screen,
            underlying,
            Screen: new OptionScreenSpec(values, underlying.Length == 0 ? null : underlying, problem));
    }

    /// <summary>
    /// A message the rules did not read but that looks like a screen: an option word with a comparison, an order or a
    /// screen word. Only such a message may be handed to the filter proposal model (when that switch is on).
    /// </summary>
    public static bool LooksLikeScreen(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return false;
        var tokens = OptionComparisonIntentRules.Tokens(AsciiDigits(message));
        if (tokens.Any(OptionAnalyticsIntentRules.AdviceWords.Contains) || tokens.Any(JudgementWords.Contains) ||
            tokens.Any(OptionAnalyticsIntentRules.IsContractLike))
            return false;
        var hasOption = tokens.Any(OptionWords.Contains);
        var hasScreen = tokens.Any(ScreenWords.Contains);
        var hasCue = tokens.Any(token => LessWords.Contains(token) || MoreWords.Contains(token) || BetweenWords.Contains(token) ||
                                         SortWords.Contains(token) || DescendingWords.Contains(token) || AscendingWords.Contains(token));
        return hasOption && (hasScreen || hasCue) || hasScreen && hasCue;
    }

    /// <summary>Sets one filter; returns a problem code when the catalogue has no such filter.</summary>
    private static string? Apply(ref OptionScreenRequestValues values, Metric metric, decimal? low, decimal? high, bool percent)
    {
        decimal? Scaled(decimal? value, bool alwaysPercent) => value is { } number ? alwaysPercent || percent ? number / 100m : number : null;
        switch (metric)
        {
            case Metric.Delta:
                values = values with { MinimumAbsoluteDelta = Scaled(low, false) ?? values.MinimumAbsoluteDelta, MaximumAbsoluteDelta = Scaled(high, false) ?? values.MaximumAbsoluteDelta };
                return null;
            case Metric.Spread when low is null:
                values = values with { MaximumRelativeSpread = Scaled(high, true) };
                return null;
            case Metric.ImpliedVolatility:
                values = values with { MinimumImpliedVolatility = Scaled(low, true) ?? values.MinimumImpliedVolatility, MaximumImpliedVolatility = Scaled(high, true) ?? values.MaximumImpliedVolatility };
                return null;
            case Metric.ImpliedToHistorical:
                values = values with { MinimumImpliedToHistorical = Scaled(low, false) ?? values.MinimumImpliedToHistorical, MaximumImpliedToHistorical = Scaled(high, false) ?? values.MaximumImpliedToHistorical };
                return null;
            case Metric.Difference:
                values = values with { MinimumDifference = Scaled(low, true) ?? values.MinimumDifference, MaximumDifference = Scaled(high, true) ?? values.MaximumDifference };
                return null;
            case Metric.DaysToExpiry when IsWhole(low) && IsWhole(high):
                values = values with { MinimumDaysToExpiry = (int?)low ?? values.MinimumDaysToExpiry, MaximumDaysToExpiry = (int?)high ?? values.MaximumDaysToExpiry };
                return null;
            case Metric.OpenInterest when high is null && IsWhole(low):
                values = values with { MinimumOpenInterest = (long)low!.Value };
                return null;
            case Metric.TradeValue when high is null:
                values = values with { MinimumTradeValue = low };
                return null;
            case Metric.Depth when high is null && IsWhole(low):
                values = values with { MinimumDepth = (long)low!.Value };
                return null;
            default:
                // A bound the catalogue does not have: a minimum spread, a maximum open interest, a leverage or theta filter.
                return OptionScreenSpec.UnsupportedFilterProblem;
        }
    }

    private static bool IsWhole(decimal? value) => value is not { } number || number == decimal.Truncate(number) && Math.Abs(number) < int.MaxValue;

    private static OptionScreenSortKey? SortKeyOf(Metric metric) => metric switch
    {
        Metric.OpenInterest => OptionScreenSortKey.OpenInterest,
        Metric.Difference => OptionScreenSortKey.Difference,
        Metric.ImpliedToHistorical => OptionScreenSortKey.ImpliedToHistorical,
        Metric.Leverage => OptionScreenSortKey.EffectiveLeverage,
        Metric.Theta => OptionScreenSortKey.ThetaToPrice,
        Metric.Spread => OptionScreenSortKey.RelativeSpread,
        Metric.DaysToExpiry => OptionScreenSortKey.DaysToExpiry,
        _ => null
    };

    /// <summary>The metric that starts at <paramref name="index"/> and the number of tokens it spans, or null.</summary>
    private static (Metric Metric, int Length)? MetricAt(List<string> tokens, int index)
    {
        var token = tokens[index];
        string? At(int offset) => index + offset < tokens.Count ? tokens[index + offset] : null;
        switch (token)
        {
            case "دلتا" or "دلتای" or "delta": return (Metric.Delta, 1);
            case "اسپرد" or "اسپردهای" or "spread" or "شکاف": return (Metric.Spread, 1);
            case "عمق" or "depth": return (Metric.Depth, 1);
            case "اهرم" or "اهرمی" or "leverage": return (Metric.Leverage, At(1) is "مؤثر" or "موثر" ? 2 : 1);
            case "تتا" or "تتای" or "theta": return (Metric.Theta, 1);
            case "فرسایش" when At(1) is "زمانی": return (Metric.Theta, 2);
            case "اختلاف" or "difference": return (Metric.Difference, 1);
            case "oi": return (Metric.OpenInterest, 1);
            case "open" when At(1) is "interest": return (Metric.OpenInterest, 2);
            case "موقعیت" or "موقعیتهای" when At(1) is "باز": return (Metric.OpenInterest, 2);
            case "ارزش" when At(1) is "معاملات" or "معامله": return (Metric.TradeValue, 2);
            case "سررسید" or "expiry": return (Metric.DaysToExpiry, 1);
            case "iv" or "ivhv":
                return token == "ivhv" || At(1) is "به" && At(2) is "hv" ? (Metric.ImpliedToHistorical, token == "ivhv" ? 1 : 3) : (Metric.ImpliedVolatility, 1);
            // «نسبت نوسان ضمنی به [نوسان] تاریخی»
            case "نسبت" when At(1) is "نوسان" && At(2) is "ضمنی":
                var end = At(3) is "به" ? At(4) is "تاریخی" ? 5 : At(4) is "نوسان" && At(5) is "تاریخی" ? 6 : 0 : 0;
                return end > 0 ? (Metric.ImpliedToHistorical, end) : (Metric.ImpliedVolatility, 3);
            case "نوسان" when At(1) is "ضمنی":
                var ratio = At(2) is "به" ? At(3) is "تاریخی" ? 4 : At(3) is "نوسان" && At(4) is "تاریخی" ? 5 : 0 : 0;
                return ratio > 0 ? (Metric.ImpliedToHistorical, ratio) : (Metric.ImpliedVolatility, 2);
            default: return null;
        }
    }

    /// <summary>A metric named right after its number («کمتر از ۵ درصد اسپرد»), consumed when found.</summary>
    private static Metric? MetricAhead(List<string> tokens, bool[] consumed, int from)
    {
        if (from >= tokens.Count || MetricAt(tokens, from) is not { } named) return null;
        for (var offset = 0; offset < named.Length; offset++) consumed[from + offset] = true;
        return named.Metric;
    }

    private static (OptionMoneyness State, int Length)? MoneynessAt(List<string> tokens, int index)
    {
        var token = tokens[index];
        var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
        return token switch
        {
            "itm" or "درسود" => (OptionMoneyness.InTheMoney, 1),
            "otm" or "درزیان" => (OptionMoneyness.OutOfTheMoney, 1),
            "atm" or "بیتفاوت" => (OptionMoneyness.AtTheMoney, 1),
            "در" when next is "سود" => (OptionMoneyness.InTheMoney, 2),
            "در" when next is "زیان" or "ضرر" => (OptionMoneyness.OutOfTheMoney, 2),
            "بی" when next is "تفاوت" => (OptionMoneyness.AtTheMoney, 2),
            _ => null
        };
    }

    private static decimal? Number(string token)
    {
        if (token.Length == 0 || !char.IsAsciiDigit(token[0])) return null;
        var text = token.Replace("point", ".", StringComparison.Ordinal);
        return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string AsciiDigits(string text) => string.Concat(text.Select(character => character switch
    {
        >= '۰' and <= '۹' => (char)('0' + character - '۰'),
        >= '٠' and <= '٩' => (char)('0' + character - '٠'),
        _ => character
    }));
}

/// <summary>Why a screen answer has no rows; rendered as text and not charged.</summary>
public enum OptionScreenUnavailableReason
{
    NoSnapshot,
    NoOptionContracts,

    /// <summary>The screen ran and no contract passed the filters.</summary>
    NoMatches,

    /// <summary>A filter or order outside the catalogue, or a value outside its bounds.</summary>
    InvalidFilters
}

/// <param name="Analysis">The empty screen of <see cref="OptionScreenUnavailableReason.NoMatches"/>, for its filters.</param>
public sealed record OptionScreenUnavailable(
    string? Underlying,
    OptionScreenUnavailableReason Reason,
    OptionScreenAnalysis? Analysis = null,
    IReadOnlyList<OptionScreenRejection>? Rejections = null);

/// <summary>
/// Feature 172: a screen of listed contracts. The dialogue gate put the filters, the order and the underlying in the
/// metricSet slot; they are validated against the filter catalogue here before anything is read. Reads stored data
/// only; no model call produces a figure.
/// </summary>
public sealed class OptionScreenCapabilityExecutor(IOptionScreenerUseCase useCase) : IConversationalCapabilityExecutor
{
    public string CapabilityCode => OptionAnalyticsCapability.ScreenCode;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var spec = OptionScreenSpec.Parse(frame.Value(QuerySlotType.MetricSet));
        // The chat asks for the most rows the screener gives; the card shows twenty and reveals the rest.
        var rejections = OptionScreenCriteria.TryCreate(spec.Values with { Limit = OptionScreenCriteria.MaximumLimit }, out var criteria);
        if (spec.Problem is not null || criteria is null)
            return NoData(frame, new OptionScreenUnavailable(spec.Underlying, OptionScreenUnavailableReason.InvalidFilters, Rejections: rejections));

        var outcome = await useCase.ExecuteAsync(new OptionScreenQuery(criteria, spec.Underlying), cancellationToken);
        if (outcome.Analysis is not { } analysis)
            return NoData(frame, new OptionScreenUnavailable(
                spec.Underlying,
                outcome.Failure == OptionScreenFailure.NoOptionContracts
                    ? OptionScreenUnavailableReason.NoOptionContracts
                    : OptionScreenUnavailableReason.NoSnapshot));

        var payload = new OptionAnalytics(OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: analysis);
        return payload.HasFigures()
            ? Success(frame, payload)
            : NoData(frame, new OptionScreenUnavailable(spec.Underlying, OptionScreenUnavailableReason.NoMatches, analysis));
    }
}
