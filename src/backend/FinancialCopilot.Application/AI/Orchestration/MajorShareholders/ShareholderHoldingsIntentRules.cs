using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

public static class ShareholderHoldingsCapability
{
    public const string Code = "shareholder_holdings";

    /// <summary>The prefix of the holder text in the metricSet slot.</summary>
    public const string SlotPrefix = "holder=";

    public static string SlotValue(string holderText) => SlotPrefix + holderText;

    public static string? ParseSlot(string? value) =>
        value?.StartsWith(SlotPrefix, StringComparison.Ordinal) == true && value.Length > SlotPrefix.Length
            ? value[SlotPrefix.Length..]
            : null;
}

/// <summary>A match of the fixed rules: the holder's name, whole or in part, as the message has it (normalized words).</summary>
public sealed record ShareholderHoldingsMatch(string HolderText);

/// <summary>
/// Change 182 «holder-holdings» requirements 1–3 (OQ-360): the reverse question «{سهامدار} سهامدار عمدهٔ چه سهم‌هایی
/// است؟». A message matches when it has a holder anchor («سهامدار», «سهام دار», «سهم دارد»), a which word right before
/// a target noun («چه سهم‌هایی», «کدام شرکت‌ها»), no fund word, and a holder text before them. Every other word must be
/// one of the small lists below, so «سهامداران عمده کدام سهم بیشتر خریدند» (no holder) and «سهامداران عمده فولاد کیست»
/// (no target) keep their routes.
/// </summary>
public static class ShareholderHoldingsIntentRules
{
    public const int MaxMessageLength = 160;
    public const int MaxHolderTokens = 12;

    private static readonly HashSet<string> Anchors = new(StringComparer.Ordinal)
    {
        "سهامدار", "سهامداران", "سهامداره", "سهامدارهای", "سهامداری", "shareholder", "stockholder"
    };

    private static readonly HashSet<string> SplitAnchorTails = new(StringComparer.Ordinal) { "دار", "داران", "داره" };

    /// <summary>«سهم دارد»: the holder has a share in the target.</summary>
    private static readonly HashSet<string> HaveVerbs = new(StringComparer.Ordinal)
    {
        "دارد", "داره", "دارند", "دارن", "داشته", "داراست"
    };

    private static readonly HashSet<string> WhichWords = new(StringComparer.Ordinal)
    {
        "چه", "کدام", "کدوم", "کدامین", "کدوما", "کدامها", "چند", "which", "what"
    };

    private static readonly HashSet<string> TargetNouns = new(StringComparer.Ordinal)
    {
        "سهم", "سهمی", "سهمها", "سهمهای", "سهمهایی", "سهمهاست", "سهام", "سهامی",
        "شرکت", "شرکتی", "شرکتها", "شرکتهای", "شرکتهایی", "شرکتهاست",
        "نماد", "نمادی", "نمادها", "نمادهای", "نمادهایی", "نمادهاست",
        "stock", "stocks", "share", "shares", "company", "companies", "symbol", "symbols"
    };

    /// <summary>The half-space split of «سهم‌هایی», «شرکت‌هاست».</summary>
    private static readonly HashSet<string> PluralTails = new(StringComparer.Ordinal) { "ها", "های", "هایی", "هاست", "ای", "ایی" };

    private static readonly HashSet<string> Qualifiers = new(StringComparer.Ordinal)
    {
        "عمده", "اصلی", "درصدی", "بزرگ", "ی", "major", "main", "a", "an", "the"
    };

    /// <summary>Words allowed after the target and between the parts.</summary>
    private static readonly HashSet<string> TailWords = new(StringComparer.Ordinal)
    {
        "است", "هست", "هستش", "هستند", "هستن", "اند", "میباشد", "باشد", "شده", "بوده", "را", "رو", "در", "تو", "از", "بورس",
        "فرابورس", "of", "in", "is", "are", "does", "do", "hold", "holds", "own", "owns"
    };

    private static readonly HashSet<string> PlaceWords = new(StringComparer.Ordinal) { "در", "تو", "توی" };

    /// <summary>Words dropped at the start of the holder text.</summary>
    private static readonly HashSet<string> LeadWords = new(StringComparer.Ordinal) { "لطفا", "آیا", "ایا", "بگو", "بگید", "بهم", "please", "tell", "me" };

    /// <summary>Words that cannot be a holder's whole name («کی سهامدار چه سهمی است»).</summary>
    private static readonly HashSet<string> NotAName = new(StringComparer.Ordinal)
    {
        "کی", "چه", "کسی", "کسانی", "کدام", "کدوم", "این", "آن", "اون", "who", "which", "what", "it", "he", "she", "they"
    };

    public static ShareholderHoldingsMatch? TryMatch(string? message)
    {
        if (string.IsNullOrWhiteSpace(message) || message.Length > MaxMessageLength) return null;
        var tokens = OptionComparisonIntentRules.Tokens(message);
        if (tokens.Count < 3 || tokens.Any(MajorShareholdersIntentRules.IsFundWord)) return null;
        return TryMatchEnglish(tokens) ?? TryMatchPersian(tokens);
    }

    private static ShareholderHoldingsMatch? TryMatchPersian(IReadOnlyList<string> tokens)
    {
        var consumed = new bool[tokens.Count];

        // The which word and its target noun: «چه سهم‌هایی», «کدام شرکت‌ها».
        var which = -1;
        for (var index = 0; index + 1 < tokens.Count; index++)
        {
            if (!WhichWords.Contains(tokens[index]) || !TargetNouns.Contains(tokens[index + 1])) continue;
            which = index;
            consumed[index] = consumed[index + 1] = true;
            if (index + 2 < tokens.Count && PluralTails.Contains(tokens[index + 2])) consumed[index + 2] = true;
            break;
        }
        if (which < 0) return null;

        // The anchor: «سهامدار», «سهام دار», or «سهم دارد» after the target.
        var anchor = -1;
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var next = index + 1 < tokens.Count ? tokens[index + 1] : null;
            if (Anchors.Contains(tokens[index]))
            {
                consumed[index] = true;
            }
            else if (tokens[index] == "سهام" && next is not null && SplitAnchorTails.Contains(next) ||
                     index > which && tokens[index] is "سهم" && next is not null && HaveVerbs.Contains(next))
            {
                consumed[index] = consumed[index + 1] = true;
            }
            else
            {
                continue;
            }

            if (anchor < 0) anchor = index;
        }
        if (anchor < 0) return null;

        // The holder: the words before the anchor (pattern A) or before «در» + which word (pattern B).
        var end = Math.Min(anchor, which);
        if (end == which && which > 0 && PlaceWords.Contains(tokens[which - 1])) end = which - 1;
        var start = 0;
        while (start < end && (LeadWords.Contains(tokens[start]) || PersianRequestWords.Contains(tokens[start]))) start++;
        if (end - start is < 1 or > MaxHolderTokens) return null;
        for (var index = start; index < end; index++) consumed[index] = true;
        for (var index = 0; index < start; index++) consumed[index] = true;

        // Every other word is a qualifier, a verb or a filler.
        for (var index = 0; index < tokens.Count; index++)
        {
            if (consumed[index]) continue;
            var token = tokens[index];
            if (Qualifiers.Contains(token) || TailWords.Contains(token) || HaveVerbs.Contains(token) ||
                PersianRequestWords.Contains(token))
                continue;
            return null;
        }

        return Holder(tokens.Skip(start).Take(end - start).ToArray());
    }

    /// <summary>"which stocks does X hold", "X is a major shareholder of which companies".</summary>
    private static ShareholderHoldingsMatch? TryMatchEnglish(IReadOnlyList<string> tokens)
    {
        var which = -1;
        for (var index = 0; index + 1 < tokens.Count; index++)
            if (tokens[index] is "which" or "what" && TargetNouns.Contains(tokens[index + 1]) && tokens[index + 1].All(char.IsAsciiLetter))
            {
                which = index;
                break;
            }
        if (which < 0) return null;

        // "which stocks does X hold/own"
        if (which + 2 < tokens.Count && tokens[which + 2] is "does" or "do")
        {
            var verb = Array.FindIndex(tokens.ToArray(), which + 3, token => token is "hold" or "own");
            if (verb < 0 || verb != tokens.Count - 1) return null;
            return Holder(tokens.Skip(which + 3).Take(verb - which - 3).ToArray());
        }

        // "X is a (major) shareholder of/in which stocks"
        var isIndex = tokens.ToList().IndexOf("is");
        if (isIndex < 1 || isIndex > which) return null;
        var between = tokens.Skip(isIndex + 1).Take(which - isIndex - 1).ToArray();
        if (!between.Any(Anchors.Contains) || between.Any(token => !Anchors.Contains(token) && !Qualifiers.Contains(token) && !TailWords.Contains(token)))
            return null;
        if (tokens.Skip(which + 2).Any(token => !TailWords.Contains(token))) return null;
        return Holder(tokens.Take(isIndex).ToArray());
    }

    private static ShareholderHoldingsMatch? Holder(IReadOnlyList<string> words)
    {
        if (words.Count is < 1 or > MaxHolderTokens || words.All(NotAName.Contains)) return null;
        if (words.Any(word => Anchors.Contains(word) || WhichWords.Contains(word))) return null;
        var text = string.Join(' ', words);
        return text.Count(char.IsLetterOrDigit) < FinancialCopilot.Domain.Financial.Shareholders.HolderNameQuery.MinimumLetters
            ? null
            : new ShareholderHoldingsMatch(text);
    }

    public static QueryInterpretation BuildInterpretation(string message, int registryVersion)
    {
        const decimal confidence = 1m;
        var evidence = new InterpretationEvidence(ShareholderHoldingsCapability.Code, "shareholder-holdings-rules", QueryValueProvenance.UserExplicit);
        return new QueryInterpretation(
            message,
            QueryNormalization.Normalize(message),
            message.Any(character => character is >= '؀' and <= 'ۿ') ? "fa" : "en",
            [new CapabilityCandidate(ShareholderHoldingsCapability.Code, registryVersion, confidence, [evidence])],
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

/// <summary>Whether a message is the reverse major-shareholder question by the fixed rules (V2 only).</summary>
public interface IShareholderHoldingsMatcher
{
    /// <summary>Null: the message keeps the route it has without this answer.</summary>
    ShareholderHoldingsMatch? Match(AiQueryRequest request);
}

public sealed class ShareholderHoldingsMatcher(IChatCapabilityAvailability availability) : IShareholderHoldingsMatcher
{
    public ShareholderHoldingsMatch? Match(AiQueryRequest request) =>
        request.Context?.InsightEventId is null &&
        availability.EvaluateForV2(CapabilityExecutionRoutes.ShareholderHoldings, ShareholderHoldingsCapability.Code).IsAvailable
            ? ShareholderHoldingsIntentRules.TryMatch(request.Message)
            : null;
}

/// <summary>
/// Change 182 «holder-holdings»: which shares a holder is a major shareholder of. No model and no provider call. Every
/// answer without a card is one sentence and free (requirements 15–17, 23).
/// </summary>
public sealed class ShareholderHoldingsCapabilityExecutor(
    IGetShareholderHoldingsCardUseCase useCase,
    ICanonicalQueryEntityResolver entityResolver,
    IShareholderHoldingsObserver? observer = null) : IConversationalCapabilityExecutor
{
    public const string QueryTooShortReasonCode = "shareholder_holdings_query_too_short";
    public const string NoListsReasonCode = "shareholder_holdings_no_lists";
    public const string NoHolderReasonCode = "shareholder_holdings_no_holder";

    public string CapabilityCode => ShareholderHoldingsCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        var holderText = ShareholderHoldingsCapability.ParseSlot(frame.Value(QuerySlotType.MetricSet))
                         ?? ShareholderHoldingsIntentRules.TryMatch(frame.Interpretation.OriginalText)?.HolderText;
        if (holderText is null) return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var started = Stopwatch.GetTimestamp();
        var result = await useCase.ExecuteAsync(holderText, cancellationToken);
        observer?.Answered(new ShareholderHoldingsAnswerLog(
            holderText.Length,
            (result.Card?.Holders.Count ?? 0) + (result.Card?.MoreHolders ?? 0),
            result.Card?.Holders.FirstOrDefault()?.Rows.Count ?? 0,
            result.Failure.ToString(),
            Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.CorrelationId));

        return result switch
        {
            { Card: { } card } => Success(frame, card),
            { Failure: ShareholderHoldingsFailure.QueryTooShort } =>
                NoDataText(frame, QueryTooShortReasonCode, ShareholderHoldingsTextComposer.QueryTooShortText),
            { Failure: ShareholderHoldingsFailure.NoLists } =>
                NoDataText(frame, NoListsReasonCode, ShareholderHoldingsTextComposer.NoListsText),
            _ => NoDataText(frame, NoHolderReasonCode,
                ShareholderHoldingsTextComposer.NoHolder(holderText, await SymbolOfAsync(holderText, cancellationToken)))
        };
    }

    /// <summary>Requirement 15: the text is exactly a symbol («شستا»), so the user may mean that share's holders.</summary>
    private async Task<string?> SymbolOfAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            return await entityResolver.ResolveMentionAsync(text, cancellationToken) is EntityResolutionResult.Resolved resolved &&
                   EntityResolutionMatchKinds.IsExact(resolved.Evidence.MatchKind)
                ? resolved.Entity.DisplaySymbol
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The hint is optional; the sentence stands without it.
            return null;
        }
    }

    private static CapabilityExecutionResult NoDataText(ValidatedQueryFrame frame, string reasonCode, string text) =>
        new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, reasonCode, text);
}

/// <summary>Change 182 «holder-holdings» requirement 25: what one answer read; no user text.</summary>
public sealed record ShareholderHoldingsAnswerLog(
    int QueryLength,
    int MatchedHolders,
    int Rows,
    string Outcome,
    double DurationMs,
    string? CorrelationId);

/// <summary>The log of each reverse answer (implemented in Infrastructure).</summary>
public interface IShareholderHoldingsObserver
{
    void Answered(ShareholderHoldingsAnswerLog answer);
}

/// <summary>Change 182 «holder-holdings» requirement 23: a card that lists a share settles at one credit; no data is free.</summary>
public static class ShareholderHoldingsBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "ShareholderHoldingsAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
