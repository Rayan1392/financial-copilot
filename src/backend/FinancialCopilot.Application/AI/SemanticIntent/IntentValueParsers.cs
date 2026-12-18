using System.Globalization;
using System.Text.RegularExpressions;

namespace FinancialCopilot.Application.AI.SemanticIntent;

public enum IntentMoneyUnit
{
    /// <summary>No unit was written; the amount is not firm until the unit is known (Gate B addition G3).</summary>
    None,
    Rial,
    Toman
}

/// <summary>Why a span could not be read as one firm value. A value with a problem is never used as firm (G3).</summary>
public enum IntentValueProblem
{
    None,
    NoNumber,

    /// <summary>The span holds more than one number that is not one compound number («۱۰ ۲۰ میلیون»).</summary>
    SeveralNumbers,

    /// <summary>Both «تومان» and «ریال».</summary>
    ConflictingUnits,
    NotWhole,
    OutOfRange
}

/// <summary>A money value as written: the number and its unit. <see cref="Rial"/> is null while the unit is unknown.</summary>
public sealed record IntentAmount(decimal Value, IntentMoneyUnit Unit)
{
    public decimal? Rial => Unit switch
    {
        IntentMoneyUnit.Rial => Value,
        IntentMoneyUnit.Toman => Value * 10m,
        _ => null
    };

    public decimal? Toman => Unit switch
    {
        IntentMoneyUnit.Rial => Value / 10m,
        IntentMoneyUnit.Toman => Value,
        _ => null
    };
}

/// <summary>A percentage as written; <see cref="Sign"/> is +1 for a rise, −1 for a fall, null when the text says neither.</summary>
public sealed record IntentPercent(decimal Magnitude, int? Sign)
{
    public decimal? Signed => Sign is { } sign ? sign * Magnitude : null;
}

public enum IntentRelativeExpiry
{
    None,
    Next,
    Nearest,
    SameAsBefore
}

public sealed record IntentParse<T>(T? Value, IntentValueProblem Problem) where T : class
{
    public bool Ok => Value is not null && Problem == IntentValueProblem.None;
}

/// <summary>
/// Feature 196 task 1.4: the numbers, units, percentages, counts and expiries in a span the model returned (the model
/// returns words; the backend reads the numbers). Persian, Arabic and ASCII digits, thousands separators, decimal points,
/// Persian number words («یک میلیارد و پانصد میلیون»، «دو و نیم میلیارد») and compound numbers («۱ میلیون و ۹۰۰ هزار»,
/// BUG-131). Domain-free: what a value means is the pack's decision.
/// </summary>
public static class IntentValueParsers
{
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);
    private static readonly Regex Thousands = new(@"(\d)[,٬'](\d{3})", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex DecimalPoint = new(@"(\d)[\.٫/](\d)", RegexOptions.CultureInvariant, RegexTimeout);
    private static readonly Regex DigitLetter = new(@"(\d)(\p{L})|(\p{L})(\d)", RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Dictionary<string, decimal> Words = new(StringComparer.Ordinal)
    {
        ["صفر"] = 0, ["یک"] = 1, ["یه"] = 1, ["دو"] = 2, ["سه"] = 3, ["چهار"] = 4, ["پنج"] = 5, ["شش"] = 6, ["شیش"] = 6,
        ["هفت"] = 7, ["هشت"] = 8, ["نه"] = 9, ["ده"] = 10, ["یازده"] = 11, ["دوازده"] = 12, ["سیزده"] = 13,
        ["چهارده"] = 14, ["پانزده"] = 15, ["پونزده"] = 15, ["شانزده"] = 16, ["شونزده"] = 16, ["هفده"] = 17,
        ["هجده"] = 18, ["هیجده"] = 18, ["نوزده"] = 19, ["بیست"] = 20, ["سی"] = 30, ["چهل"] = 40, ["پنجاه"] = 50,
        ["شصت"] = 60, ["هفتاد"] = 70, ["هشتاد"] = 80, ["نود"] = 90, ["صد"] = 100, ["یکصد"] = 100, ["دویست"] = 200,
        ["سیصد"] = 300, ["چهارصد"] = 400, ["پانصد"] = 500, ["پونصد"] = 500, ["ششصد"] = 600, ["هفتصد"] = 700,
        ["هشتصد"] = 800, ["نهصد"] = 900, ["نیم"] = 0.5m, ["one"] = 1, ["two"] = 2, ["three"] = 3, ["five"] = 5, ["ten"] = 10
    };

    private static readonly Dictionary<string, decimal> Scales = new(StringComparer.Ordinal)
    {
        ["هزار"] = 1_000m, ["میلیون"] = 1_000_000m, ["ملیون"] = 1_000_000m, ["میلیارد"] = 1_000_000_000m,
        ["ملیارد"] = 1_000_000_000m, ["thousand"] = 1_000m, ["k"] = 1_000m, ["million"] = 1_000_000m, ["m"] = 1_000_000m,
        ["billion"] = 1_000_000_000m, ["b"] = 1_000_000_000m,
        // Feature 217 (FR-2a): «همت» = هزار میلیارد تومان; it also names its unit (TomanWords) and never starts a bare number.
        [Hemmat] = 1_000_000_000_000m
    };

    private const string Hemmat = "همت";

    private static readonly HashSet<string> TomanWords = new(StringComparer.Ordinal) { "تومان", "تومن", "تومانی", "تومنی", "toman", "tomans", Hemmat };
    private static readonly HashSet<string> RialWords = new(StringComparer.Ordinal) { "ریال", "ریالی", "rial", "rials", "irr" };
    private static readonly HashSet<string> PercentWords = new(StringComparer.Ordinal) { "درصد", "درصدی", "percent", "%" };

    private static readonly HashSet<string> UpWords = new(StringComparer.Ordinal)
    {
        "رشد", "افزایش", "بالا", "بالاتر", "صعود", "گران", "up", "rise", "مثبت", "بیشتر", "برود", "بره"
    };

    private static readonly HashSet<string> DownWords = new(StringComparer.Ordinal)
    {
        "افت", "کاهش", "ریزش", "پایین", "پایینتر", "نزول", "سقوط", "down", "fall", "drop", "منفی", "کمتر", "بریزد", "بریزه", "-"
    };

    public static readonly IReadOnlyDictionary<string, int> JalaliMonths = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["فروردین"] = 1, ["اردیبهشت"] = 2, ["خرداد"] = 3, ["تیر"] = 4, ["مرداد"] = 5, ["امرداد"] = 5, ["شهریور"] = 6,
        ["مهر"] = 7, ["آبان"] = 8, ["ابان"] = 8, ["آذر"] = 9, ["اذر"] = 9, ["دی"] = 10, ["بهمن"] = 11, ["اسفند"] = 12
    };

    private static readonly HashSet<string> MonthCues = new(StringComparer.Ordinal) { "برج", "ماه", "سررسید", "month" };

    /// <summary>Normalized tokens: digits ASCII, separators removed, «1.5» kept, «٪» as «%», digits split from letters.</summary>
    public static IReadOnlyList<string> Tokens(string? text)
    {
        var ascii = PrepareDigits(text ?? string.Empty);
        for (var pass = 0; pass < 2; pass++)
            ascii = DigitLetter.Replace(ascii, match => match.Groups[1].Success
                ? match.Groups[1].Value + " " + match.Groups[2].Value
                : match.Groups[3].Value + " " + match.Groups[4].Value);
        ascii = DecimalPoint.Replace(ascii, "$1point$2");
        return IntentEvidence.Normalize(ascii)
            .Replace("%", " % ", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(token => char.IsAsciiDigit(token[0]) ? token.Replace("point", ".", StringComparison.Ordinal) : token)
            .ToArray();
    }

    /// <summary>One money amount and its unit; several numbers or both units make it a problem (G3).</summary>
    public static IntentParse<IntentAmount> Amount(string? text)
    {
        var tokens = Tokens(text);
        var numbers = NumberPhrases(tokens);
        if (numbers.Count == 0)
            return new(null, IntentValueProblem.NoNumber);
        if (numbers.Count > 1)
            return new(null, IntentValueProblem.SeveralNumbers);
        var toman = tokens.Any(TomanWords.Contains);
        var rial = tokens.Any(RialWords.Contains);
        if (toman && rial)
            return new(null, IntentValueProblem.ConflictingUnits);
        var value = numbers[0].Value;
        if (value <= 0 || value >= 1e16m)
            return new(null, IntentValueProblem.OutOfRange);
        return new(new IntentAmount(value, toman ? IntentMoneyUnit.Toman : rial ? IntentMoneyUnit.Rial : IntentMoneyUnit.None), IntentValueProblem.None);
    }

    /// <summary>A percentage («۱۵ درصد رشد»، «۱۰٪ افت»، «منفی ۲۰ درصد»).</summary>
    public static IntentParse<IntentPercent> Percent(string? text)
    {
        var tokens = Tokens(text);
        var numbers = NumberPhrases(tokens);
        if (numbers.Count == 0)
            return new(null, IntentValueProblem.NoNumber);
        if (numbers.Count > 1)
            return new(null, IntentValueProblem.SeveralNumbers);
        var value = numbers[0].Value;
        if (value < 0 || value > 10_000m)
            return new(null, IntentValueProblem.OutOfRange);
        var up = tokens.Any(UpWords.Contains);
        var down = tokens.Any(DownWords.Contains) || (text ?? string.Empty).TrimStart().StartsWith('-') ||
                   (text ?? string.Empty).TrimStart().StartsWith('−');
        int? sign = up == down ? null : up ? 1 : -1;
        return new(new IntentPercent(value, sign), IntentValueProblem.None);
    }

    /// <summary>True when the span is written as a percentage.</summary>
    public static bool IsPercent(string? text) => Tokens(text).Any(PercentWords.Contains);

    /// <summary>A whole count («۱۰ هزار سهم»، «پنج قرارداد»).</summary>
    public static IntentParse<CountValue> Count(string? text)
    {
        var numbers = NumberPhrases(Tokens(text));
        if (numbers.Count == 0)
            return new(null, IntentValueProblem.NoNumber);
        if (numbers.Count > 1)
            return new(null, IntentValueProblem.SeveralNumbers);
        var value = numbers[0].Value;
        if (value != decimal.Truncate(value))
            return new(null, IntentValueProblem.NotWhole);
        if (value < 1 || value > 1e13m)
            return new(null, IntentValueProblem.OutOfRange);
        return new(new CountValue((long)value), IntentValueProblem.None);
    }

    /// <summary>The Jalali months a span names («آذر»، «برج ۹»، «ماه نه»، «سررسید ۱۲»، «آذر و دی»), in order, distinct.</summary>
    public static IReadOnlyList<int> JalaliMonthsOf(string? text)
    {
        var tokens = Tokens(text);
        var months = new List<int>();
        var cue = tokens.Any(MonthCues.Contains);
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (JalaliMonths.TryGetValue(token, out var named))
            {
                if (!months.Contains(named)) months.Add(named);
                continue;
            }

            // «برج ۹»، «ماه نه»: a number right after a month cue, or a bare number when the whole span is an expiry.
            var afterCue = index > 0 && MonthCues.Contains(tokens[index - 1]);
            if ((afterCue || cue && tokens.Count <= 3 || tokens.Count == 1) && SingleNumber(token) is { } number &&
                number == decimal.Truncate(number) && number is >= 1 and <= 12 && !months.Contains((int)number))
                months.Add((int)number);
        }

        return months;
    }

    public static IntentRelativeExpiry RelativeExpiry(string? text)
    {
        var tokens = Tokens(text);
        if (tokens.Any(token => token is "بعدی" or "بعد" or "next" or "آینده" or "اینده"))
            return IntentRelativeExpiry.Next;
        if (tokens.Any(token => token is "نزدیک" or "نزدیکترین" or "نزدیکتر" or "اولین" or "جاری" or "nearest"))
            return IntentRelativeExpiry.Nearest;
        if (tokens.Any(token => token is "همان" or "همین" or "قبلی" or "same"))
            return IntentRelativeExpiry.SameAsBefore;
        return IntentRelativeExpiry.None;
    }

    /// <summary>The numbers of a token list; a compound number («۱ میلیون و ۹۰۰ هزار») is one.</summary>
    public static IReadOnlyList<NumberPhrase> NumberPhrases(IReadOnlyList<string> tokens)
    {
        var phrases = new List<NumberPhrase>();
        var index = 0;
        while (index < tokens.Count)
        {
            if (!IsNumberStart(tokens[index]) && !IsBareScaleStart(tokens, index))
            {
                index++;
                continue;
            }

            var start = index;
            decimal total = 0, current = 0;
            var lastScale = decimal.MaxValue;
            var sawValue = false;
            while (index < tokens.Count)
            {
                var token = tokens[index];
                if (SingleNumber(token) is { } value && (!sawValue || current == 0 || CanAdd(current, value)))
                {
                    current += value;
                    sawValue = true;
                    index++;
                    continue;
                }

                if ((sawValue || index == start) && Scales.TryGetValue(token, out var scale))
                {
                    sawValue = true;
                    if (scale > lastScale && lastScale != decimal.MaxValue)
                    {
                        total = (total + (current == 0 ? 0 : current)) * scale;
                        current = 0;
                    }
                    else
                    {
                        total += (current == 0 ? 1 : current) * scale;
                        current = 0;
                        lastScale = scale;
                    }

                    index++;
                    continue;
                }

                // «و» joins two parts of one number only when a number follows.
                if (sawValue && token == "و" && index + 1 < tokens.Count && IsNumberStart(tokens[index + 1]) &&
                    !(SingleNumber(tokens[index + 1]) is { } next && current > 0 && !CanAdd(current, next) && lastScale == decimal.MaxValue))
                {
                    index++;
                    continue;
                }

                break;
            }

            if (sawValue)
                phrases.Add(new NumberPhrase(total + current, start, index));
            else
                index = start + 1;
        }

        return phrases;
    }

    /// <summary>«صد» + «بیست» add up; «۲۰» + «۳۰» are two numbers.</summary>
    private static bool CanAdd(decimal current, decimal next) =>
        next < 1 ||
        current >= 100 && current % 100 == 0 && next < 100 ||
        current >= 20 && current < 100 && current % 10 == 0 && next < 10;

    private static bool IsNumberStart(string token) => SingleNumber(token) is not null;

    /// <summary>
    /// «هزار و پانصد تومان» starts with a bare scale (one thousand). A vague word before it («چند میلیون») is not a
    /// number, so the scale is not read as one.
    /// </summary>
    private static bool IsBareScaleStart(IReadOnlyList<string> tokens, int index) =>
        Scales.ContainsKey(tokens[index]) && tokens[index] != Hemmat && (index == 0 || !VagueQuantities.Contains(tokens[index - 1]));

    private static readonly HashSet<string> VagueQuantities = new(StringComparer.Ordinal)
    {
        "چند", "چندین", "چندتا", "حدود", "صدها", "هزاران", "میلیون‌ها", "میلیونها", "میلیاردها", "few", "several", "some"
    };

    private static decimal? SingleNumber(string token)
    {
        if (token.Length > 0 && char.IsAsciiDigit(token[0]) &&
            decimal.TryParse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number))
            return number;
        return Words.TryGetValue(token, out var word) ? word : null;
    }

    private static string PrepareDigits(string text)
    {
        var ascii = string.Concat(text.Select(character => character switch
        {
            >= '۰' and <= '۹' => (char)('0' + character - '۰'),
            >= '٠' and <= '٩' => (char)('0' + character - '٠'),
            '٪' => '%',
            '−' => '-',
            _ => character
        }));
        return Thousands.Replace(Thousands.Replace(ascii, "$1$2"), "$1$2");
    }
}

public sealed record CountValue(long Value);

/// <summary>A number found in a token list, with the tokens it spans (end exclusive).</summary>
public sealed record NumberPhrase(decimal Value, int Start, int End);
