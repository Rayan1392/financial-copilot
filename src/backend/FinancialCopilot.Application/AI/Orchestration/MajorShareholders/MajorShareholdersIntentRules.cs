using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class MajorShareholdersCapability
{
    public const string Code = "major_shareholders";
}

/// <summary>A match of the fixed rules: the request and the words that name the share (null when the message names none).</summary>
public sealed record MajorShareholdersMatch(MajorShareholdersRequest Request, string? CompanyText);

/// <summary>
/// Feature 182 requirements 1, 2 and 6. A message is a major shareholders question by the fixed rules when it has a
/// shareholder word, no fund word, and every other word is one of the known qualifier, change, question, request,
/// filler or period words — except at most four neighbouring words, which must name one share. An unknown word («سود»,
/// «مجمع», «بخرم», «حقوق») therefore leaves the message to the model or to the route it has today. A fund word keeps
/// the question with Feature 180.
/// </summary>
public static class MajorShareholdersIntentRules
{
    public const int MaxMessageLength = 120;
    public const int MaxCompanyTokens = 4;

    private static readonly HashSet<string> Anchors = new(StringComparer.Ordinal)
    {
        "سهامدار", "سهامداران", "سهامدارها", "سهامدارا", "سهامدارای", "سهامدارن", "سهامدارانش", "سهامداراش", "سهامداری",
        "مالک", "مالکان", "مالکین", "مالکیت", "درصدیها", "درصدیهای",
        "shareholder", "shareholders", "holders", "owners", "ownership"
    };

    /// <summary>A half-space becomes a space, so «سهام‌داران» arrives as «سهام» and «داران».</summary>
    private static readonly HashSet<string> SplitAnchorTails = new(StringComparer.Ordinal) { "دار", "داران", "دارها" };

    private static readonly HashSet<string> PluralTails = new(StringComparer.Ordinal) { "ها", "های" };

    private static readonly HashSet<string> FundWords = new(StringComparer.Ordinal)
    {
        "صندوق", "صندوقها", "صندوقهای", "صندوقهایی", "fund", "funds"
    };

    /// <summary>A fund word keeps a shareholder question with Features 179 / 180 (also for change «holder-holdings»).</summary>
    internal static bool IsFundWord(string token) => FundWords.Contains(token);

    private static readonly HashSet<string> Qualifiers = new(StringComparer.Ordinal)
    {
        "عمده", "اصلی", "بزرگ", "بزرگترین", "ترین", "کلان", "درصدی", "حقوقی", "حقیقی", "major", "main", "top", "largest"
    };

    /// <summary>Words before «یک درصد»: «بالای», «بیش از», «بیشتر از», «بالاتر از», «حداقل».</summary>
    private static readonly HashSet<string> Comparators = new(StringComparer.Ordinal) { "بالای", "بالاتر", "بیش", "بیشتر", "حداقل" };

    private static readonly HashSet<string> PercentUnits = new(StringComparer.Ordinal) { "درصد", "درصدی" };

    /// <summary>A change word opens the card on «تغییرها».</summary>
    private static readonly HashSet<string> ChangeWords = new(StringComparer.Ordinal)
    {
        "تغییر", "تغییرات", "تغییری", "جابجایی", "جابه", "جایی", "خرید", "فروش", "خریدند", "خریده", "خریدن", "خریدار", "خریداران",
        "فروختند", "فروخته", "فروختن", "فروشنده", "فروشندگان", "ورود", "وارد", "خروج", "خارج", "افزایش", "کاهش", "اضافه", "کم",
        "زیاد", "بیشتر", "کمتر", "جدید", "تازه", "changes", "change", "bought", "sold", "buyers", "sellers", "new"
    };

    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal)
    {
        "کیست", "کیه", "کیا", "کیان", "کی", "کسی", "کسانی", "کدام", "کدوم", "کدامها", "کدوما", "کدامند", "چیست", "چیه", "چی", "چه",
        "چند", "چندتا", "چقدر", "who", "which", "what", "are", "is"
    };

    private static readonly HashSet<string> RequestWords = new(StringComparer.Ordinal)
    {
        "نشان", "نمایش", "فهرست", "لیست", "بده", "بنویس", "کن", "کنید", "هستند", "هستن", "هست", "است", "اند", "دارد", "داره", "دارند",
        "دارن", "بوده", "شده", "شدند", "کرده", "کردند", "لطفا", "list", "show", "me", "the", "of", "please"
    };

    private static readonly HashSet<string> Fillers = new(StringComparer.Ordinal)
    {
        "سهم", "سهام", "نماد", "شرکت", "از", "به", "در", "را", "ی", "ها", "های", "این", "آن", "اون", "برای", "مال", "آخرین", "اخیر",
        "گذشته", "فعلی", "امروز", "دیروز", "ترکیب", "ساختار"
    };

    /// <summary>Allowed between the words above («خرید و فروش», «خریدند یا فروختند»), never next to a share's name.</summary>
    private static readonly HashSet<string> Joiners = new(StringComparer.Ordinal) { "و", "یا", "and", "or" };

    private static readonly HashSet<string> PeriodTails = new(StringComparer.Ordinal) { "اخیر", "گذشته", "قبل" };

    /// <summary>The fixed rules of requirement 1; whether the words name one share is the matcher's job.</summary>
    public static MajorShareholdersMatch? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count == 0 || tokens.Any(FundWords.Contains)) return null;

        var consumed = new bool[tokens.Count];
        if (!ReadAnchors(tokens, consumed)) return null;
        if (!ReadWindow(tokens, consumed, out var window)) return null;
        var comparators = ReadOnePercent(tokens, consumed);

        var changes = false;
        var company = new List<int>();
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (ChangeWords.Contains(token) && !comparators.Contains(index)) changes = true;
            if (IsVocabulary(token) || Joiners.Contains(token)) continue;
            // A bare number is neither the 1% phrase nor a period: another kind of question.
            if (token.All(char.IsAsciiDigit)) return null;
            company.Add(index);
        }

        if (company.Count > MaxCompanyTokens) return null;
        if (company.Count > 0)
        {
            // The share's name is one run of words, and no «و» / «یا» touches it («فولاد و فملی» is two shares).
            if (company[^1] - company[0] + 1 != company.Count) return null;
            if (company[0] > 0 && Joiners.Contains(tokens[company[0] - 1]) ||
                company[^1] + 1 < tokens.Count && Joiners.Contains(tokens[company[^1] + 1]))
                return null;
        }

        var view = changes || window != ShareholdingWindow.Latest ? MajorShareholdersView.Changes : MajorShareholdersView.List;
        return new MajorShareholdersMatch(
            new MajorShareholdersRequest(view, window),
            company.Count == 0 ? null : string.Join(' ', company.Select(index => tokens[index])));
    }

    /// <summary>The period a message names («۷ روز», «یک ماه», «سه ماه»); null when it names none or two (Feature 184).</summary>
    public static ShareholdingWindow? WindowNamed(string message)
    {
        var tokens = OptionComparisonIntentRules.Tokens(message);
        return ReadWindow(tokens, new bool[tokens.Count], out var window) && window != ShareholdingWindow.Latest ? window : null;
    }

    /// <summary>The request of a question the model sent to this capability: its operations, its words and its period.</summary>
    public static MajorShareholdersRequest RequestFrom(string message, QueryInterpretation interpretation)
    {
        var tokens = OptionComparisonIntentRules.Tokens(message);
        var window = ReadWindow(tokens, new bool[tokens.Count], out var named) && named != ShareholdingWindow.Latest
            ? named
            : WindowFrom(interpretation.Period);
        var view = MajorShareholdersOperations.ViewFrom(interpretation.RequestedOperations)
                   ?? (tokens.Any(ChangeWords.Contains) || window != ShareholdingWindow.Latest
                       ? MajorShareholdersView.Changes
                       : MajorShareholdersView.List);
        // A period only makes sense for the changes.
        return new MajorShareholdersRequest(window != ShareholdingWindow.Latest ? MajorShareholdersView.Changes : view, window);
    }

    public static QueryInterpretation BuildInterpretation(string message, MajorShareholdersMatch match, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(MajorShareholdersCapability.Code, "major-shareholders-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(MajorShareholdersCapability.Code, registryVersion, confidence, [evidence])],
            match.CompanyText is { } company ? [new EntityMention(company, 0, company.Length)] : [],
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
            [MajorShareholdersOperations.Code(match.Request.View)]);
    }

    /// <summary>Marks the shareholder words; false when the message has none.</summary>
    private static bool ReadAnchors(IReadOnlyList<string> tokens, bool[] consumed)
    {
        var found = false;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            if (Anchors.Contains(token))
            {
                consumed[index] = found = true;
            }
            else if (token == "سهام" && next is not null && SplitAnchorTails.Contains(next) ||
                     token == "درصدی" && next is not null && PluralTails.Contains(next))
            {
                consumed[index] = consumed[index + 1] = found = true;
                index++;
            }
        }

        return found;
    }

    /// <summary>
    /// Marks «یک درصد», «۱ درصد», «۱٪» (the sign is dropped by the tokenizer) and the comparator before it. Returns the
    /// places of the comparators, so «بیشتر از یک درصد» is not read as a change word.
    /// </summary>
    private static HashSet<int> ReadOnePercent(IReadOnlyList<string> tokens, bool[] consumed)
    {
        var comparators = new HashSet<int>();
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index] || tokens[index] is not ("1" or "یک")) continue;
            var unit = index + 1 < tokens.Count && !consumed[index + 1] && PercentUnits.Contains(tokens[index + 1]);
            // «یک» alone is not a percent; «۱» alone is what «۱٪» leaves.
            if (!unit && tokens[index] != "1") continue;
            consumed[index] = true;
            if (unit) consumed[index + 1] = true;

            var before = index - 1;
            if (before >= 0 && !consumed[before] && tokens[before] == "از") before--;
            if (before >= 0 && !consumed[before] && Comparators.Contains(tokens[before]))
            {
                for (var place = before; place < index; place++) consumed[place] = true;
                comparators.Add(before);
            }
        }

        return comparators;
    }

    /// <summary>
    /// Marks a period: «۷ روز», «هفت روز», «هفته», «یک هفته» (7); «۳۰ روز», «سی روز», «ماه», «یک ماه» (30); «۹۰ روز»,
    /// «نود روز», «سه ماه» (90), each with an optional «اخیر» / «گذشته». False for two different periods.
    /// </summary>
    private static bool ReadWindow(IReadOnlyList<string> tokens, bool[] consumed, out ShareholdingWindow window)
    {
        window = ShareholdingWindow.Latest;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            int days;
            int length;
            if (next is "روز" or "روزه" && DayCount(token) is { } named)
                (days, length) = (named, 2);
            else if (token is "یک" or "1" or "این" && next is "هفته")
                (days, length) = (7, 2);
            else if (token is "هفته" or "هفتگی")
                (days, length) = (7, 1);
            else if (token is "یک" or "1" or "این" && next is "ماه" or "ماهه")
                (days, length) = (30, 2);
            else if (token is "سه" or "3" && next is "ماه" or "ماهه")
                (days, length) = (90, 2);
            else if (token is "ماه" or "ماهه" or "ماهانه")
                (days, length) = (30, 1);
            else
                continue;

            var found = ShareholdingWindows.FromDays(days)!.Value;
            if (window != ShareholdingWindow.Latest && window != found) return false;
            window = found;
            if (index + length < tokens.Count && PeriodTails.Contains(tokens[index + length])) length++;
            for (var offset = 0; offset < length; offset++) consumed[index + offset] = true;
            index += length - 1;
        }

        return true;
    }

    private static int? DayCount(string token) => token switch
    {
        "7" or "هفت" => 7,
        "30" or "سی" => 30,
        "90" or "نود" => 90,
        _ => null
    };

    /// <summary>The model's period: «last 30 days», «last week», «last month», «last 3 months».</summary>
    private static ShareholdingWindow WindowFrom(PeriodSelection? period)
    {
        if (period is null) return ShareholdingWindow.Latest;
        var value = period.Value.ToLowerInvariant();
        var count = period.Count ?? 1;
        var days = value.Contains("day", StringComparison.Ordinal) ? count
            : value.Contains("week", StringComparison.Ordinal) ? count * 7
            : value.Contains("month", StringComparison.Ordinal) ? count * 30
            : 0;
        return ShareholdingWindows.FromDays(days) ?? ShareholdingWindow.Latest;
    }

    private static bool IsVocabulary(string token) =>
        Qualifiers.Contains(token) || Comparators.Contains(token) || PercentUnits.Contains(token) || ChangeWords.Contains(token) ||
        QuestionWords.Contains(token) || RequestWords.Contains(token) || Fillers.Contains(token) || PersianRequestWords.Contains(token);
}

/// <summary>Whether a message goes to the major shareholders answer by the fixed rules (V2 only).</summary>
public interface IMajorShareholdersMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer.</summary>
    Task<MajorShareholdersMatch?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken);
}

public sealed class MajorShareholdersMatcher(
    IChatCapabilityAvailability availability,
    ICanonicalQueryEntityResolver entityResolver,
    IFundAliasCatalog fundAliases) : IMajorShareholdersMatcher
{
    public async Task<MajorShareholdersMatch?> MatchAsync(AiQueryRequest request, CancellationToken cancellationToken)
    {
        if (request.Context?.InsightEventId is not null ||
            !availability.EvaluateForV2(CapabilityExecutionRoutes.MajorShareholders, MajorShareholdersCapability.Code).IsAvailable ||
            MajorShareholdersIntentRules.TryMatch(request.Message) is not { } match)
            return null;
        // «سهامداران عمده», «سهامدارانش»: the symbol comes from the conversation or the clarification question.
        if (match.CompanyText is not { } company) return match;

        try
        {
            // A fund's name («سهامداران اهرم») is about fund units, which this answer does not cover.
            var alias = FinancialCopilot.Domain.Financial.FundPortfolio.FundSecurityName.Normalize(company);
            if ((await fundAliases.GetAsync(cancellationToken)).Any(fund => fund.Aliases.Contains(alias, StringComparer.Ordinal)))
                return null;
            return await entityResolver.ResolveMentionAsync(company, cancellationToken) switch
            {
                EntityResolutionResult.Resolved resolved when EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind) => match,
                // Two companies with exactly this name: the existing clarification asks which one.
                EntityResolutionResult.Ambiguous ambiguous when ambiguous.Candidates.Any(candidate => EntityResolutionMatchKinds.IsExact(candidate.MatchKind)) => match,
                // BUG-100: «سهامداران عمده فولد»: the gate corrects the word or asks "did you mean" instead of the model.
                var typo when MistypedShareMention.IsMistypedSymbol(company, typo) => match,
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

/// <summary>
/// Feature 182: the latest major shareholders of one share and what changed. No model and no provider call: the card is
/// computed from the stored lists. Every answer without a card is one sentence and free (requirements 16, 22).
/// </summary>
public sealed class MajorShareholdersCapabilityExecutor(
    IGetMajorShareholdersCardUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver,
    IMajorShareholdersObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string NotAListedShareReasonCode = "major_shareholders_not_a_listed_share";
    public const string NoSnapshotReasonCode = "major_shareholders_no_snapshot";

    public string CapabilityCode => MajorShareholdersCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var symbolText = frame.Value(QuerySlotType.CompanyOrSymbol);
        if (symbolText is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var request = MajorShareholdersRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet))
                      ?? MajorShareholdersIntentRules.RequestFrom(frame.Interpretation.OriginalText, frame.Interpretation);
        var entity = frame.Slots.FirstOrDefault(slot => slot.Type == QuerySlotType.CompanyOrSymbol)?.CanonicalEntity;
        if (entity is null)
        {
            var resolution = await entityResolver.ResolveMentionAsync(symbolText, cancellationToken);
            if (resolution is EntityResolutionResult.Resolved resolved)
                entity = resolved.Entity;
            // BUG-100: a word with close symbols is a typo, not "not a listed share"; the free question asks again.
            else if (resolution is EntityResolutionResult.Ambiguous { IsTypoCandidates: true })
                return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.DisambiguationRequired,
                    DialogueOutcomeReasonCodes.EntityAmbiguous);
        }
        var symbol = entity?.DisplaySymbol ?? symbolText;

        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(entity?.CanonicalId, symbol, request, cancellationToken);
        var shown = result.Card?.ChangeSets.FirstOrDefault(set => set.Window == result.Card.Window);
        observer?.Answered(new MajorShareholdersAnswerLog(
            symbol,
            MajorShareholdersOperations.Code(request.View),
            ShareholdingWindows.Code(request.Window),
            result.Failure.ToString(),
            result.Card?.Holders.Count ?? 0,
            shown?.Items.Count ?? 0,
            shown?.CapitalChanged ?? false,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId));

        if (result.Card is { } card) return Success(frame, card);
        return result.Failure == MajorShareholdersFailure.NoSnapshot
            ? NoDataText(frame, NoSnapshotReasonCode, MajorShareholdersTextComposer.NoSnapshot(symbol))
            : NoDataText(frame, NotAListedShareReasonCode, MajorShareholdersTextComposer.NotAListedShareText);
    }

    private static CapabilityExecutionResult NoDataText(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Feature 182 requirement 23: what one answer read; no user text.</summary>
public sealed record MajorShareholdersAnswerLog(
    string Symbol,
    string View,
    string Window,
    string Outcome,
    int Holders,
    int Changes,
    bool CapitalChanged,
    double DurationMs,
    string? CorrelationId);

/// <summary>Feature 182: the log of each major shareholders answer (implemented in Infrastructure).</summary>
public interface IMajorShareholdersObserver
{
    void Answered(MajorShareholdersAnswerLog answer);
}

/// <summary>Feature 182 requirement 22: a card that lists a holder settles at one credit in every usage-based mode; no data is free.</summary>
public static class MajorShareholdersBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "MajorShareholdersAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
