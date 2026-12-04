using System.Globalization;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class FundHoldersCapability
{
    public const string Code = "fund_holders";
}

/// <summary>A match of the fixed rules: the request and the words that name the share.</summary>
/// <param name="MistypedShare">
/// BUG-100: the words are not a known share but a mistyped symbol (<see cref="MistypedShareMention"/>); the dialogue gate
/// corrects them or asks "did you mean".
/// </param>
public sealed record FundHoldersMatch(FundHoldersRequest Request, string CompanyText, bool MistypedShare = false);

/// <summary>
/// Feature 180 requirements 2–3. The measure comes from the model's <c>operations</c> or from the question's words; the
/// window from a named count. The fixed rules are the fallback when the model gives no proposal: a plural fund word (or
/// «صندوق» with «کدام / چند / چه»), a holding or movement word, and at most three other words, which must name one share.
/// </summary>
public static class FundHoldersIntentRules
{
    public const int MaxMessageLength = 120;
    private const int MaxCompanyTokens = 3;

    private static readonly HashSet<string> FundWords = new(StringComparer.Ordinal) { "صندوق", "صندوقها", "صندوقهای", "صندوقهایی", "funds", "fund" };
    private static readonly HashSet<string> PluralSuffixes = new(StringComparer.Ordinal) { "ها", "های", "هایی" };
    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal) { "کدام", "کدوم", "کدامیک", "چند", "چندتا", "چه", "چی", "which", "how", "many" };

    private static readonly HashSet<string> EntryWords = new(StringComparer.Ordinal) { "ورود", "وارد", "entered", "entry", "entries" };
    private static readonly HashSet<string> ExitWords = new(StringComparer.Ordinal) { "خروج", "خارج", "exited", "exit", "exits" };
    private static readonly HashSet<string> BuyWords = new(StringComparer.Ordinal) { "خرید", "خریدند", "خریده", "خریداری", "خریدن", "افزایش", "اضافه", "bought", "buy", "buyers" };
    private static readonly HashSet<string> SellWords = new(StringComparer.Ordinal) { "فروش", "فروختند", "فروخته", "فروختن", "کاهش", "کم", "sold", "sell", "sellers" };
    private static readonly HashSet<string> TopWords = new(StringComparer.Ordinal) { "بیشترین", "بزرگترین", "عمده", "عمدهترین", "بزرگ", "ترین", "top", "largest", "biggest" };
    private static readonly HashSet<string> HoldWords = new(StringComparer.Ordinal)
    {
        "دارند", "دارد", "داره", "دارن", "داشتند", "داشته", "نگه", "نگهداری", "دارنده", "دارندگان", "سهامدار", "سهامداران", "hold", "holds", "own", "holders"
    };

    /// <summary>Framing words removed around the share's name.</summary>
    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "سهم", "سهام", "نماد", "شرکت", "از", "به", "در", "را", "رو", "ی", "که", "بر", "اساس", "براساس", "این", "آن", "اون", "کل", "همه", "تمام", "طور", "بطور", "کامل", "کاملا",
        "اخیر", "گذشته", "ماه", "ماهه", "ماهها", "ماههای", "سال", "آخر", "آخرین", "جاری", "فعلا", "الان", "اکنون", "هنوز", "تا", "طی",
        "شدند", "شدن", "شده", "شد", "است", "هست", "هستند", "بوده", "بودند", "کردند", "کرده", "کرد", "داده", "دادند", "اند",
        "سرمایه", "گذاری", "مقدار", "تعداد", "ارزش", "مبلغ", "وزن", "بیشتر", "of", "the", "in", "from", "into", "have", "has", "did", "do", "last", "months", "month"
    };

    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["یک"] = 1, ["دو"] = 2, ["سه"] = 3, ["چهار"] = 4, ["پنج"] = 5, ["شش"] = 6, ["هفت"] = 7, ["هشت"] = 8, ["نه"] = 9,
        ["ده"] = 10, ["یازده"] = 11, ["دوازده"] = 12
    };

    /// <summary>Requirement 2: the measure from the model's operations, else from the words, else the overview.</summary>
    public static FundHoldersMeasure Measure(IEnumerable<string>? operations, string? message) =>
        FundHoldersMeasures.FromOperations(operations) ?? MeasureFromWords(OptionComparisonIntentRules.Tokens(message ?? string.Empty));

    /// <summary>The request of a question the model sent to this capability: its operations, its words and its period count.</summary>
    public static FundHoldersRequest RequestFrom(string message, QueryInterpretation interpretation)
    {
        var tokens = OptionComparisonIntentRules.Tokens(message);
        var measure = FundHoldersMeasures.FromOperations(interpretation.RequestedOperations) ?? MeasureFromWords(tokens);
        var months = ReadWindow(tokens, new bool[tokens.Count], out var named) ? named : null;
        if (months is null && interpretation.Period is { Count: { } count } period &&
            period.Value.Contains("month", StringComparison.OrdinalIgnoreCase))
            months = count;
        return new FundHoldersRequest(measure, months, OrderFromWords(measure, tokens));
    }

    /// <summary>The fixed rules of requirement 3; whether the words name one share is the matcher's job.</summary>
    public static FundHoldersMatch? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0) return null;

        var consumed = new bool[tokens.Count];
        var plural = false;
        var hasFund = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (!FundWords.Contains(tokens[index])) continue;
            hasFund = true;
            consumed[index] = true;
            if (tokens[index] is "صندوقها" or "صندوقهای" or "صندوقهایی" or "funds") plural = true;
            if (tokens[index] == "صندوق" && index + 1 < tokens.Count && PluralSuffixes.Contains(tokens[index + 1]))
            {
                plural = true;
                consumed[index + 1] = true;
            }
        }

        var asks = tokens.Any(QuestionWords.Contains);
        if (!hasFund || !(plural || asks)) return null;
        if (!tokens.Any(token => EntryWords.Contains(token) || ExitWords.Contains(token) || BuyWords.Contains(token) ||
                                 SellWords.Contains(token) || TopWords.Contains(token) || HoldWords.Contains(token)))
            return null;
        if (!ReadWindow(tokens, consumed, out var months)) return null;

        var company = tokens
            .Select((token, index) => (token, index))
            .Where(item => !consumed[item.index] && !IsVocabulary(item.token))
            .ToArray();
        // Two shares («فولاد و فملی»), a stray number or a long rest is another kind of question.
        if (company.Length is 0 or > MaxCompanyTokens || company.Any(item => item.token is "و" or "یا" or "and" or "or")) return null;
        if (company[^1].index - company[0].index + 1 != company.Length) return null;

        var measure = MeasureFromWords(tokens);
        return new FundHoldersMatch(
            new FundHoldersRequest(measure, months, OrderFromWords(measure, tokens)),
            string.Join(' ', company.Select(item => item.token)));
    }

    public static QueryInterpretation BuildInterpretation(string message, FundHoldersMatch match, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(FundHoldersCapability.Code, "fund-holders-fallback-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(FundHoldersCapability.Code, registryVersion, confidence, [evidence])],
            [new EntityMention(match.CompanyText, 0, match.CompanyText.Length)],
            [],
            null,
            null,
            null,
            [],
            [],
            confidence,
            [evidence],
            registryVersion,
            InterpretationConfidencePolicy.Band(confidence),
            [FundHoldersMeasures.Code(match.Request.Measure)]);
    }

    /// <summary>Requirement 2, in this order: entries, exits, buyers, sellers, top holders, holders; otherwise the overview.</summary>
    private static FundHoldersMeasure MeasureFromWords(IReadOnlyList<string> tokens)
    {
        if (tokens.Any(EntryWords.Contains)) return FundHoldersMeasure.Entries;
        // «کامل فروختند» is an exit, not a sale.
        if (tokens.Any(ExitWords.Contains) || tokens.Contains("کامل") && tokens.Any(SellWords.Contains)) return FundHoldersMeasure.Exits;
        if (tokens.Any(BuyWords.Contains)) return FundHoldersMeasure.Buyers;
        if (tokens.Any(SellWords.Contains)) return FundHoldersMeasure.Sellers;
        if (tokens.Any(TopWords.Contains)) return FundHoldersMeasure.TopHolders;
        if (tokens.Any(HoldWords.Contains) || tokens.Any(QuestionWords.Contains)) return FundHoldersMeasure.Holders;
        return FundHoldersMeasure.Overview;
    }

    /// <summary>Top holders by value («ارزش», «مبلغ») or share count («تعداد سهم»); weight otherwise.</summary>
    private static FundHoldersOrder OrderFromWords(FundHoldersMeasure measure, IReadOnlyList<string> tokens)
    {
        if (measure != FundHoldersMeasure.TopHolders) return FundHoldersOrder.Weight;
        if (tokens.Contains("ارزش") || tokens.Contains("مبلغ")) return FundHoldersOrder.Value;
        if (tokens.Contains("تعداد") && (tokens.Contains("سهم") || tokens.Contains("سهام"))) return FundHoldersOrder.Quantity;
        return FundHoldersOrder.Weight;
    }

    private static bool IsVocabulary(string token) =>
        Fillers.Contains(token) || QuestionWords.Contains(token) || EntryWords.Contains(token) || ExitWords.Contains(token) ||
        BuyWords.Contains(token) || SellWords.Contains(token) || TopWords.Contains(token) || HoldWords.Contains(token) ||
        PluralSuffixes.Contains(token) || PersianRequestWords.Contains(token);

    /// <summary>
    /// Consumes «۳ ماه اخیر», «سه ماهه», «یک سال اخیر» (12), «این ماه» and «ماه جاری» (1). False for another number.
    /// </summary>
    private static bool ReadWindow(IReadOnlyList<string> tokens, bool[] consumed, out int? months)
    {
        months = null;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var length = 0;
            var count = 0;
            if (index + 1 < tokens.Count && tokens[index + 1] is "ماه" or "ماهه" && ReadNumber(token) is { } named)
                (count, length) = (named, 2);
            else if (index + 1 < tokens.Count && tokens[index + 1] == "سال" && ReadNumber(token) is { } years)
                (count, length) = (years * 12, 2);
            else if (token is "یکسال" or "امسال")
                (count, length) = (12, 1);
            else if (index + 1 < tokens.Count && token == "این" && tokens[index + 1] == "ماه" ||
                     index + 1 < tokens.Count && token == "ماه" && tokens[index + 1] is "جاری" or "اخیر" or "گذشته" or "آخر")
                (count, length) = (1, 2);
            else if (token.EndsWith("ماهه", StringComparison.Ordinal) && ReadNumber(token[..^4]) is { } joined)
                (count, length) = (joined, 1);
            else if (token.Any(char.IsAsciiDigit))
                return false;

            if (length == 0) continue;
            if (count < 1 || months is { } earlier && earlier != count) return false;
            months = count;
            if (index + length < tokens.Count && tokens[index + length] is "اخیر" or "گذشته" or "آخر") length++;
            for (var offset = 0; offset < length; offset++) consumed[index + offset] = true;
            index += length - 1;
        }

        return true;
    }

    private static int? ReadNumber(string token) =>
        NumberWords.TryGetValue(token, out var word) ? word
        : token.Length is > 0 and <= 3 && token.All(char.IsAsciiDigit) ? int.Parse(token, CultureInfo.InvariantCulture)
        : null;
}

/// <summary>Whether a message goes to the fund holders answer by the fixed rules (V2 only).</summary>
public interface IFundHoldersMatcher
{
    /// <summary>The fallback of the model (Feature 180 requirement 3). Null: the message keeps the route it has without this answer.</summary>
    Task<FundHoldersMatch?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// BUG-100: a match whose share word is a mistyped symbol, asked before the model; null for an exact share, a free
    /// wording or another message, which keep Feature 180's order (the model first).
    /// </summary>
    Task<FundHoldersMatch?> MatchMistypedShareAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

public sealed class FundHoldersMatcher(
    IChatCapabilityAvailability availability,
    ICanonicalQueryEntityResolver entityResolver,
    IFundAliasCatalog fundAliases) : IFundHoldersMatcher
{
    public Task<FundHoldersMatch?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
        MatchAnyAsync(request, cancellationToken);

    public async Task<FundHoldersMatch?> MatchMistypedShareAsync(AiQueryRequest request, CancellationToken cancellationToken) =>
        await MatchAnyAsync(request, cancellationToken) is { MistypedShare: true } match ? match : null;

    private async Task<FundHoldersMatch?> MatchAnyAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.FundHolders, FundHoldersCapability.Code).IsAvailable ||
            FundHoldersIntentRules.TryMatch(request.Message) is not { } match)
            return null;

        try
        {
            // A fund's name («کدام صندوق‌ها اهرم دارند؟») is about fund units, which this answer does not cover.
            var alias = FinancialCopilot.Domain.Financial.FundPortfolio.FundSecurityName.Normalize(match.CompanyText);
            if ((await fundAliases.GetAsync(cancellationToken)).Any(fund => fund.Aliases.Contains(alias, StringComparer.Ordinal)))
                return null;
            return await entityResolver.ResolveMentionAsync(match.CompanyText, cancellationToken) switch
            {
                EntityResolutionResult.Resolved resolved when EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind) => match,
                // Two companies with exactly this name: the existing clarification asks which one.
                EntityResolutionResult.Ambiguous ambiguous when ambiguous.Candidates.Any(candidate => EntityResolutionMatchKinds.IsExact(candidate.MatchKind)) => match,
                // BUG-100: «شکل» for «شگل», «فنلی» for «فملی»: the gate corrects the word or asks "did you mean".
                var typo when MistypedShareMention.IsMistypedSymbol(match.CompanyText, typo) => match with { MistypedShare = true },
                _ => null
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The catalogs could not be read: the message keeps its route.
            return null;
        }
    }
}
