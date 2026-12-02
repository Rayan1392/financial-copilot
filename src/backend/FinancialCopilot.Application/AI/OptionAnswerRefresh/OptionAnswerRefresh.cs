using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Application.FinancialData.Options.Analytics;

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

    /// <summary>The underlying has no unexpired listed contract any more.</summary>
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

    /// <summary>The comparison question, or null when the saved answer cannot be asked again.</summary>
    public static OptionComparisonQuery? ComparisonQueryOf(OptionComparison saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (string.IsNullOrWhiteSpace(saved.UnderlyingSymbol) ||
            saved.QuantityInContracts is < 1 or > OptionComparisonUseCase.MaxQuantity)
            return null;

        var rows = saved.Views.SelectMany(view => view.Expiries).SelectMany(expiry => expiry.Rows);
        return new OptionComparisonQuery(
            saved.UnderlyingSymbol.Trim(),
            saved.RequestedView,
            saved.QuantityInContracts,
            saved.RequestedExpiryDate ?? AskedExpiryOfAnOlderAnswer(saved),
            rows.FirstOrDefault(row => row.IsRequestedContract)?.Symbol);
    }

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
    OptionAnswersOptions options) : IOptionAnswerRefreshUseCase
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

        return message.AssistantPayload?.OptionComparison is { } saved
            ? await RefreshComparisonAsync(saved, cancellationToken)
            : OptionAnswerRefreshResult.Failed(OptionAnswerRefreshFailure.NoOptionAnswer);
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
}
