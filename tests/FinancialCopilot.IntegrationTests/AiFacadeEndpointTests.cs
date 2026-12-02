using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.AI.ModelProviders;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Billing;
using FinancialCopilot.Billing.Accounts;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Billing.Usage;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

public sealed class AiFacadeEndpointTests : IClassFixture<AiFacadeApiFactory>
{
    private readonly AiFacadeApiFactory _factory;

    public AiFacadeEndpointTests(AiFacadeApiFactory factory)
    {
        _factory = factory;
        factory.EnsureBillingSeeded();
    }

    [Fact]
    public async Task AiQuery_WithScannerIntent_ReturnsConversationAndScannerPlan()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var responseKey = Assert.Single(response.Headers.GetValues("Idempotency-Key"));
        Assert.True(Guid.TryParse(responseKey, out var returnedKey));
        Assert.NotEqual(Guid.Empty, returnedKey);
        Assert.NotEqual(Guid.Empty, document.RootElement.GetProperty("conversationId").GetGuid());
        Assert.Equal("Scanner", document.RootElement.GetProperty("intent").GetString());
        Assert.False(document.RootElement.GetProperty("clarificationRequired").GetBoolean());
        var scannerPlan = document.RootElement.GetProperty("scannerPlan");
        Assert.NotEqual(Guid.Empty, scannerPlan.GetProperty("planId").GetGuid());
        Assert.Equal(1, scannerPlan.GetProperty("conditionCount").GetInt32());
        var usage = document.RootElement.GetProperty("usage");
        Assert.Equal("AiQuery.Scanner", usage.GetProperty("operationCode").GetString());
        Assert.Equal("Completed", usage.GetProperty("completionStatus").GetString());
        Assert.Equal(1m, usage.GetProperty("creditsCharged").GetDecimal());
        Assert.Equal("v1", usage.GetProperty("pricingPolicyVersion").GetString());
    }

    [Fact]
    public async Task AiQuery_ReusedIdempotencyKeyWithDifferentPayload_ReturnsConflictWithoutSecondCharge()
    {
        var countBefore = _factory.ReadUsageEntries().Count;
        var idempotencyKey = Guid.NewGuid();
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var first = await client.PostAsJsonAsync("/api/ai/v1/query", new
        {
            message = "P/E below 6",
            idempotencyKey
        });
        using var replay = await client.PostAsJsonAsync("/api/ai/v1/query", new
        {
            message = "P/E below 6",
            idempotencyKey
        });
        using var conflict = await client.PostAsJsonAsync("/api/ai/v1/query", new
        {
            message = "P/E below 5",
            idempotencyKey
        });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(idempotencyKey.ToString("D"), Assert.Single(first.Headers.GetValues("Idempotency-Key")));
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(countBefore + 1, _factory.ReadUsageEntries().Count);
    }

    [Fact]
    public async Task AiQuery_ProductComparison_ReturnsTypedResultAndPersistsIt()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
            db.Database.EnsureCreated();
            var companyId = "feature129-api-company";
            db.Companies.Add(new NormalizedCompanyRow
            {
                Id = Guid.NewGuid(), ProviderName = "Feature129Test", ExternalCompanyId = companyId,
                Name = "شغدیر", CompanySymbol = "شغدیر", LastSynchronizedAt = DateTimeOffset.UtcNow
            });
            AddProductReport(db, companyId, "2024-04-20", "2024-05-20", 100m);
            AddProductReport(db, companyId, "2024-03-20", "2024-04-19", 120m);
            db.SaveChanges();
        }

        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new
        {
            message = "فروش محصولات شغدیر در جاری 1403/02 و قبلی 1403/01 را مقایسه کن"
        });
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        Assert.True(document.RootElement.TryGetProperty("monthlyProductComparisonResult", out var result) && result.ValueKind != JsonValueKind.Null,
            $"Feature 129 payload missing. Response: {body}");
        Assert.Equal("Partial", result.GetProperty("state").GetString());
        Assert.Equal(100m, result.GetProperty("currentTotalSales").GetDecimal());
        Assert.Equal(120m, result.GetProperty("comparisonTotalSales").GetDecimal());
        Assert.Equal(-20m, result.GetProperty("salesChange").GetDecimal());
        Assert.True(result.GetProperty("salesChangePercent").ValueKind == JsonValueKind.Number);
        Assert.NotEmpty(result.GetProperty("evidence").EnumerateArray());

        using var history = await client.GetAsync($"/api/ai/v1/conversations/{document.RootElement.GetProperty("conversationId").GetGuid()}/messages");
        using var historyDocument = await ReadJsonAsync(history);
        var historyMessages = historyDocument.RootElement.GetProperty("messages");
        var replayed = historyMessages[historyMessages.GetArrayLength() - 1]
            .GetProperty("assistantContent").GetProperty("monthlyProductComparisonResult");
        Assert.Equal(-20m, replayed.GetProperty("salesChange").GetDecimal());
        Assert.Equal(result.GetProperty("evidence").GetArrayLength(), replayed.GetProperty("evidence").GetArrayLength());
    }

    private static void AddProductReport(FinancialIngestionDbContext db, string companyId, string start, string end, decimal amount)
    {
        var reportId = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = reportId, ProviderName = "Feature129Test", ExternalCompanyId = companyId,
            ExternalReportId = $"feature129-api-{reportId:N}", ReportType = "ProductSales", OutputType = 0,
            PeriodStart = DateOnly.Parse(start), PeriodEnd = DateOnly.Parse(end),
            SourcePayloadChecksum = reportId.ToString("N"), LastSynchronizedAt = DateTimeOffset.UtcNow
        });
        db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
        {
            Id = Guid.NewGuid(), MonthlyReportId = reportId, ProductCode = "A", Title = "Alpha", Unit = "ton", SalesAmount = amount
        });
    }

    [Fact]
    public async Task AiQuery_WithMissingMessage_ReturnsBadRequest()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AiQuery_BillingCooldownDenial_ReturnsTyped402()
    {
        var cooldownUntil = DateTimeOffset.UtcNow.AddDays(1);
        using var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICreditReservationService>();
            services.AddSingleton<ICreditReservationService>(new CooldownDenialReservationService(cooldownUntil));
        })).CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync("/api/ai/v1/query", new { message = "P/E below 6" });
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.PaymentRequired, response.StatusCode);
        Assert.Equal("SUBSCRIPTION_COOLDOWN_ACTIVE", document.RootElement.GetProperty("code").GetString());
        Assert.Equal(cooldownUntil, document.RootElement.GetProperty("cooldownUntilUtc").GetDateTimeOffset());
        Assert.Equal(25m, document.RootElement.GetProperty("freePlanCredits").GetDecimal());
    }

    [Fact]
    public async Task AiQuery_CreatesConversation_ThenConversationAppearsInHistory()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var queryResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        var queryDocument = await ReadJsonAsync(queryResponse);
        var conversationId = queryDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var listResponse = await client.GetAsync("/api/ai/v1/conversations", CancellationToken.None);
        var listDocument = await ReadJsonAsync(listResponse);
        var conversations = listDocument.RootElement.EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, queryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Contains(conversations, c => c.GetProperty("conversationId").GetGuid() == conversationId);
    }

    [Fact]
    public async Task AiQuery_ContinuesExistingConversation_WhenConversationIdProvided()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var firstResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        var firstDocument = await ReadJsonAsync(firstResponse);
        var conversationId = firstDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var secondResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6", conversationId },
            CancellationToken.None);
        var secondDocument = await ReadJsonAsync(secondResponse);

        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(conversationId, secondDocument.RootElement.GetProperty("conversationId").GetGuid());
    }

    [Fact]
    public async Task Messages_ReturnsUserAndAssistantMessagesForConversation()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var queryResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        var queryDocument = await ReadJsonAsync(queryResponse);
        var conversationId = queryDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var messagesResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages",
            CancellationToken.None);
        var messagesDocument = await ReadJsonAsync(messagesResponse);
        var messages = messagesDocument.RootElement.GetProperty("messages").EnumerateArray().ToList();

        Assert.Equal(HttpStatusCode.OK, messagesResponse.StatusCode);
        Assert.Equal(2, messages.Count);
        Assert.Equal("User", messages[0].GetProperty("role").GetString());
        Assert.Equal("Assistant", messages[1].GetProperty("role").GetString());
        Assert.True(messages[1].GetProperty("hasScannerPlan").GetBoolean());
    }

    [Fact]
    public async Task Conversation_NotFoundForDifferentTenant_ReturnsNotFound()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.GetAsync(
            $"/api/ai/v1/conversations/{Guid.NewGuid()}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task AiQuery_UnknownTerm_SetsClarificationRequired()
    {
        var countBefore = _factory.ReadUsageEntries().Count;
        using var client = _factory.CreateUnknownTermClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "supersecret_metric_xyz above 100" },
            CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(document.RootElement.GetProperty("clarificationRequired").GetBoolean());
        var liveActions = document.RootElement.GetProperty("suggestedActions").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()).ToArray();
        Assert.NotEmpty(liveActions);
        var conversationId = document.RootElement.GetProperty("conversationId").GetGuid();
        var usage = document.RootElement.GetProperty("usage");
        Assert.Equal("ClarificationRequired", usage.GetProperty("completionStatus").GetString());
        Assert.Equal(0m, usage.GetProperty("creditsCharged").GetDecimal());
        var entries = _factory.ReadUsageEntries();
        Assert.Equal(countBefore + 1, entries.Count);
        var entry = entries.OrderBy(item => item.OccurredAt).Last();
        Assert.Equal(0m, entry.CreditsCharged);
        Assert.Equal("ClarificationRequired", entry.CompletionStatus);

        using var messagesResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages",
            CancellationToken.None);
        using var messagesDocument = await ReadJsonAsync(messagesResponse);
        var assistant = messagesDocument.RootElement.GetProperty("messages").EnumerateArray().Last();
        var reloadedActions = assistant.GetProperty("assistantContent").GetProperty("suggestedActions").EnumerateArray()
            .Select(item => item.GetProperty("id").GetString()).ToArray();
        Assert.Equal(liveActions, reloadedActions);
    }

    [Fact]
    public async Task CapabilityGuidance_ReturnsRegistryBackedExecutableStarters()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.GetAsync("/api/ai/v1/capabilities/guidance?language=fa", CancellationToken.None);
        using var document = await ReadJsonAsync(response);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var prompts = document.RootElement.EnumerateArray().ToArray();
        Assert.NotEmpty(prompts);
        Assert.All(prompts, prompt =>
        {
            Assert.False(string.IsNullOrWhiteSpace(prompt.GetProperty("capabilityCode").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(prompt.GetProperty("example").GetString()));
            Assert.True(prompt.GetProperty("registryVersion").GetInt32() > 0);
        });
    }

    [Fact]
    public async Task AiQuery_RecordsExactlyOneAttributedUsageEntryPerFacadeExecution()
    {
        var countBefore = _factory.ReadUsageEntries().Count;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = _factory.ReadUsageEntries();
        Assert.Equal(countBefore + 1, entries.Count);
        var entry = entries.OrderBy(item => item.OccurredAt).Last();
        Assert.Equal(AiFacadeApiFactory.OrganizationAccountId, entry.CustomerAccountId);
        Assert.Equal(AuthenticationApiFactory.ClientId, entry.ActorId);
        Assert.Equal(AuthenticationApiFactory.ClientId, entry.ApiClientId);
        Assert.Equal("AiQuery.Scanner", entry.OperationCode);
        Assert.Equal(1m, entry.CreditsCharged);
        Assert.Equal("Completed", entry.CompletionStatus);
    }

    [Fact]
    public async Task AiQuery_WithWebAppUser_ChargesIndividualCustomerAccount()
    {
        var countBefore = _factory.ReadUsageEntries().Count;
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: true));

        using var response = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var entries = _factory.ReadUsageEntries();
        Assert.Equal(countBefore + 1, entries.Count);
        var entry = entries.OrderBy(item => item.OccurredAt).Last();
        Assert.Equal(AiFacadeApiFactory.IndividualAccountId, entry.CustomerAccountId);
        Assert.Equal(AuthenticationApiFactory.UserId, entry.ActorId);
        Assert.Null(entry.ApiClientId);
        Assert.Equal(1m, entry.CreditsCharged);
    }

    [Fact]
    public async Task Conversations_CreateThenDelete_ProvidesSidebarLifecycle()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var createResponse = await client.PostAsync(
            "/api/ai/v1/conversations",
            content: null,
            CancellationToken.None);
        var createDocument = await ReadJsonAsync(createResponse);
        var conversationId = createDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var deleteResponse = await client.DeleteAsync(
            $"/api/ai/v1/conversations/{conversationId}",
            CancellationToken.None);
        using var getResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}",
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        Assert.Equal("New conversation", createDocument.RootElement.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task Messages_ReloadsStructuredAssistantPayload_AndPromotesTitle()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);

        using var createResponse = await client.PostAsync(
            "/api/ai/v1/conversations",
            content: null,
            CancellationToken.None);
        var createDocument = await ReadJsonAsync(createResponse);
        var conversationId = createDocument.RootElement.GetProperty("conversationId").GetGuid();
        using var queryResponse = await client.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6", conversationId },
            CancellationToken.None);
        using var messagesResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages",
            CancellationToken.None);
        var messagesDocument = await ReadJsonAsync(messagesResponse);
        using var summaryResponse = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}",
            CancellationToken.None);
        var summaryDocument = await ReadJsonAsync(summaryResponse);

        var assistant = messagesDocument.RootElement
            .GetProperty("messages")
            .EnumerateArray()
            .Last();
        var assistantContent = assistant.GetProperty("assistantContent");

        Assert.Equal(HttpStatusCode.OK, queryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.OK, messagesResponse.StatusCode);
        Assert.Equal("P/E below 6", summaryDocument.RootElement.GetProperty("title").GetString());
        Assert.Equal(1, assistantContent.GetProperty("version").GetInt32());
        Assert.Equal("Scanner", assistantContent.GetProperty("intent").GetString());
        Assert.Equal(1m, assistantContent.GetProperty("usage").GetProperty("creditsCharged").GetDecimal());
        Assert.NotEqual(
            Guid.Empty,
            assistantContent.GetProperty("scannerTable").GetProperty("planId").GetGuid());
        Assert.Equal(
            "v1",
            assistantContent.GetProperty("explainableAnswer").GetProperty("confidence").GetProperty("policyVersion").GetString());
    }

    [Fact]
    public async Task ConversationReads_AndContinuation_AreDeniedForTenantPeer()
    {
        using var owner = _factory.CreateClient();
        owner.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        using var queryResponse = await owner.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6" },
            CancellationToken.None);
        var queryDocument = await ReadJsonAsync(queryResponse);
        var conversationId = queryDocument.RootElement.GetProperty("conversationId").GetGuid();

        using var peer = _factory.CreateClient();
        peer.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", _factory.CreateWebAppToken(includeTenant: true));
        using var summaryResponse = await peer.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}",
            CancellationToken.None);
        using var messagesResponse = await peer.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages",
            CancellationToken.None);
        using var continueResponse = await peer.PostAsJsonAsync(
            "/api/ai/v1/query",
            new { message = "P/E below 6", conversationId },
            CancellationToken.None);

        Assert.Equal(HttpStatusCode.NotFound, summaryResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, messagesResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, continueResponse.StatusCode);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        await using var content = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        return await JsonDocument.ParseAsync(content, cancellationToken: CancellationToken.None);
    }
}

internal sealed class CooldownDenialReservationService(DateTimeOffset cooldownUntilUtc) : ICreditReservationService
{
    public Task<UsageReservation> ReserveAsync(
        CustomerAccount account,
        WalletSnapshot wallet,
        string operationCode,
        decimal maximumCredits,
        string idempotencyKey,
        CancellationToken cancellationToken) =>
        throw new InsufficientCreditException(
            InsufficientCreditException.SubscriptionCooldownActiveCode,
            cooldownUntilUtc,
            25m);

    public Task<int> ExpireAbandonedAsync(int maximumCount, CancellationToken cancellationToken) => Task.FromResult(0);
}

public class AiFacadeApiFactory : AuthenticationApiFactory
{
    public static readonly Guid OrganizationAccountId = Guid.Parse("fa52a16d-4eea-462e-be0c-8964a9dcc05c");
    public static readonly Guid IndividualAccountId = Guid.Parse("a9799917-4309-4d35-acad-1c821f89cd82");
    private readonly string _billingDatabaseName = $"ai-facade-billing-{Guid.NewGuid():N}";
    private readonly string _conversationDatabaseName = $"ai-facade-conversations-{Guid.NewGuid():N}";
    private readonly string _memoryDatabaseName = $"ai-facade-memory-{Guid.NewGuid():N}";
    protected readonly string IngestionDatabaseName = $"ai-facade-ingestion-{Guid.NewGuid():N}";
    private bool _billingSeeded;
    private readonly object _billingSeedLock = new();

    // V2 test factories override this to false so the production V2 orchestration registration
    // is not clobbered. V1 test factories keep the default (true) to force V1 regardless of
    // whatever the production appsettings.json says.
    protected virtual bool ForceV1Orchestration => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            // Production appsettings may have V2 mode. Force V1 for all V1 tests.
            if (ForceV1Orchestration)
            {
                services.RemoveAll<IAiQueryOrchestrationService>();
                services.AddScoped<IAiQueryOrchestrationService, AiQueryOrchestrationService>();
            }

            services.RemoveAll<FinancialCopilot.Infrastructure.Billing.Persistence.BillingDbContext>();
            services.RemoveAll<DbContextOptions<FinancialCopilot.Infrastructure.Billing.Persistence.BillingDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FinancialCopilot.Infrastructure.Billing.Persistence.BillingDbContext>>();
            services.AddDbContext<FinancialCopilot.Infrastructure.Billing.Persistence.BillingDbContext>(options =>
                options.UseInMemoryDatabase(_billingDatabaseName));
            services.RemoveAll<IScannerCache>();
            services.AddSingleton<IScannerCache, NoOpScannerCache>();

            services.RemoveAll<ConversationDbContext>();
            services.RemoveAll<DbContextOptions<ConversationDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<ConversationDbContext>>();
            services.AddDbContext<ConversationDbContext>(options =>
                options.UseInMemoryDatabase(_conversationDatabaseName));

            services.RemoveAll<FinancialCopilot.Infrastructure.Memory.Persistence.MemoryDbContext>();
            services.RemoveAll<DbContextOptions<FinancialCopilot.Infrastructure.Memory.Persistence.MemoryDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<FinancialCopilot.Infrastructure.Memory.Persistence.MemoryDbContext>>();
            services.AddDbContext<FinancialCopilot.Infrastructure.Memory.Persistence.MemoryDbContext>(options =>
                options.UseInMemoryDatabase(_memoryDatabaseName));

            ReplaceIngestionDbContext(services, IngestionDatabaseName);

            // Replace all registered AI model clients with a single scanner-aware fake.
            services.RemoveAll<IAiModelProviderRoutingPolicy>();
            services.AddSingleton<IAiModelProviderRoutingPolicy>(new TestAiModelProviderRoutingPolicy());
            services.RemoveAll<IAiModelClient>();
            services.AddSingleton<IAiModelClient>(_ =>
                new ScannerAwareFakeAiModelClient(returnUnknownTerm: false));
        });
    }

    protected static void ReplaceIngestionDbContext(IServiceCollection services, string databaseName)
    {
        services.RemoveAll<FinancialIngestionDbContext>();
        services.RemoveAll<DbContextOptions<FinancialIngestionDbContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<FinancialIngestionDbContext>>();
        services.AddDbContext<FinancialIngestionDbContext>(options =>
            options.UseInMemoryDatabase(databaseName));
    }

    public void EnsureBillingSeeded()
    {
        if (_billingSeeded) return;

        lock (_billingSeedLock)
        {
            if (_billingSeeded) return;

            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            db.Database.EnsureCreated();
            db.CustomerAccounts.AddRange(
                new CustomerAccountRow
                {
                    Id = OrganizationAccountId,
                    TenantId = TenantId,
                    AccountType = "Organization",
                    BillingMode = "Prepaid"
                },
                new CustomerAccountRow
                {
                    Id = IndividualAccountId,
                    TenantId = TenantId,
                    UserId = UserId,
                    AccountType = "Individual",
                    BillingMode = "Prepaid"
                });
            db.WalletProjections.AddRange(
                new WalletProjectionRow
                {
                    CustomerAccountId = OrganizationAccountId,
                    Balance = 1000m,
                    ReservedAmount = 0m,
                    UpdatedAt = DateTimeOffset.UtcNow
                },
                new WalletProjectionRow
                {
                    CustomerAccountId = IndividualAccountId,
                    Balance = 1000m,
                    ReservedAmount = 0m,
                    UpdatedAt = DateTimeOffset.UtcNow
                });
            db.SaveChanges();
            if (SeedsScannerMatch) SeedScannerMatch();
            _billingSeeded = true;
        }
    }

    // A scanner turn that finds no rows is zero-charge (SemanticBillingCompletionStatus.NoData), so the charged
    // "P/E below 6" scenarios need one company that matches. Derived factories seed their own data and keep it exact.
    protected virtual bool SeedsScannerMatch => GetType() == typeof(AiFacadeApiFactory);

    private void SeedScannerMatch()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        if (db.Companies.Any(company => company.ExternalCompanyId == "facade-low-pe")) return;
        var now = DateTimeOffset.UtcNow;
        db.Companies.Add(new NormalizedCompanyRow
        {
            Id = Guid.Parse("10000000-0000-0000-0000-0000000000fa"), Name = "Low PE Corp",
            ProviderName = "test", ExternalCompanyId = "facade-low-pe", CompanySymbol = "LOWPE",
            LastSynchronizedAt = now
        });
        db.DerivedMetrics.Add(new DerivedMetricRow
        {
            Id = Guid.NewGuid(), ExternalCompanyId = "facade-low-pe",
            MetricCode = "PE_TTM", MetricVersion = "v1", CalculationPolicyVersion = "test-v1",
            PeriodType = "TwelveMonths", PeriodStart = new DateOnly(2025, 1, 1), PeriodEnd = new DateOnly(2025, 12, 31),
            Value = 3.5m, Unit = "Ratio", ObservedAt = now, LastSynchronizedAt = now,
            WarningsJson = "[]", SourceEvidenceJson = "[]", DependencyEvidenceJson = "[]"
        });
        db.SaveChanges();
    }

    public IReadOnlyCollection<UsageLedgerEntryRow> ReadUsageEntries()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        return db.UsageLedgerEntries.AsNoTracking().ToList();
    }

    public IReadOnlyCollection<UsageReservationRow> ReadBillingReservations()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        return db.UsageReservations.AsNoTracking().ToList();
    }

    public HttpClient CreateUnknownTermClient()
    {
        var client = WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAiModelClient>();
                services.AddSingleton<IAiModelClient>(_ =>
                    new ScannerAwareFakeAiModelClient(returnUnknownTerm: true));
            });
        }).CreateClient();

        return client;
    }
}

internal sealed class TestAiModelProviderRoutingPolicy : IAiModelProviderRoutingPolicy
{
    public string? DefaultProviderKey => null;
}

// Returns structured JSON shaped for either intent detection or scanner parsing based on schema name.
internal sealed class ScannerAwareFakeAiModelClient(bool returnUnknownTerm) : IAiModelClient
{
    public AiModelProviderDescriptor Descriptor { get; } = new(
        "ScannerAwareFake",
        "fake-v1",
        AiProviderHostingMode.Fake,
        AiModelCapability.ChatCompletion | AiModelCapability.StructuredOutput |
        AiModelCapability.UsageReporting | AiModelCapability.HealthCheck,
        Enabled: true,
        Priority: 1);

    public Task<AiModelResult> CompleteAsync(AiModelRequest request, CancellationToken cancellationToken)
    {
        var json = BuildJson(request.StructuredOutput?.SchemaName);
        return Task.FromResult(new AiModelResult(
            Text: null,
            StructuredJson: json,
            ToolCalls: [],
            Usage: new AiExecutionUsageFacts(
                request.CorrelationId,
                Descriptor.ProviderKey,
                Descriptor.ModelKey,
                AiExecutionStatus.Completed,
                TimeSpan.Zero,
                AttemptNumber: 0,
                InputTokens: 10,
                OutputTokens: 4)));
    }

    public IAsyncEnumerable<AiStreamingChunk> StreamAsync(
        AiModelRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiEmbeddingResult> CreateEmbeddingsAsync(
        AiEmbeddingRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<AiProviderHealthResult> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new AiProviderHealthResult(
            Descriptor.ProviderKey,
            Descriptor.ModelKey,
            Available: true,
            DateTimeOffset.UtcNow,
            "OK"));

    private string BuildJson(string? schemaName) =>
        schemaName switch
        {
            "IntentDetectionOutput" =>
                "{\"intent\":\"Scanner\",\"confidence\":0.95}",
            "ScannerParseOutput" when returnUnknownTerm =>
                """{"detectedLanguage":"en","conditions":[{"userTerminology":"supersecret_metric_xyz","language":"en","operator":"GreaterThan","threshold":100,"periodHint":null,"growthComparison":null,"inferredDefault":false,"inferredReason":null}],"requestedColumns":[],"clarificationRequired":false,"clarificationMessage":null}""",
            "ScannerParseOutput" =>
                """{"detectedLanguage":"en","conditions":[{"userTerminology":"P/E","language":"en","operator":"LessThan","threshold":6.0,"periodHint":null,"growthComparison":null,"inferredDefault":false,"inferredReason":null}],"requestedColumns":[],"clarificationRequired":false,"clarificationMessage":null}""",
            "ScannerExplanationOutput" =>
                """{"explanationText":"Found matching symbols meeting the screening criteria.","suggestedFollowUpQuestions":["Show high dividend yield stocks","Filter by revenue growth above 20%","Find stocks with PE below 4"]}""",
            _ =>
                "{}"
        };
}
