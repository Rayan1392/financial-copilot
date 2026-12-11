using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.TelegramGateway;

public sealed class TelegramApiClient
{
    /// <summary>The main bot's updates (unchanged since Feature 130/133).</summary>
    public const string MainAllowedUpdates = "%5B%22message%22,%22callback_query%22,%22channel_post%22%5D";

    /// <summary>Feature 197: the support bot only listens to its Telegram Business connection.</summary>
    public const string BusinessAllowedUpdates =
        "%5B%22business_connection%22,%22business_message%22,%22edited_business_message%22,%22deleted_business_messages%22%5D";

    private readonly IHttpClientFactory factory;
    private readonly TelegramGatewaySettings settings;
    private readonly string botToken;

    public TelegramApiClient(IHttpClientFactory factory, IOptions<TelegramGatewaySettings> options)
        : this(factory, options.Value, options.Value.BotToken)
    {
    }

    /// <summary>Feature 197: the same client for another bot (the support bot's own token); timeouts and limits are shared.</summary>
    public TelegramApiClient(IHttpClientFactory factory, TelegramGatewaySettings settings, string botToken)
    {
        this.factory = factory;
        this.settings = settings;
        this.botToken = botToken;
    }

    public Task<IReadOnlyList<TelegramGatewayUpdate>> GetUpdatesAsync(long offset, CancellationToken cancellationToken) =>
        GetUpdatesAsync(offset, MainAllowedUpdates, cancellationToken);

    public async Task<IReadOnlyList<TelegramGatewayUpdate>> GetUpdatesAsync(long offset, string allowedUpdates, CancellationToken cancellationToken)
    {
        using var client = CreateClient(settings.LongPollTimeoutSeconds + 10);
        // Feature 202: Bale has no allowed_updates filter; it sends message, edited_message and callback_query.
        var filter = settings.IsBale ? string.Empty : $"&allowed_updates={allowedUpdates}";
        var response = await client.GetFromJsonAsync<TelegramEnvelope<IReadOnlyList<TelegramGatewayUpdate>>>(
            $"getUpdates?timeout={settings.LongPollTimeoutSeconds}&limit={Math.Clamp(settings.Limit, 1, 100)}&offset={offset}{filter}", cancellationToken);
        return response?.Ok == true ? response.Result ?? [] : [];
    }

    /// <summary>Feature 197: who owns a business connection and whether the bot may reply through it.</summary>
    public async Task<TelegramBusinessConnectionResult> GetBusinessConnectionAsync(string businessConnectionId, CancellationToken cancellationToken)
    {
        try
        {
            using var content = JsonContent.Create(new { business_connection_id = businessConnectionId });
            using var client = CreateClient();
            using var response = await client.PostAsync("getBusinessConnection", content, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                return new TelegramBusinessConnectionResult(null, Transient: true);
            if (!response.IsSuccessStatusCode)
                return new TelegramBusinessConnectionResult(null, Transient: false,
                    $"http_{(int)response.StatusCode}: {await ErrorDescriptionAsync(response, cancellationToken)}");
            var envelope = await response.Content.ReadFromJsonAsync<TelegramEnvelope<TelegramBusinessConnection>>(cancellationToken: cancellationToken);
            return envelope?.Ok == true && envelope.Result is not null
                ? new TelegramBusinessConnectionResult(envelope.Result, Transient: false)
                : new TelegramBusinessConnectionResult(null, Transient: false, "telegram_not_ok");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new TelegramBusinessConnectionResult(null, Transient: true);
        }
        catch (HttpRequestException)
        {
            return new TelegramBusinessConnectionResult(null, Transient: true);
        }
        catch (JsonException)
        {
            return new TelegramBusinessConnectionResult(null, Transient: true);
        }
    }

    /// <summary>Feature 197: a text in a customer's chat with the business account, written as that account.</summary>
    public Task<TelegramGatewayOperationResult> SendBusinessMessageAsync(
        string businessConnectionId, long chatId, string text, string? parseMode, CancellationToken cancellationToken)
    {
        var payload = SendMessagePayload(chatId, text, parseMode, null);
        payload["business_connection_id"] = businessConnectionId;
        return PostOperationAsync<TelegramMessageResult>("sendMessage", payload, value => value?.MessageId?.ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    public Task<TelegramGatewayOperationResult> SendBusinessChatActionAsync(
        string businessConnectionId, long chatId, string action, CancellationToken cancellationToken) =>
        PostOperationAsync<bool>("sendChatAction", new { business_connection_id = businessConnectionId, chat_id = chatId, action }, _ => null, cancellationToken);

    public async Task DeleteWebhookAsync(CancellationToken cancellationToken)
    {
        using var client = CreateClient();
        // Feature 202: Bale documents no deleteWebhook; setWebhook with an empty url removes the webhook.
        if (settings.IsBale)
            await client.PostAsJsonAsync("setWebhook", new { url = string.Empty }, cancellationToken);
        else
            await client.PostAsJsonAsync("deleteWebhook", new { drop_pending_updates = false }, cancellationToken);
    }

    /// <summary>
    /// Feature 183: replaces the bot's command menu for private chats. Telegram shows it to every user at once, also to
    /// those who started the bot earlier. The call is idempotent.
    /// </summary>
    public Task<TelegramGatewayOperationResult> SetMyCommandsAsync(IReadOnlyList<TelegramBotCommand> commands, CancellationToken cancellationToken)
    {
        var list = commands.Select(item => new { command = item.Command, description = item.Description }).ToArray();
        // Feature 202: Bale has one global command list and no scope parameter.
        object payload = settings.IsBale
            ? new { commands = list }
            : new { commands = list, scope = new { type = "all_private_chats" } };
        return PostOperationAsync<bool>("setMyCommands", payload, _ => null, cancellationToken);
    }

    public async Task<TelegramGatewayOperationResult> SendMessageAsync(long chatId, string text, string? parseMode, IReadOnlyList<TelegramAssistantAction>? actions, CancellationToken cancellationToken)
    {
        var payload = SendMessagePayload(chatId, text, parseMode, actions);
        var result = await PostOperationAsync<TelegramMessageResult>("sendMessage", payload, value => value?.MessageId?.ToString(CultureInfo.InvariantCulture), cancellationToken);
        if (settings.IsBale) return result;

        // Telegram may reject otherwise valid MarkdownV2 when model-produced content contains
        // an entity edge case. Retry once as plain text so a valid assistant response is not lost.
        if (!result.Succeeded && result.ErrorCode == "TelegramError" && !string.IsNullOrWhiteSpace(parseMode))
        {
            var plainPayload = SendMessagePayload(chatId, text, null, actions);
            result = await PostOperationAsync<TelegramMessageResult>("sendMessage", plainPayload, value => value?.MessageId?.ToString(CultureInfo.InvariantCulture), cancellationToken);
        }

        return result;
    }

    private const int MaximumPhotoBytes = 10 * 1024 * 1024;
    private const int MaximumDocumentBytes = 20 * 1024 * 1024;

    public async Task<TelegramGatewayOperationResult> SendPhotoAsync(long chatId, string caption, string? parseMode, IReadOnlyList<TelegramAssistantAction>? actions, TelegramAssistantMediaAttachment media, CancellationToken cancellationToken)
    {
        if (!string.Equals(media.ContentType, "image/png", StringComparison.OrdinalIgnoreCase))
            return new(false, ErrorCode: "InvalidMedia", RedactedError: "Only PNG photo attachments are supported.");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(media.ContentBase64); }
        catch (FormatException) { return new(false, ErrorCode: "InvalidMedia", RedactedError: "Photo attachment validation failed."); }
        // Feature 191: a picture too large for a Telegram photo arrives as "document" and goes out as a PNG file.
        var asDocument = string.Equals(media.Kind, "document", StringComparison.OrdinalIgnoreCase);
        var maximumBytes = asDocument ? MaximumDocumentBytes : MaximumPhotoBytes;
        if (bytes.Length == 0 || bytes.Length > maximumBytes || !string.Equals(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), media.Sha256, StringComparison.OrdinalIgnoreCase))
            return new(false, ErrorCode: "InvalidMedia", RedactedError: "Photo attachment validation failed.");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId.ToString(CultureInfo.InvariantCulture)), "chat_id");
        form.Add(new StringContent(caption), "caption");
        if (!settings.IsBale && !string.IsNullOrWhiteSpace(parseMode)) form.Add(new StringContent(parseMode), "parse_mode");
        if (Markup(actions) is { } markup) form.Add(new StringContent(JsonSerializer.Serialize(markup)), "reply_markup");
        var photo = new ByteArrayContent(bytes); photo.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        form.Add(photo, asDocument ? "document" : "photo", media.FileName);
        return await SendOperationAsync<TelegramMessageResult>(asDocument ? "sendDocument" : "sendPhoto", form, response => response?.MessageId?.ToString(CultureInfo.InvariantCulture), cancellationToken);
    }

    public Task<TelegramGatewayOperationResult> SendChatActionAsync(long chatId, string action, CancellationToken cancellationToken) =>
        PostOperationAsync<TelegramMessageResult>("sendChatAction", new { chat_id = chatId, action }, _ => null, cancellationToken);

    public Task<TelegramGatewayOperationResult> AnswerCallbackQueryAsync(string callbackQueryId, CancellationToken cancellationToken) =>
        PostOperationAsync<TelegramMessageResult>("answerCallbackQuery", new { callback_query_id = callbackQueryId }, _ => null, cancellationToken);

    public async Task<TelegramGatewayMembershipResult> GetChatMemberAsync(long userId, string channelId, CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(new { chat_id = channelId, user_id = userId });
        using var client = CreateClient();
        using var response = await client.PostAsync("getChatMember", content, cancellationToken);
        var envelope = await response.Content.ReadFromJsonAsync<TelegramEnvelope<TelegramChatMember>>(cancellationToken: cancellationToken);
        return response.IsSuccessStatusCode && envelope?.Ok == true && envelope.Result is { } member
            ? new TelegramGatewayMembershipResult(true, member.Status, member.IsMember)
            : new TelegramGatewayMembershipResult(false, ErrorCode: "TelegramError", RedactedError: "Telegram membership operation failed.");
    }

    private async Task<TelegramGatewayOperationResult> PostOperationAsync<TResult>(string method, object payload, Func<TResult?, string?> id, CancellationToken cancellationToken)
    {
        using var content = JsonContent.Create(payload);
        return await SendOperationAsync(method, content, id, cancellationToken);
    }

    private async Task<TelegramGatewayOperationResult> SendOperationAsync<TResult>(string method, HttpContent content, Func<TResult?, string?> id, CancellationToken cancellationToken)
    {
        try
        {
            using var client = CreateClient();
            using var response = await client.PostAsync(method, content, cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
                return new(false, ErrorCode: "RateLimited", RedactedError: "Telegram operation was rate limited.",
                    RetryAfter: response.Headers.RetryAfter?.Delta ?? await RetryAfterFromBodyAsync(response, cancellationToken));
            if (response.StatusCode is System.Net.HttpStatusCode.RequestTimeout or System.Net.HttpStatusCode.GatewayTimeout)
                return new(false, ErrorCode: "Timeout", RedactedError: "Telegram operation timed out.");
            if ((int)response.StatusCode >= 500)
                return new(false, ErrorCode: "GatewayUnavailable", RedactedError: "Telegram operation is temporarily unavailable.");
            if (!response.IsSuccessStatusCode)
                return new(false, ErrorCode: "TelegramError", RedactedError: "Telegram permanently rejected the operation.");

            var envelope = await response.Content.ReadFromJsonAsync<TelegramEnvelope<TResult>>(cancellationToken: cancellationToken);
            return envelope?.Ok == true
                ? new(true, envelope.Result is null ? null : id(envelope.Result))
                : new(false, ErrorCode: "TelegramError", RedactedError: "Telegram permanently rejected the operation.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(false, ErrorCode: "Timeout", RedactedError: "Telegram operation timed out.");
        }
        catch (HttpRequestException)
        {
            return new(false, ErrorCode: "GatewayUnavailable", RedactedError: "Telegram operation is temporarily unavailable.");
        }
        catch (JsonException)
        {
            return new(false, ErrorCode: "GatewayUnavailable", RedactedError: "Telegram returned an unreadable response.");
        }
    }

    /// <summary>Telegram puts the wait of a 429 in <c>parameters.retry_after</c> (seconds).</summary>
    private static async Task<TimeSpan?> RetryAfterFromBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return document.RootElement.TryGetProperty("parameters", out var parameters)
                   && parameters.TryGetProperty("retry_after", out var seconds) && seconds.TryGetInt32(out var value) && value > 0
                ? TimeSpan.FromSeconds(value)
                : null;
        }
        catch (Exception exception) when (exception is JsonException or HttpRequestException)
        {
            return null;
        }
    }

    /// <summary>Telegram's own error text (at most 200 characters); the request URL with the token is never included.</summary>
    private static async Task<string> ErrorDescriptionAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var text = document.RootElement.TryGetProperty("description", out var description) ? description.GetString() : null;
            return string.IsNullOrWhiteSpace(text) ? "no description" : text.Length > 200 ? text[..200] : text;
        }
        catch (JsonException)
        {
            return "no description";
        }
    }

    private HttpClient CreateClient(int? timeoutSeconds = null)
    {
        // Request URLs carry the token: the named client's request logging is off for both messengers.
        var client = factory.CreateClient(settings.IsBale ? "TelegramGateway.Bale" : "TelegramGateway.Telegram");
        client.BaseAddress = new Uri($"{settings.BotApiBaseUrl}bot{botToken}/", UriKind.Absolute);
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds ?? settings.RequestTimeoutSeconds, 5, 180));
        return client;
    }

    private static object? Markup(IReadOnlyList<TelegramAssistantAction>? actions) => actions is { Count: > 0 }
        ? new { inline_keyboard = actions.Select(action => new[] { new { text = action.Text, callback_data = action.CallbackData } }).ToArray() }
        : null;

    private Dictionary<string, object> SendMessagePayload(long chatId, string text, string? parseMode, IReadOnlyList<TelegramAssistantAction>? actions)
    {
        var payload = new Dictionary<string, object>
        {
            ["chat_id"] = chatId,
            ["text"] = text
        };

        // Feature 202: Bale has neither parse_mode nor link-preview switches; its text is always Bale Markdown.
        if (!settings.IsBale) payload["disable_web_page_preview"] = true;
        if (!settings.IsBale && !string.IsNullOrWhiteSpace(parseMode)) payload["parse_mode"] = parseMode;
        if (Markup(actions) is { } markup) payload["reply_markup"] = markup;
        return payload;
    }

    private sealed record TelegramEnvelope<T>([property: JsonPropertyName("ok")] bool Ok, [property: JsonPropertyName("result")] T? Result);
    private sealed record TelegramMessageResult([property: JsonPropertyName("message_id")] long? MessageId);
    private sealed record TelegramChatMember([property: JsonPropertyName("status")] string Status, [property: JsonPropertyName("is_member")] bool? IsMember);
}

public sealed record TelegramGatewayUpdate(
    [property: JsonPropertyName("update_id")] long UpdateId,
    [property: JsonPropertyName("message")] TelegramGatewayMessage? Message = null,
    [property: JsonPropertyName("callback_query")] TelegramGatewayCallbackQuery? CallbackQuery = null,
    [property: JsonPropertyName("channel_post")] TelegramGatewayMessage? ChannelPost = null,
    [property: JsonPropertyName("edited_channel_post")] TelegramGatewayMessage? EditedChannelPost = null,
    [property: JsonPropertyName("business_connection")] TelegramBusinessConnection? BusinessConnection = null,
    [property: JsonPropertyName("business_message")] TelegramGatewayMessage? BusinessMessage = null,
    [property: JsonPropertyName("edited_business_message")] TelegramGatewayMessage? EditedBusinessMessage = null,
    [property: JsonPropertyName("deleted_business_messages")] TelegramBusinessMessagesDeleted? DeletedBusinessMessages = null);

public sealed record TelegramGatewayMessage(
    [property: JsonPropertyName("message_id")] long MessageId,
    [property: JsonPropertyName("message_thread_id")] int? MessageThreadId,
    [property: JsonPropertyName("from")] TelegramGatewayUser? From,
    [property: JsonPropertyName("chat")] TelegramGatewayChat? Chat,
    [property: JsonPropertyName("date")] long Date,
    [property: JsonPropertyName("text")] string? Text,
    [property: JsonPropertyName("caption")] string? Caption = null,
    [property: JsonPropertyName("business_connection_id")] string? BusinessConnectionId = null,
    [property: JsonPropertyName("sender_business_bot")] TelegramGatewayUser? SenderBusinessBot = null);

public sealed record TelegramGatewayUser(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("username")] string? Username,
    [property: JsonPropertyName("language_code")] string? LanguageCode,
    [property: JsonPropertyName("first_name")] string? FirstName = null,
    [property: JsonPropertyName("is_bot")] bool IsBot = false);

/// <summary>Feature 197: a Telegram Business account's connection to our bot.</summary>
public sealed record TelegramBusinessConnection(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("user")] TelegramGatewayUser? User,
    [property: JsonPropertyName("user_chat_id")] long UserChatId,
    [property: JsonPropertyName("is_enabled")] bool IsEnabled,
    [property: JsonPropertyName("rights")] TelegramBusinessBotRights? Rights = null,
    [property: JsonPropertyName("can_reply")] bool? LegacyCanReply = null)
{
    /// <summary>Bot API 9 moved <c>can_reply</c> into <c>rights</c>; both shapes are read.</summary>
    public bool CanReply => Rights?.CanReply ?? LegacyCanReply ?? false;

    /// <summary>Which rule a connection fails, for the log; null when it may be answered for this owner.</summary>
    public string? RefusalFor(long ownerTelegramUserId)
    {
        if (!IsEnabled) return "connection_disabled";
        if (User?.Id != ownerTelegramUserId) return $"owner_mismatch (connection owner {User?.Id.ToString(CultureInfo.InvariantCulture) ?? "unknown"})";
        if (!CanReply) return Rights is null && LegacyCanReply is null ? "no_rights_object" : "reply_right_missing";
        return null;
    }
}

public sealed record TelegramBusinessBotRights([property: JsonPropertyName("can_reply")] bool? CanReply);

public sealed record TelegramBusinessMessagesDeleted(
    [property: JsonPropertyName("business_connection_id")] string BusinessConnectionId,
    [property: JsonPropertyName("chat")] TelegramGatewayChat? Chat,
    [property: JsonPropertyName("message_ids")] IReadOnlyList<long>? MessageIds);

/// <param name="Transient">True when Telegram could not be asked now (network, 429, 5xx); try again later.</param>
/// <param name="Error">Why Telegram refused, e.g. <c>http_400: Bad Request: business connection not found</c>; never holds the token.</param>
public sealed record TelegramBusinessConnectionResult(TelegramBusinessConnection? Connection, bool Transient, string? Error = null);

public sealed record TelegramGatewayChat(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("type")] string? Type);

public sealed record TelegramGatewayCallbackQuery(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("from")] TelegramGatewayUser? From,
    [property: JsonPropertyName("message")] TelegramGatewayMessage? Message,
    [property: JsonPropertyName("data")] string? Data);
