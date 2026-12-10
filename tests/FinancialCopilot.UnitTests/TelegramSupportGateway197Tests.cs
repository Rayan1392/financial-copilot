using System.Net;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.TelegramGateway;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 197 gateway: the support bot's Telegram Business adapter (AC-1, AC-3, AC-6, AC-9; FR-11..FR-16).</summary>
public sealed class TelegramSupportGateway197Tests : IDisposable
{
    private const long Owner = 9001;
    private const string Connection = "conn-1";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "support-gw-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Customer_text_is_forwarded_and_the_answer_goes_back_through_the_same_connection_and_chat()
    {
        var harness = Harness();
        harness.Api.Reply(new TelegramSupportMessageResult(TelegramSupportStatuses.Answered,
            [new TelegramSupportReply(1, "به <a href=\"https://sapioai.ir/guide\">/guide</a> بروید.", "HTML")]));

        Assert.Null(await harness.Worker.ProcessBatchAsync([Customer(10, 42, 500, "راهنما کجاست؟")], CancellationToken.None));

        var request = Assert.Single(harness.Api.Requests);
        Assert.Equal(TelegramSupportAuthor.Customer, request.Author);
        Assert.Equal(Connection, request.BusinessConnectionId);
        Assert.Equal(42, request.ChatId);
        Assert.Equal([500L], request.MessageIds);
        Assert.Equal("Sara (@sara)", request.DisplayName);
        var sent = Assert.Single(harness.Telegram.Sent);
        Assert.Equal((Connection, 42L, "HTML"), (sent.Connection, sent.ChatId, sent.Reply.ParseMode));
        Assert.Equal([(Connection, 42L)], harness.Telegram.Typing);
        Assert.Equal(11, harness.Worker.Offset);
    }

    [Fact]
    public async Task Bot_own_messages_edits_and_deletions_never_reach_the_api()
    {
        var harness = Harness();
        var botEcho = Customer(10, 42, 501, "پاسخ خودکار") with
        {
            BusinessMessage = Customer(10, 42, 501, "پاسخ خودکار").BusinessMessage! with { SenderBusinessBot = new TelegramGatewayUser(77, "SapioAIBot", null, IsBot: true) }
        };
        var edited = new TelegramGatewayUpdate(11, EditedBusinessMessage: Customer(11, 42, 500, "ویرایش").BusinessMessage);
        var deleted = new TelegramGatewayUpdate(12, DeletedBusinessMessages: new TelegramBusinessMessagesDeleted(Connection, new TelegramGatewayChat(42, "private"), [500]));

        await harness.Worker.ProcessBatchAsync([botEcho, edited, deleted], CancellationToken.None);

        Assert.Empty(harness.Api.Requests);
        Assert.Empty(harness.Telegram.Sent);
        Assert.Equal(13, harness.Worker.Offset);
    }

    [Fact]
    public async Task Owner_message_is_a_human_agent_reply_and_gets_no_typing()
    {
        var harness = Harness();
        harness.Api.Reply(TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Paused));

        await harness.Worker.ProcessBatchAsync([Message(10, 42, 600, Owner, "سلام، همکار پشتیبانی هستم")], CancellationToken.None);

        Assert.Equal(TelegramSupportAuthor.HumanAgent, Assert.Single(harness.Api.Requests).Author);
        Assert.Empty(harness.Telegram.Typing);
        Assert.Empty(harness.Telegram.Sent);
    }

    [Fact]
    public async Task Foreign_or_disabled_connections_are_dropped()
    {
        var foreign = Harness(new TelegramBusinessConnection(Connection, new TelegramGatewayUser(1234, "someone", null), 1234, true,
            new TelegramBusinessBotRights(true)));
        await foreign.Worker.ProcessBatchAsync([Customer(10, 42, 500, "سلام")], CancellationToken.None);
        Assert.Empty(foreign.Api.Requests);
        Assert.Equal(11, foreign.Worker.Offset);

        var noReply = Harness(new TelegramBusinessConnection(Connection, new TelegramGatewayUser(Owner, "SapioAI_Support", null), Owner, true,
            new TelegramBusinessBotRights(false)));
        await noReply.Worker.ProcessBatchAsync([Customer(10, 42, 500, "سلام")], CancellationToken.None);
        Assert.Empty(noReply.Api.Requests);
    }

    [Fact]
    public void Offset_of_another_bot_is_not_reused_after_the_token_changes()
    {
        Assert.Equal((500L, "111"), SupportBotPollingWorker.ParseOffset("111:500\n", "111"));
        Assert.Equal((0L, "111"), SupportBotPollingWorker.ParseOffset("111:521626807", "222"));
        Assert.Equal((0L, null), SupportBotPollingWorker.ParseOffset("521626807", "222")); // the old plain format
        Assert.Equal((0L, "111"), SupportBotPollingWorker.ParseOffset("111:-5", "111"));
    }

    [Fact]
    public void Refusal_reason_names_the_rule_a_connection_fails()
    {
        var owner = new TelegramGatewayUser(Owner, "SapioAI_Support", null);
        Assert.Null(new TelegramBusinessConnection(Connection, owner, Owner, true, new TelegramBusinessBotRights(true)).RefusalFor(Owner));
        Assert.Null(new TelegramBusinessConnection(Connection, owner, Owner, true, LegacyCanReply: true).RefusalFor(Owner));
        Assert.Equal("connection_disabled",
            new TelegramBusinessConnection(Connection, owner, Owner, false, new TelegramBusinessBotRights(true)).RefusalFor(Owner));
        Assert.Equal("owner_mismatch (connection owner 1234)",
            new TelegramBusinessConnection(Connection, new TelegramGatewayUser(1234, "x", null), 1234, true, new TelegramBusinessBotRights(true))
                .RefusalFor(Owner));
        Assert.Equal("reply_right_missing",
            new TelegramBusinessConnection(Connection, owner, Owner, true, new TelegramBusinessBotRights(null)).RefusalFor(Owner));
        Assert.Equal("no_rights_object", new TelegramBusinessConnection(Connection, owner, Owner, true).RefusalFor(Owner));
    }

    [Fact]
    public async Task Consecutive_texts_of_one_chat_are_joined_but_other_chats_are_not()
    {
        var harness = Harness();
        harness.Api.Reply(TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Answered));
        harness.Api.Reply(TelegramSupportMessageResult.Silent(TelegramSupportStatuses.Answered));

        await harness.Worker.ProcessBatchAsync(
            [Customer(10, 42, 500, "سلام"), Customer(11, 77, 900, "سلام از علی"), Customer(12, 42, 501, "اشتراک چطور می‌خرم؟")],
            CancellationToken.None);

        Assert.Equal(2, harness.Api.Requests.Count);
        var sara = harness.Api.Requests[0];
        Assert.Equal("سلام\nاشتراک چطور می‌خرم؟", sara.Text);
        Assert.Equal([500L, 501L], sara.MessageIds);
        Assert.Equal("سلام از علی", harness.Api.Requests[1].Text);
        Assert.Equal(13, harness.Worker.Offset);
    }

    [Fact]
    public async Task Photo_without_text_is_forwarded_as_non_text()
    {
        var harness = Harness();
        harness.Api.Reply(TelegramSupportMessageResult.Silent(TelegramSupportStatuses.NeedsHuman));

        await harness.Worker.ProcessBatchAsync([Customer(10, 42, 500, null)], CancellationToken.None);

        var request = Assert.Single(harness.Api.Requests);
        Assert.True(request.HasNonText);
        Assert.Null(request.Text);
        Assert.Empty(harness.Telegram.Typing);
    }

    [Fact]
    public async Task Api_outage_keeps_the_offset_and_retries_a_bounded_number_of_times()
    {
        var harness = Harness();
        harness.Api.Fail(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable));
        harness.Api.Fail(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable));
        harness.Api.Fail(new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable));
        var update = Customer(10, 42, 500, "سلام");

        Assert.NotNull(await harness.Worker.ProcessBatchAsync([update], CancellationToken.None));
        Assert.Equal(0, harness.Worker.Offset);
        Assert.NotNull(await harness.Worker.ProcessBatchAsync([update], CancellationToken.None));
        Assert.Null(await harness.Worker.ProcessBatchAsync([update], CancellationToken.None)); // third attempt: given up

        Assert.Equal(11, harness.Worker.Offset);
        Assert.Empty(harness.Telegram.Sent);
    }

    [Fact]
    public async Task Redelivered_update_is_not_sent_twice_and_rate_limit_waits()
    {
        var harness = Harness();
        var reply = new TelegramSupportMessageResult(TelegramSupportStatuses.Answered, [new TelegramSupportReply(1, "پاسخ", "HTML")]);
        harness.Api.Reply(reply);
        harness.Api.Reply(reply with { Status = TelegramSupportStatuses.Duplicate });
        harness.Telegram.NextSend = new TelegramGatewayOperationResult(false, ErrorCode: "RateLimited", RetryAfter: TimeSpan.FromSeconds(7));
        var update = Customer(10, 42, 500, "سلام");

        Assert.Equal(TimeSpan.FromSeconds(7), await harness.Worker.ProcessBatchAsync([update], CancellationToken.None));
        Assert.Null(await harness.Worker.ProcessBatchAsync([update], CancellationToken.None));
        harness.Api.Reply(reply with { Status = TelegramSupportStatuses.Duplicate });
        Assert.Null(await harness.Worker.ProcessBatchAsync([update with { UpdateId = 10 }], CancellationToken.None)); // already past the offset

        Assert.Single(harness.Telegram.Sent);
    }

    [Fact]
    public void Settings_require_own_token_owner_and_paths_only_when_on()
    {
        var gateway = new TelegramGatewaySettings
        {
            BotToken = "main",
            PrimaryApiBaseUrl = "https://api.sapioai.ir/",
            PrimaryApiKey = "k",
            OffsetFilePath = "/state/offset.txt",
            IdempotencyFilePath = "/state/idempotency.json"
        };
        Assert.True(new TelegramSupportSettings().IsValidForStartup(gateway));
        var on = new TelegramSupportSettings
        {
            Enabled = true,
            BotToken = "support",
            OwnerTelegramUserId = Owner,
            OffsetFilePath = "/state/support/offset.txt",
            IdempotencyFilePath = "/state/support/idempotency.json"
        };
        Assert.True(on.IsValidForStartup(gateway));
        on.BotToken = "main";
        Assert.False(on.IsValidForStartup(gateway));
        on.BotToken = "support";
        on.OwnerTelegramUserId = 0;
        Assert.False(on.IsValidForStartup(gateway));
        on.OwnerTelegramUserId = Owner;
        on.OffsetFilePath = gateway.OffsetFilePath;
        Assert.False(on.IsValidForStartup(gateway));
    }

    [Fact]
    public async Task Telegram_client_sends_business_connection_id_and_reads_business_updates()
    {
        var handler = new RecordingHandler("""
            {"ok":true,"result":[{"update_id":5,"business_message":{"message_id":9,"business_connection_id":"conn-1",
            "from":{"id":42,"first_name":"Sara","username":"sara"},"chat":{"id":42,"type":"private"},"date":1765267200,"text":"سلام"}},
            {"update_id":6,"business_connection":{"id":"conn-1","user":{"id":9001,"first_name":"Sapio"},"user_chat_id":9001,"date":1,
            "is_enabled":true,"rights":{"can_reply":true}}}]}
            """);
        var client = new TelegramApiClient(new SingleClientFactory(handler), new TelegramGatewaySettings(), "support-token");

        var updates = await client.GetUpdatesAsync(0, TelegramApiClient.BusinessAllowedUpdates, CancellationToken.None);
        Assert.Contains("botsupport-token/getUpdates", handler.Requests[0].Uri);
        Assert.Contains("business_message", Uri.UnescapeDataString(handler.Requests[0].Uri));
        Assert.Equal("conn-1", updates[0].BusinessMessage!.BusinessConnectionId);
        Assert.Equal("Sara", updates[0].BusinessMessage!.From!.FirstName);
        Assert.True(updates[1].BusinessConnection!.CanReply);

        handler.Next = """{"ok":true,"result":{"message_id":1}}""";
        await client.SendBusinessMessageAsync("conn-1", 42, "پاسخ", "HTML", CancellationToken.None);
        using var body = JsonDocument.Parse(handler.Requests[^1].Body!);
        Assert.Equal("conn-1", body.RootElement.GetProperty("business_connection_id").GetString());
        Assert.Equal(42, body.RootElement.GetProperty("chat_id").GetInt64());
        Assert.Equal("HTML", body.RootElement.GetProperty("parse_mode").GetString());
    }

    [Fact]
    public void Main_bot_still_asks_only_for_its_own_updates()
    {
        Assert.Equal("[\"message\",\"callback_query\",\"channel_post\"]", Uri.UnescapeDataString(TelegramApiClient.MainAllowedUpdates));
        Assert.DoesNotContain("\"message\"", Uri.UnescapeDataString(TelegramApiClient.BusinessAllowedUpdates));
    }

    // ---- Helpers ----

    // ---- Change answer-on-resume: the API's send through the support bot (FR-5, FR-6, AC-4, AC-6) ----

    [Fact]
    public async Task Resume_send_goes_through_the_business_connection_once_per_key()
    {
        var (sender, telegram) = ReplySender();
        var request = new TelegramSupportSendRequest(Connection, 42, "پاسخ", "HTML", $"support:{Connection}:42:6:part:1");

        var first = await sender.SendAsync(request, CancellationToken.None);
        var again = await sender.SendAsync(request, CancellationToken.None);

        Assert.True(first.Succeeded);
        Assert.True(again.Succeeded);
        var sent = Assert.Single(telegram.Sent);
        Assert.Equal((Connection, 42L, "پاسخ", "HTML"), (sent.Connection, sent.ChatId, sent.Reply.Text, sent.Reply.ParseMode));
    }

    [Fact]
    public async Task Resume_send_shares_the_polling_key_so_an_answered_message_is_not_sent_again()
    {
        var store = new GatewayIdempotencyStore(Path.Combine(directory, "idempotency.json"), NullLogger.Instance, 100);
        await store.SetAsync(TelegramSupportReplyKeys.For(Connection, 42, 500, 1), new TelegramGatewayOperationResult(true, "1"), CancellationToken.None);
        var (sender, telegram) = ReplySender(store: store);

        var result = await sender.SendAsync(
            new TelegramSupportSendRequest(Connection, 42, "a", "HTML", TelegramSupportReplyKeys.For(Connection, 42, 500, 1)), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Empty(telegram.Sent);
    }

    [Fact]
    public async Task Resume_send_is_refused_when_support_is_off_the_connection_may_not_reply_or_the_key_is_foreign()
    {
        var (off, offTelegram) = ReplySender(enabled: false);
        var (noRight, noRightTelegram) = ReplySender(new TelegramBusinessConnection(
            Connection, new TelegramGatewayUser(Owner, "SapioAI_Support", null), Owner, true, new TelegramBusinessBotRights(false)));
        var (valid, validTelegram) = ReplySender();
        var key = $"support:{Connection}:42:6:part:1";

        Assert.Equal("SupportDisabled", (await off.SendAsync(new(Connection, 42, "a", "HTML", key), CancellationToken.None)).ErrorCode);
        Assert.Equal("ConnectionRefused", (await noRight.SendAsync(new(Connection, 42, "a", "HTML", key), CancellationToken.None)).ErrorCode);
        Assert.Equal("InvalidRequest", (await valid.SendAsync(new(Connection, 42, "a", "HTML", "chat:42:part:1"), CancellationToken.None)).ErrorCode);
        Assert.Equal("InvalidRequest", (await valid.SendAsync(new(Connection, 43, "a", "HTML", key), CancellationToken.None)).ErrorCode);
        Assert.Empty(offTelegram.Sent);
        Assert.Empty(noRightTelegram.Sent);
        Assert.Empty(validTelegram.Sent);
    }

    private (SupportReplySender Sender, FakeTelegram Telegram) ReplySender(
        TelegramBusinessConnection? connection = null, bool enabled = true, GatewayIdempotencyStore? store = null)
    {
        var settings = new TelegramSupportSettings
        {
            Enabled = enabled,
            BotToken = "support",
            OwnerTelegramUserId = Owner,
            OffsetFilePath = Path.Combine(directory, "offset.txt"),
            IdempotencyFilePath = Path.Combine(directory, "idempotency.json")
        };
        var telegram = new FakeTelegram(connection ?? new TelegramBusinessConnection(
            Connection, new TelegramGatewayUser(Owner, "SapioAI_Support", null), Owner, true, new TelegramBusinessBotRights(true)));
        var sender = new SupportReplySender(telegram, settings, new SupportConnectionGuard(telegram, settings, TimeProvider.System),
            store ?? new GatewayIdempotencyStore(Path.Combine(directory, "resume-idempotency.json"), NullLogger.Instance, 100),
            NullLogger<SupportReplySender>.Instance);
        return (sender, telegram);
    }

    private static TelegramGatewayUpdate Customer(long updateId, long chatId, long messageId, string? text) =>
        Message(updateId, chatId, messageId, chatId, text);

    private static TelegramGatewayUpdate Message(long updateId, long chatId, long messageId, long fromId, string? text) =>
        new(updateId, BusinessMessage: new TelegramGatewayMessage(
            messageId, null,
            fromId == Owner ? new TelegramGatewayUser(Owner, "SapioAI_Support", null, "Sapio") : new TelegramGatewayUser(fromId, "sara", "fa", "Sara"),
            new TelegramGatewayChat(chatId, "private"), 1765267200, text, BusinessConnectionId: Connection));

    private TestHarness Harness(TelegramBusinessConnection? connection = null)
    {
        var settings = new TelegramSupportSettings
        {
            Enabled = true,
            BotToken = "support",
            OwnerTelegramUserId = Owner,
            OffsetFilePath = Path.Combine(directory, "offset.txt"),
            IdempotencyFilePath = Path.Combine(directory, "idempotency.json")
        };
        var telegram = new FakeTelegram(connection ?? new TelegramBusinessConnection(
            Connection, new TelegramGatewayUser(Owner, "SapioAI_Support", null), Owner, true, new TelegramBusinessBotRights(true)));
        var api = new FakeApi();
        var worker = new SupportBotPollingWorker(telegram, api, settings,
            new GatewayIdempotencyStore(settings.IdempotencyFilePath, NullLogger.Instance, 100), TimeProvider.System,
            NullLogger<SupportBotPollingWorker>.Instance);
        return new TestHarness(worker, telegram, api);
    }

    private sealed record TestHarness(SupportBotPollingWorker Worker, FakeTelegram Telegram, FakeApi Api);

    private sealed class FakeTelegram(TelegramBusinessConnection connection) : ISupportBotTelegram
    {
        public List<(string Connection, long ChatId, TelegramSupportReply Reply)> Sent { get; } = [];
        public List<(string, long)> Typing { get; } = [];
        public TelegramGatewayOperationResult? NextSend { get; set; }

        public Task<IReadOnlyList<TelegramGatewayUpdate>> GetUpdatesAsync(long offset, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TelegramGatewayUpdate>>([]);

        public Task DeleteWebhookAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<TelegramBusinessConnectionResult> GetBusinessConnectionAsync(string businessConnectionId, CancellationToken cancellationToken) =>
            Task.FromResult(new TelegramBusinessConnectionResult(businessConnectionId == connection.Id ? connection : null, false));

        public Task<TelegramGatewayOperationResult> SendAsync(string businessConnectionId, long chatId, TelegramSupportReply reply, CancellationToken cancellationToken)
        {
            if (NextSend is { } next)
            {
                NextSend = null;
                return Task.FromResult(next);
            }

            Sent.Add((businessConnectionId, chatId, reply));
            return Task.FromResult(new TelegramGatewayOperationResult(true, "1"));
        }

        public Task TypingAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken)
        {
            Typing.Add((businessConnectionId, chatId));
            return Task.CompletedTask;
        }
    }

    private sealed class FakeApi : ISupportBotPrimaryApi
    {
        private readonly Queue<Func<TelegramSupportMessageResult>> script = new();
        public List<TelegramSupportMessageRequest> Requests { get; } = [];

        public void Reply(TelegramSupportMessageResult result) => script.Enqueue(() => result);
        public void Fail(Exception exception) => script.Enqueue(() => throw exception);

        public Task<TelegramSupportMessageResult?> HandleAsync(TelegramSupportMessageRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult<TelegramSupportMessageResult?>(script.Dequeue()());
        }
    }

    private sealed class RecordingHandler(string first) : HttpMessageHandler
    {
        public List<(string Uri, string? Body)> Requests { get; } = [];
        public string Next { get; set; } = first;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.ToString(), request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Next, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }
}
