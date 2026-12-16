namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 204 phase 4 task 9 (OQ-513, AC-7): a chat screen that runs a Market Filter Expression and lists a symbol costs
/// two credits, three when it also has fundamental conditions; an empty list or a clarification is free (their own
/// statuses). A screen without an expression keeps the one-credit scanner tariff.
/// </summary>
public static class MarketScreenBillingPolicy
{
    public const decimal CreditsPerAnswer = 2m;
    public const decimal CombinedCreditsPerAnswer = 3m;
    public const string AnsweredStatus = "MarketScreenAnswered";
    public const string CombinedAnsweredStatus = "MarketScreenCombinedAnswered";

    public static string? StatusFor(SemanticScannerPayload scanner)
    {
        ArgumentNullException.ThrowIfNull(scanner);
        if (!MarketScreenTextComposer.Applies(scanner.Plan) || scanner.Table.Rows.Count == 0)
            return null;
        return scanner.Plan.Conditions.Count > 0 || scanner.Plan.SalesGrowth is not null
            ? CombinedAnsweredStatus
            : AnsweredStatus;
    }

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, CombinedAnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CombinedCreditsPerAnswer
        : string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer
        : null;

    /// <summary>
    /// The hold before the screen runs, when the question was routed by its market-data wording (switch on): two credits,
    /// three with a fundamental part, so a short balance gets the insufficient-credit outcome before the model call.
    /// </summary>
    public static decimal? RequiredCredits(ValidatedQueryFrame frame) =>
        frame.CapabilityCode != "stock_screening" ||
        !frame.Interpretation.Evidence.Any(item => item.Value == MarketScreenPhrasing.Evidence)
            ? null
            : TechnicalScreenIntentRules.HasFundamentalPart(frame.Interpretation.OriginalText) ? CombinedCreditsPerAnswer
            : CreditsPerAnswer;
}
