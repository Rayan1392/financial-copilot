using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundCatalog;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class FundCategoryListCapability
{
    public const string Code = "fund_category_list";
}

/// <summary>
/// Feature 187 requirement 8: «فهرست صندوق‌های درآمد ثابت», «صندوق‌های اهرمی کدامند؟», «چه صندوق‌هایی طلا هستند؟». A message
/// matches when it has a plural fund word («صندوق‌های», «صندوق‌ها», «صندوق‌هایی») or a list word with «صندوق», exactly one
/// category phrase, and only framing words besides. A fund name of the catalog in the message («صندوق‌های اهرمی کاریزما»)
/// leaves it to the fund portfolio answer; any other word («چرا», «ریختند») leaves it to its route today.
/// </summary>
public static class FundCategoryIntentRules
{
    public const int MaxMessageLength = 120;

    private static readonly HashSet<string> FundWords = new(StringComparer.Ordinal) { "صندوق", "صندوقها", "صندوقهای", "صندوقهایی", "funds" };
    private static readonly HashSet<string> PluralMarks = new(StringComparer.Ordinal) { "ها", "های", "هایی" };
    private static readonly HashSet<string> ListWords = new(StringComparer.Ordinal) { "فهرست", "لیست", "list" };

    private static readonly HashSet<string> Framing = new(StringComparer.Ordinal)
    {
        "فهرست", "لیست", "همه", "همهٔ", "تمام", "تمامی", "کل", "کلیه", "را", "رو", "نشان", "بده", "بدهید", "بدید", "بدین", "نمایش",
        "کن", "کنید", "کدامند", "کدام", "کدوم", "کدومن", "کدوما", "کدامها", "چه", "چیه", "چیست", "چیا", "هستند", "هستن", "هست",
        "اند", "است", "لطفا", "لطفاً", "سرمایه", "گذاری", "سرمایهگذاری", "بورسی", "قابل", "معامله", "موجود", "بازار", "در", "ساپیو",
        "ی", "یی", "از", "به", "من", "بهم", "میخواهم", "میخوام", "می", "خواهم", "خوام", "ببینم", "معرفی", "اسم", "نام", "و", "با",
        "عنوان", "نوع", "دسته", "دستهٔ", "ایران", "the", "list", "of", "show", "me", "all", "which", "are", "what", "please"
    };

    /// <summary>Feature 209: a word asking for the size of the funds; it turns the answer into the assets view.</summary>
    public static readonly IReadOnlySet<string> AssetWords = new HashSet<string>(StringComparer.Ordinal)
    {
        "دارایی", "داراییها", "داراییهای", "داراییهاشون", "ارزش", "اندازه", "اندازهٔ", "اندازهی", "حجم", "بزرگی", "assets", "aum", "size"
    };

    /// <summary>Feature 209: framing words of a size question («جمع», «چقدر»); allowed only beside an <see cref="AssetWords"/> word.</summary>
    public static readonly IReadOnlySet<string> SizeWords = new HashSet<string>(StringComparer.Ordinal)
    {
        "جمع", "مجموع", "کل", "چقدر", "چقدره", "چقد", "چند", "میزان", "مقدار", "total", "sum", "how", "much", "is", "net"
    };

    /// <summary>Category phrases, longest first; each is a run of whole tokens.</summary>
    private static readonly (string[] Words, FundCategory Category)[] Phrases =
    [
        (["تضمین", "اصل", "سرمایه"], FundCategory.CapitalProtected),
        (["زمین", "و", "ساختمان"], FundCategory.RealEstate),
        (["با", "درآمد", "ثابت"], FundCategory.FixedIncome),
        (["با", "درامد", "ثابت"], FundCategory.FixedIncome),
        (["در", "سهام"], FundCategory.EquityActive),
        (["سهامی", "عادی"], FundCategory.EquityActive),
        (["سهام", "عادی"], FundCategory.EquityActive),
        (["سهامی", "شاخصی"], FundCategory.EquityIndex),
        (["سهامی", "اهرمی"], FundCategory.Leveraged),
        (["سهامی", "بخشی"], FundCategory.EquitySector),
        (["درآمد", "ثابت"], FundCategory.FixedIncome),
        (["درامد", "ثابت"], FundCategory.FixedIncome),
        (["تضمین", "سرمایه"], FundCategory.CapitalProtected),
        (["fixed", "income"], FundCategory.FixedIncome),
        (["درآمدثابت"], FundCategory.FixedIncome),
        (["درامدثابت"], FundCategory.FixedIncome),
        (["شاخصی"], FundCategory.EquityIndex),
        (["index"], FundCategory.EquityIndex),
        (["بخشی"], FundCategory.EquitySector),
        (["اهرمی"], FundCategory.Leveraged),
        (["leveraged"], FundCategory.Leveraged),
        (["مختلط"], FundCategory.Mixed),
        (["تضمینی"], FundCategory.CapitalProtected),
        (["طلا"], FundCategory.Gold),
        (["طلایی"], FundCategory.Gold),
        (["gold"], FundCategory.Gold),
        (["نقره"], FundCategory.Silver),
        (["کالایی"], FundCategory.OtherCommodity),
        (["املاک"], FundCategory.RealEstate),
        (["مسکن"], FundCategory.RealEstate),
        (["جسورانه"], FundCategory.VentureCapital),
        (["خصوصی"], FundCategory.PrivateEquity),
        (["فراصندوق"], FundCategory.FundOfFunds),
        (["پروژه"], FundCategory.Project),
        (["پروژهای"], FundCategory.Project),
        (["سهامی"], FundCategory.EquityActive),
        (["equity"], FundCategory.EquityActive)
    ];

    /// <summary>The category the message asks for; null when it is not a category list question.</summary>
    /// <param name="funds">The fund names chat knows; a message naming one keeps the fund portfolio route.</param>
    public static FundCategory? TryMatch(string? message, IReadOnlyList<FundAliasEntry> funds) =>
        Parse(message) is { } category && !NamesFund(message!, funds) ? category : null;

    /// <summary>
    /// Feature 211: the question this answer takes (types, comparison, one type's list or sum); null when the message is
    /// not one, or names a fund of the catalog.
    /// </summary>
    public static FundCategoryQuestion? TryMatchQuestion(string? message, IReadOnlyList<FundAliasEntry> funds) =>
        ParseQuestion(message) is { } question && !NamesFund(message!, funds) ? question : null;

    /// <summary>Feature 211: the types or comparison question first, then the Feature 187/209 one-type question.</summary>
    public static FundCategoryQuestion? ParseQuestion(string? message)
    {
        if (ParseTypesQuestion(message) is { } types) return types;
        return ParseRequest(message) is var (category, view) ? new FundCategoryQuestion(view, [category], null) : null;
    }

    private static bool NamesFund(string message, IReadOnlyList<FundAliasEntry> funds)
    {
        var tokens = Tokens(message);
        foreach (var fund in funds)
        foreach (var alias in fund.Aliases.Append(fund.Symbol ?? string.Empty))
        {
            var aliasTokens = OptionComparisonIntentRules.Tokens(alias);
            if (aliasTokens.Count == 0) continue;
            // A one-word alias that is itself a category word («اهرمی», «طلا») does not name a fund here.
            if (aliasTokens.Count == 1 && Phrases.Any(phrase => phrase.Words.Length == 1 && phrase.Words[0] == aliasTokens[0])) continue;
            // BUG-159: nor does a one-word alias that is a size word («ارزش» is a fund's symbol): «ارزش صندوق‌های اهرمی».
            if (aliasTokens.Count == 1 && AssetWords.Contains(aliasTokens[0].Replace("\u200c", string.Empty, StringComparison.Ordinal))) continue;
            for (var start = 0; start + aliasTokens.Count <= tokens.Count; start++)
                if (aliasTokens.Select((token, offset) => tokens[start + offset] == token).All(same => same))
                    return true;
        }

        return false;
    }

    /// <summary>The category of a message by the words alone (the executor reads the slot this way).</summary>
    public static FundCategory? Parse(string? message) => ParseRequest(message)?.Category;

    /// <summary>Feature 209: the category and whether the list or the sum of total assets is asked.</summary>
    public static (FundCategory Category, FundCategoryView View)? ParseRequest(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = Tokens(message);
        if (tokens.Count == 0) return null;

        var (consumed, found) = FindCategories(tokens);

        if (found.Count != 1) return null;

        var fundWord = false;
        var plural = false;
        var listWord = false;
        var assetWord = false;
        var sizeWords = new List<int>();
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            if (consumed[index]) continue;
            if (FundWords.Contains(token))
            {
                fundWord = true;
                plural |= token != "صندوق" || index + 1 < tokens.Count && PluralMarks.Contains(tokens[index + 1]);
                continue;
            }

            if (PluralMarks.Contains(token)) continue;
            if (ListWords.Contains(token)) listWord = true;
            if (AssetWords.Contains(token))
            {
                assetWord = true;
                continue;
            }

            if (Framing.Contains(token)) continue;
            if (SizeWords.Contains(token))
            {
                sizeWords.Add(index);
                continue;
            }

            return null;
        }

        // A size word with no assets word («چند صندوق اهرمی داریم») is not a sum question.
        if (sizeWords.Count > 0 && !assetWord) return null;
        if (!fundWord || !(plural || listWord || assetWord)) return null;
        // «دارایی‌های صندوق‌های اهرمی» or «جمع دارایی صندوق‌های اهرمی» asks for the sum; a list word keeps the list.
        var view = assetWord && !listWord ? FundCategoryView.Assets : FundCategoryView.List;
        return (found.Single(), view);
    }

    /// <summary>Feature 211: words asking for the kinds of funds («انواع», «نوع», «دسته‌بندی»).</summary>
    private static readonly HashSet<string> TypeWords = new(StringComparer.Ordinal)
    {
        "انواع", "نوع", "نوعها", "نوعهای", "نوعهایی", "نوعی", "نوعاند", "نوعند", "دستهبندی", "دستهبندیها", "دستهها", "دستههای",
        "گونه", "گونهها", "گونههای", "اقسام", "بندی", "types", "kinds", "categories", "type"
    };

    /// <summary>Feature 211: words asking to compare the types side by side.</summary>
    private static readonly HashSet<string> CompareWords = new(StringComparer.Ordinal)
    {
        "مقایسه", "مقایسهای", "مقایسهی", "نمودار", "چارت", "تفکیک", "بزرگتر", "بزرگترین", "بیشتر", "بیشترین", "کوچکتر",
        "سهم", "بزرگ", "کوچک", "compare", "comparison", "chart", "vs", "versus", "largest", "bigger"
    };

    /// <summary>Feature 211: words that ask about every fund («همهٔ صندوق‌ها»).</summary>
    private static readonly HashSet<string> AllWords = new(StringComparer.Ordinal)
    {
        "همه", "همهی", "تمام", "تمامی", "کل", "کلیه", "مجموع", "جمع", "all", "total"
    };

    /// <summary>Feature 211: verbs and fillers of a types question («چه نوع صندوق‌هایی داریم؟», «کدام بزرگ‌تر است»).</summary>
    private static readonly HashSet<string> TypesFraming = new(StringComparer.Ordinal)
    {
        "داریم", "دارد", "دارند", "داره", "وجود", "هستش", "بر", "اساس", "براساس", "حسب", "برحسب", "بین", "میان", "هر", "یک",
        "شان", "شون", "شده", "تر", "ترین", "ای", "بازار", "سرمایه", "ها", "های", "را", "رو", "اونها", "آنها", "and", "by", "between", "funds", "fund"
    };

    /// <summary>
    /// Feature 211: «انواع صندوق‌ها» (types), «مقایسه جمع دارایی انواع صندوق‌ها» (all types compared),
    /// «مقایسه صندوق‌های طلا و اهرمی» (two or more named types compared), «انواع صندوق‌های سهامی» (one group's titles).
    /// Every other word must be framing; a single named type without a group word is left to <see cref="ParseRequest"/>.
    /// </summary>
    public static FundCategoryQuestion? ParseTypesQuestion(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = Tokens(message);
        if (tokens.Count == 0) return null;
        var (consumed, found) = FindCategories(tokens);

        bool fundWord = false, typeWord = false, compareWord = false, assetWord = false, allWord = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (FundWords.Contains(token) || token == "صندوقهاشون" || token == "صندوقا") fundWord = true;
            else if (TypeWords.Contains(token)) typeWord = true;
            else if (CompareWords.Contains(token)) compareWord = true;
            else if (AssetWords.Contains(token)) assetWord = true;
            else if (AllWords.Contains(token)) allWord = true;
            else if (!PluralMarks.Contains(token) && !Framing.Contains(token) && !SizeWords.Contains(token) && !TypesFraming.Contains(token))
                return null;
        }

        if (!fundWord) return null;
        var categories = FundCategories.Listed.Where(found.Contains).ToList();
        switch (categories.Count)
        {
            case 0 when typeWord && (compareWord || assetWord):
            case 0 when (compareWord || assetWord) && allWord:
                return new FundCategoryQuestion(FundCategoryView.Comparison, [], null);
            case 0 when typeWord:
                return new FundCategoryQuestion(FundCategoryView.Types, [], null);
            // «انواع صندوق‌های سهامی» / «انواع صندوق‌های کالایی»: the titles of that group.
            case 1 when typeWord && !compareWord && !assetWord && GroupWord(categories[0], tokens) is { } group:
                return new FundCategoryQuestion(FundCategoryView.Types, [], group);
            case >= 2 when compareWord || assetWord:
                return new FundCategoryQuestion(FundCategoryView.Comparison, categories, null);
            default:
                return null;
        }
    }

    /// <summary>«سهامی» alone names the equity group and «کالایی» the commodity group; other type words name one type.</summary>
    private static FundTypeGroup? GroupWord(FundCategory category, List<string> tokens) => category switch
    {
        FundCategory.EquityActive when tokens.Contains("سهامی") && !tokens.Contains("عادی") => FundTypeGroup.Equity,
        FundCategory.OtherCommodity when tokens.Contains("کالایی") => FundTypeGroup.Commodity,
        _ => null
    };

    private static (bool[] Consumed, HashSet<FundCategory> Found) FindCategories(List<string> tokens)
    {
        var consumed = new bool[tokens.Count];
        var found = new HashSet<FundCategory>();
        foreach (var (words, category) in Phrases)
        {
            for (var start = 0; start + words.Length <= tokens.Count; start++)
            {
                if (Enumerable.Range(0, words.Length).Any(offset => consumed[start + offset] || tokens[start + offset] != words[offset]))
                    continue;
                for (var offset = 0; offset < words.Length; offset++) consumed[start + offset] = true;
                found.Add(category);
            }
        }

        // «صندوق در صندوق» is the fund-of-funds category, not two fund words.
        for (var index = 0; index + 2 < tokens.Count; index++)
        {
            if (tokens[index] is not ("صندوق" or "صندوقهای" or "صندوقها") || tokens[index + 1] != "در" || tokens[index + 2] != "صندوق") continue;
            if (!consumed[index + 2])
            {
                consumed[index + 1] = consumed[index + 2] = true;
                found.Add(FundCategory.FundOfFunds);
            }
        }

        return (consumed, found);
    }

    private static List<string> Tokens(string message) =>
        OptionComparisonIntentRules.Tokens(message)
            .Select(token => token.Replace("‌", string.Empty, StringComparison.Ordinal))
            .ToList();

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(FundCategoryListCapability.Code, "fund-category-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(FundCategoryListCapability.Code, registryVersion, confidence, [evidence])],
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
}

/// <summary>
/// What a fund category question asks (Features 187, 209, 211). <see cref="Categories"/> holds the one type of a list or
/// sum, the named types of a comparison (empty: every type), and is empty for the types list; <see cref="Group"/> limits
/// the types list to one group.
/// </summary>
public sealed record FundCategoryQuestion(FundCategoryView View, IReadOnlyList<FundCategory> Categories, FundTypeGroup? Group);

/// <summary>Whether a message is a fund category list question (V2 only, switch on).</summary>
public interface IFundCategoryMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer.</summary>
    Task<FundCategoryQuestion?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

public sealed class FundCategoryMatcher(IChatCapabilityAvailability availability, IFundAliasCatalog catalog) : IFundCategoryMatcher
{
    public async Task<FundCategoryQuestion?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null || FundCategoryIntentRules.ParseQuestion(request.Message) is null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.FundCategoryList, FundCategoryListCapability.Code).IsAvailable)
            return null;
        try
        {
            return FundCategoryIntentRules.TryMatchQuestion(request.Message, await catalog.GetAsync(cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The fund names could not be read: the message keeps today's route.
            return null;
        }
    }
}

/// <summary>Feature 187: the funds of one category. No model and no provider call; answers without a card are free.</summary>
public sealed class FundCategoryListCapabilityExecutor(
    IGetFundCategoryListCardUseCase useCase,
    IFundCategoryListObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string EmptyReasonCode = "fund_category_list_empty";
    public const string NotReadyReasonCode = "fund_category_list_not_ready";
    public const string NoCategoryReasonCode = "fund_category_list_no_category";
    public const string NoAssetsReasonCode = "fund_category_list_no_assets";

    public string CapabilityCode => FundCategoryListCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        if (FundCategoryIntentRules.ParseQuestion(frame.Interpretation.OriginalText) is not { } question)
            return NoDataText(frame, NoCategoryReasonCode, FundCategoryListTextComposer.NotReadyText);
        if (question.View is FundCategoryView.Types or FundCategoryView.Comparison)
            return await ExecuteTypesAsync(frame, context, question, cancellationToken);

        var (category, view) = (question.Categories[0], question.View);
        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(category, view, cancellationToken);
        var noAssets = result.Card is { IsAssetsView: true, Assets: null };
        observer?.Answered(new FundCategoryListAnswerLog(
            FundCategories.Code(category),
            result.Card?.Total ?? 0,
            result.Card?.Rows.Count(row => row.MarketValue is not null) ?? 0,
            noAssets ? "NoAssets" : result.Card is not null ? "Answered" : result.CatalogEmpty ? "NotReady" : "Empty",
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId)
        {
            View = view == FundCategoryView.Assets ? FundCategoryListCard.AssetsView : FundCategoryListCard.ListView,
            FundsInSum = result.Card?.Assets?.IncludedCount
        });

        return result switch
        {
            { Card: { IsAssetsView: true, Assets: null } } =>
                NoDataText(frame, NoAssetsReasonCode, FundCategoryListTextComposer.NoAssetsText(category)),
            { Card: { } card } => Success(frame, card),
            { CatalogEmpty: true } => NoDataText(frame, NotReadyReasonCode, FundCategoryListTextComposer.NotReadyText),
            _ => NoDataText(frame, EmptyReasonCode, FundCategoryListTextComposer.EmptyText(category))
        };
    }

    /// <summary>Feature 211: the types list (free) or the comparison of the types' total assets (one credit).</summary>
    private async Task<CapabilityExecutionResult> ExecuteTypesAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        FundCategoryQuestion question,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var types = question.View == FundCategoryView.Types;
        var result = types
            ? await useCase.ExecuteTypesAsync(question.Group, cancellationToken)
            : await useCase.ExecuteComparisonAsync(question.Categories, cancellationToken);
        var noAssets = result.Card is { IsComparisonView: true, Comparison.Rows.Count: 0 };
        observer?.Answered(new FundCategoryListAnswerLog(
            types ? question.Group is { } group ? FundTypeGroups.Code(group) : "all" : question.Categories.Count == 0 ? "all"
                : string.Join(",", question.Categories.Select(FundCategories.Code)),
            result.Card?.Comparison?.FundCount ?? result.Card?.Total ?? 0,
            0,
            noAssets ? "NoAssets" : result.Card is not null ? "Answered" : result.CatalogEmpty ? "NotReady" : "Empty",
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId)
        {
            View = types ? FundCategoryListCard.TypesView : FundCategoryListCard.ComparisonView,
            FundsInSum = result.Card?.Comparison?.IncludedCount
        });

        return result switch
        {
            // No compared type has a monthly report: the free text names them.
            { Card: { Comparison: { Rows.Count: 0 } comparison } } =>
                NoDataText(frame, NoAssetsReasonCode, FundTypesTextComposer.ComposeComparison(comparison)),
            { Card: { } card } => Success(frame, card),
            { CatalogEmpty: true } => NoDataText(frame, NotReadyReasonCode, FundCategoryListTextComposer.NotReadyText),
            _ => NoDataText(frame, NotReadyReasonCode, FundCategoryListTextComposer.NotReadyText)
        };
    }

    private static CapabilityExecutionResult NoDataText(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>What one answer read; no user text.</summary>
public sealed record FundCategoryListAnswerLog(
    string Category,
    int Funds,
    int FundsWithPrice,
    string Outcome,
    double DurationMs,
    string? CorrelationId)
{
    /// <summary>Feature 209: «list» or «assets».</summary>
    public string View { get; init; } = FundCategoryListCard.ListView;

    /// <summary>Feature 209: funds counted in the sum (assets view).</summary>
    public int? FundsInSum { get; init; }
}

public interface IFundCategoryListObserver
{
    void Answered(FundCategoryListAnswerLog answer);
}

/// <summary>
/// Feature 187 (OQ-394): a list with at least one fund settles at one credit; an empty list or a clarification is free.
/// Feature 211 (OQ-562): a comparison of the types settles the same way; the types list is an informational reply (free).
/// Not counted by the Feature 185 fair-use limit.
/// </summary>
public static class FundCategoryListBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "FundCategoryListAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
