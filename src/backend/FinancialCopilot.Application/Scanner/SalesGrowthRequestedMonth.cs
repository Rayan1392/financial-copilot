using System.Globalization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.AI.SemanticIntent;

namespace FinancialCopilot.Application.Scanner;

/// <summary>A Jalali month the user named in a sales-growth list question («بیشترین رشد فروش در آبان»).</summary>
/// <param name="Period">The month as the monthly-sales snapshots store it (Jalali year and month).</param>
/// <param name="Phrase">The words that named it, so they are not read as anything else (for example «پارسال» as the basis).</param>
public sealed record SalesGrowthRequestedMonth(SalesGrowthEvaluationPeriod Period, string Phrase)
{
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);
    private static readonly PersianCalendar Persian = new();

    // «مهر» (seal), «تیر» (arrow) and «دی» are ordinary words too: they name a month only next to a cue.
    private static readonly HashSet<string> AmbiguousMonthWords = new(StringComparer.Ordinal) { "مهر", "تیر", "دی" };
    private static readonly HashSet<string> MonthCuesBefore = new(StringComparer.Ordinal) { "در", "ماه", "برج", "طی" };
    private static readonly HashSet<string> ThisYearWords = new(StringComparer.Ordinal) { "امسال", "جاری" };
    private static readonly HashSet<string> LastYearWords = new(StringComparer.Ordinal) { "پارسال" };
    private static readonly Regex YearToken = new("^(13|14)\\d\\d$", RegexOptions.CultureInvariant);

    private static readonly string[] MonthNames =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    /// <summary>
    /// Reads the first named Jalali month, with an optional year right after it (1405, «امسال», «پارسال», «سال قبل»).
    /// With no year it is the latest such month not after today's Tehran date.
    /// </summary>
    public static SalesGrowthRequestedMonth? Read(string? text, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var tokens = Tokenize(text);
        for (var index = 0; index < tokens.Count; index++)
        {
            var month = MonthOf(tokens[index]);
            if (month is null)
                continue;

            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            var cued = index > 0 && MonthCuesBefore.Contains(tokens[index - 1]) ||
                       next is not null && (next == "ماه" || YearToken.IsMatch(next) || ThisYearWords.Contains(next) ||
                                            LastYearWords.Contains(next));
            if (AmbiguousMonthWords.Contains(tokens[index]) && !cued)
                continue;

            var tehranToday = utcNow.ToOffset(TehranOffset).DateTime;
            var currentYear = Persian.GetYear(tehranToday);
            var currentMonth = Persian.GetMonth(tehranToday);

            // «آبان ماه ۱۴۰۴»: the year may follow «ماه».
            var yearIndex = next == "ماه" ? index + 2 : index + 1;
            var yearWord = yearIndex < tokens.Count ? tokens[yearIndex] : null;
            var yearNext = yearIndex + 1 < tokens.Count ? tokens[yearIndex + 1] : null;
            var phraseEnd = next == "ماه" ? index + 1 : index;
            int year;
            if (yearWord is not null && YearToken.IsMatch(yearWord))
            {
                year = int.Parse(yearWord, CultureInfo.InvariantCulture);
                phraseEnd = yearIndex;
            }
            else if (yearWord is not null && ThisYearWords.Contains(yearWord))
            {
                year = currentYear;
                phraseEnd = yearIndex;
            }
            else if (yearWord is not null && LastYearWords.Contains(yearWord) ||
                     yearWord == "سال" && yearNext is "قبل" or "گذشته" &&
                     !IsBasisPhrase(tokens, index))
            {
                year = currentYear - 1;
                phraseEnd = yearWord == "سال" ? yearIndex + 1 : yearIndex;
            }
            else
            {
                year = month.Value <= currentMonth ? currentYear : currentYear - 1;
            }

            return new SalesGrowthRequestedMonth(
                new SalesGrowthEvaluationPeriod(year, month.Value),
                string.Join(' ', tokens.Skip(index).Take(phraseEnd - index + 1)));
        }

        return null;
    }

    /// <summary>«آبان ۱۴۰۵».</summary>
    public static string Display(SalesGrowthEvaluationPeriod period) =>
        $"{MonthNames[period.Month - 1]} {ToPersianDigits(period.Year.ToString(CultureInfo.InvariantCulture))}";

    /// <summary>«آبان ۱۴۰۵» for a stored first-of-month date (Jalali year and month kept as the date's parts).</summary>
    public static string Display(DateOnly firstDay) => Display(new SalesGrowthEvaluationPeriod(firstDay.Year, firstDay.Month));

    /// <summary>
    /// The text with the month phrase taken out (digits already ASCII), so «پارسال» or the year «1405» is not read
    /// again as the basis or as a growth threshold. Punctuation and the rest of the text are kept.
    /// </summary>
    public string RemoveFrom(string text)
    {
        var pattern = "(?<![\\p{L}\\p{N}])" +
                      string.Join("[\\s\\u200C]+", Phrase.Split(' ').Select(Regex.Escape)) +
                      "(?![\\p{L}\\p{N}])";
        return Regex.Replace(text.Replace('ي', 'ی').Replace('ك', 'ک'), pattern, " ", RegexOptions.CultureInvariant);
    }

    public static bool IsMonthWord(string token) => MonthOf(token) is not null;

    private static int? MonthOf(string token) =>
        IntentValueParsers.JalaliMonths.TryGetValue(token, out var month) ? month : null;

    // «آبان نسبت به سال قبل» is the basis, not the year: «سال قبل» right after the month names the year only when
    // nothing in the question already says «نسبت به».
    private static bool IsBasisPhrase(IReadOnlyList<string> tokens, int monthIndex) =>
        tokens.Take(monthIndex).Any(token => token == "نسبت");

    private static List<string> Tokenize(string text)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var character in text)
        {
            var mapped = character switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                'أ' or 'إ' => 'ا',
                '‌' or '‍' or '﻿' => ' ',
                >= '۰' and <= '۹' => (char)('0' + character - '۰'),
                >= '٠' and <= '٩' => (char)('0' + character - '٠'),
                _ => char.IsLetterOrDigit(character) ? character : ' '
            };
            builder.Append(mapped);
        }

        return builder.ToString().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static string ToPersianDigits(string value) =>
        new(value.Select(character => character is >= '0' and <= '9' ? (char)('۰' + character - '0') : character).ToArray());
}
