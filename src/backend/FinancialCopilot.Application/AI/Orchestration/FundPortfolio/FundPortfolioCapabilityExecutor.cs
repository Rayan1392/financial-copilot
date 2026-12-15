using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using static FinancialCopilot.Application.AI.Orchestration.SemanticExecutionResultFactory;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 179: the monthly portfolio card of one fund. No model and no provider call: the card is computed from the
/// stored report. A fund with no report, or a named month not on file, gets one sentence and no charge.
/// </summary>
public sealed class FundPortfolioCapabilityExecutor(IGetFundPortfolioCardUseCase useCase) : IConversationalCapabilityExecutor
{
    public const string NoReportReasonCode = "fund_portfolio_no_report";
    public const string MonthNotOnFileReasonCode = "fund_portfolio_month_not_on_file";

    public string CapabilityCode => FundPortfolioCapability.Code;

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        ValidatedQueryFrame frame,
        QueryExecutionContext context,
        CancellationToken cancellationToken)
    {
        // BUG-100: a mistyped fund name with close funds asks "did you mean"; the funds are the reply's buttons. Free, like
        // Feature 178's question for a mistyped symbol.
        if (FundPortfolioRequest.ParseChoiceSlot(frame.Value(QuerySlotType.MetricSet)) is { } typedName)
            return new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.ClarificationRequired,
                DialogueOutcomeReasonCodes.EntityAmbiguous, FundNameCorrection.DidYouMean(typedName, context.ReplyLanguage));
        if (FundPortfolioRequest.ParseSlot(frame.Value(QuerySlotType.MetricSet)) is not { } request)
            return Missing(frame, DialogueOutcomeReasonCodes.RequiredInputMissing);

        var result = await useCase.ExecuteAsync(request.FundId, null, request.Month, cancellationToken);
        // Feature 209 requirement 7: «جمع دارایی صندوق اهرم» gets one sentence from the same report.
        if (result.Card is { } card)
            return Success(frame, FundPortfolioIntentRules.IsTotalAssetsQuestion(frame.Interpretation.OriginalText)
                ? card with { TotalAssetsOnly = true }
                : card);

        var name = result.Fund is { } fund ? FundPortfolioTextComposer.FundName(fund.Symbol, fund.OfficialName, fund.NameInReports) : "این صندوق";
        return result.Failure == FundPortfolioCardFailure.MonthNotOnFile && request.Month is { } month
            ? new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, MonthNotOnFileReasonCode,
                FundPortfolioTextComposer.MonthNotOnFile(name, month, result.MonthsOnFile ?? []))
            : new(frame.CapabilityCode, frame.RegistryVersion, CapabilityExecutionStatus.NoData, NoReportReasonCode,
                FundPortfolioTextComposer.NoReport(name));
    }
}

/// <summary>Feature 179 (OQ-307): a fund card with rows settles at one credit in every usage-based mode; no data is free.</summary>
public static class FundPortfolioBillingPolicy
{
    public const decimal CreditsPerAnswer = 1m;
    public const string AnsweredStatus = "FundPortfolioAnswered";

    public static decimal? FixedCredits(string? completionStatus) =>
        string.Equals(completionStatus, AnsweredStatus, StringComparison.OrdinalIgnoreCase) ? CreditsPerAnswer : null;
}
