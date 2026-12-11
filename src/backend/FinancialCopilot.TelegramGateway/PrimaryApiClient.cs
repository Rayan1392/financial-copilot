using System.Net.Http.Headers;
using System.Net.Http.Json;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.TelegramGateway;

public sealed class PrimaryApiClient(IHttpClientFactory factory, IOptions<TelegramGatewaySettings> options) : IHealthCheck
{
    private readonly TelegramGatewaySettings settings = options.Value;
    private int authenticationFailed;

    /// <summary>Feature 202: the API route segment of this gateway's messenger (<c>telegram</c> or <c>bale</c>); the API
    /// key of each gateway is allowed only its own segment, so a gateway cannot speak for the other messenger.</summary>
    private string Messenger => FinancialCopilot.Domain.Identity.Telegram.MessengerPlatforms.Key(settings.MessengerPlatform);

    public async Task<TelegramAssistantResult?> HandleUpdateAsync(TelegramAssistantUpdateRequest request, CancellationToken cancellationToken)
    {
        try
        {
            using var client = CreateClient("TelegramGateway.PrimaryApi");
            using var message = new HttpRequestMessage(HttpMethod.Post, $"api/v1/{Messenger}/assistant/updates")
            {
                Content = JsonContent.Create(request)
            };
            message.Headers.TryAddWithoutValidation("X-Correlation-Id", request.CorrelationId);
            using var response = await client.SendAsync(message, cancellationToken);
            ObserveAuthentication(response.StatusCode);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<TelegramAssistantResult>(cancellationToken: cancellationToken);
        }
        catch(Exception ex)
        {
            Console.WriteLine(ex.Message, ex);
            throw;
        }
    }

    /// <summary>
    /// Feature 197: forwards one support-account business message; the API decides and returns what to send. A 400
    /// (malformed) is returned as its body; other failures throw <see cref="HttpRequestException"/> with the status.
    /// </summary>
    public async Task<TelegramSupportMessageResult?> HandleSupportMessageAsync(TelegramSupportMessageRequest request, CancellationToken cancellationToken)
    {
        using var client = CreateClient("TelegramGateway.PrimaryApi");
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/telegram/support/messages")
        {
            Content = JsonContent.Create(request)
        };
        if (request.CorrelationId is { } correlationId)
            message.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);
        using var response = await client.SendAsync(message, cancellationToken);
        ObserveAuthentication(response.StatusCode);
        if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
            return TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Invalid);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<TelegramSupportMessageResult>(cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Maps the primary API's documented confirm responses (200, 409 conflict, 400 invalid token) to an outcome
    /// the bot can explain; anything else is treated as a temporary failure.
    /// </summary>
    public async Task<TelegramLinkConfirmOutcome> ConfirmLinkAsync(TelegramLinkConfirmRequest request, CancellationToken cancellationToken)
    {
        using var client = CreateClient("TelegramGateway.PrimaryApi");
        using var response = await client.PostAsJsonAsync($"api/v1/{Messenger}/link/confirm", request, cancellationToken);
        ObserveAuthentication(response.StatusCode);
        return response.StatusCode switch
        {
            _ when response.IsSuccessStatusCode => TelegramLinkConfirmOutcome.Linked,
            System.Net.HttpStatusCode.Conflict => TelegramLinkConfirmOutcome.Conflict,
            System.Net.HttpStatusCode.BadRequest => TelegramLinkConfirmOutcome.InvalidOrExpired,
            _ => TelegramLinkConfirmOutcome.Unavailable
        };
    }

    /// <summary>Revokes whatever account link the Telegram user currently has; the primary API is idempotent per update id.</summary>
    public async Task<bool> UnlinkFromTelegramAsync(TelegramUnlinkRequest request, CancellationToken cancellationToken)
    {
        using var client = CreateClient("TelegramGateway.PrimaryApi");
        using var response = await client.PostAsJsonAsync($"api/v1/{Messenger}/link/unlink-from-telegram", request, cancellationToken);
        ObserveAuthentication(response.StatusCode);
        return response.IsSuccessStatusCode;
    }

    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(Volatile.Read(ref authenticationFailed) == 0
            ? HealthCheckResult.Healthy("Primary API authentication has not failed.")
            : HealthCheckResult.Unhealthy("Primary API rejected the configured service credential."));

    private HttpClient CreateClient(string name)
    {
        var client = factory.CreateClient(name);
        client.BaseAddress = new Uri(settings.PrimaryApiBaseUrl.TrimEnd('/') + "/", UriKind.Absolute);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.RequestTimeoutSeconds, 5, 120));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        client.DefaultRequestHeaders.TryAddWithoutValidation("X-Api-Key", settings.PrimaryApiKey);
        return client;
    }

    private void ObserveAuthentication(System.Net.HttpStatusCode statusCode)
    {
        if (statusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            Volatile.Write(ref authenticationFailed, 1);
        }
        else if ((int)statusCode is >= 200 and < 300)
        {
            Volatile.Write(ref authenticationFailed, 0);
        }
    }
}

public sealed record TelegramAssistantUpdateRequest(
    long TelegramUpdateId,
    TelegramAssistantUpdateKind Kind,
    long TelegramUserId,
    long TelegramChatId,
    int? MessageThreadId,
    long? TelegramMessageId,
    string? CallbackQueryId,
    string? CallbackData,
    string? Text,
    string Locale,
    DateTimeOffset ReceivedAtUtc,
    string CorrelationId,
    string? ChatType = null);

public sealed record TelegramLinkConfirmRequest(
    string StartParameter,
    long TelegramUserId,
    long TelegramChatId,
    string? Username,
    long TelegramUpdateId);

public sealed record TelegramUnlinkRequest(long TelegramUserId, long TelegramUpdateId);

public enum TelegramLinkConfirmOutcome
{
    Linked,
    Conflict,
    InvalidOrExpired,
    Unavailable
}
