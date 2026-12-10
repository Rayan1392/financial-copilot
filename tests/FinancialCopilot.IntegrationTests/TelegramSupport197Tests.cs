using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Telegram;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Domain.HelpAssistant;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 197 host: website helper off, Telegram support on; model, log and conversations in memory.</summary>
public class TelegramSupport197ApiFactory : HelpAssistant194ApiFactory
{
    public InMemorySupportConversations Conversations { get; } = new();
    public RecordingSupportSender Sender { get; } = new();
    protected override bool Enabled => false;
    protected virtual bool SupportEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("HelpAssistant:TelegramSupport:Enabled", SupportEnabled ? "true" : "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISupportConversationRepository>();
            services.AddSingleton<ISupportConversationRepository>(Conversations);
            services.RemoveAll<ITelegramSupportSender>();
            services.AddSingleton<ITelegramSupportSender>(Sender);
        });
    }
}

public sealed class TelegramSupport197OffApiFactory : TelegramSupport197ApiFactory
{
    protected override bool SupportEnabled => false;
}

/// <summary>Feature 197 endpoint: service-only access, the shared helper's answer, duplicate replay, switch (AC-2, AC-6, AC-11).</summary>
public sealed class TelegramSupport197EndpointTests(TelegramSupport197ApiFactory factory, TelegramSupport197OffApiFactory off)
    : IClassFixture<TelegramSupport197ApiFactory>, IClassFixture<TelegramSupport197OffApiFactory>
{
    private const string Route = "/api/v1/telegram/support/messages";
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Only_the_gateways_api_client_may_call_it()
    {
        using var anonymous = factory.CreateClient();
        using var response = await anonymous.PostAsJsonAsync(Route, Request(1_970_001, 11));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Customer_message_is_answered_by_the_shared_helper_once()
    {
        factory.Model.Next = """{"disposition":"Answered","answer":"به /guide بروید.","pagePaths":["/guide"]}""";
        using var gateway = Gateway(factory);
        var request = Request(1_970_002, 21);

        var first = await ReadAsync(await gateway.PostAsJsonAsync(Route, request, WebJson));
        var calls = factory.Model.Calls.Count;
        var replay = await ReadAsync(await gateway.PostAsJsonAsync(Route, request, WebJson));

        Assert.Equal(TelegramSupportStatuses.Answered, first.Status);
        var part = Assert.Single(first.Messages);
        Assert.Equal("HTML", part.ParseMode);
        Assert.Contains("https://sapioai.ir/guide", part.Text);
        Assert.Equal(TelegramSupportStatuses.Duplicate, replay.Status);
        Assert.Equal(part.Text, Assert.Single(replay.Messages).Text);
        Assert.Equal(calls, factory.Model.Calls.Count);
        Assert.Contains(factory.Log.Rows, row => row.Channel == HelpChannels.TelegramSupport && row.SourceMessageId == 21);
    }

    [Fact]
    public async Task Website_helper_stays_off_while_support_is_on()
    {
        using var web = factory.CreateClient();
        web.DefaultRequestHeaders.Authorization = new("Bearer", factory.CreateWebAppToken(includeTenant: true));

        using var response = await web.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = "سلام" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Switched_off_means_no_reply_and_no_model_call()
    {
        using var gateway = Gateway(off);

        var result = await ReadAsync(await gateway.PostAsJsonAsync(Route, Request(1_970_003, 31), WebJson));

        Assert.Equal(TelegramSupportStatuses.Disabled, result.Status);
        Assert.Empty(result.Messages);
        Assert.Empty(off.Model.Calls);
        Assert.Empty(off.Conversations.All);
    }

    /// <summary>Change answer-on-resume AC-1/AC-4 through the real wiring: the paused question is answered on resume, once.</summary>
    [Fact]
    public async Task Resume_answers_the_question_that_waited_during_the_pause()
    {
        factory.Model.Next = """{"disposition":"Answered","answer":"آپشن یعنی اختیار معامله؛ /options-guide را ببینید.","pagePaths":["/options-guide"]}""";
        using var gateway = Gateway(factory);
        var human = Request(1_970_010, 51) with { ChatId = 5151, Author = TelegramSupportAuthor.HumanAgent, Text = "سلام", DisplayName = null };
        var customer = Request(1_970_011, 52) with { ChatId = 5151, Text = "آپشن چیه" };

        await ReadAsync(await gateway.PostAsJsonAsync(Route, human, WebJson));
        var paused = await ReadAsync(await gateway.PostAsJsonAsync(Route, customer, WebJson));
        var id = factory.Conversations.All.Single(item => item.ChatId == 5151).Id;
        SupportResumeOutcome first, second;
        using (var scope = factory.Services.CreateScope())
        {
            var manage = scope.ServiceProvider.GetRequiredService<ManageSupportConversation>();
            first = await manage.ResumeAsync(id, CancellationToken.None);
            second = await manage.ResumeAsync(id, CancellationToken.None);
        }

        Assert.Equal(TelegramSupportStatuses.Paused, paused.Status);
        Assert.Equal(SupportResumeOutcome.Answered, first);
        Assert.Equal(SupportResumeOutcome.NothingWaiting, second);
        var sent = Assert.Single(factory.Sender.Sent, item => item.ChatId == 5151);
        Assert.Equal("support:conn-197:5151:52:part:1", sent.Key);
        Assert.Contains("https://sapioai.ir/options-guide", sent.Reply.Text);
    }

    private static HttpClient Gateway(TelegramSupport197ApiFactory host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        return client;
    }

    private static TelegramSupportMessageRequest Request(long updateId, long messageId) =>
        new(updateId, "conn-197", 4242, [messageId], TelegramSupportAuthor.Customer, "راهنما کجاست؟", false, "Sara",
            DateTimeOffset.UtcNow, $"telegram-support:{updateId}");

    private static async Task<TelegramSupportMessageResult> ReadAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<TelegramSupportMessageResult>(WebJson))!;
        }
    }
}

public sealed class RecordingSupportSender : ITelegramSupportSender
{
    private readonly object gate = new();
    private readonly List<(string Connection, long ChatId, TelegramSupportReply Reply, string Key)> sent = [];

    public IReadOnlyList<(string Connection, long ChatId, TelegramSupportReply Reply, string Key)> Sent
    {
        get
        {
            lock (gate) return sent.ToArray();
        }
    }

    public Task<TelegramGatewayOperationResult> SendSupportMessageAsync(
        string businessConnectionId, long chatId, TelegramSupportReply reply, string idempotencyKey, CancellationToken cancellationToken)
    {
        lock (gate) sent.Add((businessConnectionId, chatId, reply, idempotencyKey));
        return Task.FromResult(new TelegramGatewayOperationResult(true, "1"));
    }
}

public sealed class InMemorySupportConversations : ISupportConversationRepository
{
    private readonly Dictionary<Guid, SupportConversation> rows = [];
    private readonly object gate = new();

    public IReadOnlyCollection<SupportConversation> All
    {
        get
        {
            lock (gate) return rows.Values.ToArray();
        }
    }

    public Task<SupportConversation?> FindAsync(string businessConnectionId, long chatId, CancellationToken cancellationToken)
    {
        lock (gate)
            return Task.FromResult(rows.Values.FirstOrDefault(row => row.BusinessConnectionId == businessConnectionId && row.ChatId == chatId));
    }

    public Task<SupportConversation?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        lock (gate) return Task.FromResult(rows.GetValueOrDefault(id));
    }

    public Task SaveAsync(SupportConversation conversation, CancellationToken cancellationToken)
    {
        lock (gate) rows[conversation.Id] = conversation;
        return Task.CompletedTask;
    }

    public Task<int> DeleteIdleSinceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
}

/// <summary>Feature 197 persistence against PostgreSQL: migration, unique dedupe, history isolation, conversation round trip.</summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class TelegramSupport197PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-09T08:00:00Z");

    [SkippableFact]
    public async Task Same_message_is_stored_once_even_when_two_requests_race()
    {
        await using var database = await CreateDatabaseAsync();
        await using var first = database.CreateConversationContext();
        await using var second = database.CreateConversationContext();

        var results = await Task.WhenAll(
            Store(new EfCoreHelpAssistantInteractionLog(first), Interaction("tg-support:c:1", 10, Now)),
            Store(new EfCoreHelpAssistantInteractionLog(second), Interaction("tg-support:c:1", 10, Now)));

        Assert.Equal(1, results.Count(stored => stored));
        await using var read = database.CreateConversationContext();
        var log = new EfCoreHelpAssistantInteractionLog(read);
        Assert.NotNull(await log.FindBySourceAsync("tg-support:c:1", 10, CancellationToken.None));
        Assert.Null(await log.FindBySourceAsync("tg-support:c:2", 10, CancellationToken.None));

        // Website rows have no source id; any number of them may share a null key.
        await new EfCoreHelpAssistantInteractionLog(read).AddAsync(Interaction(null, null, Now), CancellationToken.None);
        await new EfCoreHelpAssistantInteractionLog(read).AddAsync(Interaction(null, null, Now), CancellationToken.None);
    }

    [SkippableFact]
    public async Task Recent_answered_turns_are_this_conversations_newest_inside_the_window()
    {
        await using var database = await CreateDatabaseAsync();
        await using (var context = database.CreateConversationContext())
        {
            var log = new EfCoreHelpAssistantInteractionLog(context);
            await log.AddAsync(Interaction("tg-support:c:1", 1, Now.AddMinutes(-90)), CancellationToken.None);
            for (var index = 2; index <= 6; index++)
                await log.AddAsync(Interaction("tg-support:c:1", index, Now.AddMinutes(-10 + index)), CancellationToken.None);
            await log.AddAsync(Interaction("tg-support:c:1", 7, Now, HelpOutcomes.DailyLimit), CancellationToken.None);
            await log.AddAsync(Interaction("tg-support:c:2", 1, Now), CancellationToken.None);
        }

        await using var read = database.CreateConversationContext();
        var turns = await new EfCoreHelpAssistantInteractionLog(read)
            .RecentAnsweredAsync("tg-support:c:1", Now.AddMinutes(-60), 3, CancellationToken.None);

        Assert.Equal([4L, 5L, 6L], turns.Select(turn => turn.SourceMessageId!.Value));
        Assert.All(turns, turn => Assert.Equal("tg-support:c:1", turn.ConversationKey));
    }

    [SkippableFact]
    public async Task Conversation_round_trips_and_idle_ones_are_deleted()
    {
        await using var database = await CreateDatabaseAsync();
        var conversation = SupportConversation.Start("conn", 42, "Sara", Now);
        conversation.RecordHumanReply(TimeSpan.FromHours(12), Now);
        await using (var context = database.CreateConversationContext())
            await new EfCoreSupportConversationRepository(context).SaveAsync(conversation, CancellationToken.None);

        await using (var context = database.CreateConversationContext())
        {
            var repository = new EfCoreSupportConversationRepository(context);
            var loaded = await repository.FindAsync("conn", 42, CancellationToken.None);
            Assert.NotNull(loaded);
            Assert.Equal(SupportAiState.PausedByHumanReply, loaded.AiState);
            Assert.Equal(Now.AddHours(12), loaded.PausedUntil);
            loaded.Resume(Now.AddHours(1));
            await repository.SaveAsync(loaded, CancellationToken.None);
            Assert.Equal(SupportAiState.Active, (await repository.FindAsync(conversation.Id, CancellationToken.None))!.AiState);
            Assert.Equal(1, await repository.DeleteIdleSinceAsync(Now.AddDays(1), CancellationToken.None));
        }
    }

    [SkippableFact]
    public async Task Admin_list_filters_by_state_and_counts_todays_answers()
    {
        await using var database = await CreateDatabaseAsync();
        var waiting = SupportConversation.Start("conn", 1, "Sara", Now.AddMinutes(-5));
        waiting.MarkNeedsHuman(Now.AddMinutes(-5));
        var human = SupportConversation.Start("conn", 2, "Ali", Now.AddMinutes(-4));
        human.RecordHumanReply(TimeSpan.FromHours(12), Now.AddMinutes(-4));
        var expired = SupportConversation.Start("conn", 3, "Reza", Now.AddDays(-1));
        expired.RecordHumanReply(TimeSpan.FromHours(1), Now.AddDays(-1));
        var admin = SupportConversation.Start("conn", 4, null, Now.AddMinutes(-3));
        admin.Pause(Now.AddMinutes(-3));
        await using (var context = database.CreateConversationContext())
        {
            var repository = new EfCoreSupportConversationRepository(context);
            foreach (var conversation in new[] { waiting, human, expired, admin })
                await repository.SaveAsync(conversation, CancellationToken.None);
            var log = new EfCoreHelpAssistantInteractionLog(context);
            await log.AddAsync(Interaction(waiting.ConversationKey, 1, Now.AddMinutes(-10)), CancellationToken.None);
            await log.AddAsync(Interaction(waiting.ConversationKey, 2, Now.AddMinutes(-9)), CancellationToken.None);
            await log.AddAsync(Interaction(waiting.ConversationKey, 3, Now.AddDays(-2)), CancellationToken.None);
        }

        await using var read = database.CreateConversationContext();
        var queries = new EfCoreAdminTelegramSupportQueries(read);
        var all = await queries.GetPageAsync(new SupportConversationQuery(1, 20), Now, CancellationToken.None);
        var active = await queries.GetPageAsync(new SupportConversationQuery(1, 20, SupportConversationStateFilter.Active), Now, CancellationToken.None);
        var paused = await queries.GetPageAsync(new SupportConversationQuery(1, 20, SupportConversationStateFilter.Paused), Now, CancellationToken.None);
        var needsHuman = await queries.GetPageAsync(new SupportConversationQuery(1, 20, NeedsHuman: true), Now, CancellationToken.None);

        Assert.Equal(4, all.TotalCount);
        Assert.Equal(1, all.NeedsHumanCount);
        Assert.Equal([admin.Id, human.Id, waiting.Id, expired.Id], all.Items.Select(item => item.Id));
        Assert.Equal(2, all.Items.Single(item => item.Id == waiting.Id).AnswersToday);
        Assert.Equal(SupportAiState.Active, all.Items.Single(item => item.Id == expired.Id).State);
        Assert.Equal(Now.AddMinutes(-4).AddHours(12), all.Items.Single(item => item.Id == human.Id).PausedUntil);
        Assert.Equal([waiting.Id, expired.Id], active.Items.Select(item => item.Id));
        Assert.Equal([admin.Id, human.Id], paused.Items.Select(item => item.Id));
        Assert.Equal([waiting.Id], needsHuman.Items.Select(item => item.Id));

        Assert.False(all.Items.Single(item => item.Id == admin.Id).HasWaitingQuestion);
    }

    /// <summary>Change answer-on-resume: the waiting question's three columns round-trip and clear.</summary>
    [SkippableFact]
    public async Task Waiting_question_round_trips_and_clears()
    {
        await using var database = await CreateDatabaseAsync();
        var conversation = SupportConversation.Start("conn", 9, null, Now);
        conversation.Pause(Now);
        conversation.RememberWaitingQuestion("آپشن چیه", 77, Now);
        await using (var context = database.CreateConversationContext())
            await new EfCoreSupportConversationRepository(context).SaveAsync(conversation, CancellationToken.None);

        await using (var context = database.CreateConversationContext())
        {
            var repository = new EfCoreSupportConversationRepository(context);
            var read = (await repository.FindAsync(conversation.Id, CancellationToken.None))!;
            Assert.Equal(("آپشن چیه", 77L, Now), (read.WaitingQuestion!.Text, read.WaitingQuestion.SourceMessageId, read.WaitingQuestion.Since));
            var listed = await new EfCoreAdminTelegramSupportQueries(context).GetPageAsync(new SupportConversationQuery(1, 20), Now, CancellationToken.None);
            Assert.True(Assert.Single(listed.Items).HasWaitingQuestion);
            read.Resume(Now);
            Assert.NotNull(read.TakeWaitingQuestion(Now));
            await repository.SaveAsync(read, CancellationToken.None);
        }

        await using (var context = database.CreateConversationContext())
        {
            var read = (await new EfCoreSupportConversationRepository(context).FindAsync(conversation.Id, CancellationToken.None))!;
            Assert.Null(read.WaitingQuestion);
            Assert.True(read.CanAutoReply(Now));
        }
    }

    private static async Task<bool> Store(EfCoreHelpAssistantInteractionLog log, HelpAssistantInteraction interaction)
    {
        try
        {
            await log.AddAsync(interaction, CancellationToken.None);
            return true;
        }
        catch (HelpInteractionDuplicateException)
        {
            return false;
        }
    }

    private static HelpAssistantInteraction Interaction(string? key, long? source, DateTimeOffset at, string outcome = HelpOutcomes.Answered) =>
        new(Guid.NewGuid(), at, key is null ? HelpChannels.Web : HelpChannels.TelegramSupport, "hash", $"پرسش {source}", 0, "پاسخ",
            HelpDisposition.Answered, outcome, "OpenAI", "m", false, "abc", 1, 0, 1, 10, ConversationKey: key, SourceMessageId: source);

    private async Task<PostgreSqlTestDatabase> CreateDatabaseAsync()
    {
        var database = await fixture.CreateBillingDatabaseAsync("feature197_support");
        await using (var conversations = database.CreateConversationContext())
            await conversations.Database.MigrateAsync();
        return database;
    }
}
