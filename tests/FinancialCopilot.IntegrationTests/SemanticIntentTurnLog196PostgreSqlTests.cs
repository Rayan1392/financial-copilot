using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.Administration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Infrastructure.Administration;
using FinancialCopilot.Infrastructure.Authentication.TahlilApp;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 196 task 10.1: the Semantic Intent Layer's turn log against PostgreSQL — the daily summary split by entry and
/// chunked vs single (C7), the turn list, retention, and the conversation-log filter that pairs a record with its turn.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class SemanticIntentTurnLog196PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-12-08T08:00:00Z");
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid OtherTenantId = Guid.NewGuid();
    private readonly EphemeralDataProtectionProvider dataProtection = new();

    [SkippableFact]
    public async Task Summary_splits_by_day_entry_and_chunking_and_keeps_tenants_apart()
    {
        await using var database = await CreateDatabaseAsync();
        await using (var context = database.CreateConversationContext())
        {
            await new EfCoreSemanticIntentTurnStore(context).AddAsync(
            [
                Entry(T0, IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, calls: 1, chunks: 1, latency: 900, cost: 0.002m),
                Entry(T0.AddMinutes(1), IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, calls: 1, chunks: 1, latency: 1100, cost: 0.003m, fallback: "timeout", failed: 1),
                Entry(T0.AddMinutes(2), IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.LlmChunked, calls: 3, chunks: 3, latency: 2400, cost: null),
                Entry(T0.AddMinutes(3), IntentEntry.Handover, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, calls: 1, chunks: 1, latency: 700, cost: 0.001m),
                Entry(T0.AddMinutes(4), IntentEntry.Detector, SemanticIntentOutcome.FastPath, IntentExtractionPath.None, calls: 0, chunks: 0, latency: 0, cost: 0m),
                Entry(T0.AddDays(-1), IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, calls: 1, chunks: 1, latency: 500, cost: 0.001m),
                Entry(T0, IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, calls: 1, chunks: 1, latency: 500, cost: 1m, tenant: OtherTenantId)
            ], CancellationToken.None);
        }

        await using var read = database.CreateConversationContext();
        var day = DateOnly.FromDateTime(T0.UtcDateTime);
        var rows = await new EfCoreSemanticIntentTurnQueries(read).GetDailySummaryAsync(
            TenantId, new SemanticIntentSummaryQuery(day.AddDays(-1), day), CancellationToken.None);

        var single = rows.Single(row => row.Day == day && row.Entry == IntentEntry.Detector && !row.Chunked);
        Assert.Equal(3, single.Turns); // two model reads and one fast path
        Assert.Equal(2, single.LlmCalls);
        Assert.Equal(1, single.FailedCalls);
        Assert.Equal(1, single.Fallbacks);
        Assert.Equal(1, single.FastPaths);
        Assert.Equal(0.005m, single.CostUsd);
        Assert.Equal(1000d, single.LatencyP50Milliseconds); // fast path (no model read) is not in the percentiles

        var chunked = rows.Single(row => row.Day == day && row.Chunked);
        Assert.Equal(3, chunked.LlmCalls);
        Assert.Equal(1, chunked.TurnsWithoutCost);
        Assert.Single(rows, row => row.Day == day && row.Entry == IntentEntry.Handover);
        Assert.Single(rows, row => row.Day == day.AddDays(-1));
        Assert.DoesNotContain(rows, row => row.CostUsd == 1m);

        var page = await new EfCoreSemanticIntentTurnQueries(read).GetTurnsAsync(
            TenantId, new SemanticIntentTurnsQuery(PageSize: 2, WithFallback: true), CancellationToken.None);
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("timeout", Assert.Single(page.Items).FallbackReason);
    }

    [SkippableFact]
    public async Task Retention_deletes_only_old_records()
    {
        await using var database = await CreateDatabaseAsync();
        await using var context = database.CreateConversationContext();
        var store = new EfCoreSemanticIntentTurnStore(context);
        await store.AddAsync(
        [
            Entry(T0.AddDays(-100), IntentEntry.Detector, SemanticIntentOutcome.FastPath, IntentExtractionPath.None, 0, 0, 0, 0m),
            Entry(T0, IntentEntry.Detector, SemanticIntentOutcome.FastPath, IntentExtractionPath.None, 0, 0, 0, 0m)
        ], CancellationToken.None);

        Assert.Equal(1, await store.DeleteOlderThanAsync(T0.AddDays(-90), CancellationToken.None));
        Assert.Equal(1, await context.SemanticIntentTurns.CountAsync());
    }

    [SkippableFact]
    public async Task Conversation_log_filter_pairs_a_layer_record_with_its_own_turn()
    {
        await using var database = await CreateDatabaseAsync();
        var actor = Guid.NewGuid();
        var conversationId = Guid.NewGuid();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid(), third = Guid.NewGuid();
        await using (var context = database.CreateConversationContext())
        {
            context.Conversations.Add(new ConversationRow
            {
                Id = conversationId, TenantId = TenantId, ActorId = actor, StartedAt = T0, UpdatedAt = T0, Title = "اختیار"
            });
            // Exchanges are stored after the answer: the layer's record starts before its question's CreatedAt.
            AddExchange(context, conversationId, first, T0.AddSeconds(10));
            AddExchange(context, conversationId, second, T0.AddSeconds(60));
            AddExchange(context, conversationId, third, T0.AddSeconds(120));
            await context.SaveChangesAsync();
            await new EfCoreSemanticIntentTurnStore(context).AddAsync(
            [
                Entry(T0.AddSeconds(5), IntentEntry.Detector, SemanticIntentOutcome.FastPath, IntentExtractionPath.None, 0, 0, 0, 0m, conversationId: conversationId),
                Entry(T0.AddSeconds(50), IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, 1, 1, 800, 0.001m, fallback: "schema_invalid", conversationId: conversationId),
                Entry(T0.AddSeconds(100), IntentEntry.Detector, SemanticIntentOutcome.Planned, IntentExtractionPath.Llm, 1, 1, 800, 0.001m, tenant: OtherTenantId, conversationId: conversationId)
            ], CancellationToken.None);
        }

        async Task<Guid[]> TurnsAsync(SemanticIntentLogFilter filter)
        {
            await using var conversations = database.CreateConversationContext();
            await using var auth = database.CreateAuthContext();
            var page = await new EfCoreAdminConversationLogQueries(
                    conversations, auth,
                    new AdminUserLookup(auth, new TahlilAppProfileProtector(dataProtection), dataProtection, NullLogger<AdminUserLookup>.Instance),
                    new NoApiClients(),
                    TimeProvider.System, NullLogger<EfCoreAdminConversationLogQueries>.Instance)
                .GetPageAsync(TenantId, new AdminConversationLogQuery(PageSize: 20, SemanticIntent: filter), CancellationToken.None);
            return page.Items.Select(item => item.TurnId).Order().ToArray();
        }

        Assert.Equal(new[] { first, second }.Order(), await TurnsAsync(SemanticIntentLogFilter.Any));
        Assert.Equal([first], await TurnsAsync(SemanticIntentLogFilter.FastPath));
        Assert.Equal([second], await TurnsAsync(SemanticIntentLogFilter.Llm));
        Assert.Equal([second], await TurnsAsync(SemanticIntentLogFilter.Fallback));
        Assert.Empty(await TurnsAsync(SemanticIntentLogFilter.Shadow));
    }

    private static void AddExchange(ConversationDbContext context, Guid conversationId, Guid questionId, DateTimeOffset at)
    {
        context.Messages.Add(new MessageRow { Id = questionId, ConversationId = conversationId, Role = "User", Content = "پرسش", CreatedAt = at });
        context.Messages.Add(new MessageRow { Id = Guid.NewGuid(), ConversationId = conversationId, Role = "Assistant", Content = "پاسخ", CreatedAt = at });
    }

    private static SemanticIntentTurnEntry Entry(
        DateTimeOffset startedAt,
        IntentEntry entry,
        SemanticIntentOutcome outcome,
        IntentExtractionPath path,
        int calls,
        int chunks,
        long latency,
        decimal? cost,
        string? fallback = null,
        int failed = 0,
        Guid? tenant = null,
        Guid? conversationId = null) =>
        new(Guid.NewGuid(), startedAt.AddSeconds(1), startedAt, tenant ?? TenantId, conversationId, "corr", "hash",
            SemanticIntentMode.Primary, false, "options", entry, outcome, path, calls, failed, chunks, calls * 500, 0,
            calls * 100, cost, latency, true, 0, 1, 1, "contract_selection", "option_selection", fallback, false);

    private async Task<PostgreSqlTestDatabase> CreateDatabaseAsync()
    {
        var database = await fixture.CreateBillingDatabaseAsync("feature196_intent_log");
        await using (var auth = database.CreateAuthContext())
            await auth.Database.MigrateAsync();
        await using (var conversations = database.CreateConversationContext())
            await conversations.Database.MigrateAsync();
        return database;
    }

    private sealed class NoApiClients : IApiClientDirectory
    {
        public ApiClientDescriptor? Find(Guid tenantId, Guid clientId) => null;
    }
}
