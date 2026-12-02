using System.Globalization;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class FundPortfolioCapability
{
    public const string Code = "fund_portfolio";
}

/// <summary>A question about the monthly portfolio of one fund (Feature 179).</summary>
/// <param name="Month">1–12 when the question names a month («آبان»).</param>
/// <param name="Year">The Jalali year written after the month («آبان ۱۴۰۵»).</param>
public sealed record FundPortfolioRequest(Guid FundId, string FundName, int? Month = null, int? Year = null)
{
    private const string FundKey = "fund=";
    private const string MonthKey = "month=";

    /// <summary>The fund and month as they travel in the task state; slice 3 reads the active fund from it (requirement 24).</summary>
    public string SlotValue => FundKey + FundId.ToString("N") +
                               (Month is { } month
                                   ? ";" + MonthKey + (Year is { } year ? year.ToString(CultureInfo.InvariantCulture) + "/" : string.Empty) +
                                     month.ToString(CultureInfo.InvariantCulture)
                                   : string.Empty);

    public FundPortfolioMonthQuery? MonthQuery => Month is { } value ? new FundPortfolioMonthQuery(value, Year) : null;

    public static (Guid FundId, FundPortfolioMonthQuery? Month)? ParseSlot(string? value)
    {
        if (value?.StartsWith(FundKey, StringComparison.Ordinal) != true) return null;
        var parts = value.Split(';');
        if (!Guid.TryParseExact(parts[0][FundKey.Length..], "N", out var fundId)) return null;
        FundPortfolioMonthQuery? month = null;
        if (parts.Length > 1 && parts[1].StartsWith(MonthKey, StringComparison.Ordinal))
        {
            var text = parts[1][MonthKey.Length..].Split('/');
            int? year = text.Length == 2 && int.TryParse(text[0], NumberStyles.None, CultureInfo.InvariantCulture, out var y) ? y : null;
            if (int.TryParse(text[^1], NumberStyles.None, CultureInfo.InvariantCulture, out var m) && m is >= 1 and <= 12)
                month = new FundPortfolioMonthQuery(m, year);
        }

        return (fundId, month);
    }
}

/// <summary>
/// Feature 179 requirements 16–17. A message is a fund portfolio question when it names one fund of the catalog
/// after «صندوق» or a portfolio word, or is only the fund's name. Every other word must be one of the known request,
/// framing or month words, so another kind of question («قیمت اهرم», «اهرم مؤثر ضمخا9021», «چرا اهرم ریخت») keeps
/// its route. The catalog holds only funds with an active report.
/// </summary>
public static class FundPortfolioIntentRules
{
    public const int MaxMessageLength = 120;

    private static readonly HashSet<string> FundWords = new(StringComparer.Ordinal) { "صندوق", "fund" };

    private static readonly HashSet<string> PortfolioWords = new(StringComparer.Ordinal)
    {
        "پرتفوی", "پورتفوی", "پرتفو", "پورتفو", "پرتفولیو", "پورتفولیو", "سبد", "portfolio", "holdings"
    };

    /// <summary>Framing words accepted around a fund named after «صندوق» or a portfolio word.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "دارایی", "داراییهای", "دارایی‌های", "های", "ها", "ی", "را", "رو", "برای", "از", "در", "به", "این", "مال",
        "سرمایه", "گذاری", "سرمایهگذاری", "سهام", "سهامی", "ترکیب", "وضعیت", "تغییرات", "تغییر", "گزارش", "ماه", "ماهانه",
        "ماهیانه", "آخرین", "اخیر", "جدید", "فعلی", "کنونی", "منتهی", "چیست", "چیه", "چی", "هست", "است", "بده", "بدهید",
        "نشان", "نمایش", "کن", "کنید", "لطفا", "لطفاً", "show", "me", "the", "of", "please", "latest", "monthly"
    };

    private static readonly Dictionary<string, int> MonthWords = new(StringComparer.Ordinal)
    {
        ["فروردین"] = 1, ["اردیبهشت"] = 2, ["خرداد"] = 3, ["تیر"] = 4, ["مرداد"] = 5, ["امرداد"] = 5, ["شهریور"] = 6,
        ["مهر"] = 7, ["آبان"] = 8, ["ابان"] = 8, ["آذر"] = 9, ["اذر"] = 9, ["دی"] = 10, ["بهمن"] = 11, ["اسفند"] = 12
    };

    public static FundPortfolioRequest? TryMatch(string? message, IReadOnlyList<FundAliasEntry> funds)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength || funds.Count == 0) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0) return null;

        var match = FindFund(tokens, funds);
        if (match is null) return null;
        var (fund, start, length) = match.Value;

        var consumed = new bool[tokens.Count];
        for (var offset = 0; offset < length; offset++) consumed[start + offset] = true;

        // «صندوق» or a portfolio word before the name.
        var hasTrigger = false;
        for (var index = 0; index < start; index++)
        {
            if (!FundWords.Contains(tokens[index]) && !PortfolioWords.Contains(tokens[index])) continue;
            consumed[index] = true;
            hasTrigger = true;
        }

        int? month = null;
        int? year = null;
        if (hasTrigger)
        {
            for (var index = 0; index < tokens.Count; index++)
            {
                if (consumed[index]) continue;
                var token = tokens[index];
                if (MonthWords.TryGetValue(token, out var named))
                {
                    if (month is not null) return null;
                    month = named;
                    consumed[index] = true;
                    if (index + 1 < tokens.Count && ReadYear(tokens[index + 1]) is { } written)
                    {
                        year = written;
                        consumed[index + 1] = true;
                        index++;
                    }

                    continue;
                }

                if (Fillers.Contains(token) || FundWords.Contains(token) || PortfolioWords.Contains(token) ||
                    PersianRequestWords.Contains(token))
                    consumed[index] = true;
                else
                    return null;
            }
        }
        else
        {
            // Only the fund's name, with request words around it (OQ-306: «قیمت اهرم» keeps the symbol snapshot).
            for (var index = 0; index < tokens.Count; index++)
                if (!consumed[index] && !PersianRequestWords.Contains(tokens[index]))
                    return null;
        }

        return new FundPortfolioRequest(fund.FundId, fund.DisplayName, month, year);
    }

    public static QueryInterpretation BuildInterpretation(string message, FundPortfolioRequest request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(FundPortfolioCapability.Code, "explicit-fund-portfolio", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(FundPortfolioCapability.Code, registryVersion, confidence, [evidence])],
            [],
            [],
            null,
            null,
            null,
            [],
            [],
            confidence,
            [evidence],
            registryVersion,
            InterpretationConfidencePolicy.Band(confidence));
    }

    /// <summary>The longest alias of exactly one fund that appears as whole tokens; null for none or two funds.</summary>
    private static (FundAliasEntry Fund, int Start, int Length)? FindFund(IReadOnlyList<string> tokens, IReadOnlyList<FundAliasEntry> funds)
    {
        (FundAliasEntry Fund, int Start, int Length)? best = null;
        var fundsSeen = new HashSet<Guid>();
        foreach (var fund in funds)
        {
            foreach (var alias in fund.Aliases)
            {
                var aliasTokens = OptionComparisonIntentRules.Tokens(alias);
                if (aliasTokens.Count == 0) continue;
                for (var start = 0; start + aliasTokens.Count <= tokens.Count; start++)
                {
                    if (!aliasTokens.Select((token, offset) => tokens[start + offset] == token).All(same => same)) continue;
                    fundsSeen.Add(fund.FundId);
                    if (best is null || aliasTokens.Count > best.Value.Length) best = (fund, start, aliasTokens.Count);
                }
            }
        }

        // Two funds named in one message are a comparison, which this answer does not give.
        return fundsSeen.Count == 1 ? best : null;
    }

    private static int? ReadYear(string token) =>
        token.Length == 4 && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var year) && year is >= 1380 and <= 1499
            ? year
            : null;
}

/// <summary>Whether a message goes to the fund portfolio card (V2 only).</summary>
public interface IFundPortfolioMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer.</summary>
    Task<FundPortfolioRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

public sealed class FundPortfolioMatcher(
    IChatCapabilityAvailability availability,
    IFundAliasCatalog catalog) : IFundPortfolioMatcher
{
    public async Task<FundPortfolioRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null || string.IsNullOrWhiteSpace(request.Message) ||
            request.Message.Length > FundPortfolioIntentRules.MaxMessageLength ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.FundPortfolio, FundPortfolioCapability.Code).IsAvailable)
            return null;
        try
        {
            return FundPortfolioIntentRules.TryMatch(request.Message, await catalog.GetAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The fund list could not be read: the message keeps today's route.
            return null;
        }
    }
}
