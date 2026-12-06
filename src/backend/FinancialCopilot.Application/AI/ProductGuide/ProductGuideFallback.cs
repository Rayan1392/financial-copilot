using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 186 requirement 5: the one rule for when the guide answer may replace a reply. Pure: no I/O. It runs only on
/// the generic «این پرسش را نمی‌توانم…» reply; every fixed availability reply and every Feature 163 offer keeps its
/// text. The daily allowance is checked by the handler after this rule.
/// </summary>
public static class ProductGuideFallbackEligibility
{
    public static string? IneligibleReason(ProductGuideFallbackRequest turn, ProductGuideOptions options)
    {
        if (!options.Enabled) return "disabled";
        if (turn.Kind == ProductGuideTurnKind.WhereQuestion)
        {
            if (turn.Outcome is DialogueOutcome.Answered or DialogueOutcome.PartialAnswer) return "answered_turn";
            if (HasValidSymbol(turn.Request)) return "symbol_present";
        }
        else
        {
            if (turn.Outcome != DialogueOutcome.Unsupported) return "outcome_not_unsupported";
            if (ChatCapabilityAvailability.MessageForReasonCode(turn.ReasonCode, persian: true) is not null)
                return "fixed_availability_reply";
        }
        if (turn.AnalysisOfferAttached) return "analysis_offer_attached";
        if (turn.ReportDiscussionApplied) return "report_discussion_turn";
        if (!string.Equals(turn.ReplyLanguage, "fa", StringComparison.OrdinalIgnoreCase)) return "reply_language_not_persian";
        var request = turn.Request;
        if (!string.IsNullOrWhiteSpace(request.SuggestedActionId) ||
            request.Context?.InsightEventId is not null || request.Context?.AlertId is not null)
            return "structured_action";
        var question = QuestionOf(request);
        if (string.IsNullOrWhiteSpace(question)) return "empty_question";
        if (question.Length > options.MaxQuestionLength) return "question_too_long";
        return null;
    }

    /// <summary>
    /// The workflow's first gate: the reply is exactly the generic Persian non-answer. Every other reply (a fixed
    /// availability text, an answer, a Feature 163 offer appended to the text) is never touched.
    /// </summary>
    public static bool IsGenericNonAnswer(DialogueOutcome outcome, string? reply) =>
        outcome == DialogueOutcome.Unsupported &&
        string.Equals(reply, ProductGuideReplyComposer.GenericUnsupported, StringComparison.Ordinal);

    /// <summary>
    /// The workflow's gate: the generic non-answer is always a candidate; any other reply only for a where-question.
    /// Null means the turn is not a candidate and nothing is logged for it.
    /// </summary>
    public static ProductGuideTurnKind? CandidateKind(DialogueOutcome outcome, string? reply, AiQueryRequest request) =>
        IsGenericNonAnswer(outcome, reply) ? ProductGuideTurnKind.GenericNonAnswer
        : ProductGuideWhereCue.Matches(QuestionOf(request)) ? ProductGuideTurnKind.WhereQuestion
        : null;

    /// <summary>A company or symbol the question names and the router resolved: the question is about that symbol.</summary>
    public static bool HasValidSymbol(AiQueryRequest request) =>
        request.SemanticFrame?.Slots.Any(slot =>
            slot.Type is QuerySlotType.CompanyOrSymbol or QuerySlotType.CompaniesOrSymbols &&
            slot.ValidationState == QuerySlotValidationState.Valid &&
            !string.IsNullOrWhiteSpace(slot.Value)) == true;

    /// <summary>The user's own words: the original text when the turn ran on a rewrite (Feature 178 slice 2).</summary>
    public static string QuestionOf(AiQueryRequest request) => (request.OriginalUserMessage ?? request.Message).Trim();
}

/// <summary>
/// Change «free-non-answers-and-where-questions» R2: a question that asks where something is in Sapio. Pure and
/// deterministic; Arabic ي/ك and zero-width non-joiners are normalized first.
/// </summary>
public static class ProductGuideWhereCue
{
    private static readonly string[] Phrases =
    [
        "کدوم قسمت", "کدام قسمت", "کدوم بخش", "کدام بخش", "چه قسمتی", "چه بخشی"
    ];

    public static bool Matches(string? question)
    {
        if (string.IsNullOrWhiteSpace(question)) return false;
        var text = question.Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' ');
        if (Phrases.Any(phrase => text.Contains(phrase, StringComparison.Ordinal))) return true;
        // «کجا» as a word or its start (کجا، کجاست، کجای، کجاها), never inside another word.
        var index = text.IndexOf("کجا", StringComparison.Ordinal);
        while (index >= 0)
        {
            if (index == 0 || !char.IsLetter(text[index - 1])) return true;
            index = text.IndexOf("کجا", index + 1, StringComparison.Ordinal);
        }
        return false;
    }
}

/// <summary>Feature 186 requirement 7: the reply texts. One owner, so the wording is tested in one place.</summary>
public static class ProductGuideReplyComposer
{
    public const string LinkLabel = "راهنمای کامل ساپیو";

    /// <summary>The generic Persian non-answer of <see cref="AiDialogueOutcomePolicy"/>, unchanged.</summary>
    public static string GenericUnsupported =>
        AiDialogueOutcomePolicy.ComposeSystemMessage(
            new DialogueOutcomeResult(DialogueOutcome.Unsupported, DialogueOutcomeReasonCodes.CapabilityNotRecognized, "fa", null, false),
            null);

    public static string? LinkLine(string? guideUrl) =>
        ProductGuideOptions.IsValidGuideUrl(guideUrl) ? $"{LinkLabel}: {guideUrl}" : null;

    /// <summary>Adds a blank line and the guide link; the text itself when no address is configured.</summary>
    public static string WithLink(string text, string? guideUrl) =>
        LinkLine(guideUrl) is { } line ? $"{text.TrimEnd()}\n\n{line}" : text;

    public static string Compose(ProductGuideModelReply reply, string? guideUrl) => reply.Disposition switch
    {
        ProductGuideDisposition.NotAboutSapio when string.IsNullOrWhiteSpace(reply.Answer) =>
            WithLink(GenericUnsupported, guideUrl),
        ProductGuideDisposition.NotAboutSapio =>
            WithLink($"{GenericUnsupported}\n\n{reply.Answer.Trim()}", guideUrl),
        _ => WithLink(reply.Answer.Trim(), guideUrl)
    };

    /// <summary>The reply when no model answer is used (failure, allowance used up): today's text plus the link.</summary>
    public static string Fallback(string? guideUrl) => WithLink(GenericUnsupported, guideUrl);
}
