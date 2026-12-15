using FinancialCopilot.Application.FinancialData.Technical.Overview;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 199 change "index gauges" (task 4): the index a technical question names. The word «شاخص» is required, so a
/// share whose symbol is also an industry word («خودرو») keeps its own card. What follows it, after the topic and framing
/// words are dropped, decides the index:
/// <list type="bullet">
/// <item>nothing, «کل», «بورس», «کل بورس»: the total index (TEDPIX);</item>
/// <item>«هم وزن» / «هموزن»: the equal-weight total index;</item>
/// <item>«فرابورس»: the Farabourse total index;</item>
/// <item>«قیمت» (with or without «هم وزن»): the price index;</item>
/// <item>anything else of one to four words: an industry index by name («شاخص خودرو», «شاخص فلزات اساسی»).</item>
/// </list>
/// A message with other content (a second «شاخص», a number, a comparison) is not taken.
/// </summary>
public static class TechnicalIndexIntentRules
{
    public const string IndexWord = "شاخص";
    public const int MaxIndustryWords = 4;

    private static readonly HashSet<string> TopicWords = new(StringComparer.Ordinal)
    {
        "تکنیکال", "تکنیکالی", "پیوت", "technical", "analysis", "pivot", "تحلیل", "وضعیت", "خلاصه", "خلاصهٔ", "گیج", "گیجهای", "عقربه"
    };

    private static readonly HashSet<string> FramingWords = new(StringComparer.Ordinal)
    {
        "ی", "ها", "های", "را", "رو", "از", "در", "به", "برای", "با", "چیه", "چیست", "چطوره", "چطور", "چگونه", "چی", "چه", "است", "هست",
        "امروز", "الان", "فعلی", "بگو", "بده", "نشان", "نشون", "کن", "بکن", "لطفا", "لطفاً", "میخوام", "میخواهم", "ببینم", "of", "the",
        "index", "بازار", "تهران", "اوراق", "بهادار"
    };

    private static readonly HashSet<string> RejectWords = new(StringComparer.Ordinal)
    {
        "و", "یا", "مقایسه", "فهرست", "لیست", "همه", "سهام", "سهمهای", "سهم", "نماد", "نمادهای", "صندوق", "صندوقهای"
    };

    public static TechnicalIndexName? Match(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return null;
        var tokens = OptionComparisonIntentRules.Tokens(text)
            .Select(token => token.Replace("‌", string.Empty, StringComparison.Ordinal))
            .Where(token => !TopicWords.Contains(token) && !FramingWords.Contains(token))
            .ToList();
        var at = tokens.IndexOf(IndexWord);
        if (at < 0 || tokens.Count(token => token == IndexWord) > 1 || tokens.Any(RejectWords.Contains) ||
            tokens.Any(token => token.Any(char.IsAsciiDigit)))
            return null;
        // «شاخص» must open the name: «خودرو شاخص» is not an index question.
        if (at != 0) return null;

        var rest = JoinEqualWeight(tokens.Skip(1).ToList());
        var equalWeight = rest.Remove("هموزن");
        var price = rest.Remove("قیمت");
        var farabourse = rest.Remove("فرابورس");
        rest.RemoveAll(token => token is "کل" or "بورس");

        if (farabourse)
            return rest.Count == 0 && !equalWeight && !price ? TechnicalIndexName.Farabourse : null;
        if (price)
            return rest.Count == 0 ? equalWeight ? TechnicalIndexName.PriceEqualWeight : TechnicalIndexName.Price : null;
        if (equalWeight)
            return rest.Count == 0 ? TechnicalIndexName.TotalEqualWeight : null;
        if (rest.Count == 0)
            return TechnicalIndexName.Total;

        // Industry: the words after «شاخص» exactly as typed (minus «کل»/«بورس», which never name an industry).
        var industry = tokens.Skip(1).Where(token => token is not "کل" and not "بورس").ToList();
        return industry.Count <= MaxIndustryWords && industry.All(token => token.All(char.IsLetter))
            ? TechnicalIndexName.Industry(string.Join(' ', industry))
            : null;
    }

    /// <summary>«هم وزن» typed as two words becomes one token.</summary>
    private static List<string> JoinEqualWeight(List<string> tokens)
    {
        var result = new List<string>(tokens.Count);
        for (var index = 0; index < tokens.Count; index++)
        {
            if (tokens[index] == "هم" && index + 1 < tokens.Count && tokens[index + 1] == "وزن")
            {
                result.Add("هموزن");
                index++;
                continue;
            }

            result.Add(tokens[index]);
        }

        return result;
    }
}
