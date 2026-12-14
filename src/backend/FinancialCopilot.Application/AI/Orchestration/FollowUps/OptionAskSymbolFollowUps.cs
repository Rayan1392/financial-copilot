using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// BUG-151 (OQ-a, owner 2026-12-14): an option question asked without its share («میخوام اختیار خرید بگیرم») gets the free
/// «which share?» reply; it offers the list of shares with options of the asked side, which Feature 188 part A answers for
/// free. Only while that answer is available.
/// </summary>
public sealed class OptionAskSymbolFollowUpProvider(
    IConversationalCapabilityRegistry registry,
    IChatCapabilityAvailability? availability = null) : IFollowUpSuggestionProvider
{
    public const string RelevanceReason = "option_symbol_missing_underlyings";
    public const string CallsQuestion = "نمادهای دارای اختیار خرید";
    public const string PutsQuestion = "نمادهای دارای اختیار فروش";

    /// <summary>Before the one-company providers (90–100); this reply names no company.</summary>
    public int Order => 86;

    public bool CanHandle(FollowUpSuggestionContext context) =>
        availability?.EvaluateForV2(CapabilityExecutionRoutes.OptionUnderlyings, OptionAnalyticsCapability.UnderlyingsCode).IsAvailable == true &&
        context.Outcome == DialogueOutcome.ClarificationNeeded &&
        context.Request.SemanticFrame is { } frame &&
        frame.CapabilityCode is OptionComparisonCapability.Code or OptionAnalyticsCapability.SelectionCode &&
        string.IsNullOrWhiteSpace(frame.Value(QuerySlotType.CompanyOrSymbol));

    public Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(FollowUpSuggestionContext context, CancellationToken cancellationToken)
    {
        var message = IsPut(context.Request.SemanticFrame!) ? PutsQuestion : CallsQuestion;
        IReadOnlyCollection<SuggestedAction> actions = [Build(message, registry.Version)];
        return Task.FromResult(actions);
    }

    /// <summary>The side the question asked: the Feature 168 view, or the selection's right.</summary>
    public static bool IsPut(ValidatedQueryFrame frame)
    {
        var slot = frame.Value(QuerySlotType.MetricSet);
        return frame.CapabilityCode == OptionComparisonCapability.Code
            ? OptionComparisonRequest.ParseSlot(slot, null).View == OptionComparisonView.Put
            : OptionSelectionSpec.Parse(slot).Right == FinancialCopilot.Domain.Financial.Options.Pricing.OptionRight.Put;
    }

    private static SuggestedAction Build(string message, int registryVersion)
    {
        var idInput = string.Join('\n', RelevanceReason, OptionAnalyticsCapability.UnderlyingsCode, registryVersion, message);
        var id = "related:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idInput))).ToLowerInvariant()[..32];
        return new SuggestedAction(
            id,
            SuggestedActionKind.RunRelatedCapability,
            message,
            message,
            OptionAnalyticsCapability.UnderlyingsCode,
            new Dictionary<string, string>(StringComparer.Ordinal),
            RelevanceReason,
            registryVersion);
    }
}
