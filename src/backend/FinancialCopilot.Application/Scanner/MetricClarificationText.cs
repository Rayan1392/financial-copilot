namespace FinancialCopilot.Application.Scanner;

/// <summary>
/// BUG-159: the clarification sentences of the symbol lookup and scanner parsers when a metric word is not understood.
/// They can be shown to the user, so a question written in Persian gets a Persian sentence.
/// </summary>
public static class MetricClarificationText
{
    public static string NotRecognized(string term, string? question) =>
        IsPersian(question)
            ? $"معیار «{term}» را نمی‌شناسم؛ مثلاً قیمت، P/E یا ارزش بازار را بپرسید."
            : $"Metric term '{term}' is not recognized in the supported catalog.";

    public static string NoneResolved(string? question) =>
        IsPersian(question)
            ? "معیار خواسته‌شده را نشناختم؛ مثلاً قیمت، P/E یا ارزش بازار را بپرسید."
            : "None of the requested metric terms could be resolved.";

    public static string NotResolved(IEnumerable<string> terms, string? question)
    {
        var list = terms.ToList();
        return IsPersian(question)
            ? $"این معیارها را نشناختم: {string.Join("، ", list.Select(term => $"«{term}»"))}. لطفاً معیار را دقیق‌تر بنویسید."
            : $"The following metric terms could not be uniquely resolved: {string.Join(", ", list.Select(term => $"'{term}'"))}.";
    }

    private static bool IsPersian(string? text) =>
        text is not null && text.Any(character => character is >= '؀' and <= 'ۿ');
}
