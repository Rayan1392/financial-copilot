using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Domain.Identity.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.TelegramGateway;

public sealed class TelegramGatewayPollingWorker(
    TelegramApiClient telegram,
    PrimaryApiClient primaryApi,
    GatewayIdempotencyStore idempotency,
    IOptions<TelegramGatewaySettings> options,
    ILogger<TelegramGatewayPollingWorker> logger) : BackgroundService
{
    private readonly TelegramGatewaySettings settings = options.Value;

    private string CorrelationPrefix => FinancialCopilot.Domain.Identity.Telegram.MessengerPlatforms.Key(settings.MessengerPlatform);
    private long offset;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.Enabled)
        {
            logger.LogInformation("Telegram Gateway polling is disabled.");
            return;
        }

        offset = await LoadOffsetAsync(stoppingToken);
        if (settings.DeleteWebhookOnStart) await telegram.DeleteWebhookAsync(stoppingToken);
        if (settings.RegisterCommandsOnStart) await RegisterCommandsAsync(stoppingToken);
        logger.LogInformation("Telegram Gateway polling started with persisted offset {Offset}.", offset);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var updates = await telegram.GetUpdatesAsync(offset, stoppingToken);
                
                var completed = await ProcessUpdatesAsync(updates, stoppingToken);
                if (!completed)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                else if (updates.Count == 0)
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(Math.Clamp(settings.PollIntervalSeconds, 0, 30)),
                        stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(
                    "Telegram Gateway polling cycle failed ({ExceptionType}); retrying with the persisted offset.",
                    exception.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    /// <summary>
    /// Feature 183: registers the command menu once per start. The menu is a convenience, so a failure is logged and
    /// polling goes on; the next start registers it again.
    /// </summary>
    internal async Task<bool> RegisterCommandsAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await telegram.SetMyCommandsAsync(TelegramBotCommandMenu.Commands, cancellationToken);
            if (result.Succeeded)
            {
                logger.LogInformation(
                    "Telegram bot command menu registered with {CommandCount} commands.", TelegramBotCommandMenu.Commands.Count);
                return true;
            }

            logger.LogWarning("Telegram bot command menu was not registered ({ErrorCode}).", result.ErrorCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                "Telegram bot command menu was not registered ({ExceptionType}).", exception.GetType().Name);
        }

        return false;
    }

    internal async Task<bool> ProcessUpdatesAsync(
        IReadOnlyList<TelegramGatewayUpdate> updates,
        CancellationToken cancellationToken)
    {
        foreach (var update in updates.OrderBy(item => item.UpdateId))
        {
            if (await ProcessUpdateAsync(update, cancellationToken) == UpdateCompletion.Retry)
            {
                return false;
            }

            offset = Math.Max(offset, update.UpdateId + 1);
            await SaveOffsetAsync(offset, cancellationToken);
        }

        return true;
    }

    internal async Task<UpdateCompletion> ProcessUpdateAsync(
        TelegramGatewayUpdate update,
        CancellationToken cancellationToken)
    {
        if (update.EditedChannelPost is not null)
        {
            LogUnsupported(update.UpdateId, "edited channel posts are ignored");
            return UpdateCompletion.Complete;
        }

        if (update.ChannelPost is not null && settings.IsBale)
        {
            // Feature 202: channel posts feed Noavaran monthly reports from Telegram only.
            LogUnsupported(update.UpdateId, "channel posts are ignored on Bale");
            return UpdateCompletion.Complete;
        }

        if (update.ChannelPost is { Chat: { } channel } channelPost)
        {
            if (!string.Equals(channel.Type, "channel", StringComparison.OrdinalIgnoreCase) ||
                channel.Id == 0 || channelPost.MessageId <= 0)
            {
                LogUnsupported(update.UpdateId, "invalid channel post identity");
                return UpdateCompletion.Complete;
            }

            var source = string.IsNullOrWhiteSpace(channelPost.Text) ? channelPost.Caption : channelPost.Text;
            if (string.IsNullOrWhiteSpace(source))
            {
                LogUnsupported(update.UpdateId, "channel post text and caption are missing");
                return UpdateCompletion.Complete;
            }

            TelegramAssistantResult? result;
            try
            {
                result = await primaryApi.HandleUpdateAsync(
                    new TelegramAssistantUpdateRequest(
                        update.UpdateId,
                        TelegramAssistantUpdateKind.ChannelPost,
                        0,
                        channel.Id,
                        channelPost.MessageThreadId,
                        channelPost.MessageId,
                        null,
                        null,
                        source.Trim(),
                        "fa-IR",
                        DateTimeOffset.FromUnixTimeSeconds(channelPost.Date),
                        $"telegram:channel:{channel.Id}:{channelPost.MessageId}",
                        channel.Type),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LogPrimaryTransient(update.UpdateId, "Timeout");
                return UpdateCompletion.Retry;
            }
            catch (HttpRequestException exception) when (IsTransientPrimaryFailure(exception.StatusCode))
            {
                LogPrimaryTransient(update.UpdateId, exception.StatusCode?.ToString() ?? "NetworkError");
                return UpdateCompletion.Retry;
            }
            catch (HttpRequestException exception)
            {
                logger.LogError("Primary API rejected channel post {TelegramUpdateId} with status {StatusCode}.", update.UpdateId, exception.StatusCode);
                return UpdateCompletion.Complete;
            }

            return result is null
                ? UpdateCompletion.Retry
                : await SendMessagesAsync(channel.Id, update.UpdateId, result.Messages, cancellationToken);
        }

        if (update.Message is { From: { } from, Chat: { } chat } message)
        {
            if (string.IsNullOrWhiteSpace(message.Text))
            {
                LogUnsupported(update.UpdateId, "message text is missing");
                return UpdateCompletion.Complete;
            }

            if (TryGetLinkStartParameter(message.Text, chat.Type, out var startParameter))
            {
                var outcome = await primaryApi.ConfirmLinkAsync(
                    new TelegramLinkConfirmRequest(
                        startParameter,
                        from.Id,
                        chat.Id,
                        from.Username,
                        update.UpdateId),
                    cancellationToken);
                if (outcome != TelegramLinkConfirmOutcome.Linked)
                {
                    logger.LogWarning(
                        "Telegram link confirmation for update {TelegramUpdateId} ended with {Outcome}.",
                        update.UpdateId,
                        outcome);
                }
                await telegram.SendMessageAsync(chat.Id, Localize(LinkOutcomeText(outcome)), null, null, cancellationToken);
                return UpdateCompletion.Complete;
            }

            if (IsUnlinkCommand(message.Text))
            {
                var text = !string.Equals(chat.Type, "private", StringComparison.OrdinalIgnoreCase)
                    ? "این دستور فقط در گفت‌وگوی خصوصی با ربات کار می‌کند."
                    : await primaryApi.UnlinkFromTelegramAsync(
                        new TelegramUnlinkRequest(from.Id, update.UpdateId),
                        cancellationToken)
                        ? "اتصال این حساب تلگرام به ساپیو قطع شد. برای اتصال دوباره، در سایت به صفحهٔ «اتصال حساب تلگرام» بروید و یک پیوند تازه بسازید."
                        : LinkOutcomeText(TelegramLinkConfirmOutcome.Unavailable);
                await telegram.SendMessageAsync(chat.Id, Localize(text), null, null, cancellationToken);
                return UpdateCompletion.Complete;
            }

            await telegram.SendChatActionAsync(chat.Id, "typing", cancellationToken);
            TelegramAssistantResult? result;
            try
            {
                result = await primaryApi.HandleUpdateAsync(
                    new TelegramAssistantUpdateRequest(
                        update.UpdateId,
                        TelegramAssistantUpdateKind.Message,
                        from.Id,
                        chat.Id,
                        message.MessageThreadId,
                        message.MessageId,
                        null,
                        null,
                        message.Text.Trim(),
                        from.LanguageCode ?? "fa-IR",
                        DateTimeOffset.FromUnixTimeSeconds(message.Date),
                        $"{CorrelationPrefix}:{update.UpdateId}"),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LogPrimaryTransient(update.UpdateId, "Timeout");
                return UpdateCompletion.Retry;
            }
            catch (HttpRequestException exception) when (IsAuthenticationFailure(exception.StatusCode))
            {
                LogPrimaryAuthenticationFailure(update.UpdateId, exception.StatusCode!.Value, callback: false);
                await SendAuthenticationFailureAsync(chat.Id, update.UpdateId, cancellationToken);
                return UpdateCompletion.Complete;
            }
            catch (HttpRequestException exception) when (IsTransientPrimaryFailure(exception.StatusCode))
            {
                LogPrimaryTransient(update.UpdateId, exception.StatusCode?.ToString() ?? "NetworkError");
                return UpdateCompletion.Retry;
            }
            catch (HttpRequestException exception)
            {
                logger.LogError(
                    "Primary API permanently rejected Telegram update {TelegramUpdateId} with status {StatusCode}.",
                    update.UpdateId,
                    exception.StatusCode is null ? "Unknown" : ((int)exception.StatusCode.Value).ToString());
                await SendAuthenticationFailureAsync(chat.Id, update.UpdateId, cancellationToken);
                return UpdateCompletion.Complete;
            }

            if (result is null)
            {
                LogPrimaryTransient(update.UpdateId, "EmptyResponse");
                return UpdateCompletion.Retry;
            }

            return await SendMessagesAsync(chat.Id, update.UpdateId, result.Messages, cancellationToken);
        }

        if (update.CallbackQuery is { } callback &&
            callback.From is { } callbackFrom &&
            callback.Message?.Chat is { } callbackChat)
        {
            // Change «sol-deep-analysis-web-search» (T13): an analysis offer button can run for up to about 90 s, so it
            // is answered before the primary call and the button stops spinning at once. Other callbacks are unchanged.
            // Feature 183: an askable question button runs a full answer, so it is answered first too.
            var answeredFirst = FinancialCopilot.Application.AI.GroundedAnalysis.GroundedAnalysisOfferActions
                .IsOfferAction(callback.Data) || AskableQuestionCallbacks.IsQuestionAction(callback.Data) ||
                // Change «messenger-suggestion-buttons»: a suggestion button runs a full answer too.
                SuggestionCallbacks.IsSuggestionAction(callback.Data);
            if (answeredFirst)
                await telegram.AnswerCallbackQueryAsync(callback.Id, cancellationToken);
            await telegram.SendChatActionAsync(callbackChat.Id, "typing", cancellationToken);
            TelegramAssistantResult? result;
            try
            {
                result = await primaryApi.HandleUpdateAsync(
                    new TelegramAssistantUpdateRequest(
                        update.UpdateId,
                        TelegramAssistantUpdateKind.CallbackQuery,
                        callbackFrom.Id,
                        callbackChat.Id,
                        callback.Message!.MessageThreadId,
                        callback.Message.MessageId,
                        callback.Id,
                        callback.Data,
                        null,
                        callbackFrom.LanguageCode ?? "fa-IR",
                        DateTimeOffset.UtcNow,
                        $"{CorrelationPrefix}:{update.UpdateId}"),
                    cancellationToken);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                LogPrimaryTransient(update.UpdateId, "Timeout");
                return UpdateCompletion.Retry;
            }
            catch (HttpRequestException exception) when (IsAuthenticationFailure(exception.StatusCode))
            {
                LogPrimaryAuthenticationFailure(update.UpdateId, exception.StatusCode!.Value, callback: true);
                await SendAuthenticationFailureAsync(callbackChat.Id, update.UpdateId, cancellationToken);
                return UpdateCompletion.Complete;
            }
            catch (HttpRequestException exception) when (IsTransientPrimaryFailure(exception.StatusCode))
            {
                LogPrimaryTransient(update.UpdateId, exception.StatusCode?.ToString() ?? "NetworkError");
                return UpdateCompletion.Retry;
            }

            if (!answeredFirst)
                await telegram.AnswerCallbackQueryAsync(callback.Id, cancellationToken);
            return result is null
                ? UpdateCompletion.Retry
                : await SendMessagesAsync(callbackChat.Id, update.UpdateId, result.Messages, cancellationToken);
        }

        LogUnsupported(update.UpdateId, "unsupported or incomplete update shape");
        return UpdateCompletion.Complete;
    }

    internal async Task<UpdateCompletion> SendMessagesAsync(
        long chatId,
        long updateId,
        IReadOnlyList<TelegramAssistantRenderedMessage>? messages,
        CancellationToken cancellationToken)
    {
        foreach (var message in (messages ?? []).OrderBy(item => item.PartNumber))
        {
            var key = $"update:{updateId}:part:{message.PartNumber}";
            if (idempotency.TryGet(key, out _)) continue;

            var result = message.Media is not null
                ? await telegram.SendPhotoAsync(
                    chatId,
                    message.Text,
                    message.ParseMode,
                    message.Actions,
                    message.Media,
                    cancellationToken)
                : await telegram.SendMessageAsync(
                    chatId,
                    message.Text,
                    message.ParseMode,
                    message.Actions,
                    cancellationToken);

            if (result.Succeeded)
            {
                try
                {
                    await idempotency.SetAsync(key, result, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    logger.LogWarning(
                        "Telegram response part persistence failed for update {TelegramUpdateId}, part {PartNumber} ({ExceptionType}).",
                        updateId,
                        message.PartNumber,
                        exception.GetType().Name);
                    // Telegram already confirmed the send. Retrying here causes
                    // duplicate messages when the state file is temporarily unavailable.
                    idempotency.Remember(key, result);
                }

                continue;
            }

            if (IsTransientTelegramFailure(result.ErrorCode))
            {
                logger.LogWarning(
                    "Telegram response delivery is transiently incomplete for update {TelegramUpdateId}, part {PartNumber}, code {ErrorCode}.",
                    updateId,
                    message.PartNumber,
                    result.ErrorCode);
                return UpdateCompletion.Retry;
            }

            logger.LogWarning(
                "Telegram permanently rejected response delivery for update {TelegramUpdateId}, chat {TelegramChatId}, part {PartNumber}, code {ErrorCode}.",
                updateId,
                chatId,
                message.PartNumber,
                result.ErrorCode ?? "TelegramError");
            return UpdateCompletion.Complete;
        }

        return UpdateCompletion.Complete;
    }

    private async Task SendAuthenticationFailureAsync(
        long chatId,
        long updateId,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await telegram.SendMessageAsync(
                chatId,
                "در حال حاضر سرویس موقتاً در دسترس نیست. لطفاً بعداً دوباره تلاش کنید.",
                null,
                null,
                cancellationToken);
            if (!result.Succeeded)
            {
                logger.LogWarning(
                    "Telegram authentication-failure notice was not delivered for update {TelegramUpdateId}, chat {TelegramChatId}, code {ErrorCode}.",
                    updateId,
                    chatId,
                    result.ErrorCode ?? "TelegramError");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(
                "Telegram authentication-failure notice failed for update {TelegramUpdateId}, chat {TelegramChatId} ({ExceptionType}).",
                updateId,
                chatId,
                exception.GetType().Name);
        }
    }

    /// <summary>Feature 202: the gateway's own fixed texts name the messenger; Bale calls a bot «بازو».</summary>
    private string Localize(string text) =>
        settings.IsBale ? text.Replace("تلگرام", "بله", StringComparison.Ordinal).Replace("ربات", "بازو", StringComparison.Ordinal) : text;

    private static string LinkOutcomeText(TelegramLinkConfirmOutcome outcome) => outcome switch
    {
        TelegramLinkConfirmOutcome.Linked => "حساب تلگرام شما با موفقیت متصل شد.",
        TelegramLinkConfirmOutcome.Conflict =>
            "این حساب تلگرام از قبل به حساب دیگری در ساپیو متصل است. برای اتصال به حساب فعلی، ابتدا دستور /unlink را همین‌جا بفرستید، سپس در سایت به صفحهٔ «اتصال حساب تلگرام» بروید و یک پیوند تازه بسازید.",
        TelegramLinkConfirmOutcome.InvalidOrExpired =>
            "این پیوند اتصال منقضی شده یا قبلاً استفاده شده است. در سایت به صفحهٔ «اتصال حساب تلگرام» بروید و یک پیوند تازه بسازید.",
        _ => "اتصال حساب تلگرام در حال حاضر ممکن نشد. لطفاً چند دقیقه دیگر دوباره تلاش کنید."
    };

    /// <summary>
    /// Telegram: <c>/start link_&lt;token&gt;</c> from the deep link. Feature 202, Bale: the start payload is not
    /// documented, so the user may also send <c>/start CODE</c> or just the code in the private chat; the API checks it.
    /// </summary>
    internal bool TryGetLinkStartParameter(string text, string? chatType, out string startParameter)
    {
        startParameter = string.Empty;
        var value = text.Trim();
        if (value.StartsWith("/start link_", StringComparison.Ordinal))
        {
            startParameter = value["/start ".Length..];
            return true;
        }

        if (!settings.IsBale || !string.Equals(chatType, "private", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (value.StartsWith("/start ", StringComparison.Ordinal))
        {
            value = value["/start ".Length..].Trim();
        }

        if (!BaleLinkCode.TryNormalize(value, out var code))
        {
            return false;
        }

        startParameter = $"link_{code}";
        return true;
    }

    /// <summary>Accepts "/unlink" and Telegram's group form "/unlink@BotName".</summary>
    private static bool IsUnlinkCommand(string text)
    {
        var command = text.Trim();
        return command == "/unlink" || command.StartsWith("/unlink@", StringComparison.Ordinal);
    }

    private static bool IsAuthenticationFailure(System.Net.HttpStatusCode? statusCode) =>
        statusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden;

    private static bool IsTransientPrimaryFailure(System.Net.HttpStatusCode? statusCode) =>
        statusCode is null or System.Net.HttpStatusCode.TooManyRequests || (int)statusCode.Value >= 500;

    private static bool IsTransientTelegramFailure(string? errorCode) =>
        errorCode is "RateLimited" or "Timeout" or "GatewayUnavailable";

    private void LogUnsupported(long updateId, string reason) =>
        logger.LogWarning("Telegram update {TelegramUpdateId} was skipped: {Reason}.", updateId, reason);

    private void LogPrimaryTransient(long updateId, string failure) =>
        logger.LogWarning(
            "Primary API handling is transiently incomplete for Telegram update {TelegramUpdateId}: {Failure}.",
            updateId,
            failure);

    private void LogPrimaryAuthenticationFailure(
        long updateId,
        System.Net.HttpStatusCode statusCode,
        bool callback) =>
        logger.LogError(
            "Primary API rejected Telegram {UpdateKind} {TelegramUpdateId} with service authentication status {StatusCode}.",
            callback ? "callback update" : "update",
            updateId,
            (int)statusCode);

    private async Task<long> LoadOffsetAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(settings.OffsetFilePath)) return 0;
        var text = await File.ReadAllTextAsync(settings.OffsetFilePath, cancellationToken);
        return long.TryParse(text, out var value) && value >= 0 ? value : 0;
    }

    private async Task SaveOffsetAsync(long value, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(settings.OffsetFilePath));
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(settings.OffsetFilePath, value.ToString(), cancellationToken);
    }
}

internal enum UpdateCompletion
{
    Complete,
    Retry
}
