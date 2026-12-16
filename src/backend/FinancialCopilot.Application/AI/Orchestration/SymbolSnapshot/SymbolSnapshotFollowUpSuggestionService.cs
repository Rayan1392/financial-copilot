using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.Application.AI.Orchestration;

public interface ISymbolSnapshotFollowUpSuggestionService
{
    Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(SymbolSnapshotResult result, CancellationToken cancellationToken);
}

/// <summary>
/// Next-step buttons for a Symbol Snapshot. Change «symbol-card-enrich» (owner, 2026-12-16): the buttons offer what the
/// symbol menu offers (<c>symbol-prompts.ts</c>, same order and sentences) plus the technical overview and the product
/// mix, each under the menu's condition. Free-routed capabilities must also really route their text (interpreter
/// check); gate-routed ones (valuation gauges, options, hedge, production, shareholders, technical) are offered when
/// their capability is available and the symbol fact holds, as the menu does.
/// </summary>
public sealed class SymbolSnapshotFollowUpSuggestionService(
    IConversationalCapabilityRegistry registry,
    ICapabilityInterpreter interpreter,
    IChatCapabilityAvailability? availability = null,
    IGetSymbolAnswerScopeUseCase? answerScope = null,
    IOptionUnderlyingFactsReader? optionUnderlyings = null) : ISymbolSnapshotFollowUpSuggestionService
{
    public const string RelevanceReason = "symbol_snapshot_follow_up";

    /// <summary>The snapshot's own cap (owner, 2026-12-16); every other answer keeps <see cref="FollowUpSuggestionPipeline.MaximumPresentedActions"/>.</summary>
    public const int MaxActions = FollowUpSuggestionPipeline.MaximumSymbolSnapshotActions;

    private enum Check
    {
        /// <summary>The text must route to the capability through the interpreter.</summary>
        Interpreter,

        /// <summary>Gate routed: the capability must be enabled and available.</summary>
        Available
    }

    public async Task<IReadOnlyCollection<SuggestedAction>> BuildAsync(SymbolSnapshotResult result, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(result);
        var symbol = result.Symbol.Trim();
        var hasMonthly = result.MonthlySales.Status == SymbolSnapshotSectionStatus.Available;
        var hasStatements = result.QuarterlyReport.Status == SymbolSnapshotSectionStatus.Available;
        var hasTechnical = result.Technical?.Status == SymbolSnapshotSectionStatus.Available;
        var industryComparable = await IsIndustryComparableAsync(symbol, cancellationToken);
        var options = await ListedOptionsAsync(symbol, cancellationToken);

        var candidates = new (bool Allowed, Check Check, string Capability, string Route, string Label, string Message)[]
        {
            (hasMonthly, Check.Interpreter, "monthly_activity_trend", "", "روند فروش ماهانه", $"روند فروش ماهانه {symbol} را نشان بده"),
            (hasMonthly, Check.Available, ProductionSalesTrendCapability.Code, CapabilityExecutionRoutes.ProductionSalesTrend,
                "روند تولید و فروش", $"روند تولید و فروش {symbol}"),
            (hasStatements, Check.Interpreter, "financial_statement_table", "", "گزارش فصلی کامل", $"گزارش فصلی {symbol} را نشان بده"),
            (hasStatements, Check.Interpreter, "financial_statement_table", "", "ترازنامه", $"ترازنامه {symbol} را نشان بده"),
            (industryComparable, Check.Interpreter, ChatCapabilityAvailability.PeerComparisonCapabilityCode, "",
                "مقایسه با صنعت", $"{symbol} را با صنعت خودش مقایسه کن"),
            (true, Check.Available, ValuationGaugeCapability.Code, CapabilityExecutionRoutes.ValuationGauges,
                "گیج‌های ارزش‌گذاری", $"گیج‌های ارزش‌گذاری {symbol}"),
            (hasTechnical, Check.Available, TechnicalOverviewCapability.Code, CapabilityExecutionRoutes.TechnicalOverview,
                "تحلیل تکنیکال", $"تحلیل تکنیکال {symbol}"),
            (options.Any, Check.Available, OptionComparisonCapability.Code, CapabilityExecutionRoutes.OptionComparison,
                "اختیار خرید", $"اختیار خرید {symbol}"),
            (options.Puts, Check.Available, OptionComparisonCapability.Code, CapabilityExecutionRoutes.OptionComparison,
                "اختیار فروش", $"اختیار فروش {symbol}"),
            (options.Puts, Check.Available, OptionAnalyticsCapability.HedgeCode, CapabilityExecutionRoutes.OptionHedge,
                "پوشش ریسک", $"پوشش ریسک {symbol}"),
            (true, Check.Available, MajorShareholdersCapability.Code, CapabilityExecutionRoutes.MajorShareholders,
                "سهامداران عمده", $"سهامداران عمده {symbol}"),
            (hasMonthly, Check.Interpreter, "product_revenue_mix", "", "ترکیب فروش محصولات", $"ترکیب فروش محصولات {symbol}")
        };

        return candidates
            .Where(candidate => candidate.Allowed && (candidate.Check == Check.Interpreter
                ? Routes(candidate.Capability, candidate.Message, symbol)
                : IsAvailable(candidate.Capability, candidate.Route)))
            .Take(MaxActions)
            .Select(candidate => new SuggestedAction(
                ActionId(candidate.Capability, candidate.Message),
                SuggestedActionKind.RunRelatedCapability,
                candidate.Label,
                candidate.Message,
                candidate.Capability,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["symbol"] = symbol },
                RelevanceReason,
                registry.Version))
            .ToArray();
    }

    /// <summary>The menu's rule (BUG-145): only shares in a current peer calculation. Unknown (no reader or failure): hidden.</summary>
    private async Task<bool> IsIndustryComparableAsync(string symbol, CancellationToken cancellationToken)
    {
        if (answerScope is null) return false;
        try
        {
            var scope = await answerScope.ExecuteAsync(cancellationToken);
            var key = SymbolSnapshotIntentRules.CompactKey(symbol);
            return scope.IndustryComparable.Any(item => SymbolSnapshotIntentRules.CompactKey(item) == key);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>The menu's rule (Feature 168, 188): any unexpired listed contract, and unexpired puts. Failure: none.</summary>
    private async Task<(bool Any, bool Puts)> ListedOptionsAsync(string symbol, CancellationToken cancellationToken)
    {
        if (optionUnderlyings is null ||
            !IsAvailable(OptionComparisonCapability.Code, CapabilityExecutionRoutes.OptionComparison))
            return (false, false);
        try
        {
            var facts = await optionUnderlyings.ListUnderlyingFactsAsync(cancellationToken);
            var key = SymbolSnapshotIntentRules.CompactKey(symbol);
            var row = facts.Underlyings.FirstOrDefault(item => SymbolSnapshotIntentRules.CompactKey(item.Symbol) == key);
            return row is null ? (false, false) : (row.ActiveCalls + row.ActivePuts > 0, row.ActivePuts > 0);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return (false, false);
        }
    }

    private bool IsAvailable(string capability, string route) =>
        registry.Find(capability) is { Enabled: true } &&
        (availability?.Evaluate(route).IsAvailable ?? false);

    private bool Routes(string capability, string message, string symbol)
    {
        if (registry.Find(capability) is not { Enabled: true } definition ||
            availability?.Evaluate(definition.ExecutionRoute).IsAvailable == false)
            return false;

        try
        {
            var interpretation = interpreter.Interpret(message);
            var key = SymbolSnapshotIntentRules.CompactKey(symbol);
            return interpretation.CapabilityCandidates.FirstOrDefault()?.CapabilityCode == capability &&
                   interpretation.MissingSlots.Count == 0 &&
                   interpretation.EntityMentions.Count(entity => entity.EntityType != "product") == 1 &&
                   interpretation.EntityMentions.Any(entity => SymbolSnapshotIntentRules.CompactKey(entity.Text) == key);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private string ActionId(string capability, string message)
    {
        var input = string.Join('\n', RelevanceReason, capability, registry.Version, message);
        return "symbol-snapshot:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }
}
