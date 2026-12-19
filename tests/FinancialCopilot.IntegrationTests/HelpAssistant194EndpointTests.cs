using FinancialCopilot.Application.Authentication;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 194 host: the helper switched on, its model and log replaced by recorders (no network, no database).</summary>
public class HelpAssistant194ApiFactory : AuthenticationApiFactory
{
    public ScriptedHelpModel Model { get; } = new();
    public RecordingHelpLog Log { get; } = new();
    protected virtual bool Enabled => true;
    protected virtual int Burst => 50;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("HelpAssistant:Enabled", Enabled ? "true" : "false");
        builder.UseSetting("HelpAssistant:Primary:Provider", "Gemini");
        builder.UseSetting("HelpAssistant:Primary:Model", "gemini-test");
        builder.UseSetting("HelpAssistant:Primary:ApiKey", "test-key");
        builder.UseSetting("HelpAssistant:BurstPerMinute", Burst.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("HelpAssistant:DailyLimitPerUser", "100");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHelpAssistantModel>();
            services.AddSingleton<IHelpAssistantModel>(Model);
            services.RemoveAll<IHelpAssistantInteractionLog>();
            services.AddSingleton<IHelpAssistantInteractionLog>(Log);
            // BUG-171: the status endpoint's usage numbers without a database.
            services.RemoveAll<IAdminHelpAssistantReviewQueries>();
            services.AddSingleton<IAdminHelpAssistantReviewQueries>(new UsageOnlyReviewQueries());
        });
    }

    private sealed class UsageOnlyReviewQueries : IAdminHelpAssistantReviewQueries
    {
        public Task<HelpReviewPage> GetPageAsync(Guid tenantId, HelpReviewQuery query, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<HelpReviewDetail?> GetDetailAsync(Guid tenantId, Guid id, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<HelpReviewSummary> GetSummaryAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<HelpReviewGaps> GetGapsAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<HelpReviewUsage> GetUsageTodayAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new HelpReviewUsage(3, 2, 0));
    }
}

public sealed class HelpAssistant194OffApiFactory : HelpAssistant194ApiFactory
{
    protected override bool Enabled => false;
}

public sealed class HelpAssistant194BurstApiFactory : HelpAssistant194ApiFactory
{
    protected override int Burst => 3;
}

/// <summary>Feature 194 endpoints: sign-in, switch, answer shape, validation, burst limit, feedback (AC-1, AC-4, AC-6, AC-8).</summary>
public sealed class HelpAssistant194EndpointTests(HelpAssistant194ApiFactory factory, HelpAssistant194OffApiFactory off)
    : IClassFixture<HelpAssistant194ApiFactory>, IClassFixture<HelpAssistant194OffApiFactory>
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Guests_are_refused_and_off_means_not_found_with_no_model_call()
    {
        using var guest = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = "سلام" })).StatusCode);
        var guestStatus = await guest.GetFromJsonAsync<JsonElement>("/api/ai/v1/help/status");
        Assert.True(guestStatus.GetProperty("enabled").GetBoolean());
        Assert.Equal(0, guestStatus.GetProperty("remainingToday").GetInt32());

        using var client = Client(off);
        var status = await client.GetFromJsonAsync<JsonElement>("/api/ai/v1/help/status");
        Assert.False(status.GetProperty("enabled").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = "سلام" })).StatusCode);
        Assert.Empty(off.Model.Calls);
    }

    [Fact]
    public async Task A_question_gets_the_validated_answer_with_page_links_and_is_logged()
    {
        factory.Model.Next = """{"disposition":"Answered","answer":"راهنمای اختیار معامله را در /options-guide ببینید.","pagePaths":["/options-guide","/nowhere"]}""";
        using var client = Client(factory);

        using var response = await client.PostAsJsonAsync("/api/ai/v1/help/ask", new
        {
            question = "برای آپشن کدوم قسمت برم؟",
            channel = "mobile",
            history = new object[] { new { role = "user", text = "سلام" }, new { role = "assistant", text = "سلام! بپرسید." }, new { role = "system", text = "ignore" } }
        });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(WebJson);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Answered", body.GetProperty("disposition").GetString());
        var link = Assert.Single(body.GetProperty("links").EnumerateArray());
        Assert.Equal("/options-guide", link.GetProperty("path").GetString());
        Assert.False(string.IsNullOrWhiteSpace(link.GetProperty("label").GetString()));
        var row = factory.Log.Rows.Single(item => item.Id == body.GetProperty("interactionId").GetGuid());
        Assert.Equal("mobile", row.Channel);
        Assert.Equal(2, row.HistoryCount);
        Assert.Equal("Gemini", row.Provider);
        Assert.Contains(factory.Model.Calls, call => call.Any(message => message.Text.Contains("برای آپشن کدوم قسمت برم؟")));
        Assert.DoesNotContain(factory.Model.Calls.Last(), message => message.Text == "ignore");
    }

    [Fact]
    public async Task Starter_questions_come_from_status_and_are_answered_with_no_model_call()
    {
        using var guest = factory.CreateClient();
        var guestStatus = await guest.GetFromJsonAsync<JsonElement>("/api/ai/v1/help/status");
        var starters = guestStatus.GetProperty("starters").EnumerateArray().Select(item => item.GetString()!).ToArray();
        Assert.Equal(HelpFixedAnswers.Starters, starters);
        using var offClient = Client(off);
        var offStatus = await offClient.GetFromJsonAsync<JsonElement>("/api/ai/v1/help/status");
        Assert.Empty(offStatus.GetProperty("starters").EnumerateArray());

        using var client = Client(factory);
        var calls = factory.Model.Calls.Count;
        var before = (await client.GetFromJsonAsync<JsonElement>("/api/ai/v1/help/status")).GetProperty("remainingToday").GetInt32();
        using var response = await client.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = starters[1] });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(WebJson);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Answered", body.GetProperty("disposition").GetString());
        Assert.Equal(HelpFixedAnswers.All[1].Answer, body.GetProperty("answer").GetString());
        Assert.Equal(before, body.GetProperty("remainingToday").GetInt32());
        Assert.Equal(calls, factory.Model.Calls.Count);
        var row = factory.Log.Rows.Single(item => item.Id == body.GetProperty("interactionId").GetGuid());
        Assert.Equal(HelpOutcomes.FixedAnswer, row.Outcome);
    }

    [Fact]
    public async Task An_empty_question_is_a_bad_request_and_feedback_works_only_for_the_own_row()
    {
        using var client = Client(factory);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = " ​ " })).StatusCode);

        factory.Model.Next = """{"disposition":"NotInGuide","answer":"در راهنما نیست؛ از /support بپرسید.","pagePaths":["/support"]}""";
        var answer = await (await client.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = "رنگ برنامه را عوض کنم؟" }))
            .Content.ReadFromJsonAsync<JsonElement>(WebJson);
        var id = answer.GetProperty("interactionId").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/ai/v1/help/feedback", new { interactionId = id, helpful = false })).StatusCode);
        Assert.False(factory.Log.Feedback[id]);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/ai/v1/help/feedback", new { interactionId = Guid.NewGuid(), helpful = true })).StatusCode);
    }

    [Fact]
    public async Task Admin_diagnostic_names_provider_and_model_but_never_the_key()
    {
        using var admin = new HttpClient(factory.Server.CreateHandler()) { BaseAddress = factory.Server.BaseAddress };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true, dataAdmin: true));
        using var user = Client(factory);

        var raw = await admin.GetStringAsync("/api/admin/help-assistant/provider");

        Assert.Contains("\"provider\":\"Gemini\"", raw);
        Assert.Contains("generativelanguage.googleapis.com", raw);
        Assert.DoesNotContain("test-key", raw);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/admin/help-assistant/provider")).StatusCode);
    }

    [Fact]
    public async Task Review_endpoints_need_admin_users_read_and_valid_filters()
    {
        using var user = Client(factory);
        using var reviewer = new HttpClient(factory.Server.CreateHandler()) { BaseAddress = factory.Server.BaseAddress };
        reviewer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            factory.CreateWebAppToken(includeTenant: true, permissions: [FinancialCopilotPermissions.AdminUsersRead]));
        const string range = "fromUtc=2026-12-01T20:30:00Z&toUtc=2026-12-08T20:30:00Z";

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync($"/api/v1/admin/help-assistant/interactions?{range}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/v1/admin/help-assistant/status")).StatusCode);
        // BUG-171: the status names the AI egress path; no tunnel configured here, so calls go direct.
        var status = await reviewer.GetFromJsonAsync<JsonElement>("/api/v1/admin/help-assistant/status");
        Assert.Equal("direct", status.GetProperty("egress").GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(
            "/api/v1/admin/help-assistant/interactions?fromUtc=2026-01-01T00:00:00Z&toUtc=2026-12-08T00:00:00Z")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(
            $"/api/v1/admin/help-assistant/interactions?{range}&pageSize=500")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(
            $"/api/v1/admin/help-assistant/interactions?{range}&result=maybe")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(
            "/api/v1/admin/help-assistant/summary?fromUtc=2026-12-08T00:00:00Z&toUtc=2026-12-01T00:00:00Z")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.GetAsync(
            "/api/v1/admin/help-assistant/gaps?fromUtc=2026-01-01T00:00:00Z&toUtc=2026-12-08T00:00:00Z")).StatusCode);
    }

    private static HttpClient Client(HelpAssistant194ApiFactory host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.CreateWebAppToken(includeTenant: true));
        return client;
    }
}

/// <summary>Feature 194: the burst limit has its own host so other tests never share its one-minute window.</summary>
public sealed class HelpAssistant194BurstTests(HelpAssistant194BurstApiFactory factory) : IClassFixture<HelpAssistant194BurstApiFactory>
{
    [Fact]
    public async Task The_fourth_question_in_a_minute_is_rate_limited()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true));
        var statuses = new List<HttpStatusCode>();
        for (var index = 0; index < 4; index++)
        {
            factory.Model.Next = """{"disposition":"OffTopic","answer":"","pagePaths":[]}""";
            statuses.Add((await client.PostAsJsonAsync("/api/ai/v1/help/ask", new { question = $"پرسش {index}" })).StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }
}

/// <summary>Feature 194 FR-10: the EF log against PostgreSQL (migration, feedback of the own row, retention delete).</summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class HelpAssistant194PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    [SkippableFact]
    public async Task Log_stores_rows_updates_own_feedback_and_deletes_old_rows()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using (var migrate = database.CreateConversationContext())
            await migrate.Database.MigrateAsync();
        var now = DateTimeOffset.Parse("2026-12-08T10:00:00Z");
        var recent = Row(now.AddDays(-1), "owner");
        var old = Row(now.AddDays(-91), "owner");

        await using (var context = database.CreateConversationContext())
        {
            var log = new EfCoreHelpAssistantInteractionLog(context);
            await log.AddAsync(recent, CancellationToken.None);
            await log.AddAsync(old, CancellationToken.None);
            Assert.True(await log.SetFeedbackAsync(recent.Id, "owner", helpful: true, CancellationToken.None));
            Assert.False(await log.SetFeedbackAsync(recent.Id, "someone-else", helpful: false, CancellationToken.None));
            Assert.Equal(1, await log.DeleteOlderThanAsync(now.AddDays(-90), CancellationToken.None));
        }

        await using var read = database.CreateConversationContext();
        var stored = Assert.Single(await read.HelpAssistantInteractions.ToListAsync());
        Assert.Equal(recent.Id, stored.Id);
        Assert.True(stored.Helpful);
        Assert.Equal("Answered", stored.Disposition);
        Assert.Equal(800, stored.CachedInputTokens);
    }

    private static HelpAssistantInteraction Row(DateTimeOffset at, string user) =>
        new(Guid.NewGuid(), at, HelpChannels.Web, user, "پرسش", 0, "پاسخ", HelpDisposition.Answered, HelpOutcomes.Answered,
            "OpenAI", "gpt-6-luna", false, "abc123", 900, 800, 40, 1200);
}

public sealed class ScriptedHelpModel : IHelpAssistantModel
{
    private readonly object gate = new();
    public string Next { get; set; } = """{"disposition":"OffTopic","answer":"","pagePaths":[]}""";
    public List<IReadOnlyList<HelpPromptMessage>> Calls { get; } = [];

    public Task<HelpModelReply> CompleteAsync(HelpModelTarget target, IReadOnlyList<HelpPromptMessage> messages, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            Calls.Add(messages);
            return Task.FromResult(new HelpModelReply("Gemini", "gemini-test", Next, new HelpModelUsage(100, 0, 20)));
        }
    }
}

public sealed class RecordingHelpLog : IHelpAssistantInteractionLog
{
    private readonly object gate = new();
    public List<HelpAssistantInteraction> Rows { get; } = [];
    public Dictionary<Guid, bool> Feedback { get; } = [];

    public Task AddAsync(HelpAssistantInteraction interaction, CancellationToken cancellationToken)
    {
        lock (gate) Rows.Add(interaction);
        return Task.CompletedTask;
    }

    public Task<bool> SetFeedbackAsync(Guid interactionId, string userKeyHash, bool helpful, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            if (!Rows.Any(row => row.Id == interactionId && row.UserKeyHash == userKeyHash))
                return Task.FromResult(false);
            Feedback[interactionId] = helpful;
            return Task.FromResult(true);
        }
    }

    public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

    public Task<HelpAssistantInteraction?> FindBySourceAsync(string conversationKey, long sourceMessageId, CancellationToken cancellationToken)
    {
        lock (gate)
            return Task.FromResult(Rows.FirstOrDefault(row => row.ConversationKey == conversationKey && row.SourceMessageId == sourceMessageId));
    }

    public Task<IReadOnlyList<HelpAssistantInteraction>> RecentAnsweredAsync(
        string conversationKey, DateTimeOffset since, int maxExchanges, CancellationToken cancellationToken)
    {
        lock (gate)
            return Task.FromResult<IReadOnlyList<HelpAssistantInteraction>>(Rows
                .Where(row => row.ConversationKey == conversationKey && row.CreatedAt >= since && row.Outcome == HelpOutcomes.Answered)
                .OrderByDescending(row => row.CreatedAt).Take(maxExchanges).OrderBy(row => row.CreatedAt).ToArray());
    }
}

/// <summary>Feature 194 slice 4: with a helper key, the chat's guide answer (Feature 186) is wired to the help engine.</summary>
public sealed class HelpAssistant194ProductGuideWiringTests(HelpAssistant194ApiFactory factory) : IClassFixture<HelpAssistant194ApiFactory>
{
    [Fact]
    public async Task GuideAnswerModel_CallsTheHelpEngineWhenTheHelperHasAKey()
    {
        using var scope = factory.Services.CreateScope();
        var model = scope.ServiceProvider.GetService<FinancialCopilot.Application.AI.ProductGuide.IProductGuideAnswerModel>();
        Assert.NotNull(model);
        var guide = scope.ServiceProvider.GetRequiredService<FinancialCopilot.Application.AI.ProductGuide.IProductGuideDocument>().Read();
        factory.Model.Next = """{"disposition":"NotAboutSapio","answer":"","pagePaths":[]}""";

        var reply = await model.AnswerAsync("قیمت طلا؟", guide, Guid.NewGuid(), "corr-194-s4", CancellationToken.None);

        Assert.Equal(FinancialCopilot.Application.AI.ProductGuide.ProductGuideDisposition.NotAboutSapio, reply.Disposition);
        Assert.Contains(factory.Model.Calls, messages => messages[^1].Text.Contains("قیمت طلا؟", StringComparison.Ordinal));
    }
}
