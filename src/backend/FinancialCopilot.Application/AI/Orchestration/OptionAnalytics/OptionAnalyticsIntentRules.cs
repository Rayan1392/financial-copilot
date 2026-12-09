using System.Globalization;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class OptionAnalyticsCapability
{
    public const string ContractAnalysisCode = "option_contract_analysis";
    public const string VolatilityCode = "option_volatility";
    public const string ScenarioCode = "option_scenario";

    /// <summary>Feature 172: contracts filtered and ordered across underlyings.</summary>
    public const string ScreenCode = "option_screen";

    /// <summary>Feature 188 part A: the underlyings that have listed options. Free (OQ-401).</summary>
    public const string UnderlyingsCode = "option_underlyings";

    /// <summary>Feature 188 part B: the protective put hedge optimizer. One credit under the B.4.7 rule.</summary>
    public const string HedgeCode = "option_hedge";

    /// <summary>Feature 196 S2: contract selection and sizing. Three credits with at least one compared contract.</summary>
    public const string SelectionCode = "option_selection";

    public static bool IsAnalyticsCode(string? code) =>
        code is ContractAnalysisCode or VolatilityCode or ScenarioCode or ScreenCode or UnderlyingsCode or HedgeCode or SelectionCode;

    public static string CodeFor(OptionAnalyticsKind kind) => kind switch
    {
        OptionAnalyticsKind.Volatility => VolatilityCode,
        OptionAnalyticsKind.Scenario => ScenarioCode,
        OptionAnalyticsKind.Screen => ScreenCode,
        OptionAnalyticsKind.Underlyings => UnderlyingsCode,
        OptionAnalyticsKind.Hedge => HedgeCode,
        OptionAnalyticsKind.Selection => SelectionCode,
        _ => ContractAnalysisCode
    };
}

/// <summary>
/// An option analytics question (Feature 170): the kind, the subject as written (a contract or an underlying symbol)
/// and the quantity. After the dialogue gate looks a contract up, <see cref="SubjectText"/> is its underlying and
/// <see cref="ContractSymbol"/> the stored contract symbol. A scenario (Feature 171) also carries its
/// <see cref="Scenario"/> parameters. A screen (Feature 172) carries its <see cref="Screen"/> filters, and its subject
/// is the underlying it is limited to, or empty for the whole market.
/// </summary>
public sealed record OptionAnalyticsRequest(
    OptionAnalyticsKind Kind,
    string SubjectText,
    int Quantity = 1,
    string? ContractSymbol = null,
    OptionScenarioSpec? Scenario = null,
    OptionScreenSpec? Screen = null,
    OptionUnderlyingsSide UnderlyingsSide = OptionUnderlyingsSide.Any,
    OptionHedgeSpec? Hedge = null,
    OptionSelectionSpec? Selection = null)
{
    public string CapabilityCode => OptionAnalyticsCapability.CodeFor(Kind);

    /// <summary>The request as it travels in the task state (metricSet slot), so a follow-up keeps the contract.</summary>
    public string SlotValue => string.Join(';', new[]
    {
        "kind=" + Kind switch
        {
            OptionAnalyticsKind.Volatility => "volatility",
            OptionAnalyticsKind.Scenario => "scenario",
            OptionAnalyticsKind.Screen => "screen",
            OptionAnalyticsKind.Underlyings => "underlyings",
            OptionAnalyticsKind.Hedge => "hedge",
            OptionAnalyticsKind.Selection => "selection",
            _ => "contract"
        },
        "qty=" + Quantity.ToString(CultureInfo.InvariantCulture),
        ContractSymbol is { Length: > 0 } contract ? "contract=" + contract : null,
        Kind == OptionAnalyticsKind.Scenario && Scenario?.SlotParts is { Length: > 0 } scenario ? scenario : null,
        Kind == OptionAnalyticsKind.Screen && Screen?.SlotParts is { Length: > 0 } screen ? screen : null,
        Kind == OptionAnalyticsKind.Underlyings && UnderlyingsSide != OptionUnderlyingsSide.Any
            ? "side=" + (UnderlyingsSide == OptionUnderlyingsSide.Puts ? "put" : "call")
            : null,
        Kind == OptionAnalyticsKind.Hedge && Hedge?.SlotParts is { Length: > 0 } hedge ? hedge : null,
        Kind == OptionAnalyticsKind.Selection && Selection?.SlotParts is { Length: > 0 } selection ? selection : null
    }.Where(part => part is not null));

    /// <summary>Feature 188 part A: the side of an underlyings slot («side=put»); any side without one.</summary>
    public static OptionUnderlyingsSide ParseUnderlyingsSide(string? value)
    {
        foreach (var part in (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (part == "side=put") return OptionUnderlyingsSide.Puts;
            if (part == "side=call") return OptionUnderlyingsSide.Calls;
        }

        return OptionUnderlyingsSide.Any;
    }

    /// <summary>Reads an analytics slot, or the contract of a Feature 168 slot («contract=…»).</summary>
    public static (int Quantity, string? ContractSymbol) ParseSlot(string? value)
    {
        var quantity = 1;
        string? contract = null;
        foreach (var part in (value ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0) continue;
            var (key, text) = (part[..separator], part[(separator + 1)..]);
            if (key == "qty" && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) &&
                parsed is >= 1 and <= ContractAnalyticsCalculator.MaxQuantity)
                quantity = parsed;
            else if (key == "contract" && text.Length > 0)
                contract = text;
        }

        return (quantity, contract);
    }
}

/// <summary>What a short follow-up («دلتاش چقدره؟», «نوسانش؟») asks about the subject kept in the task state.</summary>
public enum OptionAnalyticsFollowUp
{
    /// <summary>A contract figure (Greeks, theoretical value, leverage, IV): needs a contract in the task state.</summary>
    ContractFigure,

    /// <summary>Volatility of the underlying kept in the task state.</summary>
    Volatility,

    /// <summary>«نوسان ضمنیش»: the contract's IV after a contract answer, otherwise the underlying's volatility.</summary>
    ImpliedVolatility
}

/// <summary>
/// Recognizes option analytics questions (Feature 170): a contract symbol with analysis words («تحلیل ضمخا۹۰۲۱»،
/// «دلتای ضمخا۹۰۲۱»، «ارزش نظری ضمخا۹۰۲۱»، «یونانی‌های ضمخا۹۰۲۱»، «نوسان ضمنی ضمخا۹۰۲۱», optionally «۵ قرارداد»),
/// and the volatility of an underlying («نوسان اخابر»، «نوسان ضمنی و تاریخی اخابر»). Advice wording keeps its own
/// route. A contract subject must contain digits; whether it is a listed contract, or whether an underlying has listed
/// options, is checked by the dialogue gate. A bare contract with option words («اختیار خرید ضمخا9021») has no analysis
/// word, so it stays with Feature 168.
/// </summary>
public static class OptionAnalyticsIntentRules
{
    public const int MaxMessageLength = 100;
    private const int MaxUnderlyingTokens = 3;
    private const int MaxFollowUpTokens = 4;

    internal static readonly HashSet<string> AdviceWords = new(StringComparer.Ordinal)
    {
        "بخرم", "بفروشم", "بخریم", "بفروشیم", "بخر", "بفروش", "توصیه", "سیگنال", "پیشنهاد", "buy", "sell",
        "یا", "vs", "تکنیکال", "بنیادی", "خبر", "خبرم", "هشدار", "وقتی", "هروقت", "زمانی", "اطلاع", "alert", "notify"
    };

    /// <summary>Words that ask for one contract's figures.</summary>
    private static readonly HashSet<string> ContractWords = new(StringComparer.Ordinal)
    {
        "تحلیل", "analysis", "analytics", "دلتا", "دلتای", "delta", "گاما", "گامای", "gamma", "تتا", "تتای", "theta",
        "وگا", "وگای", "vega", "یونانی", "یونانیها", "یونانیهای", "greeks", "greek", "ارزش", "نظری", "تئوریک",
        "theoretical", "ضمنی", "iv"
    };

    /// <summary>Words that ask for volatility.</summary>
    private static readonly HashSet<string> VolatilityWords = new(StringComparer.Ordinal)
    {
        "نوسان", "نوسانات", "نوسانهای", "volatility", "hv", "تاریخی", "ضمنی", "iv"
    };

    internal static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "نماد", "سهم", "سهام", "شرکت", "برای", "را", "رو", "از", "به", "در", "با", "روی", "of", "for", "the", "show", "me", "on",
        "نشان", "نمایش", "بده", "بدهید", "بدین", "کن", "کنید", "بگو", "بگید", "ببینم", "میخواهم", "میخوام",
        "چیست", "چیه", "چه", "چطور", "چقدر", "چقدره", "چند", "چنده", "است", "هست", "لطفا", "لطفاً", "please", "ی", "های", "ها",
        "و", "and", "قرارداد", "اختیار", "اختیارهای", "آپشن", "اپشن", "option", "options", "خرید", "فروش", "call", "put",
        "معامله", "اوراق"
    };

    private static readonly Dictionary<string, OptionAnalyticsFollowUp> FollowUpWords = new(StringComparer.Ordinal)
    {
        ["دلتاش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["گاماش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["تتاش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["وگاش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["یونانیهاش"] = OptionAnalyticsFollowUp.ContractFigure,
        // «یونانی‌هاش»: the zero-width non-joiner becomes a space, so «هاش» follows «یونانی».
        ["هاش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["نظریش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["تئوریکش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["اهرمش"] = OptionAnalyticsFollowUp.ContractFigure,
        ["نوسانش"] = OptionAnalyticsFollowUp.Volatility,
        ["تاریخیش"] = OptionAnalyticsFollowUp.Volatility,
        ["ضمنیش"] = OptionAnalyticsFollowUp.ImpliedVolatility
    };

    /// <summary>Words a follow-up may carry besides its follow-up word.</summary>
    private static readonly HashSet<string> FollowUpFillers = new(StringComparer.Ordinal)
    {
        "چقدره", "چقدر", "چنده", "چند", "چیه", "چیست", "هست", "است", "ارزش", "نوسان", "یونانی", "و", "اون", "این", "حالا"
    };

    public static OptionAnalyticsRequest? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0 || tokens.Any(AdviceWords.Contains))
            return null;

        var consumed = new bool[tokens.Count];
        var quantity = 1;
        var hasContractWord = false;
        var hasVolatilityWord = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            // «۵ قرارداد» / «5 قرارداد»
            if (token is "قرارداد" && index > 0 &&
                int.TryParse(tokens[index - 1], NumberStyles.None, CultureInfo.InvariantCulture, out var count))
            {
                if (count is < 1 or > ContractAnalyticsCalculator.MaxQuantity) return null;
                quantity = count;
                consumed[index] = consumed[index - 1] = true;
                continue;
            }

            if (ContractWords.Contains(token)) { hasContractWord = true; consumed[index] = true; }
            if (VolatilityWords.Contains(token)) { hasVolatilityWord = true; consumed[index] = true; }
        }

        if (!hasContractWord && !hasVolatilityWord)
            return null;

        var subject = tokens.Where((token, index) => !consumed[index] && !Fillers.Contains(token)).ToArray();
        if (subject.Length == 0)
            return null;

        // One contract symbol («ضمخا9021»): letters followed by digits, as one token.
        if (subject.Length == 1 && IsContractLike(subject[0]))
            return new OptionAnalyticsRequest(OptionAnalyticsKind.ContractAnalysis, subject[0], quantity);

        // The volatility of an underlying: a volatility word, no contract figure word, no stray number.
        var onlyVolatility = tokens
            .Where((token, index) => consumed[index] && ContractWords.Contains(token))
            .All(token => VolatilityWords.Contains(token));
        if (hasVolatilityWord && onlyVolatility && subject.Length <= MaxUnderlyingTokens &&
            !subject.Any(token => token.Any(char.IsAsciiDigit)) && quantity == 1)
            return new OptionAnalyticsRequest(OptionAnalyticsKind.Volatility, string.Join(' ', subject));

        return null;
    }

    /// <summary>A short follow-up about the subject in the task state, or null.</summary>
    public static OptionAnalyticsFollowUp? TryMatchFollowUp(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength)
            return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count is 0 or > MaxFollowUpTokens)
            return null;

        OptionAnalyticsFollowUp? followUp = null;
        foreach (var token in tokens)
        {
            if (FollowUpWords.TryGetValue(token, out var kind))
            {
                // A contract figure wins over volatility when both appear («دلتاش و نوسانش»).
                followUp = followUp is OptionAnalyticsFollowUp.ContractFigure ? followUp : kind;
                continue;
            }

            if (!FollowUpFillers.Contains(token)) return null;
        }

        return followUp;
    }

    public static QueryInterpretation BuildInterpretation(string message, OptionAnalyticsRequest request, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(request.CapabilityCode, "explicit-option-analytics", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            "fa",
            [new CapabilityCandidate(request.CapabilityCode, registryVersion, confidence, [evidence])],
            // A screen of the whole market names no underlying.
            request.SubjectText.Length == 0 ? [] : [new EntityMention(request.SubjectText, 0, request.SubjectText.Length)],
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

    /// <summary>Letters then digits, at least one of each («ضمخا9021», «طخود1004»).</summary>
    public static bool IsContractLike(string token) =>
        token.Length >= 3 && token.Any(char.IsAsciiDigit) && char.IsLetter(token[0]) &&
        token.SkipWhile(char.IsLetter).All(char.IsAsciiDigit);
}
