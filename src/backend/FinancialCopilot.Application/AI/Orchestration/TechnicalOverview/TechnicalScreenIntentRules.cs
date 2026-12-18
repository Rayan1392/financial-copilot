using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.Technical.Screen;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;

using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>What a technical screen question asks: its conditions and whether it is limited to the user's watchlist.</summary>
public sealed record TechnicalScreenAsk(
    IReadOnlyList<TechnicalScreenCondition> Conditions,
    bool Watchlist,
    IReadOnlyList<ValuationRatioCondition>? Ratios = null)
{
    /// <summary>A list by P/E or P/S alone: no technical condition (owner 2026-12-15).</summary>
    public bool IsValuationOnly => Conditions.Count == 0 && Ratios is { Count: > 0 };
}

/// <summary>«P/E زیر ۸», «P/S بالای ۲»: one ratio read from the stored valuation gauges.</summary>
/// <param name="Metric">"PE_TTM" or "PS_TTM" (the scanner's codes).</param>
public sealed record ValuationRatioCondition(string Metric, bool Below, decimal Level)
{
    public string TitleFa => $"{(Metric == "PE_TTM" ? "P/E" : "P/S")} {(Below ? "کمتر از" : "بیشتر از")} {TechnicalScreenIntentRules.PersianNumber(Level)}";
}

/// <summary>
/// Feature 199 phase 1 G2: the fixed phrasings of a technical screen («سهم‌هایی که RSI زیر ۳۰ دارند», «نمادهای با تکنیکال
/// مثبت قوی», «تقاطع طلایی امروز», «سهم‌های بالای میانگین ۲۰۰ روزه», «نزدیک میانگین ۵۰»، «کراس MACD هفتگی», «واچ‌لیست
/// من»). A message matches only with a list word (سهم‌ها, نمادها, کدام, فهرست …) and at least one technical condition
/// the rules read in full; anything vague keeps today's route. The rules only map words to typed conditions; the
/// screen validates and executes them (FR-7).
/// </summary>
public static class TechnicalScreenIntentRules
{
    public const int MaxMessageLength = 300;

    /// <summary>Window of an event condition without a stated window («در روزهای اخیر»): five market days.</summary>
    public const int DefaultWithinBars = 5;

    public const double DefaultNearPercent = 2;

    private static readonly string[] ListWords =
        ["سهم", "سهام", "نماد", "کدام", "کدوم", "فهرست", "لیست", "صندوق", "which", "list", "stocks", "symbols"];

    private static readonly string[] WatchlistWords = ["واچ لیست", "واچلیست", "دیده بان", "دیدهبان", "watchlist"];

    private static readonly string[] CrossWords = ["عبور", "کراس", "قطع", "شکست", "رد کرد", "رد کرده", "cross"];

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly Regex MaPattern = new(
        @"(?:میانگین(?:\s*متحرک)?(?:\s*(ساده|نمایی))?\s*(\d{1,3})(?:\s*روزه)?|\b(sma|ema|ma)\s*(\d{1,3})\b)",
        RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex RsiNumber = new(
        @"(زیر|کمتر از|کمتر|پایین|پایینتر از|بالای|بیشتر از|بیشتر|بالاتر از)\s*(\d{1,2}(?:\.\d+)?)",
        RegexOptions.CultureInvariant, RegexTimeout);

    private const string Level = @"(?:زیر|کمتر از|کمتر|پایین|پایینتر از|بالای|بیشتر از|بیشتر|بالاتر از)\s*\d{1,2}(?:\.\d+)?";

    /// <summary>
    /// A bare RSI level with no list word («RSI زیر ۴۰», «rsi روزانه بالای ۷۰ و زیر ۹۰»): the whole message is the
    /// condition, so it is a screen of the market, not a question about one symbol (owner 2026-12-15).
    /// </summary>
    private static readonly Regex BareRsi = new(
        @"^\s*(?:rsi|ار اس ای|اراسای)\s*(?:(?:روزانه|هفتگی|daily|weekly)\s*)?" + Level + @"(?:\s*و\s*" + Level + @")?\s*[?؟.!]*\s*$",
        RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>
    /// BUG-167: «RSI اشباع فروش», «اشباع خرید هفتگی»: an oversold/overbought ask with no list word and no number is a screen
    /// of the market too (it was read as the symbol «rsi»).
    /// </summary>
    private static readonly Regex BareOversold = new(
        @"^\s*(?:(?:rsi|ار اس ای|اراسای)\s*)?(?:(?:روزانه|هفتگی|daily|weekly)\s*)?(?:در\s*)?(?:ناحیه\s*)?اشباع\s*(?:فروش|خرید)" +
        @"(?:\s*(?:روزانه|هفتگی|daily|weekly))?\s*[?؟.!]*\s*$",
        RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>
    /// BUG-167: market conditions these rules never read («بعد رشد شارپ، اصلاح کرده», «حجم دو برابر», «سقف ۲۰ روزه»). A
    /// question that holds one is not answered by the fixed rules, which would drop it silently and answer a narrower
    /// question; the chat screener's expression parser reads it instead (or the reply names the unread part).
    /// </summary>
    private static readonly Regex UnreadMarketPattern = new(
        @"(?<![\p{L}])(?:رشد|اصلاح|پولبک|pullback|ریزش|افت|ریخته|سقف|کف|حجم|volume|ارزش معاملات|ارزش معامله|تعداد معاملات|درصد|روز پیاپی|روز متوالی|" +
        @"مثبت بسته|منفی بسته|گپ|صعود|بالا رفته|پایین امده|قیمت پایانی|اخرین قیمت)(?![\p{L}])",
        RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex WindowPattern = new(@"(\d{1,2})\s*(?:روز|جلسه|هفته)(?!ه)", RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex PercentPattern = new(@"(\d{1,2}(?:\.\d+)?)\s*(?:درصد|%)", RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>The ask, or null when the message is not a technical screen or holds a condition the rules do not read.</summary>
    public static TechnicalScreenAsk? TryMatch(string? message) =>
        UnreadMarketWord(message) is null ? Read(message) : null;

    /// <summary>
    /// BUG-167: the ask the rules would read if the unread market condition were left out. Only for the reply that names
    /// the unread part when the chat screener's expressions are off; never answer with it.
    /// </summary>
    public static TechnicalScreenAsk? TryMatchIgnoringUnread(string? message) => Read(message);

    /// <summary>
    /// BUG-167: the first market-condition word the rules do not read («رشد», «اصلاح», «حجم» …), after the fundamental
    /// part (read by the scanner in a combined screen) is left out; null when there is none.
    /// </summary>
    public static string? UnreadMarketWord(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var folded = Fold(message);
        if (folded.Contains("حمایت") || folded.Contains("مقاومت"))
            folded = folded.Replace("پولبک", " ");
        var fundamental = FundamentalPattern.IsMatch(folded);
        var text = FundamentalPattern.Replace(folded, " ");
        foreach (Match match in UnreadMarketPattern.Matches(text))
        {
            // «نزدیک میانگین ۵۰ (۳ درصد)»: the near-average rule reads the percent; «رشد فروش بالای ۵۰ درصد»: the scanner
            // reads the percent of the fundamental part.
            if (match.Value == "درصد" && (text.Contains("نزدیک") || fundamental))
                continue;
            return match.Value;
        }

        return null;
    }

    private static readonly HashSet<string> IndicatorOnlyWords = new(StringComparer.Ordinal)
    {
        "rsi", "macd", "mfi", "atr", "ار", "اس", "ای", "اراسای", "مکدی", "اشباع", "فروش", "خرید", "روزانه", "هفتگی",
        "daily", "weekly", "در", "ناحیه", "و"
    };

    private static readonly string[] IndicatorWords = ["rsi", "macd", "mfi", "atr", "اراسای", "مکدی", "اشباع"];

    /// <summary>
    /// BUG-167 F5: a message made only of indicator words («rsi», «MACD», «RSI اشباع») names no symbol, so it is never read
    /// as one («نماد «rsi» را پیدا نکردم»); the technical screen answers it, or explains what it can read.
    /// </summary>
    public static bool IsIndicatorOnly(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return false;
        var text = Fold(message);
        var words = text.Split([' ', '?', '؟', '.', '!', '،', ','], StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 0 && words.All(IndicatorOnlyWords.Contains) &&
            (words.Any(IndicatorWords.Contains) || text.Contains("ار اس ای", StringComparison.Ordinal));
    }

    private static TechnicalScreenAsk? Read(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var text = Fold(message);
        if (!ListWords.Any(text.Contains) && !BareRsi.IsMatch(text) && !BareOversold.IsMatch(text))
            return null;

        var timeframes = Timeframes(text);
        var conditions = new List<TechnicalScreenCondition>();
        var rest = text;

        var resistance = text.Contains("مقاومت");
        var support = text.Contains("حمایت");
        if (resistance || support)
        {
            if (resistance == support || timeframes.Any(f => f != TechnicalTimeframe.Daily) ||
                text.Contains("نشکست") || text.Contains("نزدیک نیست") || text.Contains("خط روند")) return null;
            var near = text.Contains("نزدیک");
            var retest = text.Contains("پولبک") || text.Contains("بازآزمایی") || text.Contains("تست مجدد");
            var broken = text.Contains("شکست") || text.Contains("شکسته");
            if (near && (retest || broken) || !near && !retest && !broken) return null;
            var distance = PercentPattern.Match(text) is { Success: true } percentMatch
                ? double.Parse(percentMatch.Groups[1].Value, CultureInfo.InvariantCulture) : DefaultNearPercent;
            conditions.Add(new ZoneCondition(resistance,
                near ? null : retest ? EventKind.Retest : resistance ? EventKind.BreakUp : EventKind.BreakDown,
                near ? 1 : Window(text), distance));
        }

        // Golden/death cross first: its words contain «میانگین» and numbers the MA rule would read.
        if (text.Contains("طلایی") || text.Contains("گلدن") || text.Contains("golden"))
            Add(conditions, timeframes, frame => new MaCrossCondition(frame, MaCrossCondition.GoldenCross, CrossDirection.Up, Window(text)));
        else if (text.Contains("تقاطع مرگ") || text.Contains("دث کراس") || text.Contains("death cross"))
            Add(conditions, timeframes, frame => new MaCrossCondition(frame, MaCrossCondition.GoldenCross, CrossDirection.Down, Window(text)));
        else if (MaPattern.Match(text) is { Success: true } ma)
        {
            var average = Average(ma);
            if (average is null)
                return null;
            rest = text.Remove(ma.Index, ma.Length);
            var before = text[..ma.Index];
            if (text.Contains("نزدیک"))
            {
                var percent = PercentPattern.Match(rest) is { Success: true } found
                    ? double.Parse(found.Groups[1].Value, CultureInfo.InvariantCulture)
                    : DefaultNearPercent;
                Add(conditions, timeframes, frame => new NearMaCondition(frame, average, percent));
            }
            else if (CrossWords.Any(text.Contains))
            {
                var down = Down(text);
                Add(conditions, timeframes, frame => new MaCrossCondition(
                    frame, $"PRICE_X_{average}", down ? CrossDirection.Down : CrossDirection.Up, Window(rest)));
            }
            else if (EndsWithAny(before, "بالای", "بالا", "روی", "above"))
                Add(conditions, timeframes, frame => new MaPositionCondition(frame, average, Above: true));
            else if (EndsWithAny(before, "زیر", "پایین", "below"))
                Add(conditions, timeframes, frame => new MaPositionCondition(frame, average, Above: false));
            else
                return null;
        }

        if (text.Contains("rsi") || text.Contains("ار اس ای") || text.Contains("اراسای"))
        {
            var levels = RsiConditions(text);
            if (levels.Count == 0)
                return null;
            foreach (var rsi in levels)
                Add(conditions, timeframes, frame => rsi with { Timeframe = frame });
        }
        else if (text.Contains("اشباع فروش"))
            Add(conditions, timeframes, frame => new RsiCondition(frame, 30, Below: true));
        else if (text.Contains("اشباع خرید"))
            Add(conditions, timeframes, frame => new RsiCondition(frame, 70, Below: false));

        if (text.Contains("macd") || text.Contains("مکدی"))
        {
            if (!CrossWords.Any(text.Contains) && !text.Contains("تقاطع"))
                return null;
            var down = Down(text, explicitOnly: true);
            Add(conditions, timeframes, frame => new MacdCrossCondition(frame, down ? CrossDirection.Down : CrossDirection.Up, Window(rest)));
        }

        if (Rating(text) is { } rating)
            Add(conditions, timeframes, frame => rating with { Timeframe = frame });

        if (conditions.Count == 0)
            return ValuationOnly(text, WatchlistWords.Any(text.Contains));
        if (conditions.Count > TechnicalScreenQuery.MaxConditions)
            return null;
        var ask = new TechnicalScreenAsk(conditions, WatchlistWords.Any(text.Contains));
        return TechnicalScreenQuery.Validate(new TechnicalScreenRequest(ask.Conditions)) is null ? ask : null;
    }

    private static readonly Regex RatioPattern = new(
        @"(?<![a-z])(p\s*/?\s*e|p\s*/?\s*s|پی[\s\0]*ای|پی[\s\0]*اس)(?![a-z])\s*(?:سهم\s*)?(زیر|کمتر از|کمتر|پایین|پایینتر از|بالای|بیشتر از|بیشتر|بالاتر از|<|>)\s*(\d{1,4}(?:\.\d+)?)",
        RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>
    /// «سهم‌های با P/E زیر ۸» (and P/S): a list by valuation ratios alone. Null when anything else fundamental is left after
    /// the ratios, so «P/E زیر ۸ و رشد فروش …» still goes to the general scanner.
    /// </summary>
    private static TechnicalScreenAsk? ValuationOnly(string text, bool watchlist)
    {
        var ratios = new List<ValuationRatioCondition>();
        var rest = text;
        foreach (Match match in RatioPattern.Matches(text))
        {
            var word = new string(match.Groups[1].Value.Where(character => !char.IsWhiteSpace(character) && character is not '/' and not '\0').ToArray());
            var metric = word is "pe" or "پیای" ? "PE_TTM" : "PS_TTM";
            var below = match.Groups[2].Value is "زیر" or "کمتر از" or "کمتر" or "پایین" or "پایینتر از" or "<";
            ratios.Add(new ValuationRatioCondition(metric, below, decimal.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture)));
            rest = rest.Replace(match.Value, " ");
        }

        if (ratios.Count is 0 or > 4 || FundamentalPattern.IsMatch(rest))
            return null;
        return new TechnicalScreenAsk([], watchlist, ratios);
    }

    public static string PersianNumber(decimal value) =>
        string.Concat(value.ToString("0.##", CultureInfo.InvariantCulture).Select(character => character switch
        {
            >= '0' and <= '9' => (char)('۰' + (character - '0')),
            '.' => '٫',
            _ => character
        }));

    private static void Add(
        List<TechnicalScreenCondition> conditions, IReadOnlyList<TechnicalTimeframe> timeframes,
        Func<TechnicalTimeframe, TechnicalScreenCondition> create) =>
        conditions.AddRange(timeframes.Select(create));

    private static IReadOnlyList<TechnicalTimeframe> Timeframes(string text)
    {
        var weekly = text.Contains("هفتگی") || text.Contains("weekly");
        var daily = text.Contains("روزانه") || text.Contains("daily");
        if (weekly && daily) return [TechnicalTimeframe.Daily, TechnicalTimeframe.Weekly];
        return weekly ? [TechnicalTimeframe.Weekly] : [TechnicalTimeframe.Daily];
    }

    private static string? Average(Match match)
    {
        var kind = match.Groups[1].Success
            ? (match.Groups[1].Value == "نمایی" ? "EMA" : "SMA")
            : match.Groups[3].Success && match.Groups[3].Value == "ema" ? "EMA" : "SMA";
        var period = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[4].Value;
        var average = kind + period;
        return TechnicalScreenAverages.IsKnown(average) ? average : null;
    }

    /// <summary>
    /// The RSI levels read after the RSI word: one («RSI زیر ۳۰») or a range («RSI بالای ۷۰ و زیر ۹۰», owner 2026-12-15).
    /// A second level is read only when no fundamental word stands between them, so «RSI زیر ۳۰ و P/E زیر ۸» keeps 30.
    /// </summary>
    private static IReadOnlyList<RsiCondition> RsiConditions(string text)
    {
        var levels = new List<RsiCondition>();
        var at = RsiWordIndex(text);
        if (at >= 0)
        {
            var from = at;
            for (var match = RsiNumber.Match(text, at); match.Success && levels.Count < 2; match = match.NextMatch())
            {
                if (levels.Count > 0 && FundamentalPattern.IsMatch(text[from..match.Index]))
                    break;
                var level = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                var below = match.Groups[1].Value is "زیر" or "کمتر از" or "کمتر" or "پایین" or "پایینتر از";
                if (levels.Count == 1 && levels[0].Below == below)
                    break;
                levels.Add(new RsiCondition(TechnicalTimeframe.Daily, level, below));
                from = match.Index + match.Length;
            }

            if (levels.Count > 0)
                return levels;
        }

        if (text.Contains("اشباع فروش")) return [new RsiCondition(TechnicalTimeframe.Daily, 30, Below: true)];
        if (text.Contains("اشباع خرید")) return [new RsiCondition(TechnicalTimeframe.Daily, 70, Below: false)];
        return [];
    }

    private static int RsiWordIndex(string text)
    {
        foreach (var word in new[] { "rsi", "ار اس ای", "اراسای" })
            if (text.IndexOf(word, StringComparison.Ordinal) is var index and >= 0)
                return index;
        return -1;
    }

    // Fundamental, valuation and Codal words the general scanner (007/008) reads. A technical screen that also names one
    // of them is a combined screen (FR-9): the scanner reads that part and the technical screen runs on its symbols.
    private static readonly Regex FundamentalPattern = new(
        @"(?<![a-z])(?:p\s*/?\s*e|p\s*/?\s*b|p\s*/?\s*s|eps|dps|roe|roa|ev\s*/?\s*ebitda)(?![a-z])" +
        @"|پی\s*ای|پی\s*بی|پی\s*اس|قیمت\s*به\s*(?:سود|درآمد|ارزش\s*دفتری|فروش)|سود\s*(?:هر\s*سهم|خالص|عملیاتی|ناخالص|نقدی|سهام)" +
        @"|حاشیه\s*سود|بازده\s*(?:حقوق|دارایی|سرمایه)|رشد\s*(?:فروش|سود|درآمد)|فروش\s*(?:ماهانه|ماه|فصلی|سالانه)" +
        @"|ارزش\s*(?:بازار|دفتری)|مارکت\s*کپ|نسبت\s*(?:جاری|بدهی|سریع)|بدهی|درآمد\s*عملیاتی|تقسیم\s*سود",
        RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex OrWord = new(@"(?:^|[\s«(،,])(?:یا|or)(?=$|[\s»),،])", RegexOptions.CultureInvariant, RegexTimeout);

    /// <summary>Whether conditions are joined by «یا» (or): the screen only intersects them (owner test 2026-12-15).</summary>
    public static bool HasOr(string? message) =>
        !string.IsNullOrWhiteSpace(message) && message.Length <= MaxMessageLength && OrWord.IsMatch(Fold(message));

    /// <summary>Whether a technical screen question also names a fundamental, valuation or Codal condition.</summary>
    public static bool HasFundamentalPart(string? message) =>
        !string.IsNullOrWhiteSpace(message) && message.Length <= MaxMessageLength && FundamentalPattern.IsMatch(Fold(message));

    /// <summary>
    /// Whether a term the scanner parser could not resolve is one of the technical words these rules read, so a combined
    /// question does not ask the user about «RSI» or «میانگین ۲۰۰ روزه».
    /// </summary>
    public static bool IsTechnicalTerm(string? term)
    {
        if (string.IsNullOrWhiteSpace(term)) return false;
        var text = Fold(term);
        return RsiWordIndex(text) >= 0 || text.Contains("macd") || text.Contains("مکدی") || text.Contains("اشباع") ||
            MaPattern.IsMatch(text) || text.Contains("میانگین") || text.Contains("طلایی") || text.Contains("گلدن") ||
            text.Contains("golden") || text.Contains("تقاطع") || text.Contains("کراس") || text.Contains("cross") ||
            text.Contains("تکنیکال") || text.Contains("technical") || text.Contains("گیج") || text.Contains("سیگنال") ||
            text.Contains("نوسانگر") || text.Contains("اسیلاتور") || text.Contains("oscillator") || text.Contains("sma") ||
            text.Contains("ema") || text.Contains("واچ") || text.Contains("دیده بان") || text.Contains("watchlist");
    }

    private static RatingCondition? Rating(string text)
    {
        var technical = text.Contains("تکنیکال") || text.Contains("گیج") || text.Contains("سیگنال") || text.Contains("technical") ||
            text.Contains("نوسانگر") || text.Contains("اسیلاتور") || text.Contains("oscillator");
        if (!technical) return null;
        var gauge = text.Contains("نوسانگر") || text.Contains("اسیلاتور") || text.Contains("oscillator")
            ? TechnicalGauge.Oscillators
            : text.Contains("میانگین متحرک") && !MaPattern.IsMatch(text) ? TechnicalGauge.MovingAverages : TechnicalGauge.Summary;
        if (text.Contains("مثبت قوی") || text.Contains("خرید قوی") || text.Contains("strong buy"))
            return new RatingCondition(TechnicalTimeframe.Daily, gauge, Positive: true, StrongOnly: true);
        if (text.Contains("منفی قوی") || text.Contains("فروش قوی") || text.Contains("strong sell"))
            return new RatingCondition(TechnicalTimeframe.Daily, gauge, Positive: false, StrongOnly: true);
        if (text.Contains("مثبت")) return new RatingCondition(TechnicalTimeframe.Daily, gauge, Positive: true);
        if (text.Contains("منفی")) return new RatingCondition(TechnicalTimeframe.Daily, gauge, Positive: false);
        return null;
    }

    private static int Window(string text)
    {
        if (text.Contains("امروز") || text.Contains("today")) return 1;
        if (WindowPattern.Match(text) is { Success: true } match)
        {
            var count = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            if (match.Value.Contains("هفته")) count *= 5;
            return Math.Clamp(count, 1, MaCrossCondition.MaxWithinBars);
        }

        if (text.Contains("این هفته") || text.Contains("هفته اخیر") || text.Contains("هفته گذشته")) return 5;
        if (text.Contains("ماه اخیر") || text.Contains("ماه گذشته")) return MaCrossCondition.MaxWithinBars;
        return DefaultWithinBars;
    }

    private static bool Down(string text, bool explicitOnly = false) =>
        text.Contains("به پایین") || text.Contains("نزولی") || text.Contains("down") ||
        (!explicitOnly && (text.Contains("به زیر") || (text.Contains("زیر") && !text.Contains("بالای"))));

    private static bool EndsWithAny(string text, params string[] words)
    {
        var trimmed = text.TrimEnd();
        foreach (var filler in new[] { "قیمت", "قیمتشان", "قیمت آنها" })
            if (trimmed.EndsWith(filler, StringComparison.Ordinal)) trimmed = trimmed[..^filler.Length].TrimEnd();
        return words.Any(word => trimmed.EndsWith(word, StringComparison.Ordinal));
    }

    /// <summary>Lower case, Persian letters and ASCII digits, ZWNJ and hamza variants folded, «/» kept.</summary>
    public static string Fold(string message)
    {
        var builder = new StringBuilder(message.Length);
        foreach (var character in message.ToLowerInvariant())
        {
            builder.Append(character switch
            {
                >= '۰' and <= '۹' => (char)('0' + (character - '۰')),
                >= '٠' and <= '٩' => (char)('0' + (character - '٠')),
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                'آ' or 'أ' or 'إ' => 'ا',
                '‌' => '\0',
                '٫' => '.',
                _ => character
            });
        }

        return Regex.Replace(builder.ToString().Replace("\0", string.Empty), @"\s+", " ", RegexOptions.None, RegexTimeout).Trim();
    }
}
