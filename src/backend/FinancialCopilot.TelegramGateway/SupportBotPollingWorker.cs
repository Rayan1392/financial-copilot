using System.Net;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.TelegramGateway;

/// <summary>The support bot's Telegram calls (Feature 197); a seam for tests.</summary>
public interface ISupportBotTelegram
{
    Task<IReadOnlyList<TelegramGatewayUpdate>> GetUpdatesAsync(long offset, CancellationToken cancellationToken);
    Task DeleteWebhookAsync(CancellationToken cancellationToken);
    Task<TelegramBusinessConnectionResult> GetBusinessConnectionAsync(string businessConnectionId, CancellationToken cancellationToken);
    Task<TelegramGatewayOperationResult> SendAsync(string businessConnectionId, long chatId, TelegramSupportReply reply, CancellationToken cancellationToken);
    Task TypingAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken);
}

/// <summary>The primary API's support endpoint (Feature 197); a seam for tests.</summary>
public interface ISupportBotPrimaryApi
{
    Task<TelegramSupportMessageResult?> HandleAsync(TelegramSupportMessageRequest request, CancellationToken cancellationToken);
}

internal sealed class SupportBotTelegram(TelegramApiClient telegram) : ISupportBotTelegram
{
    public Task<IReadOnlyList<TelegramGatewayUpdate>> GetUpdatesAsync(long offset, CancellationToken cancellationToken) =>
        telegram.GetUpdatesAsync(offset, TelegramApiClient.BusinessAllowedUpdates, cancellationToken);

    public Task DeleteWebhookAsync(CancellationToken cancellationToken) => telegram.DeleteWebhookAsync(cancellationToken);

    public Task<TelegramBusinessConnectionResult> GetBusinessConnectionAsync(string businessConnectionId, CancellationToken cancellationToken) =>
        telegram.GetBusinessConnectionAsync(businessConnectionId, cancellationToken);

    public Task<TelegramGatewayOperationResult> SendAsync(string businessConnectionId, long chatId, TelegramSupportReply reply, CancellationToken cancellationToken) =>
        telegram.SendBusinessMessageAsync(businessConnectionId, chatId, reply.Text, reply.ParseMode, cancellationToken);

    public Task TypingAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken) =>
        telegram.SendBusinessChatActionAsync(businessConnectionId, chatId, "typing", cancellationToken);
}

internal sealed class SupportBotPrimaryApi(PrimaryApiClient primaryApi) : ISupportBotPrimaryApi
{
    public Task<TelegramSupportMessageResult?> HandleAsync(TelegramSupportMessageRequest request, CancellationToken cancellationToken) =>
        primaryApi.HandleSupportMessageAsync(request, cancellationToken);
}

/// <summary>
/// Feature 197: long-polls the support bot's Telegram Business updates and acts as the Telegram adapter of the shared help
/// assistant. It checks the connection belongs to the official support account, classifies each message (customer,
/// human agent, our bot), joins a customer's consecutive texts from one batch, asks the primary API and sends the answer
/// in the same chat through the business connection. The offset advances only past finished updates; sends are
/// idempotent per update and part. Nothing runs while <see cref="TelegramSupportSettings.Enabled"/> is false, and the
/// main bot's worker is untouched.
/// </summary>
public sealed class SupportBotPollingWorker(
    ISupportBotTelegram telegram,
    ISupportBotPrimaryApi primaryApi,
    TelegramSupportSettings settings,
    GatewayIdempotencyStore idempotency,
    TimeProvider time,
    ILogger<SupportBotPollingWorker> logger) : BackgroundService
{
    private static readonly TimeSpan MaximumRateLimitWait = TimeSpan.FromSeconds(30);
    private readonly Dictionary<string, (TelegramBusinessConnection Connection, DateTimeOffset ReadAt)> connections = new(StringComparer.Ordinal);
    private readonly Dictionary<long, int> attempts = [];
    private long offset;

    internal long Offset => offset;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
        {
            logger.LogInformation("Telegram support bot polling is disabled.");
            return;
        }

        offset = await LoadOffsetAsync(stoppingToken);
        await telegram.DeleteWebhookAsync(stoppingToken);
        logger.LogInformation("Telegram support bot polling started with persisted offset {Offset}.", offset);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var updates = await telegram.GetUpdatesAsync(offset, stoppingToken);
                var delay = await ProcessBatchAsync(updates, stoppingToken);
                if (delay is { } wait)
                    await Task.Delay(wait, time, stoppingToken);
                else if (updates.Count == 0)
                    await Task.Delay(TimeSpan.FromSeconds(1), time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning("Telegram support bot polling cycle failed ({ExceptionType}); retrying with the persisted offset.",
                    exception.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), time, stoppingToken);
            }
        }
    }

    /// <summary>
    /// Processes one batch in update order. Returns null when every update finished, or how long to wait before the
    /// unfinished rest is fetched again.
    /// </summary>
    internal async Task<TimeSpan?> ProcessBatchAsync(IReadOnlyList<TelegramGatewayUpdate> updates, CancellationToken cancellationToken)
    {
        var ordered = updates.Where(update => update.UpdateId >= offset).OrderBy(update => update.UpdateId).ToArray();
        var completed = new HashSet<long>();
        foreach (var item in Plan(ordered))
        {
            var outcome = await ProcessItemAsync(item, cancellationToken);
            if (outcome.Completed || GiveUp(item))
            {
                foreach (var update in item.Updates)
                {
                    completed.Add(update.UpdateId);
                    attempts.Remove(update.UpdateId);
                }

                await AdvanceAsync(ordered, completed, cancellationToken);
                continue;
            }

            return outcome.Wait ?? TimeSpan.FromSeconds(5);
        }

        return null;
    }

    /// <summary>
    /// FR-15: a customer's text messages from one batch become one item (oldest first), answered once; everything else is
    /// its own item. Items run in the order of their first update.
    /// </summary>
    internal static IReadOnlyList<SupportWorkItem> Plan(IReadOnlyList<TelegramGatewayUpdate> ordered)
    {
        var items = new List<SupportWorkItem>();
        var open = new Dictionary<(string, long), SupportWorkItem>();
        foreach (var update in ordered)
        {
            if (update.BusinessMessage is { BusinessConnectionId: { } connection, Chat: { } chat, SenderBusinessBot: null } message &&
                !string.IsNullOrWhiteSpace(message.Text))
            {
                var key = (connection, chat.Id);
                if (open.TryGetValue(key, out var item) && item.From == message.From?.Id)
                {
                    item.Updates.Add(update);
                    continue;
                }

                item = new SupportWorkItem([update], message.From?.Id);
                open[key] = item;
                items.Add(item);
                continue;
            }

            if (update.BusinessMessage is { BusinessConnectionId: { } other, Chat: { } otherChat })
                open.Remove((other, otherChat.Id)); // a non-text or bot message ends the run, so order is kept
            items.Add(new SupportWorkItem([update], null));
        }

        return items;
    }

    private async Task<ItemOutcome> ProcessItemAsync(SupportWorkItem item, CancellationToken cancellationToken)
    {
        var first = item.Updates[0];
        if (first.BusinessConnection is { } connection)
        {
            Remember(connection);
            logger.LogInformation(
                "Telegram support business connection {BusinessConnectionId} {ConnectionState} (owner match {OwnerMatches}, can reply {CanReply}, refusal {RefusalReason}).",
                connection.Id, connection.IsEnabled ? "enabled" : "disabled", connection.User?.Id == settings.OwnerTelegramUserId,
                connection.CanReply, connection.RefusalFor(settings.OwnerTelegramUserId) ?? "none");
            return ItemOutcome.Done;
        }

        if (first.EditedBusinessMessage is not null)
        {
            logger.LogInformation("Telegram support update {TelegramUpdateId}: edited message ignored.", first.UpdateId);
            return ItemOutcome.Done;
        }

        if (first.DeletedBusinessMessages is not null)
        {
            logger.LogInformation("Telegram support update {TelegramUpdateId}: deleted messages ignored.", first.UpdateId);
            return ItemOutcome.Done;
        }

        if (first.BusinessMessage is not { BusinessConnectionId: { } connectionId, Chat: { } chat } message || chat.Id == 0)
        {
            logger.LogWarning("Telegram support update {TelegramUpdateId} was skipped: unsupported or incomplete shape.", first.UpdateId);
            return ItemOutcome.Done;
        }

        // Loop prevention: what our bot sent for the account comes back as a business message; never answer it.
        if (message.SenderBusinessBot is not null)
            return ItemOutcome.Done;

        var (check, refusal) = await CheckConnectionAsync(connectionId, cancellationToken);
        if (check == ConnectionCheck.Transient)
            return ItemOutcome.Later(TimeSpan.FromSeconds(5));
        if (check == ConnectionCheck.Refused)
        {
            logger.LogWarning(
                "Telegram support update {TelegramUpdateId} dropped: business connection {BusinessConnectionId} refused ({RefusalReason}).",
                first.UpdateId, connectionId, refusal);
            return ItemOutcome.Done;
        }

        var author = message.From?.Id == settings.OwnerTelegramUserId ? TelegramSupportAuthor.HumanAgent : TelegramSupportAuthor.Customer;
        var messages = item.Updates.Select(update => update.BusinessMessage!).ToArray();
        var text = JoinText(messages);
        if (author == TelegramSupportAuthor.Customer && text is not null)
            await TypingAsync(connectionId, chat.Id, cancellationToken);

        TelegramSupportMessageResult? result;
        try
        {
            result = await primaryApi.HandleAsync(
                new TelegramSupportMessageRequest(
                    first.UpdateId,
                    connectionId,
                    chat.Id,
                    messages.Select(item => item.MessageId).ToArray(),
                    author,
                    text,
                    text is null,
                    author == TelegramSupportAuthor.Customer ? DisplayName(message.From) : null,
                    DateTimeOffset.FromUnixTimeSeconds(messages[^1].Date),
                    $"telegram-support:{first.UpdateId}"),
                cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            LogTransient(first.UpdateId, "Timeout");
            return ItemOutcome.Later(null);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is null or HttpStatusCode.TooManyRequests || (int)exception.StatusCode >= 500)
        {
            LogTransient(first.UpdateId, exception.StatusCode?.ToString() ?? "NetworkError");
            return ItemOutcome.Later(null);
        }
        catch (HttpRequestException exception)
        {
            logger.LogError("Primary API rejected Telegram support update {TelegramUpdateId} with status {StatusCode}.",
                first.UpdateId, (int)exception.StatusCode!.Value);
            return ItemOutcome.Done;
        }

        if (result is null)
        {
            LogTransient(first.UpdateId, "EmptyResponse");
            return ItemOutcome.Later(null);
        }

        logger.LogInformation(
            "Telegram support update {TelegramUpdateId} ({SupportAuthor}) handled by the API: {SupportStatus}, {ReplyParts} reply part(s).",
            first.UpdateId, author, result.Status, result.Messages.Count);

        // Keyed by the answered message (the newest joined one), like the API's dedupe, so a re-planned batch never resends.
        return await SendAsync(connectionId, chat.Id, first.UpdateId, messages.Max(item => item.MessageId), result.Messages, cancellationToken);
    }

    private async Task<ItemOutcome> SendAsync(
        string connectionId, long chatId, long updateId, long sourceMessageId, IReadOnlyList<TelegramSupportReply> replies,
        CancellationToken cancellationToken)
    {
        foreach (var reply in replies.OrderBy(item => item.PartNumber))
        {
            var key = $"support:{connectionId}:{chatId}:{sourceMessageId}:part:{reply.PartNumber}";
            if (idempotency.TryGet(key, out _))
                continue;
            var sent = await telegram.SendAsync(connectionId, chatId, reply, cancellationToken);
            if (sent.Succeeded)
            {
                try
                {
                    await idempotency.SetAsync(key, sent, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning("Telegram support reply persistence failed for update {TelegramUpdateId} ({ExceptionType}).",
                        updateId, exception.GetType().Name);
                    idempotency.Remember(key, sent);
                }

                continue;
            }

            if (sent.ErrorCode == "RateLimited")
                return ItemOutcome.Later(Clamp(sent.RetryAfter ?? TimeSpan.FromSeconds(5)));
            if (sent.ErrorCode is "Timeout" or "GatewayUnavailable")
                return ItemOutcome.Later(null);

            // 400/403: the chat was paused in Telegram, the right to reply removed, or the text refused. Nothing to retry.
            logger.LogWarning("Telegram refused the support reply for update {TelegramUpdateId}, part {PartNumber} ({ErrorCode}).",
                updateId, reply.PartNumber, sent.ErrorCode ?? "TelegramError");
            return ItemOutcome.Done;
        }

        return ItemOutcome.Done;
    }

    private async Task<(ConnectionCheck Check, string? Refusal)> CheckConnectionAsync(string connectionId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (!connections.TryGetValue(connectionId, out var cached) || now - cached.ReadAt > TimeSpan.FromMinutes(settings.ConnectionCacheMinutes))
        {
            var read = await telegram.GetBusinessConnectionAsync(connectionId, cancellationToken);
            if (read.Connection is null)
                return read.Transient
                    ? (ConnectionCheck.Transient, null)
                    : (ConnectionCheck.Refused, $"getBusinessConnection failed: {read.Error ?? "unknown"}");
            Remember(read.Connection);
            cached = connections[connectionId];
        }

        var refusal = cached.Connection.RefusalFor(settings.OwnerTelegramUserId);
        return refusal is null ? (ConnectionCheck.Accepted, null) : (ConnectionCheck.Refused, refusal);
    }

    private void Remember(TelegramBusinessConnection connection)
    {
        if (connections.Count > 100)
            connections.Clear();
        connections[connection.Id] = (connection, time.GetUtcNow());
    }

    private async Task TypingAsync(string connectionId, long chatId, CancellationToken cancellationToken)
    {
        try
        {
            await telegram.TypingAsync(connectionId, chatId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogDebug("Telegram support typing action failed ({ExceptionType}).", exception.GetType().Name);
        }
    }

    /// <summary>Null when no message has text (a photo, voice, file or sticker): the API flags it for a human.</summary>
    private string? JoinText(IReadOnlyList<TelegramGatewayMessage> messages)
    {
        var texts = messages.Select(message => message.Text?.Trim()).Where(text => !string.IsNullOrEmpty(text)).ToArray();
        if (texts.Length == 0)
            return null;
        var joined = string.Join('\n', texts);
        return joined.Length <= settings.MaxJoinedTextLength ? joined : joined[^settings.MaxJoinedTextLength..];
    }

    private static string? DisplayName(TelegramGatewayUser? user)
    {
        if (user is null)
            return null;
        var name = user.FirstName?.Trim();
        return user.Username is { Length: > 0 } username
            ? string.IsNullOrEmpty(name) ? $"@{username}" : $"{name} (@{username})"
            : name;
    }

    private bool GiveUp(SupportWorkItem item)
    {
        var id = item.Updates[0].UpdateId;
        var count = attempts.GetValueOrDefault(id) + 1;
        attempts[id] = count;
        if (count < settings.MaxAttemptsPerUpdate)
            return false;
        logger.LogError("Telegram support update {TelegramUpdateId} given up after {Attempts} attempts; a human sees the chat.", id, count);
        return true;
    }

    private async Task AdvanceAsync(IReadOnlyList<TelegramGatewayUpdate> ordered, HashSet<long> completed, CancellationToken cancellationToken)
    {
        var next = offset;
        foreach (var update in ordered)
        {
            if (update.UpdateId < next)
                continue;
            if (!completed.Contains(update.UpdateId))
                break;
            next = update.UpdateId + 1;
        }

        if (next == offset)
            return;
        offset = next;
        var directory = Path.GetDirectoryName(Path.GetFullPath(settings.OffsetFilePath));
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(settings.OffsetFilePath,
            $"{BotId}:{offset.ToString(System.Globalization.CultureInfo.InvariantCulture)}", cancellationToken);
    }

    /// <summary>
    /// The offset is stored as <c>botId:offset</c>. Update ids belong to one bot: after the token is replaced by another
    /// bot's, an old (larger) offset would make Telegram return nothing, so a different or unknown bot starts from 0.
    /// </summary>
    private async Task<long> LoadOffsetAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(settings.OffsetFilePath))
            return 0;
        var (value, storedBot) = ParseOffset(await File.ReadAllTextAsync(settings.OffsetFilePath, cancellationToken), BotId);
        if (storedBot != BotId)
            logger.LogWarning("Telegram support offset belongs to bot {StoredBotId}, not {BotId}; starting from the oldest pending update.",
                storedBot ?? "unknown", BotId);
        return value;
    }

    /// <summary>Reads <c>botId:offset</c>; an offset of another or unknown bot (incl. the old plain number) counts as 0.</summary>
    internal static (long Offset, string? StoredBotId) ParseOffset(string text, string botId)
    {
        text = text.Trim();
        var separator = text.IndexOf(':');
        var storedBot = separator > 0 ? text[..separator] : null;
        var number = separator > 0 ? text[(separator + 1)..] : text;
        if (!long.TryParse(number, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value))
            return (0, storedBot);
        return (storedBot == botId ? value : 0, storedBot);
    }

    /// <summary>The numeric bot id is the part of the token before ':'; it is public (getMe returns it), the rest is not.</summary>
    private string BotId
    {
        get
        {
            var separator = settings.BotToken.IndexOf(':');
            return separator > 0 ? settings.BotToken[..separator] : "unknown";
        }
    }

    private static TimeSpan Clamp(TimeSpan wait) => wait > MaximumRateLimitWait ? MaximumRateLimitWait : wait;

    private void LogTransient(long updateId, string failure) =>
        logger.LogWarning("Primary API handling of Telegram support update {TelegramUpdateId} is transiently incomplete: {Failure}.",
            updateId, failure);

    private enum ConnectionCheck
    {
        Accepted,
        Refused,
        Transient
    }

    private readonly record struct ItemOutcome(bool Completed, TimeSpan? Wait)
    {
        public static ItemOutcome Done => new(true, null);
        public static ItemOutcome Later(TimeSpan? wait) => new(false, wait);
    }
}

/// <summary>One unit of work: a single update, or a customer's joined text messages from one batch.</summary>
internal sealed record SupportWorkItem(List<TelegramGatewayUpdate> Updates, long? From);
