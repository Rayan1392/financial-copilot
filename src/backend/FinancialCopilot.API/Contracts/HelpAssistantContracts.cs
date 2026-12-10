using FinancialCopilot.Application.AI.HelpAssistant;

namespace FinancialCopilot.API.Contracts;

/// <summary>Feature 194: one earlier message of the helper conversation, as the browser keeps it.</summary>
public sealed record HelpAssistantTurnHttpRequest(string? Role, string? Text);

public sealed record HelpAssistantAskHttpRequest(string? Question, IReadOnlyList<HelpAssistantTurnHttpRequest>? History, string? Channel)
{
    public IReadOnlyList<HelpTurn> Turns() =>
        (History ?? [])
        .Where(turn => turn is not null && (turn.Role is "user" or "assistant"))
        .Select(turn => new HelpTurn(turn.Role == "user" ? HelpRole.User : HelpRole.Assistant, turn.Text ?? string.Empty))
        .ToArray();
}

public sealed record HelpAssistantLinkHttpResponse(string Label, string Path);

public sealed record HelpAssistantAskHttpResponse(
    Guid InteractionId,
    string Answer,
    string? Disposition,
    IReadOnlyList<HelpAssistantLinkHttpResponse> Links,
    int RemainingToday,
    string? Limit)
{
    public static HelpAssistantAskHttpResponse From(HelpAskResult result) =>
        new(result.InteractionId, result.Answer, result.Disposition?.ToString(),
            result.Links.Select(link => new HelpAssistantLinkHttpResponse(link.Label, link.Path)).ToArray(),
            result.RemainingToday, result.Limit switch
            {
                HelpOutcomes.DailyLimit => "daily",
                HelpOutcomes.GlobalLimit => "global",
                _ => null
            });
}

/// <summary>Whether the helper is on, the user's remaining free questions, and the panel's starter questions.</summary>
public sealed record HelpAssistantStatusHttpResponse(bool Enabled, int RemainingToday, IReadOnlyList<string> Starters)
{
    public static HelpAssistantStatusHttpResponse From(HelpStatus status) =>
        new(status.Enabled, status.RemainingToday, status.Starters);
}

public sealed record HelpAssistantFeedbackHttpRequest(Guid InteractionId, bool Helpful);

/// <summary>Admin diagnostic (FR-15); never carries a key.</summary>
public sealed record HelpAssistantProviderHttpResponse(
    bool Enabled,
    string Provider,
    string BaseHost,
    string Model,
    string? FallbackProvider,
    string? FallbackModel,
    string Breaker,
    int CallsToday,
    int GlobalDailyLimit,
    string CorpusHash,
    int CorpusCharacters,
    bool ProductGuideUsesHelpEngine);
