using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Pricing;

namespace FinancialCopilot.Application.AI.OptionAnswerRefresh;

/// <summary>The saved option answer of one message, asked for again by its owner.</summary>
public sealed record OptionAnswerRefreshQuery(Guid TenantId, Guid ActorId, Guid ConversationId, Guid MessageId);

public enum OptionAnswerRefreshFailure
{
    None,

    /// <summary>No such assistant message in a conversation of the caller.</summary>
    NotFound,

    /// <summary>The message carries no option answer, or its question cannot be rebuilt from what was saved.</summary>
    NoOptionAnswer,

    /// <summary>The underlying, or the contract of a contract analysis, has no unexpired listed contract any more.</summary>
    NoOptionContracts,

    /// <summary>The expiry the answer was asked for is no longer listed.</summary>
    ExpiryNotListed,

    NoUnderlyingPrice,

    /// <summary>The refresh, or the capability the answer came from, is switched off.</summary>
    SwitchedOff
}

/// <summary>The same kind of payload the message carries, in its current version, or why there is none.</summary>
public sealed record OptionAnswerRefreshResult(
    OptionAnswerRefreshFailure Failure,
    OptionComparison? OptionComparison = null,
    OptionAnalytics? OptionAnalytics = null)
{
    /// <summary>Which card was asked for, for the log; null when the message has no option answer.</summary>
    public string? Kind { get; init; }

    public static OptionAnswerRefreshResult Failed(OptionAnswerRefreshFailure failure, string? kind = null) =>
        new(failure) { Kind = kind };
}

public interface IOptionAnswerRefreshUseCase
{
    Task<OptionAnswerRefreshResult> ExecuteAsync(OptionAnswerRefreshQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Rebuilds the question of a saved option answer from the answer itself. It is the one owner of these rules: clients
/// send only the identity of the message.
/// </summary>
public static class OptionAnswerRefreshRequest
{
    public const string ComparisonKind = "comparison";
    public const string ContractAnalysisKind = "contract_analysis";
    public const string VolatilityKind = "volatility";
    public const string ScreenKind = "screen";
    public const string ScenarioKind = "scenario";

    /// <summary>The comparison question, or null when the saved answer cannot be asked again.</summary>
    public static OptionComparisonQuery? ComparisonQueryOf(OptionComparison saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (string.IsNullOrWhiteSpace(saved.UnderlyingSymbol) || !IsQuantity(saved.QuantityInContracts))
            return null;

        var rows = saved.Views.SelectMany(view => view.Expiries).SelectMany(expiry => expiry.Rows);
        return new OptionComparisonQuery(
            saved.UnderlyingSymbol.Trim(),
            saved.RequestedView,
            saved.QuantityInContracts,
            saved.RequestedExpiryDate ?? AskedExpiryOfAnOlderAnswer(saved),
            rows.FirstOrDefault(row => row.IsRequestedContract)?.Symbol);
    }

    /// <summary>The contract analysis question: the contract and the number of contracts.</summary>
    public static OptionContractAnalysisQuery? ContractQueryOf(OptionContractAnalysis saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return string.IsNullOrWhiteSpace(saved.ContractSymbol) || !IsQuantity(saved.Quantity)
            ? null
            : new OptionContractAnalysisQuery(saved.ContractSymbol.Trim(), saved.Quantity);
    }

    /// <summary>The underlying of a volatility answer.</summary>
    public static string? VolatilityUnderlyingOf(OptionVolatilityAnalysis saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        return string.IsNullOrWhiteSpace(saved.UnderlyingSymbol) ? null : saved.UnderlyingSymbol.Trim();
    }

    /// <summary>
    /// The screen question: the filters as they were applied, the order, the size and the underlying. Null when a saved
    /// filter is unknown or no longer passes the bounds of <see cref="OptionScreenCriteria"/>, so a screen is never
    /// refreshed with other conditions than it shows.
    /// </summary>
    public static OptionScreenQuery? ScreenQueryOf(OptionScreenAnalysis saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        var values = new OptionScreenRequestValues();
        foreach (var filter in saved.Filters ?? [])
        {
            if (!TryCode<OptionScreenField>(filter.Field, out var field) || FilterValues(values, field, filter) is not { } next)
                return null;
            values = next;
        }

        OptionScreenSortKey? sortKey = null;
        if (!saved.SortIsDefault)
        {
            if (!TryCode<OptionScreenSortKey>(saved.SortKey, out var key)) return null;
            sortKey = key;
        }

        if (!TryCode<OptionScreenSortDirection>(saved.SortDirection, out var direction))
            return null;

        values = values with { SortKey = sortKey, SortDirection = direction, Limit = saved.Limit };
        return OptionScreenCriteria.TryCreate(values, out var criteria).Count == 0 && criteria is not null
            ? new OptionScreenQuery(criteria, string.IsNullOrWhiteSpace(saved.UnderlyingSymbol) ? null : saved.UnderlyingSymbol.Trim())
            : null;
    }

    /// <summary>
    /// The scenario question: contract, stance, quantity, the entry price only when the user gave it, the asked days and
    /// volatility shifts, and the asked target prices (version 5) as prices, so they do not move with the price of the
    /// share. The other asked changes stay changes. A payload before version 5 kept only changes, so a target asked
    /// then is asked again as the same change. Null when the saved answer cannot be asked again.
    /// </summary>
    public static OptionScenarioQuery? ScenarioQueryOf(OptionScenarioAnalysis saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (string.IsNullOrWhiteSpace(saved.ContractSymbol) || !IsQuantity(saved.Quantity)
            || !TryCode<OptionStance>(saved.Stance, out var stance))
            return null;

        decimal? entryPrice = null;
        if (saved.EntryPriceSource == UserEntryPrice)
        {
            if (saved.EntryPrice <= 0) return null;
            entryPrice = saved.EntryPrice;
        }

        var targets = saved.RequestedTargetPrices ?? [];
        if (targets.Any(target => target <= 0) || targets.Count > 0 && saved.UnderlyingPrice <= 0)
            return null;
        // The changes the targets were turned into, exactly as the scenario use case rounds them.
        var targetMoves = targets.Select(target => Math.Round(target / saved.UnderlyingPrice - 1, 4)).ToHashSet();
        var moves = (saved.RequestedMoves ?? []).Where(move => !targetMoves.Contains(move)).ToArray();

        return new OptionScenarioQuery(
            saved.ContractSymbol.Trim(),
            stance,
            saved.Quantity,
            entryPrice,
            NullWhenEmpty(moves),
            NullWhenEmpty(targets),
            NullWhenEmpty(saved.RequestedDays),
            NullWhenEmpty(saved.RequestedVolatilityShifts));
    }

    /// <summary>The entry price source of a premium the user gave (Feature 171).</summary>
    private const string UserEntryPrice = "user";

    private static IReadOnlyList<T>? NullWhenEmpty<T>(IReadOnlyList<T>? values) => values is { Count: > 0 } ? values : null;

    /// <summary>The request values with one saved filter put back; null when the filter does not fit its field.</summary>
    private static OptionScreenRequestValues? FilterValues(
        OptionScreenRequestValues values, OptionScreenField field, OptionScreenFilterView filter)
    {
        switch (field)
        {
            case OptionScreenField.Side:
                return filter.Values is [var side] && TryCode<OptionRight>(side, out var right)
                    ? values with { Right = right }
                    : null;
            case OptionScreenField.Moneyness:
                var states = new List<OptionMoneyness>();
                foreach (var code in filter.Values ?? [])
                {
                    if (!TryCode<OptionMoneyness>(code, out var state)) return null;
                    states.Add(state);
                }

                return states.Count > 0 ? values with { Moneyness = states } : null;
            case OptionScreenField.DaysToExpiry:
                return WholeDays(filter.Minimum, out var fewestDays) && WholeDays(filter.Maximum, out var mostDays)
                    ? values with { MinimumDaysToExpiry = fewestDays, MaximumDaysToExpiry = mostDays }
                    : null;
            case OptionScreenField.Delta:
                return values with { MinimumAbsoluteDelta = filter.Minimum, MaximumAbsoluteDelta = filter.Maximum };
            case OptionScreenField.OpenInterest:
                return filter.Maximum is null && Whole(filter.Minimum, out var openInterest)
                    ? values with { MinimumOpenInterest = openInterest }
                    : null;
            case OptionScreenField.TradeValue:
                return filter.Maximum is null ? values with { MinimumTradeValue = filter.Minimum } : null;
            case OptionScreenField.RelativeSpread:
                return filter.Minimum is null ? values with { MaximumRelativeSpread = filter.Maximum } : null;
            case OptionScreenField.Depth:
                return filter.Maximum is null && Whole(filter.Minimum, out var depth)
                    ? values with { MinimumDepth = depth }
                    : null;
            case OptionScreenField.ImpliedVolatility:
                return values with { MinimumImpliedVolatility = filter.Minimum, MaximumImpliedVolatility = filter.Maximum };
            case OptionScreenField.ImpliedToHistorical:
                return values with { MinimumImpliedToHistorical = filter.Minimum, MaximumImpliedToHistorical = filter.Maximum };
            case OptionScreenField.Difference:
                return values with { MinimumDifference = filter.Minimum, MaximumDifference = filter.Maximum };
            default:
                // Sort and limit are not filters; a payload that lists them as one was not written by the screener.
                return null;
        }
    }

    /// <summary>A snake_case code of the payload back to its enum. Digits are refused: they would parse as a number.</summary>
    private static bool TryCode<TEnum>(string? code, out TEnum value) where TEnum : struct, Enum
    {
        value = default;
        return !string.IsNullOrWhiteSpace(code)
               && code.All(character => character == '_' || char.IsAsciiLetter(character))
               && Enum.TryParse(code.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out value)
               && Enum.IsDefined(value);
    }

    private static bool Whole(decimal? bound, out long? whole)
    {
        whole = null;
        if (bound is not { } value) return true;
        if (value != decimal.Truncate(value) || value is < long.MinValue or > long.MaxValue) return false;
        whole = (long)value;
        return true;
    }

    private static bool WholeDays(decimal? bound, out int? days)
    {
        days = null;
        if (!Whole(bound, out var whole) || whole is < 0 or > int.MaxValue) return false;
        days = (int?)whole;
        return true;
    }

    private static bool IsQuantity(int quantity) => quantity is >= 1 and <= OptionComparisonUseCase.MaxQuantity;

    /// <summary>
    /// Answers saved before version 3 did not keep the asked expiry. An answer for the nearest expiries shows every
    /// listed one up to the configured maximum, so one shown expiry among several listed ones was asked for.
    /// </summary>
    private static DateOnly? AskedExpiryOfAnOlderAnswer(OptionComparison saved)
    {
        if (saved.Version >= 3 || saved.AvailableExpiryDates.Count < 2)
            return null;
        var shown = saved.Views.SelectMany(view => view.Expiries).Select(expiry => expiry.ExpiryDate).Distinct().ToArray();
        return shown.Length == 1 ? shown[0] : null;
    }
}

/// <summary>
/// Change 168 «option-answer-refresh»: answers the saved option answer of one message again from the data stored now.
/// It only reads: no message, usage row or credit hold is written, and no model or market data provider is called. It is
/// not an assistant turn.
/// </summary>
public sealed class OptionAnswerRefreshUseCase(
    IConversationRepository conversations,
    IMessageRepository messages,
    IOptionComparisonUseCase comparison,
    IOptionContractAnalyticsUseCase contractAnalytics,
    IUnderlyingVolatilityUseCase volatility,
    IOptionScreenerUseCase screener,
    IOptionScenarioUseCase scenario,
    OptionAnswersOptions options,
    OptionAnalyticsOptions analyticsOptions) : IOptionAnswerRefreshUseCase
{
    public async Task<OptionAnswerRefreshResult> ExecuteAsync(OptionAnswerRefreshQuery query, CancellationToken cancellationToken)
    {
        if (!options.RefreshEnabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff);

        // Tenant, actor and conversation are checked together; a message is then looked up inside that conversation only.
        if (await conversations.FindAsync(query.ConversationId, query.TenantId, query.ActorId, cancellationToken) is null)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NotFound);
        var message = await messages.FindAsync(query.ConversationId, query.MessageId, cancellationToken);
        if (message is not { Role: MessageRole.Assistant })
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NotFound);

        if (message.AssistantPayload?.OptionComparison is { } savedComparison)
            return await RefreshComparisonAsync(savedComparison, cancellationToken);
        return message.AssistantPayload?.OptionAnalytics switch
        {
            { Kind: OptionAnalyticsKind.ContractAnalysis, Contract: { } contract } =>
                await RefreshContractAsync(contract, cancellationToken),
            { Kind: OptionAnalyticsKind.Volatility, Volatility: { } saved } =>
                await RefreshVolatilityAsync(saved, cancellationToken),
            { Kind: OptionAnalyticsKind.Screen, Screen: { } screen } =>
                await RefreshScreenAsync(screen, cancellationToken),
            { Kind: OptionAnalyticsKind.Scenario, Scenario: { } savedScenario } =>
                await RefreshScenarioAsync(savedScenario, cancellationToken),
            _ => OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer)
        };
    }

    private async Task<OptionAnswerRefreshResult> RefreshComparisonAsync(OptionComparison saved, CancellationToken cancellationToken)
    {
        const string kind = OptionAnswerRefreshRequest.ComparisonKind;
        if (!options.Enabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff, kind);
        if (OptionAnswerRefreshRequest.ComparisonQueryOf(saved) is not { } question)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind);

        var outcome = await comparison.ExecuteAsync(question, cancellationToken);
        return outcome.Failure switch
        {
            OptionComparisonFailure.None when outcome.Comparison is { } fresh && fresh.HasRows() =>
                new OptionAnswerRefreshResult(OptionAnswerRefreshFailure.None, fresh) { Kind = kind },
            OptionComparisonFailure.ExpiryNotListed =>
                OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.ExpiryNotListed, kind),
            OptionComparisonFailure.NoUnderlyingPrice =>
                OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoUnderlyingPrice, kind),
            _ => OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionContracts, kind)
        };
    }

    private async Task<OptionAnswerRefreshResult> RefreshContractAsync(OptionContractAnalysis saved, CancellationToken cancellationToken)
    {
        const string kind = OptionAnswerRefreshRequest.ContractAnalysisKind;
        if (!analyticsOptions.ContractAnalysisEnabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff, kind);
        if (OptionAnswerRefreshRequest.ContractQueryOf(saved) is not { } question)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind);

        var outcome = await contractAnalytics.ExecuteAsync(question, cancellationToken);
        return outcome is { Failure: OptionAnalyticsFailure.None, Analysis: { } fresh }
            ? Analytics(kind, new OptionAnalytics(
                OptionAnalytics.CurrentVersion, OptionAnalyticsKind.ContractAnalysis, Contract: fresh))
            : OptionAnswerRefreshResult.Failed(AnalyticsFailure(outcome.Failure), kind);
    }

    private async Task<OptionAnswerRefreshResult> RefreshVolatilityAsync(OptionVolatilityAnalysis saved, CancellationToken cancellationToken)
    {
        const string kind = OptionAnswerRefreshRequest.VolatilityKind;
        if (!analyticsOptions.VolatilityEnabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff, kind);
        if (OptionAnswerRefreshRequest.VolatilityUnderlyingOf(saved) is not { } underlying)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind);

        var outcome = await volatility.ExecuteAsync(underlying, cancellationToken);
        return outcome is { Failure: OptionAnalyticsFailure.None, Analysis: { } fresh }
            ? Analytics(kind, new OptionAnalytics(
                OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Volatility, Volatility: fresh))
            : OptionAnswerRefreshResult.Failed(AnalyticsFailure(outcome.Failure), kind);
    }

    private async Task<OptionAnswerRefreshResult> RefreshScreenAsync(OptionScreenAnalysis saved, CancellationToken cancellationToken)
    {
        const string kind = OptionAnswerRefreshRequest.ScreenKind;
        if (!analyticsOptions.ScreenEnabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff, kind);
        if (OptionAnswerRefreshRequest.ScreenQueryOf(saved) is not { } question)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind);

        // A screen that no contract passes now is an answer, not a failure: the card says that nothing matches.
        var outcome = await screener.ExecuteAsync(question, cancellationToken);
        return outcome switch
        {
            { Failure: OptionScreenFailure.None, Analysis: { } fresh } => Analytics(kind, new OptionAnalytics(
                OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Screen, Screen: fresh)),
            { Failure: OptionScreenFailure.NoOptionContracts } =>
                OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionContracts, kind),
            _ => OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind)
        };
    }

    private async Task<OptionAnswerRefreshResult> RefreshScenarioAsync(OptionScenarioAnalysis saved, CancellationToken cancellationToken)
    {
        const string kind = OptionAnswerRefreshRequest.ScenarioKind;
        if (!analyticsOptions.ScenarioEnabled)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.SwitchedOff, kind);
        if (OptionAnswerRefreshRequest.ScenarioQueryOf(saved) is not { } question)
            return OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind);

        var outcome = await scenario.ExecuteAsync(question, cancellationToken);
        return outcome switch
        {
            { Failure: OptionScenarioFailure.None, Analysis: { } fresh } => Analytics(kind, new OptionAnalytics(
                OptionAnalytics.CurrentVersion, OptionAnalyticsKind.Scenario, Scenario: fresh)),
            // The contract of the answer has expired or is no longer listed (requirement 6 has no code of its own for it).
            { Failure: OptionScenarioFailure.UnknownContract or OptionScenarioFailure.ContractExpired } =>
                OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionContracts, kind),
            { Failure: OptionScenarioFailure.NoUnderlyingPrice } =>
                OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoUnderlyingPrice, kind),
            // No entry price, volatility or rate now, or asked days past the expiry: the question cannot be answered again.
            _ => OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer, kind)
        };
    }

    private static OptionAnswerRefreshResult Analytics(string kind, OptionAnalytics fresh) =>
        new(OptionAnswerRefreshFailure.None, OptionAnalytics: fresh) { Kind = kind };

    private static OptionAnswerRefreshFailure AnalyticsFailure(OptionAnalyticsFailure failure) => failure switch
    {
        // The contract of the answer has expired or is no longer listed (requirement 6 has no code of its own for it).
        OptionAnalyticsFailure.UnknownContract or OptionAnalyticsFailure.ContractExpired => OptionAnswerRefreshFailure.NoOptionContracts,
        OptionAnalyticsFailure.ExpiryNotListed => OptionAnswerRefreshFailure.ExpiryNotListed,
        OptionAnalyticsFailure.NoUnderlyingPrice => OptionAnswerRefreshFailure.NoUnderlyingPrice,
        OptionAnalyticsFailure.NoOptionContracts => OptionAnswerRefreshFailure.NoOptionContracts,
        _ => OptionAnswerRefreshFailure.NoOptionAnswer
    };
}
