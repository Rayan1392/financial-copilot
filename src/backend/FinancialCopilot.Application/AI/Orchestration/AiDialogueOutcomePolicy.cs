using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.FinancialData.Ingestion;

namespace FinancialCopilot.Application.AI.Orchestration;

public enum DialogueOutcome
{
    Answered,
    PartialAnswer,
    ClarificationNeeded,
    DisambiguationNeeded,
    NoData,
    Unsupported,
    TemporarilyUnavailable,
    Failed
}

public static class DialogueOutcomeReasonCodes
{
    public const string None = "none";
    public const string CapabilityNotRecognized = "capability_not_recognized";
    public const string RequiredInputMissing = "required_input_missing";
    public const string EntityAmbiguous = "entity_ambiguous";
    public const string EntityNotFound = "entity_not_found";
    /// <summary>
    /// Change «analysis-recency-window» (Feature 159): no TahlilApp analysis of the symbol was published in the recent
    /// window. A no-data answer that the Feature 163 fallback may answer from the income statement.
    /// </summary>
    public const string ComprehensiveAnalysisNotRecent = "comprehensive_analysis_not_recent";
    public const string SupportedButNoRows = "supported_but_no_rows";
    /// <summary>BUG-145 FR-2: a company-only question asked about a fund.</summary>
    public const string SubjectIsFund = "subject_is_fund";
    /// <summary>BUG-145 FR-8: a share without P/E, P/S and equilibrium price cannot be compared with its peers.</summary>
    public const string IndustryComparisonNotApplicable = "industry_comparison_not_applicable";
    public const string DataStaleOrIneligible = "data_stale_or_ineligible";
    public const string PartialEvidence = "partial_evidence";
    public const string ProviderOrToolTimeout = "provider_or_tool_timeout";
    public const string ProviderOrToolFailure = "provider_or_tool_failure";
    public const string ResponseValidationFailed = "response_validation_failed";
    public const string LanguageGuardApplied = "language_guard_applied";
    public const string DifferentIndustries = "different_industries";
    public const string InvalidIndustryMembership = "invalid_industry_membership";
    public const string ResultLimitExceeded = "result_limit_exceeded";
    public const string AssistantHelp = "assistant_help";
    public const string MonthlyReportNotCovered = "monthly_report_not_covered";
    public const string MultipleCompaniesNotSupported = "multiple_companies_not_supported";
}

public static class AiDialogueOutcomePolicy
{
    public static string DetectReplyLanguage(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return "en";

        var persianScriptCount = message.Count(character =>
            character is >= '\u0600' and <= '\u06ff' or
            >= '\u0750' and <= '\u077f' or
            >= '\u08a0' and <= '\u08ff');

        return persianScriptCount > 0 ? "fa" : "en";
    }

    public static DialogueOutcomeResult Determine(
        string message,
        DetectedIntent intent,
        bool clarificationRequired,
        string? clarificationMessage,
        bool hasStructuredResult,
        bool hasData,
        bool hasUnresolvedEntity = false,
        bool hasPartialEvidence = false,
        bool hasStaleOrIneligibleData = false)
    {
        var language = DetectReplyLanguage(message);

        if (hasUnresolvedEntity && clarificationRequired)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.DisambiguationNeeded,
                DialogueOutcomeReasonCodes.EntityAmbiguous,
                language,
                null,
                false);
        }

        if (clarificationRequired)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.ClarificationNeeded,
                DialogueOutcomeReasonCodes.RequiredInputMissing,
                language,
                clarificationMessage,
                false);
        }

        if (hasUnresolvedEntity)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.DisambiguationNeeded,
                DialogueOutcomeReasonCodes.EntityNotFound,
                language,
                clarificationMessage,
                false);
        }

        if (hasPartialEvidence)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.PartialAnswer,
                DialogueOutcomeReasonCodes.PartialEvidence,
                language,
                null,
                false);
        }

        if (hasStructuredResult && !hasData)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.NoData,
                hasStaleOrIneligibleData
                    ? DialogueOutcomeReasonCodes.DataStaleOrIneligible
                    : DialogueOutcomeReasonCodes.SupportedButNoRows,
                language,
                null,
                false);
        }

        if (!hasStructuredResult && intent == DetectedIntent.Unknown)
        {
            return new DialogueOutcomeResult(
                DialogueOutcome.Unsupported,
                DialogueOutcomeReasonCodes.CapabilityNotRecognized,
                language,
                null,
                false);
        }

        return new DialogueOutcomeResult(
            DialogueOutcome.Answered,
            DialogueOutcomeReasonCodes.None,
            language,
            null,
            false);
    }

    /// <summary>The company's report type has no verified monthly route. English omits the symbol: it is usually Persian script.</summary>
    public static string ComposeMonthlyReportNotCovered(string language, string categoryFa, string categoryEn, string symbol) =>
        language == "fa"
            ? $"پوشش گزارش ماهانهٔ فروش برای شرکت‌های {categoryFa} در منبع دادهٔ فعلی فراهم نیست، بنابراین برای «{symbol}» نمودار فروش ماهانه نداریم."
            : $"Monthly sales report coverage for {categoryEn} companies is not available from the current data source, so there is no monthly sales chart for this symbol.";

    public static string ComposeMonthlyReportOutsideScope(string language) =>
        language == "fa"
            ? "این نماد در فهرست شرکت‌های تحت پوشش گزارش ماهانه نیست."
            : "This symbol is not on the list of companies covered by monthly reports.";

    /// <summary>The one mapping from a company's monthly coverage to the reply for a monthly question with no data.</summary>
    public static MonthlyReportNoDataReply ComposeMonthlyReportNoData(MonthlyReportCoverage coverage, string language, string symbol) =>
        coverage.Kind switch
        {
            MonthlyReportCoverageKind.NoRoute => new(
                CapabilityExecutionStatus.NoData,
                DialogueOutcomeReasonCodes.MonthlyReportNotCovered,
                ComposeMonthlyReportNotCovered(language, coverage.CategoryFa!, coverage.CategoryEn!, symbol)),
            MonthlyReportCoverageKind.OutsideScope => new(
                CapabilityExecutionStatus.NoData,
                DialogueOutcomeReasonCodes.DataStaleOrIneligible,
                ComposeMonthlyReportOutsideScope(language)),
            MonthlyReportCoverageKind.CompanyAmbiguous => new(
                CapabilityExecutionStatus.DisambiguationRequired,
                DialogueOutcomeReasonCodes.EntityAmbiguous,
                null),
            _ => new(CapabilityExecutionStatus.NoData, DialogueOutcomeReasonCodes.SupportedButNoRows, null)
        };

    public static DialogueOutcomeResult FromException(string message, Exception exception)
    {
        var language = DetectReplyLanguage(message);
        var (outcome, reason) = exception switch
        {
            OperationCanceledException or TimeoutException =>
                (DialogueOutcome.TemporarilyUnavailable, DialogueOutcomeReasonCodes.ProviderOrToolTimeout),
            AiModelProviderException { Status: AiExecutionStatus.TimedOut } =>
                (DialogueOutcome.TemporarilyUnavailable, DialogueOutcomeReasonCodes.ProviderOrToolTimeout),
            AiModelProviderException { Status: AiExecutionStatus.InvalidStructuredOutput } =>
                (DialogueOutcome.Failed, DialogueOutcomeReasonCodes.ResponseValidationFailed),
            AiModelProviderException { Status: AiExecutionStatus.CapabilityUnavailable or AiExecutionStatus.RuntimeUnavailable } =>
                (DialogueOutcome.TemporarilyUnavailable, DialogueOutcomeReasonCodes.ProviderOrToolFailure),
            AiModelProviderException =>
                (DialogueOutcome.Failed, DialogueOutcomeReasonCodes.ProviderOrToolFailure),
            _ => (DialogueOutcome.Failed, DialogueOutcomeReasonCodes.ProviderOrToolFailure)
        };

        return new DialogueOutcomeResult(outcome, reason, language, null, false);
    }

    /// <summary>
    /// Feature 178: the reply to a symbol that is not in the catalog. It names the typed word, and asks "did you
    /// mean" when close symbols are offered with it. Null when the frame has no such word.
    /// </summary>
    public static string? ComposeUnresolvedSymbol(ValidatedQueryFrame? frame, string language)
    {
        if (frame?.TypedEntityMention is not { Length: > 0 } typed)
            return null;
        var hasCandidates = frame.EntityCandidates is { Count: > 0 };
        // BUG-100: the typed word is a fund name, offered with close funds.
        if (hasCandidates && frame.CapabilityCode == FundPortfolioCapability.Code)
            return FundNameCorrection.DidYouMean(typed, language);
        return language == "fa"
            ? hasCandidates
                ? $"نماد «{typed}» را پیدا نکردم. منظورتان یکی از این نمادهاست؟"
                : $"نماد «{typed}» را در فهرست نمادها پیدا نکردم."
            : hasCandidates
                ? $"I could not find the symbol \"{typed}\". Did you mean one of these?"
                : $"I could not find the symbol \"{typed}\" in the symbol list.";
    }

    /// <summary>Feature 178: the line shown with an answer whose symbol was a corrected typing slip.</summary>
    public static string ComposeEntityCorrectionNotice(EntityCorrection correction, string language) =>
        language == "fa"
            ? $"«{correction.Typed}» را «{correction.Symbol}» در نظر گرفتم."
            : $"I read \"{correction.Typed}\" as \"{correction.Symbol}\".";

    /// <summary>Feature 178 slice 2: the line shown with an answer computed for a rewritten question.</summary>
    public static string ComposeQuestionRewriteNotice(QuestionRewrite rewrite, string language) =>
        language == "fa"
            ? $"پرسش را این‌طور فهمیدم: «{rewrite.Rewritten}»"
            : $"I understood the question as: \"{rewrite.Rewritten}\"";

    public static string ComposeSystemMessage(
        DialogueOutcomeResult outcome,
        string? safeDetail = null)
    {
        var detail = IsCompatibleWithLanguage(safeDetail, outcome.ReplyLanguage)
            ? safeDetail!.Trim()
            : null;

        if (outcome.Outcome == DialogueOutcome.ClarificationNeeded && detail is not null)
            return detail;

        return outcome.ReplyLanguage == "fa"
            ? ComposePersian(outcome, detail)
            : ComposeEnglish(outcome, detail);
    }

    public static bool IsCompatibleWithLanguage(string? value, string language)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var containsPersian = value.Any(character =>
            character is >= '\u0600' and <= '\u06ff' or
            >= '\u0750' and <= '\u077f' or
            >= '\u08a0' and <= '\u08ff');

        if (!string.Equals(language, "fa", StringComparison.OrdinalIgnoreCase))
            return !containsPersian;

        // BUG-159: an English sentence that quotes one Persian word («Metric term 'ارزش' is not recognized…») is not
        // Persian. Text counts as Persian only when its Latin letters do not outnumber its Persian letters.
        var persianLetters = value.Count(character => char.IsLetter(character) &&
            (character is >= '\u0600' and <= '\u06ff' or >= '\u0750' and <= '\u077f' or >= '\u08a0' and <= '\u08ff'));
        var latinLetters = value.Count(char.IsAsciiLetter);
        return containsPersian && latinLetters <= persianLetters;
    }

    private static string ComposePersian(DialogueOutcomeResult outcome, string? detail) =>
        outcome.Outcome switch
        {
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported => "این پرسش فقط برای یک نماد قابل پاسخ است. لطفاً نماد موردنظرتان را بنویسید.",
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.DifferentIndustries => "این دو نماد متعلق به صنایع مختلف هستند. کدام را نسبت به صنعت خودش بررسی کنم؟",
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.InvalidIndustryMembership => "این نماد عضو صنعت انتخاب‌شده نیست. لطفاً نماد یا صنعت درست را مشخص کنید.",
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.EntityNotFound => "نماد یا شرکت درخواست‌شده در فهرست شرکت‌های معتبر پیدا نشد.",
            DialogueOutcome.ClarificationNeeded => detail
                ?? "برای پاسخ دقیق، لطفاً اطلاعات بیشتری درباره نماد، معیار یا بازه موردنظر بنویسید.",
            DialogueOutcome.DisambiguationNeeded =>
                "نام نماد یا شرکت به‌طور قطعی مشخص نشد. لطفاً نام نماد دقیق را وارد کنید.",
            DialogueOutcome.NoData =>
                detail
                ?? "درخواست شما پشتیبانی می‌شود، اما داده قابل استفاده‌ای برای آن در بازه موجود پیدا نشد.",
            DialogueOutcome.Unsupported when ChatCapabilityAvailability.MessageForReasonCode(outcome.ReasonCode, persian: true) is { } availabilityMessage =>
                availabilityMessage,
            DialogueOutcome.Unsupported =>
                "این پرسش را نمی‌توانم به‌صورت قابل اتکا پاسخ بدهم. می‌توانم نمادها را با معیارهای مالی فیلتر کنم، شاخص‌های یک نماد را نشان بدهم، روند فروش ماهانه را نمایش دهم یا تحلیل‌های ثبت‌شده را ارائه کنم.",
            DialogueOutcome.TemporarilyUnavailable =>
                "این قابلیت موقتاً در دسترس نیست. لطفاً کمی بعد دوباره تلاش کنید.",
            DialogueOutcome.Failed =>
                "در پردازش پرسش خطایی رخ داد. لطفاً دوباره تلاش کنید.",
            DialogueOutcome.PartialAnswer =>
                detail ?? "بخشی از اطلاعات درخواست‌شده در دسترس بود و همان بخش نمایش داده شد.",
            _ => detail ?? "پاسخ آماده است."
        };

    private static string ComposeEnglish(DialogueOutcomeResult outcome, string? detail) =>
        outcome.Outcome switch
        {
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.MultipleCompaniesNotSupported => "This question can be answered for one symbol only. Please send the symbol you want.",
            DialogueOutcome.ClarificationNeeded when outcome.ReasonCode == DialogueOutcomeReasonCodes.EntityNotFound => "The requested symbol or company was not found in the authoritative company catalog.",
            DialogueOutcome.ClarificationNeeded => detail
                ?? "Please provide more information about the symbol, metric, or period you want.",
            DialogueOutcome.DisambiguationNeeded =>
                "I could not identify the symbol or company with enough confidence. Please provide the exact symbol.",
            DialogueOutcome.NoData =>
                detail
                ?? "This request is supported, but no usable data was found for the available period.",
            DialogueOutcome.Unsupported when ChatCapabilityAvailability.MessageForReasonCode(outcome.ReasonCode, persian: false) is { } availabilityMessage =>
                availabilityMessage,
            DialogueOutcome.Unsupported =>
                "I cannot answer this question reliably yet. I can screen symbols by financial conditions, show metrics for a symbol, display monthly sales trends, or provide stored analysis posts.",
            DialogueOutcome.TemporarilyUnavailable =>
                "This capability is temporarily unavailable. Please try again shortly.",
            DialogueOutcome.Failed =>
                "The request could not be processed. Please try again.",
            DialogueOutcome.PartialAnswer =>
                detail ?? "Only part of the requested information was available, so I displayed that part.",
            _ => detail ?? "The answer is ready."
        };

    public static DialogueOutcomeResult ApplyLanguageGuard(
        DialogueOutcomeResult outcome,
        string? candidateDetail)
    {
        var guardApplied = !string.IsNullOrWhiteSpace(candidateDetail) &&
                           !IsCompatibleWithLanguage(candidateDetail, outcome.ReplyLanguage);
        return guardApplied
            ? outcome with { LanguageGuardApplied = true }
            : outcome;
    }
}

/// <summary>Text is null when the caller keeps its own default sentence.</summary>
public sealed record MonthlyReportNoDataReply(CapabilityExecutionStatus Status, string ReasonCode, string? Text);

public sealed record DialogueOutcomeResult(
    DialogueOutcome Outcome,
    string ReasonCode,
    string ReplyLanguage,
    string? SafeDetail,
    bool LanguageGuardApplied);
