using FinancialCopilot.Application.AI.HelpAssistant;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Authentication.TahlilApp;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 194 change admin-review: the review queries against a real PostgreSQL database.</summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class HelpAssistantReview194PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    // 2026-12-08 10:00 UTC = 13:30 Tehran on 18 Azar.
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-08T10:00:00Z");
    private static readonly DateTimeOffset From = DateTimeOffset.Parse("2026-12-01T20:30:00Z"); // Tehran 2026-12-02 00:00
    private static readonly DateTimeOffset To = DateTimeOffset.Parse("2026-12-08T20:30:00Z");   // Tehran 2026-12-09 00:00
    private static readonly Guid TenantId = Guid.NewGuid();
    private readonly EphemeralDataProtectionProvider dataProtection = new();

    [SkippableFact]
    public async Task List_filters_page_and_counts_chips()
    {
        await using var database = await CreateDatabaseAsync();
        var seed = await SeedAsync(database);
        await using var conversations = database.CreateConversationContext();
        await using var auth = database.CreateAuthContext();
        var queries = Queries(conversations, auth);

        async Task<HelpReviewPage> Page(HelpReviewQuery query) => await queries.GetPageAsync(TenantId, query, CancellationToken.None);
        var all = await Page(new HelpReviewQuery(1, 20, From, To));

        Assert.Equal(seed.InRange, all.TotalCount);
        Assert.Equal(all.Items.OrderByDescending(item => item.CreatedAt).Select(item => item.Id), all.Items.Select(item => item.Id));
        Assert.DoesNotContain(all.Items, item => item.Id == seed.OldRowId);
        Assert.Equal(new HelpReviewChipCounts(Down: 2, NotInGuide: 3, Failures: 2, Slow: 1), all.Chips);

        var ali = all.Items.First(item => item.Id == seed.AnsweredId);
        Assert.Equal("Ali Rezaei", ali.User!.DisplayName);
        Assert.Null(all.Items.Single(item => item.Id == seed.LegacyId).User);

        Assert.Equal(3, (await Page(new HelpReviewQuery(1, 20, From, To, Result: HelpReviewResult.NotInGuide))).TotalCount);
        Assert.Equal([seed.TimeoutId], (await Page(new HelpReviewQuery(1, 20, From, To, SlowOnly: true))).Items.Select(item => item.Id));
        Assert.Equal(2, (await Page(new HelpReviewQuery(1, 20, From, To, Feedback: HelpReviewFeedback.Down))).TotalCount);
        Assert.Equal(1, (await Page(new HelpReviewQuery(1, 20, From, To, Feedback: HelpReviewFeedback.Up))).TotalCount);
        Assert.Equal(1, (await Page(new HelpReviewQuery(1, 20, From, To, Channel: HelpChannels.Mobile))).TotalCount);
        Assert.Equal(1, (await Page(new HelpReviewQuery(1, 20, From, To, Result: HelpReviewResult.Limit))).TotalCount);
        Assert.Equal(1, (await Page(new HelpReviewQuery(1, 20, From, To, Result: HelpReviewResult.Failure))).TotalCount);

        // Text matches question or answer; Arabic «ك» matches Persian «ک».
        Assert.Equal([seed.AnsweredId], (await Page(new HelpReviewQuery(1, 20, From, To, Text: "رادار"))).Items.Select(item => item.Id));
        Assert.Contains(seed.AnsweredId, (await Page(new HelpReviewQuery(1, 20, From, To, Text: "كجا"))).Items.Select(item => item.Id));

        var byUser = await Page(new HelpReviewQuery(1, 20, From, To, User: "Rezaei"));
        Assert.All(byUser.Items, item => Assert.Equal(seed.AliId, item.User!.UserId));
        Assert.Equal(seed.AliRows, byUser.TotalCount);

        var second = await Page(new HelpReviewQuery(2, 20, From, To));
        Assert.Equal(seed.InRange - 20, second.Items.Count);
        Assert.Equal(2, second.TotalPages);
    }

    [SkippableFact]
    public async Task Detail_shows_cited_pages_and_the_users_other_questions()
    {
        await using var database = await CreateDatabaseAsync();
        var seed = await SeedAsync(database);
        await using var conversations = database.CreateConversationContext();
        await using var auth = database.CreateAuthContext();

        var detail = await Queries(conversations, auth).GetDetailAsync(TenantId, seed.AnsweredId, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal(HelpReviewResult.Answered, detail.Result);
        Assert.Equal([new HelpReviewPageLink("/radar", "رادار نمادها"), new HelpReviewPageLink("/gone", null)], detail.Pages);
        Assert.Equal(2, detail.Attempts);
        Assert.Equal("Ali Rezaei", detail.User!.DisplayName);
        Assert.Equal(HelpReviewRules.OtherQuestionsLimit, detail.OtherQuestions.Count);
        Assert.DoesNotContain(detail.OtherQuestions, other => other.Id == seed.AnsweredId);

        var legacy = await Queries(conversations, auth).GetDetailAsync(TenantId, seed.LegacyId, CancellationToken.None);
        Assert.Null(legacy!.User);
        Assert.Empty(legacy.Pages);
        Assert.Equal(0, legacy.Attempts);

        Assert.Null(await Queries(conversations, auth).GetDetailAsync(TenantId, Guid.NewGuid(), CancellationToken.None));
    }

    [SkippableFact]
    public async Task Summary_counts_in_tehran_days()
    {
        await using var database = await CreateDatabaseAsync();
        var seed = await SeedAsync(database);
        await using var conversations = database.CreateConversationContext();
        await using var auth = database.CreateAuthContext();

        var summary = await Queries(conversations, auth).GetSummaryAsync(From, To, CancellationToken.None);

        Assert.Equal(seed.InRange, summary.Questions);
        Assert.Equal(1, summary.PreviousPeriodQuestions);
        Assert.Equal(3, summary.Users);
        Assert.Equal(seed.AnsweredRows, summary.Answered);
        Assert.Equal(1, summary.Up);
        Assert.Equal(2, summary.Down);
        Assert.Equal(1, summary.Retried);
        Assert.Equal(1, summary.Fallbacks);
        Assert.True(summary.P95LatencyMilliseconds >= summary.MedianLatencyMilliseconds);
        Assert.Equal(seed.InRange, summary.Daily.Sum(day => day.Count));
        // 2026-12-01 21:00 UTC is 2026-12-02 00:30 in Tehran.
        Assert.Contains(summary.Daily, day => day.Day == new DateOnly(2026, 12, 2) && day.Result == HelpReviewResult.NotInGuide);
        Assert.DoesNotContain(summary.Daily, day => day.Day == new DateOnly(2026, 12, 1));
        Assert.Equal(new HelpReviewCount("/radar", 17), summary.Pages[0]);
        Assert.Contains(summary.Results, count => count.Key == nameof(HelpReviewResult.Limit) && count.Count == 1);
        Assert.Contains(summary.Models, count => count.Key == "OpenAI · gpt-6-luna");
    }

    [SkippableFact]
    public async Task Gaps_group_the_same_question_and_usage_counts_today()
    {
        await using var database = await CreateDatabaseAsync();
        await SeedAsync(database);
        await using var conversations = database.CreateConversationContext();
        await using var auth = database.CreateAuthContext();
        var queries = Queries(conversations, auth);

        var gaps = await queries.GetGapsAsync(From, To, CancellationToken.None);

        var transfer = gaps.Groups[0];
        Assert.Equal(3, transfer.Count);
        Assert.Equal(2, transfer.Users);
        Assert.Equal(HelpReviewGapReason.Both, transfer.Reason);
        Assert.Equal(2, gaps.Groups.Count);
        Assert.Equal(2, gaps.RecentGroups);
        Assert.False(gaps.Truncated);

        var usage = await queries.GetUsageTodayAsync(CancellationToken.None);
        Assert.Equal(3, usage.QuestionsToday);
        Assert.Equal(2, usage.ModelCallsToday);
        Assert.Equal(1, usage.UsersAtDailyLimitToday);
    }

    [SkippableFact]
    public async Task Fixed_starter_answers_are_answers_marked_fixed_and_not_model_calls()
    {
        await using var database = await CreateDatabaseAsync();
        await using (var seeding = database.CreateConversationContext())
        {
            HelpAssistantInteractionRow Row(string outcome, string? provider) => new()
            {
                Id = Guid.NewGuid(), CreatedAt = Now.AddHours(-1), Channel = HelpChannels.Web, UserKeyHash = "k",
                Question = "چطور تلگرام را به حسابم وصل کنم؟", Answer = "پاسخ", Outcome = outcome, Disposition = "Answered",
                CorpusHash = "abc", Provider = provider, Model = provider is null ? null : "gpt-6-luna",
                Attempts = provider is null ? 0 : 1, LatencyMilliseconds = 5
            };
            seeding.HelpAssistantInteractions.AddRange(Row(HelpOutcomes.FixedAnswer, null), Row(HelpOutcomes.Answered, "OpenAI"));
            await seeding.SaveChangesAsync();
        }

        await using var conversations = database.CreateConversationContext();
        await using var auth = database.CreateAuthContext();
        var queries = Queries(conversations, auth);

        var page = await queries.GetPageAsync(TenantId, new HelpReviewQuery(1, 20, From, To), CancellationToken.None);
        var usage = await queries.GetUsageTodayAsync(CancellationToken.None);

        Assert.All(page.Items, item => Assert.Equal(HelpReviewResult.Answered, item.Result));
        Assert.Single(page.Items, item => item.FixedAnswer);
        Assert.Equal(2, usage.QuestionsToday);
        Assert.Equal(1, usage.ModelCallsToday);
    }

    private EfCoreAdminHelpAssistantReviewQueries Queries(ConversationDbContext conversations, AuthDbContext auth) =>
        new(conversations,
            new AdminUserLookup(auth, new TahlilAppProfileProtector(dataProtection), dataProtection, NullLogger<AdminUserLookup>.Instance),
            new FixedCorpus(),
            new FixedClock(Now));

    private async Task<PostgreSqlTestDatabase> CreateDatabaseAsync()
    {
        var database = await fixture.CreateBillingDatabaseAsync("feature194_review");
        await using (var auth = database.CreateAuthContext())
            await auth.Database.MigrateAsync();
        await using (var conversations = database.CreateConversationContext())
            await conversations.Database.MigrateAsync();
        return database;
    }

    private static async Task<Seed> SeedAsync(PostgreSqlTestDatabase database)
    {
        var ali = new FinancialCopilotUser
        {
            Id = Guid.NewGuid(), UserName = "ali@example.test", NormalizedUserName = "ALI@EXAMPLE.TEST",
            Email = "ali@example.test", NormalizedEmail = "ALI@EXAMPLE.TEST", SecurityStamp = "s", ConcurrencyStamp = "c",
            IsEnabled = true
        };
        var sara = new FinancialCopilotUser
        {
            Id = Guid.NewGuid(), UserName = "sara@example.test", NormalizedUserName = "SARA@EXAMPLE.TEST",
            Email = "sara@example.test", NormalizedEmail = "SARA@EXAMPLE.TEST", SecurityStamp = "s", ConcurrencyStamp = "c",
            IsEnabled = true
        };
        await using (var auth = database.CreateAuthContext())
        {
            auth.Tenants.Add(new TenantRow { Id = TenantId, Name = "Tenant" });
            auth.Users.AddRange(ali, sara);
            auth.UserTenants.AddRange(
                new UserTenantRow { TenantId = TenantId, UserId = ali.Id },
                new UserTenantRow { TenantId = TenantId, UserId = sara.Id });
            auth.UserProfiles.Add(new UserProfileRow { UserId = ali.Id, DisplayName = "Ali Rezaei" });
            await auth.SaveChangesAsync();
        }

        var seed = new Seed { AliId = ali.Id };
        var rows = new List<HelpAssistantInteractionRow>();
        HelpAssistantInteractionRow Row(DateTimeOffset at, Guid? user, string key, string question, string outcome, string? disposition)
        {
            var row = new HelpAssistantInteractionRow
            {
                Id = Guid.NewGuid(), CreatedAt = at, Channel = HelpChannels.Web, UserKeyHash = key, Question = question,
                Answer = "پاسخ", Outcome = outcome, Disposition = disposition, CorpusHash = "abc", UserId = user,
                Provider = outcome is HelpOutcomes.DailyLimit or HelpOutcomes.GlobalLimit ? null : "OpenAI",
                Model = outcome is HelpOutcomes.DailyLimit or HelpOutcomes.GlobalLimit ? null : "gpt-6-luna",
                Attempts = outcome is HelpOutcomes.DailyLimit or HelpOutcomes.GlobalLimit ? 0 : 1,
                LatencyMilliseconds = 2_000, InputTokens = 100, OutputTokens = 10
            };
            rows.Add(row);
            return row;
        }

        // 16 plain answered rows by Ali over the week, citing /radar.
        for (var i = 0; i < 16; i++)
            Row(From.AddHours(30 + i * 6), ali.Id, "ali", $"سؤال شمارهٔ {i}", HelpOutcomes.Answered, "Answered").PagePaths = "/radar";

        var answered = Row(Now.AddHours(-2), ali.Id, "ali", "رادار نمادها کجاست؟", HelpOutcomes.Answered, "Answered");
        answered.PagePaths = "/radar|/gone";
        answered.Attempts = 2;
        answered.Helpful = true;
        answered.Answer = "به صفحهٔ رادار نمادها بروید.";
        seed.AnsweredId = answered.Id;

        // The same «transfer» question three times: twice not in guide, once disliked.
        Row(From.AddMinutes(30), sara.Id, "sara", "چطور اشتراکم رو منتقل کنم؟", HelpOutcomes.Answered, "NotInGuide").Channel = HelpChannels.Mobile;
        Row(Now.AddDays(-1), sara.Id, "sara", "چطور  اشتراکم رو منتقل کنم", HelpOutcomes.Answered, "NotInGuide");
        var disliked = Row(Now.AddDays(-2), null, "legacy", "چطور اشتراکم رو منتقل کنم!", HelpOutcomes.Answered, "Answered");
        disliked.Helpful = false;
        disliked.Attempts = 0;
        disliked.PagePaths = null;
        seed.LegacyId = disliked.Id;

        var other = Row(Now.AddDays(-3), sara.Id, "sara", "اپ اندروید دارید؟", HelpOutcomes.Answered, "NotInGuide");
        other.Helpful = false;
        other.UsedFallback = true;

        var timeout = Row(Now.AddHours(-1), sara.Id, "sara", "صندوق طلا", HelpOutcomes.Timeout, null);
        timeout.LatencyMilliseconds = 20_000;
        timeout.FailureReason = "timeout";
        seed.TimeoutId = timeout.Id;
        Row(Now.AddMinutes(-30), sara.Id, "sara", "باز هم", HelpOutcomes.DailyLimit, null);

        seed.OldRowId = Row(From.AddDays(-2), ali.Id, "ali", "قدیمی", HelpOutcomes.Answered, "Answered").Id;

        await using (var conversations = database.CreateConversationContext())
        {
            conversations.HelpAssistantInteractions.AddRange(rows);
            await conversations.SaveChangesAsync();
        }

        seed.InRange = rows.Count - 1;
        seed.AliRows = 17;
        seed.AnsweredRows = 18;
        return seed;
    }

    private sealed class Seed
    {
        public Guid AliId { get; set; }
        public Guid AnsweredId { get; set; }
        public Guid LegacyId { get; set; }
        public Guid TimeoutId { get; set; }
        public Guid OldRowId { get; set; }
        public int InRange { get; set; }
        public int AliRows { get; set; }
        public int AnsweredRows { get; set; }
    }

    private sealed class FixedCorpus : IHelpCorpus
    {
        public HelpCorpusView Read() => new("متن", new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/radar"] = "رادار نمادها",
            ["/guide"] = "راهنمای ساپیو"
        }, "abc");
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
