using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Domain.Financial.Entities;
using System.Globalization;
using System.Text.RegularExpressions;

namespace FinancialCopilot.Application.AI.Orchestration;

public static partial class FinancialStatementTableIntentRules
{
    public static bool LooksLikeQuarterlyReportTableQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return false;
        var normalized = NormalizeText(query);
        var hasQuarter = ContainsAny(normalized, "فصلی", "فصل", "quarterly", "quarter", "دوره اخیر", "دوره های اخیر", "دوره‌های اخیر") ||
                         ContainsAny(normalized, QuarterlyReportAliases);
        if (!hasQuarter)
            return false;
        // BUG-120: «گزارش عملکرد ماهانه X» asks for the monthly activity report, not the quarterly income table.
        // «ماهانه» (monthly) is a different word from «ماهه» («۱۲ ماهه»), which keeps its current reading.
        if (HasMonthlyCue(normalized) && !HasExplicitQuarterCue(normalized))
            return false;

        var hasIncomeStatement = ResolveStatementType(normalized) == FinancialStatementType.IncomeStatement ||
                                 ContainsAny(normalized, QuarterlyReportAliases) ||
                                 ContainsAny(normalized, "\u0633\u0648\u062f \u062e\u0627\u0644\u0635", "\u0632\u06cc\u0627\u0646 \u062e\u0627\u0644\u0635") ||
                                 ContainsAny(normalized, "income statement", "income statements", "profit and loss", "profit & loss", "financial report", "financial reports");
        var hasTableIntent = ContainsAny(normalized, QuarterlyReportAliases) ||
                             ContainsAny(normalized, "trend", "\u0631\u0648\u0646\u062f") || ContainsAny(normalized,
            "\u062c\u062f\u0648\u0644", "\u06af\u0632\u0627\u0631\u0634", "\u0635\u0648\u0631\u062a \u0633\u0648\u062f", "\u0635\u0648\u0631\u062a \u062f\u0631\u0622\u0645\u062f", "\u062c\u062f\u0648\u0644 \u062f\u0631\u0622\u0645\u062f", "\u0686\u0642\u062f\u0631", "\u0628\u0648\u062f\u0647", "\u0686\u0637\u0648\u0631 \u0628\u0648\u062f\u0647", "\u0622\u062e\u0631\u06cc\u0646",
            "table", "report", "show", "display", "give me", "latest", "last");
        // BUG-135: «تفسیر» («صورت سود و زیان X را تفسیر کن») is an analysis request like «تحلیل».
        var hasAnalysisIntent = ContainsAny(normalized, "تحلیل", "تفسیر", "بررسی", "ارزیابی", "analyze", "analyse", "analysis", "review");
        if (hasIncomeStatement)
            return hasTableIntent && (!hasAnalysisIntent || ContainsAny(normalized,
                "\u06af\u0632\u0627\u0631\u0634", "\u062c\u062f\u0648\u0644", "table", "report", "show", "display"));

        // Preserve established Persian shorthand such as "گزارش فصلی" and "عملکرد ۵ فصل اخیر".
        return ContainsAny(normalized, "گزارش", "جدول", "عملکرد") && !hasAnalysisIntent;
    }

    private static bool HasMonthlyCue(string normalized) =>
        Regex.IsMatch(normalized, @"(?<![\p{L}\p{N}])(?:ماهانه|monthly)(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);

    private static bool HasExplicitQuarterCue(string normalized) =>
        Regex.IsMatch(normalized, @"(?<![\p{L}\p{N}])(?:فصلی|فصل|quarterly|quarters?)(?![\p{L}\p{N}])", RegexOptions.CultureInvariant);

    public static int ResolveQuarterCount(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return 5;
        var normalized = NormalizeText(query);
        if (normalized.Contains("\u0686\u0647\u0627\u0631 \u0641\u0635\u0644", StringComparison.Ordinal)) return 4;
        var match = Regex.Match(normalized, @"(?<count>\d+)\s*(?:فصل|دوره|quarters?)");
        if (!match.Success || !int.TryParse(match.Groups["count"].Value, out var count)) return 5;
        return count;
    }

    public static DateOnly? ResolveEndingPeriod(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        var normalized = NormalizeText(query);
        var match = Regex.Match(normalized, @"(?<year>13\d{2}|14\d{2})[/-](?<month>\d{1,2})[/-](?<day>\d{1,2})");
        if (match.Success && int.TryParse(match.Groups["year"].Value, out var year) &&
            int.TryParse(match.Groups["month"].Value, out var month) && int.TryParse(match.Groups["day"].Value, out var day))
        {
            try
            {
                return DateOnly.FromDateTime(new PersianCalendar().ToDateTime(year, month, day, 0, 0, 0, 0));
            }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        var iso = Regex.Match(normalized, @"(?<date>20\d{2}-\d{2}-\d{2})");
        return iso.Success && DateOnly.TryParse(iso.Groups["date"].Value, out var parsed) ? parsed : null;
    }

    private static readonly string[] IncomeAliases =
    [
        "\u06af\u0632\u0627\u0631\u0634 \u0639\u0645\u0644\u06a9\u0631\u062f",
        "صورت سود و زیان",
        "سود و زیان",
        "صورت درآمد",
        "صورت عملکرد",
        "درآمدها و هزینه ها",
        "درآمدها و هزینه‌ها"
    ];

    private static readonly string[] QuarterlyReportAliases =
    [
        "\u06af\u0632\u0627\u0631\u0634 \u0641\u0635\u0644\u06cc",
        "\u0635\u0648\u0631\u062a \u0633\u0648\u062f \u0648 \u0632\u06cc\u0627\u0646",
        "\u0633\u0648\u062f \u0648 \u0632\u06cc\u0627\u0646",
        "\u06af\u0632\u0627\u0631\u0634 \u0639\u0645\u0644\u06a9\u0631\u062f"
    ];
    private static readonly string[] BalanceAliases =
    [
        "ترازنامه",
        "صورت وضعیت مالی",
        "دارایی و بدهی",
        "دارایی‌ها و بدهی‌ها",
        "دارایی ها و بدهی ها"
    ];

    private static readonly string[] CashFlowAliases =
    [
        "جریان وجه نقد",
        "جریان وجوه نقد",
        "صورت جریان وجوه نقد",
        "صورت جریان نقد",
        "جریان نقدی"
    ];

    private static readonly string[] TableActionAliases =
    [
        "\u0646\u0634\u0648\u0646\u0645 \u0628\u062f\u0647",
        "\u0646\u0645\u0627\u06cc\u0634 \u0628\u062f\u0647",
        "\u0646\u0634\u0627\u0646 \u0628\u062f\u0647",
        "\u0628\u062f\u0647",
        "آخرین",
        "نشان بده",
        "نمایش بده",
        "بده",
        "\u06af\u0632\u0627\u0631\u0634 \u0628\u062f\u0647",
        "چیست",
        "جدول",
        "گزارش"
    ];

    private static readonly string[] AnalysisAliases =
    [
        "تحلیل",
        "بررسی",
        "ارزیابی",
        "نظر"
    ];

    private static readonly string[] StopWords =
    [
        "و",
        "یا",
        "در",
        "به",
        "از",
        "برای",
        "نماد",
        "شرکت",
        "سهم",
        "را",
        "کن",
        "بده",
        "نشان",
        "نمایش",
        "گزارش",
        "آخرین",
        "جدیدترین",
        "جدول",
        "چیست",
        "چیه",
        "فصلی",
        "فصل",
        "quarterly",
        "quarter",
        "financial",
        "statement",
        "statements",
        "report",
        "reports",
        "table",
        "income",
        "profit",
        "loss",
        "show",
        "display",
        "latest",
        "last",
        "give",
        "me",
        "recent",
        "recently",
        "\u0633\u0648\u062f",
        "\u062e\u0627\u0644\u0635",
        "\u0632\u06cc\u0627\u0646",
        "دوره",
        "اخیر",
        "لطفا",
        "لطفاً"
    ];

    // Question and copula words that end a question («سود خالص آخرین فصل فولاد چقدر بوده؟») are never part of the
    // company entity named by a quarterly company hint.
    // BUG-120: the period word «ماهانه» is never part of the company entity either.
    private static readonly string[] QuarterlyHintQuestionWords = ["چقدر", "چقدره", "بوده", "بود", "است", "هست", "چطور", "چگونه", "ماهانه"];

    /// <summary>
    /// The company entity span inside a quarterly company hint («5 غالبر», «فولاد چقدر بوده» → «غالبر», «فولاد»):
    /// question words and a bare number (a quarter count or a year) are never part of a company name. The hint
    /// itself (the request object's CompanyQuery) is unchanged; DeterministicCapabilityInterpreter uses this span.
    /// </summary>
    public static string? QuarterlyCompanyEntityMention(string? companyHint)
    {
        if (string.IsNullOrWhiteSpace(companyHint)) return null;
        var tokens = companyHint.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !QuarterlyHintQuestionWords.Contains(token, StringComparer.OrdinalIgnoreCase) &&
                            !token.All(char.IsDigit))
            .ToArray();
        return tokens.Length == 0 ? null : string.Join(' ', tokens);
    }

    public static bool LooksLikeFinancialStatementTableQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return false;

        var normalized = NormalizeText(query);
        if (ContainsAny(normalized, AnalysisAliases) && !ContainsAny(normalized, "نشان بده", "نمایش بده", "جدول"))
            return false;

        return ResolveStatementType(normalized) is not null &&
               (ContainsAny(normalized, TableActionAliases) ||
                ContainsAny(normalized, IncomeAliases) ||
                ContainsAny(normalized, BalanceAliases) ||
                ContainsAny(normalized, CashFlowAliases));
    }

    public static FinancialStatementTableQuery BuildQuery(string userMessage)
    {
        var normalized = NormalizeText(userMessage);
        return new FinancialStatementTableQuery(
            userMessage,
            ExtractCompanyHint(userMessage),
            ResolveStatementType(normalized),
            ResolvePeriodMonths(normalized),
            ResolveAuditedPreference(normalized),
            ResolveRepresentedPreference(normalized),
            ResolveComposingPreference(normalized));
    }

    /// <summary>
    /// Builds the quarterly report table request used by the V2 workflow. Persian plural report
    /// cues are removed as whole words so their suffixes cannot become part of a ticker hint.
    /// </summary>
    public static FinancialStatementTableQuery BuildQuarterlyQuery(string userMessage)
    {
        var query = BuildQuery(userMessage);
        return query with
        {
            CompanyQuery = ExtractQuarterlyCompanyHint(userMessage),
            StatementType = FinancialStatementType.IncomeStatement,
            UseQuarterlyReportTable = true,
            QuarterCount = ResolveQuarterCount(userMessage),
            EndingPeriod = ResolveEndingPeriod(userMessage)
        };
    }

    public static string NormalizeText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var normalized = text.Trim()
            .Replace('ك', 'ک')
            .Replace('ي', 'ی')
            .Replace('ى', 'ی')
            .Replace("\u200c", " ")
            .ToLowerInvariant();

        for (var i = 0; i <= 9; i++)
        {
            normalized = normalized.Replace((char)(0x06F0 + i), (char)('0' + i));
            normalized = normalized.Replace((char)(0x0660 + i), (char)('0' + i));
        }

        while (normalized.Contains("  ", StringComparison.Ordinal))
            normalized = normalized.Replace("  ", " ", StringComparison.Ordinal);

        return normalized;
    }

    private static FinancialStatementType? ResolveStatementType(string normalized)
    {
        if (ContainsAny(normalized, BalanceAliases))
            return FinancialStatementType.BalanceSheet;

        if (ContainsAny(normalized, CashFlowAliases))
            return FinancialStatementType.CashFlow;

        if (ContainsAny(normalized, IncomeAliases))
            return FinancialStatementType.IncomeStatement;

        return null;
    }

    private static int? ResolvePeriodMonths(string normalized) => normalized switch
    {
        var s when ContainsAny(s, "12 ماهه", "12ماهه", "دوازده ماهه", "سالانه") => 12,
        var s when ContainsAny(s, "9 ماهه", "9ماهه", "نه ماهه") => 9,
        var s when ContainsAny(s, "6 ماهه", "6ماهه", "شش ماهه") => 6,
        var s when ContainsAny(s, "3 ماهه", "3ماهه", "سه ماهه", "فصلی") => 3,
        _ => null
    };

    private static bool? ResolveAuditedPreference(string normalized)
    {
        if (ContainsAny(normalized, "حسابرسی نشده", "حسابرسی‌نشده"))
            return false;

        if (ContainsAny(normalized, "حسابرسی شده", "حسابرسی‌شده"))
            return true;

        return null;
    }

    private static bool? ResolveRepresentedPreference(string normalized)
    {
        if (ContainsAny(normalized, "تجدید ارائه نشده", "تجدیدارائه نشده", "اصلی"))
            return false;

        if (ContainsAny(normalized, "تجدید ارائه شده", "تجدیدارائه شده"))
            return true;

        return null;
    }

    private static bool? ResolveComposingPreference(string normalized)
    {
        if (ContainsAny(normalized, "غیرتلفیقی", "غیر تلفیقی", "شرکت اصلی", "standalone", "parent"))
            return false;

        if (ContainsAny(normalized, "تلفیقی", "consolidated", "گروه"))
            return true;

        return null;
    }

    private static string? ExtractCompanyHint(string userMessage)
    {
        var normalized = NormalizeText(userMessage);
        foreach (var phrase in IncomeAliases
                     .Concat(BalanceAliases)
                     .Concat(CashFlowAliases)
                     .Concat(TableActionAliases)
                     .Concat(AnalysisAliases)
                     .OrderByDescending(phrase => phrase.Length))
        {
            normalized = normalized.Replace(NormalizeText(phrase), " ", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var phrase in new[]
                 {
                     "3 ماهه", "سه ماهه", "6 ماهه", "شش ماهه", "9 ماهه", "نه ماهه",
                     "12 ماهه", "دوازده ماهه", "سالانه", "حسابرسی شده", "حسابرسی نشده",
                     "تجدید ارائه شده", "تجدید ارائه نشده", "تلفیقی", "غیرتلفیقی",
                     "غیر تلفیقی", "شرکت اصلی", "اصلی", "فصل اخیر", "فصل آخر",
                     "دوره اخیر", "last quarters", "last quarter", "quarterly"
                 })
        {
            normalized = normalized.Replace(NormalizeText(phrase), " ", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var ch in new[] { "؟", "?", "!", "،", ",", ":", ";", "(", ")", "«", "»" })
            normalized = normalized.Replace(ch, " ", StringComparison.OrdinalIgnoreCase);

        while (normalized.Contains("  ", StringComparison.Ordinal))
            normalized = normalized.Replace("  ", " ", StringComparison.Ordinal);

        var tokens = normalized
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !StopWords.Contains(token, StringComparer.OrdinalIgnoreCase))
            .ToList();

        return tokens.Count == 0 ? null : string.Join(' ', tokens);
    }

    private static string? ExtractQuarterlyCompanyHint(string userMessage)
    {
        var normalized = NormalizeText(userMessage);
        var phraseCues = IncomeAliases
            .Concat(QuarterlyReportAliases)
            .Concat(BalanceAliases)
            .Concat(CashFlowAliases)
            .Concat(TableActionAliases)
            .Concat(AnalysisAliases)
            .Concat(["trend", "\u0631\u0648\u0646\u062f", "\u0686\u0647\u0627\u0631 \u0641\u0635\u0644 \u0627\u062e\u06cc\u0631", "\u0686\u0637\u0648\u0631 \u0628\u0648\u062f\u0647"])
            .Concat(["گزارشات", "گزارش ها", "گزارش های", "گزارشها", "گزارشهای"])
            .OrderByDescending(phrase => phrase.Length);
        foreach (var phrase in phraseCues)
            normalized = RemoveWholePhrase(normalized, NormalizeText(phrase));

        foreach (var phrase in new[]
                 {
                     "3 ماهه", "سه ماهه", "6 ماهه", "شش ماهه", "9 ماهه", "نه ماهه",
                     "12 ماهه", "دوازده ماهه", "سالانه", "فصل اخیر", "فصل آخر", "دوره اخیر",
                     "دوره آخر", "last quarters", "last quarter", "quarterly", "financial reports",
                     "financial report", "income statements", "income statement", "profit and loss",
                     "profit & loss", "reports", "report", "table", "quarter", "quarters"
                 })
        {
            normalized = RemoveWholePhrase(normalized, NormalizeText(phrase));
        }

        foreach (var ch in new[] { "؟", "?", "!", "،", ",", ":", ";", "(", ")", "«", "»" })
            normalized = normalized.Replace(ch, " ", StringComparison.OrdinalIgnoreCase);

        while (normalized.Contains("  ", StringComparison.Ordinal))
            normalized = normalized.Replace("  ", " ", StringComparison.Ordinal);

        var stopWords = StopWords.Concat(["های", "ها", "اخیر", "آخر", "فصلی", "فصل", "دوره"]);
        var tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(token => !stopWords.Contains(token, StringComparer.OrdinalIgnoreCase))
            .ToArray();
        return tokens.Length == 0 ? null : string.Join(' ', tokens);
    }

    private static string RemoveWholePhrase(string value, string phrase)
    {
        var words = Regex.Escape(phrase).Replace("\\ ", "\\s+");
        return Regex.Replace(value, $"(?<![\\p{{L}}\\p{{N}}]){words}(?![\\p{{L}}\\p{{N}}])", " ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static bool ContainsAny(string value, IEnumerable<string> candidates) =>
        candidates.Any(candidate => value.Contains(NormalizeText(candidate), StringComparison.OrdinalIgnoreCase));

    private static bool ContainsAny(string value, params string[] candidates) =>
        candidates.Any(candidate => value.Contains(NormalizeText(candidate), StringComparison.OrdinalIgnoreCase));
}
