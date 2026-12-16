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
    private const string ChoiceKey = "fund-choice=";

    /// <summary>
    /// BUG-100: the fund name as typed (normalized words) when it was not a catalog name. With <see cref="Choices"/> the
    /// fund is not chosen yet; without them <see cref="FundId"/> is the fund the slip was corrected to.
    /// </summary>
    public string? TypedName { get; init; }

    /// <summary>BUG-100: the funds close to a mistyped name, best first, offered as "did you mean".</summary>
    public IReadOnlyList<FundNameChoice>? Choices { get; init; }

    /// <summary>BUG-100: the name was mistyped and the user is asked which fund was meant.</summary>
    public bool IsChoice => Choices is { Count: > 0 };

    /// <summary>BUG-100: a mistyped name with the funds it may mean; no fund is chosen.</summary>
    public static FundPortfolioRequest Choose(string typedName, IReadOnlyList<FundNameChoice> choices) =>
        new(Guid.Empty, typedName) { TypedName = typedName, Choices = choices };

    /// <summary>BUG-100: the typed name of a "did you mean" slot; null for any other slot.</summary>
    public static string? ParseChoiceSlot(string? value) =>
        value?.StartsWith(ChoiceKey, StringComparison.Ordinal) == true && value.Length > ChoiceKey.Length ? value[ChoiceKey.Length..] : null;

    /// <summary>The fund and month as they travel in the task state; slice 3 reads the active fund from it (requirement 24).</summary>
    public string SlotValue => IsChoice ? ChoiceKey + TypedName : FundKey + FundId.ToString("N") +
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
/// its route. The catalog holds only funds with an active report. BUG-100: in the explicit shape («صندوق» or a portfolio
/// word before the name) a name that is no catalog name is read as a possibly mistyped fund name.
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

    /// <summary>The most words a mistyped fund name may span («اهرمی کاریزما» is two).</summary>
    private const int MaxTypedNameWords = 3;

    /// <param name="typoOptions">
    /// BUG-100: the Feature 178 settings the typo rule reads (auto-correct switch, candidate threshold and count).
    /// </param>
    public static FundPortfolioRequest? TryMatch(
        string? message,
        IReadOnlyList<FundAliasEntry> funds,
        CanonicalEntityResolutionOptions? typoOptions = null)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength || funds.Count == 0) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0) return null;

        var (match, fundsNamed) = FindFund(tokens, funds);
        // BUG-159: an alias that starts with «صندوق» («صندوق اهرم», a stored alias in prod) swallowed the trigger word, so
        // the words around it («جمع دارایی صندوق اهرم») were read as if no «صندوق» came before the name. The leading fund
        // word is the trigger, and the name is the rest.
        while (match is { Length: > 1 } named && FundWords.Contains(tokens[named.Start]))
            match = named with { Start = named.Start + 1, Length = named.Length - 1 };
        if (match is { } found)
            return ReadWords(tokens, found.Start, found.Length, triggerRequired: false) is { } words
                ? new FundPortfolioRequest(found.Fund.FundId, found.Fund.DisplayName, words.Month, words.Year)
                : null;

        // BUG-100: no catalog name in the message (two names are a comparison and keep their route).
        return fundsNamed == 0 ? TryMatchMistyped(tokens, funds, typoOptions ?? new CanonicalEntityResolutionOptions()) : null;
    }

    /// <summary>
    /// BUG-100: an explicit fund question («پرتفوی صندوق اهرن», «صندوق اهرن») whose name is not a catalog name. Only the
    /// shape with «صندوق» or a portfolio word before the name is read, so a bare word or free text keeps its route; the
    /// name is the one run of words that are not framing words. <see cref="FundNameCorrection"/> decides between a
    /// corrected fund, "did you mean" choices and nothing.
    /// </summary>
    private static FundPortfolioRequest? TryMatchMistyped(
        IReadOnlyList<string> tokens,
        IReadOnlyList<FundAliasEntry> funds,
        CanonicalEntityResolutionOptions options)
    {
        var unknown = Enumerable.Range(0, tokens.Count).Where(index => !IsFramingWord(tokens, index)).ToArray();
        if (unknown.Length is 0 or > MaxTypedNameWords || unknown[^1] - unknown[0] + 1 != unknown.Length) return null;
        if (ReadWords(tokens, unknown[0], unknown.Length, triggerRequired: true) is not { } words) return null;

        var typed = string.Join(' ', tokens.Skip(unknown[0]).Take(unknown.Length));
        return FundNameCorrection.Find(typed, funds, options) switch
        {
            { Choices.Count: > 0 } choices => FundPortfolioRequest.Choose(typed, choices.Choices),
            { Corrected: { } fund } => new FundPortfolioRequest(fund.FundId, fund.DisplayName, words.Month, words.Year) { TypedName = typed },
            _ => null
        };
    }

    /// <summary>Feature 209: words that ask for a fund's size and nothing else («ارزش صندوق اهرم»).</summary>
    private static readonly HashSet<string> SizeOnlyWords = new(StringComparer.Ordinal) { "ارزش", "اندازه", "اندازهٔ", "اندازهی", "حجم", "بزرگی", "aum", "size" };

    /// <summary>Feature 209: verbs of a size question («چقدر دارایی دارد»).</summary>
    private static readonly HashSet<string> HaveWords = new(StringComparer.Ordinal) { "دارد", "داره", "داراست", "has" };

    /// <summary>A Feature 209 size word: an assets word, a size word, or «دارد» beside them.</summary>
    private static bool IsSizeWord(string token)
    {
        var bare = token.Replace("\u200c", string.Empty, StringComparison.Ordinal);
        return FundCategoryIntentRules.AssetWords.Contains(bare) || FundCategoryIntentRules.SizeWords.Contains(bare) || HaveWords.Contains(bare);
    }

    /// <summary>
    /// Feature 209 requirement 7: the message asks only for the fund's total assets («جمع دارایی صندوق اهرم», «ارزش صندوق
    /// اهرم چقدر است») — a size-only word, or «دارایی» with a size word — and has no portfolio word. «دارایی صندوق اهرم»
    /// alone keeps the portfolio card: it asks for holdings as often as size.
    /// </summary>
    public static bool IsTotalAssetsQuestion(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return false;
        var tokens = OptionComparisonIntentRules.Tokens(message).Select(token => token.Replace("\u200c", string.Empty, StringComparison.Ordinal)).ToList();
        if (tokens.Any(PortfolioWords.Contains)) return false;
        if (tokens.Any(SizeOnlyWords.Contains)) return true;
        return tokens.Any(FundCategoryIntentRules.AssetWords.Contains) && tokens.Any(FundCategoryIntentRules.SizeWords.Contains);
    }

    /// <summary>A word the fund rules read around a fund name: trigger, framing, request or month word, or a month's year.</summary>
    private static bool IsFramingWord(IReadOnlyList<string> tokens, int index)
    {
        var token = tokens[index];
        return FundWords.Contains(token) || PortfolioWords.Contains(token) || Fillers.Contains(token) || IsSizeWord(token) ||
               MonthWords.ContainsKey(token) || PersianRequestWords.Contains(token) ||
               index > 0 && MonthWords.ContainsKey(tokens[index - 1]) && ReadYear(token) is not null;
    }

    /// <summary>
    /// The words around the fund name at <paramref name="start"/>: the month (and its year) when «صندوق» or a portfolio
    /// word comes before the name, otherwise only request words. Null when another word is left.
    /// </summary>
    private static (int? Month, int? Year)? ReadWords(IReadOnlyList<string> tokens, int start, int length, bool triggerRequired)
    {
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

        if (triggerRequired && !hasTrigger) return null;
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
                    PersianRequestWords.Contains(token) || IsSizeWord(token))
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

        return (month, year);
    }

    public static QueryInterpretation BuildInterpretation(string message, FundPortfolioRequest request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(FundPortfolioCapability.Code,
            request.TypedName is null ? "explicit-fund-portfolio" : "mistyped-fund-portfolio", QueryValueProvenance.UserExplicit);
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

    /// <summary>
    /// The longest alias of exactly one fund that appears as whole tokens (null for none or two funds), and how many
    /// funds the message names.
    /// </summary>
    private static ((FundAliasEntry Fund, int Start, int Length)? Match, int FundsNamed) FindFund(
        IReadOnlyList<string> tokens, IReadOnlyList<FundAliasEntry> funds)
    {
        var matches = new List<(FundAliasEntry Fund, int Start, int Length)>();
        foreach (var fund in funds)
        {
            foreach (var alias in fund.Aliases)
            {
                var aliasTokens = OptionComparisonIntentRules.Tokens(alias);
                if (aliasTokens.Count == 0) continue;
                for (var start = 0; start + aliasTokens.Count <= tokens.Count; start++)
                {
                    if (!aliasTokens.Select((token, offset) => tokens[start + offset] == token).All(same => same)) continue;
                    matches.Add((fund, start, aliasTokens.Count));
                }
            }
        }

        // BUG-159: «ارزش» is the symbol of a fund (ارزش آفرین بیدار). Beside another fund's name a one-word size match is
        // the size word of a Feature 209 question («ارزش صندوق اهرم چقدر است؟»), not a second fund.
        if (matches.Select(match => match.Fund.FundId).Distinct().Count() > 1)
        {
            var named = matches.Where(match => !IsSizeWordMatch(tokens, match.Start, match.Length)).ToList();
            if (named.Count > 0) matches = named;
        }

        (FundAliasEntry Fund, int Start, int Length)? best = null;
        foreach (var match in matches)
            if (best is null || match.Length > best.Value.Length) best = match;
        var fundsNamed = matches.Select(match => match.Fund.FundId).Distinct().Count();

        // Two funds named in one message are a comparison, which this answer does not give.
        return (fundsNamed == 1 ? best : null, fundsNamed);
    }

    private static bool IsSizeWordMatch(IReadOnlyList<string> tokens, int start, int length) =>
        length == 1 && SizeOnlyWords.Contains(tokens[start].Replace("\u200c", string.Empty, StringComparison.Ordinal));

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

/// <param name="typoOptions">BUG-100: Feature 178's settings for mistyped names; the defaults when not registered.</param>
public sealed class FundPortfolioMatcher(
    IChatCapabilityAvailability availability,
    IFundAliasCatalog catalog,
    CanonicalEntityResolutionOptions? typoOptions = null) : IFundPortfolioMatcher
{
    public async Task<FundPortfolioRequest?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null || string.IsNullOrWhiteSpace(request.Message) ||
            request.Message.Length > FundPortfolioIntentRules.MaxMessageLength ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.FundPortfolio, FundPortfolioCapability.Code).IsAvailable)
            return null;
        try
        {
            return FundPortfolioIntentRules.TryMatch(request.Message, await catalog.GetAsync(cancellationToken), typoOptions);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The fund list could not be read: the message keeps today's route.
            return null;
        }
    }
}
