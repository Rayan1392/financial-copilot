using System.Data.Common;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.AI.OptionAnswerRefresh;
using FinancialCopilot.Application.Conversations;
using FinancialCopilot.Application.FinancialData.Options;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Change 168 «option-answer-refresh», step 1, end to end: a saved comparison answer is computed again from the data
/// stored now, for its owner only, without a charge, a message, a model call or a provider call.
/// </summary>
public sealed class OptionAnswerRefreshE2ETests : IClassFixture<OptionAnswerRefreshApiFactory>
{
    private readonly OptionAnswerRefreshApiFactory _factory;

    public OptionAnswerRefreshE2ETests(OptionAnswerRefreshApiFactory factory)
    {
        _factory = factory;
        factory.EnsureOptionsSeeded();
        factory.ResetRecorders();
    }

    // AC-01 and AC-02.
    [Fact]
    public async Task ARefresh_ShowsTheNewOrderBook_AndWritesNothing()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "اختیار خرید شاراک");
        var conversationId = answer.GetProperty("conversationId").GetGuid();
        var messageId = answer.GetProperty("assistantMessageId").GetGuid();
        var savedCost = FirstCallRow(answer.GetProperty("optionComparison")).GetProperty("effectivePurchaseCost").GetDecimal();
        var usageBefore = _factory.ReadUsageEntries().Count;
        var reservationsBefore = _factory.ReadBillingReservations().Count;
        var messagesBefore = (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetRawText();
        _factory.ResetRecorders();

        var newAsk = await _factory.MoveBestAskAsync("ضشارا1", by: 7);
        var (status, body) = await RefreshAsync(conversationId, messageId);

        Assert.Equal(HttpStatusCode.OK, status);
        var refreshed = body.GetProperty("optionComparison");
        var row = FirstCallRow(refreshed);
        Assert.Equal("ضشارا1", row.GetProperty("symbol").GetString());
        Assert.Equal(newAsk, row.GetProperty("fillPrice").GetDecimal());
        // strike 1,000 × 1.0005 + ask × 1.001
        Assert.Equal(1000.5m + newAsk * 1.001m, row.GetProperty("effectivePurchaseCost").GetDecimal());
        Assert.NotEqual(savedCost, row.GetProperty("effectivePurchaseCost").GetDecimal());
        Assert.Equal(3, refreshed.GetProperty("version").GetInt32());
        Assert.True(body.GetProperty("optionAnalytics").ValueKind == JsonValueKind.Null);

        Assert.Equal(usageBefore, _factory.ReadUsageEntries().Count);
        Assert.Equal(reservationsBefore, _factory.ReadBillingReservations().Count);
        Assert.Equal(messagesBefore, (await Feature148Chat.MessagesAsync(_factory, conversationId)).GetRawText());
        Assert.Empty(_factory.Fake.ToolCalls);
        Feature148Chat.NoOutboundCalls(_factory.Http);
    }

    // AC-04.
    [Fact]
    public async Task ARefresh_KeepsTheAskedQuantityAndExpiry()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "اختیار خرید شاراک 15 قرارداد نزدیک‌ترین سررسید");
        var saved = answer.GetProperty("optionComparison");

        var (status, body) = await RefreshAsync(answer);

        Assert.Equal(HttpStatusCode.OK, status);
        var refreshed = body.GetProperty("optionComparison");
        Assert.Equal(15, refreshed.GetProperty("quantityInContracts").GetInt32());
        Assert.Equal(saved.GetProperty("requestedExpiryDate").GetString(), refreshed.GetProperty("requestedExpiryDate").GetString());
        Assert.NotNull(refreshed.GetProperty("requestedExpiryDate").GetString());
        Assert.Single(refreshed.GetProperty("views").EnumerateArray().First().GetProperty("expiries").EnumerateArray().ToArray());
    }

    // AC-04.
    [Fact]
    public async Task ARefresh_KeepsTheMarkOfTheNamedContract()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "اختیار خرید ضشارا3");

        var (status, body) = await RefreshAsync(answer);

        Assert.Equal(HttpStatusCode.OK, status);
        var row = Assert.Single(body.GetProperty("optionComparison").GetProperty("views").EnumerateArray()
            .Single(view => view.GetProperty("view").GetString() == "Call")
            .GetProperty("expiries").EnumerateArray().Single()
            .GetProperty("rows").EnumerateArray().ToArray());
        Assert.Equal("ضشارا3", row.GetProperty("symbol").GetString());
        Assert.True(row.GetProperty("isRequestedContract").GetBoolean());
    }

    // AC-06.
    [Fact]
    public async Task OnlyTheOwnersAssistantMessage_CanBeRefreshed()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "اختیار خرید شاراک");
        var other = await ValuationGaugeChat.AskAsync(_factory, "اختیار فروش شاراک");
        var conversationId = answer.GetProperty("conversationId").GetGuid();
        var messageId = answer.GetProperty("assistantMessageId").GetGuid();

        var unknownMessage = await RefreshAsync(conversationId, Guid.NewGuid());
        var userMessage = await RefreshAsync(conversationId, answer.GetProperty("messageId").GetGuid());
        var otherConversation = await RefreshAsync(other.GetProperty("conversationId").GetGuid(), messageId);
        var otherTenant = await RefreshAsync(conversationId, messageId, OptionAnswerRefreshApiFactory.OtherTenantApiKey);

        Assert.Equal(HttpStatusCode.NotFound, unknownMessage.Status);
        Assert.Equal(HttpStatusCode.NotFound, userMessage.Status);
        Assert.Equal(HttpStatusCode.NotFound, otherConversation.Status);
        Assert.Equal(HttpStatusCode.NotFound, otherTenant.Status);
    }

    // AC-06.
    [Fact]
    public async Task AnAnswerWithoutAnOptionPayload_IsRefusedWithItsCode()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "قیمت شاراک");

        var (status, body) = await RefreshAsync(answer);

        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Equal("no_option_answer", body.GetProperty("detail").GetString());
    }

    // AC-07.
    [Fact]
    public async Task Availability_OffersTheRefreshWithItsGap()
    {
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);

        Assert.True(availability.GetProperty("optionAnswerRefresh").GetBoolean());
        Assert.Equal(15, availability.GetProperty("optionAnswerRefreshGapSeconds").GetInt32());
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(JsonElement answer) =>
        RefreshAsync(answer.GetProperty("conversationId").GetGuid(), answer.GetProperty("assistantMessageId").GetGuid());

    private Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(Guid conversationId, Guid messageId, string? apiKey = null) =>
        OptionAnswerRefreshHttp.RefreshAsync(_factory, conversationId, messageId, apiKey);

    private static JsonElement FirstCallRow(JsonElement comparison) =>
        comparison.GetProperty("views").EnumerateArray()
            .Single(view => view.GetProperty("view").GetString() == "Call")
            .GetProperty("expiries").EnumerateArray().First()
            .GetProperty("rows").EnumerateArray().First();
}

/// <summary>AC-07: with `OptionAnswers:RefreshEnabled` off the read answers 503 and the client is told to show no button.</summary>
public sealed class OptionAnswerRefreshSwitchedOffE2ETests : IClassFixture<OptionAnswerRefreshSwitchedOffApiFactory>
{
    private readonly OptionAnswerRefreshSwitchedOffApiFactory _factory;

    public OptionAnswerRefreshSwitchedOffE2ETests(OptionAnswerRefreshSwitchedOffApiFactory factory)
    {
        _factory = factory;
        factory.EnsureOptionsSeeded();
        factory.ResetRecorders();
    }

    [Fact]
    public async Task TheReadIsUnavailable_AndTheOptionAnswerItselfStillWorks()
    {
        var answer = await ValuationGaugeChat.AskAsync(_factory, "اختیار خرید شاراک");
        Assert.Equal("option_comparison", answer.GetProperty("semanticCapabilityCode").GetString());

        var (status, body) = await OptionAnswerRefreshHttp.RefreshAsync(
            _factory, answer.GetProperty("conversationId").GetGuid(), answer.GetProperty("assistantMessageId").GetGuid());
        var availability = await ValuationGaugeChat.AvailabilityAsync(_factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.Equal("switched_off", body.GetProperty("detail").GetString());
        Assert.False(availability.GetProperty("optionAnswerRefresh").GetBoolean());
        Assert.Equal(0, availability.GetProperty("optionAnswerRefreshGapSeconds").GetInt32());
    }
}

internal static class OptionAnswerRefreshHttp
{
    public static async Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(
        WebApplicationFactory<Program> factory, Guid conversationId, Guid messageId, string? apiKey = null)
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey ?? AuthenticationApiFactory.ApiKey);
        using var response = await client.GetAsync(
            $"/api/ai/v1/conversations/{conversationId}/messages/{messageId}/option-refresh", CancellationToken.None);
        var text = await response.Content.ReadAsStringAsync(CancellationToken.None);
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }
}

public class OptionAnswerRefreshApiFactory : OptionAnswersApiFactory
{
    public const string OtherTenantApiKey = "option-refresh-other-tenant-secret";

    protected virtual bool RefreshEnabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OptionAnswers:RefreshEnabled", RefreshEnabled ? "true" : "false");
        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            // A second API client in another tenant: it must not reach the first client's messages.
            ["Authentication:ApiKeys:Clients:2:ClientId"] = Guid.NewGuid().ToString(),
            ["Authentication:ApiKeys:Clients:2:TenantId"] = Guid.NewGuid().ToString(),
            ["Authentication:ApiKeys:Clients:2:Name"] = "Other Tenant Client",
            ["Authentication:ApiKeys:Clients:2:KeySha256"] =
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(OtherTenantApiKey))),
            ["Authentication:ApiKeys:Clients:2:IsActive"] = "true"
        }));
    }

    /// <summary>Stores a newer level-1 ask for one contract, as the next order-book sync would; returns the new price.</summary>
    public async Task<decimal> MoveBestAskAsync(string contractSymbol, decimal by)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FinancialIngestionDbContext>();
        var instrumentId = await db.TradingInstruments.Where(row => row.Symbol == contractSymbol).Select(row => row.Id).SingleAsync();
        var level = await db.OptionOrderBookLevels.SingleAsync(row => row.TradingInstrumentId == instrumentId && row.Level == 1);
        var now = DateTimeOffset.UtcNow;
        level.AskPrice += by;
        level.ObservedAt = now;
        var state = await db.StockMarketSyncStates.SingleAsync(row => row.Dataset == "Tsetmc_OptionOrderBook");
        state.Watermark = now;
        state.LastRunCompletedAt = now;
        await db.SaveChangesAsync();
        return level.AskPrice!.Value;
    }
}

public sealed class OptionAnswerRefreshSwitchedOffApiFactory : OptionAnswerRefreshApiFactory
{
    protected override bool RefreshEnabled => false;
}

/// <summary>
/// The refresh on a migrated PostgreSQL database with the stored repositories: the message is read with one keyed
/// query, and the whole read stays inside its time budget for an underlying with 200 contracts.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class OptionAnswerRefreshPostgreSqlTests(PostgreSqlIntegrationFixture fixture, Xunit.Abstractions.ITestOutputHelper output)
{
    private const string Provider = "TsetmcWebService";
    private const int Contracts = 200;
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Actor = Guid.NewGuid();

    [SkippableFact]
    public async Task TheRefresh_ReadsOneMessageByKey_AndAnswers200ContractsInTime()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using (var migrate = database.CreateConversationContext())
            await migrate.Database.MigrateAsync();
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.ToOffset(TimeSpan.FromHours(3.5)).DateTime);
        var expiry = today.AddDays(11);

        await using var market = database.CreateContext();
        var firstContract = SeedMarket(market, now, today, expiry);
        await market.SaveChangesAsync();
        market.ChangeTracker.Clear();

        var options = new OptionAnswersOptions { Enabled = true };
        var comparison = new OptionComparisonUseCase(new EfCoreOptionChainReader(market, TimeProvider.System), options);
        var saved = (await comparison.ExecuteAsync(new OptionComparisonQuery("اخابر", OptionComparisonView.Call, 1, expiry), default)).Comparison!;
        Assert.Equal(Contracts, saved.Views.Single(view => view.View == OptionComparisonView.Call).Expiries.Single().Rows.Count);

        var conversationId = Guid.NewGuid();
        var otherConversationId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        await using (var seed = database.CreateConversationContext())
        {
            foreach (var id in new[] { conversationId, otherConversationId })
                seed.Conversations.Add(new ConversationRow
                {
                    Id = id, TenantId = Tenant, ActorId = Actor, StartedAt = now, UpdatedAt = now, Title = "اختیار خرید اخابر"
                });
            var payload = JsonSerializer.Deserialize<AssistantMessagePayload>("""{"Version":1}""")! with { OptionComparison = saved };
            seed.Messages.Add(new MessageRow
            {
                Id = messageId, ConversationId = conversationId, Role = nameof(MessageRole.Assistant), Content = "متن پاسخ",
                CreatedAt = now, AssistantPayloadJson = JsonSerializer.Serialize(payload)
            });
            for (var index = 0; index < 40; index++)
                seed.Messages.Add(new MessageRow
                {
                    Id = Guid.NewGuid(), ConversationId = conversationId, Role = nameof(MessageRole.User), Content = "پرسش",
                    CreatedAt = now.AddSeconds(-index - 1)
                });
            await seed.SaveChangesAsync();
        }

        // A newer best ask, as the next order-book sync stores it.
        var level = await market.OptionOrderBookLevels.SingleAsync(row => row.TradingInstrumentId == firstContract && row.Level == 1);
        level.AskPrice = 777;
        level.ObservedAt = now.AddMinutes(1);
        await market.SaveChangesAsync();
        market.ChangeTracker.Clear();

        var commands = new CommandLog();
        await using var conversations = database.CreateConversationContext(commands);
        var useCase = new OptionAnswerRefreshUseCase(
            new ConversationRepository(conversations), new MessageRepository(conversations), comparison, options);
        var query = new OptionAnswerRefreshQuery(Tenant, Actor, conversationId, messageId);

        var result = await useCase.ExecuteAsync(query, default);

        Assert.Equal(OptionAnswerRefreshFailure.None, result.Failure);
        var rows = result.OptionComparison!.Views.Single(view => view.View == OptionComparisonView.Call).Expiries.Single().Rows;
        Assert.Equal(Contracts, rows.Count);
        Assert.Equal(777m, rows[0].FillPrice);
        Assert.Equal(expiry, result.OptionComparison.RequestedExpiryDate);

        // One query on Messages, by the message key inside its conversation; no write on any table.
        var messageReads = commands.Commands.Where(command => command.Contains("\"Messages\"", StringComparison.Ordinal)).ToArray();
        var messageRead = Assert.Single(messageReads);
        Assert.Contains("\"Id\" = @", messageRead, StringComparison.Ordinal);
        Assert.Contains("\"ConversationId\" = @", messageRead, StringComparison.Ordinal);
        Assert.Contains("LIMIT", messageRead, StringComparison.Ordinal);
        Assert.DoesNotContain(commands.Commands, command =>
            command.StartsWith("INSERT", StringComparison.OrdinalIgnoreCase) ||
            command.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase) ||
            command.StartsWith("DELETE", StringComparison.OrdinalIgnoreCase));

        // The message of another conversation of the same owner is not found.
        Assert.Equal(OptionAnswerRefreshFailure.NotFound,
            (await useCase.ExecuteAsync(query with { ConversationId = otherConversationId }, default)).Failure);

        // Non-functional requirement: under 100 ms on the server. Measured on 2026-12-02 with this test run alone:
        // median 78 ms, of which the comparison itself (unchanged by this change) takes 61 ms. Inside the whole suite,
        // where the other collections run at the same time, the same five runs took 131 to 286 ms. The assertion is
        // therefore a guard against a change of another order (500 ms on the fastest run), not the requirement; every
        // run is written to the test output. The test database opens a new connection for every command (no pool),
        // which production does not, so the timed runs use pooled connections as the API does.
        var pooled = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString) { Pooling = true }.ConnectionString;
        await using var pooledMarket = new FinancialIngestionDbContext(
            new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseNpgsql(pooled).Options);
        await using var pooledConversations = new ConversationDbContext(
            new DbContextOptionsBuilder<ConversationDbContext>().UseNpgsql(pooled).Options);
        var pooledComparison = new OptionComparisonUseCase(new EfCoreOptionChainReader(pooledMarket, TimeProvider.System), options);
        var pooledUseCase = new OptionAnswerRefreshUseCase(
            new ConversationRepository(pooledConversations), new MessageRepository(pooledConversations), pooledComparison, options);
        await pooledUseCase.ExecuteAsync(query, default);

        var whole = new List<double>();
        var comparisonOnly = new List<double>();
        var question = OptionAnswerRefreshRequest.ComparisonQueryOf(saved)!;
        for (var run = 0; run < 5; run++)
        {
            var started = Stopwatch.GetTimestamp();
            await pooledUseCase.ExecuteAsync(query, default);
            whole.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            started = Stopwatch.GetTimestamp();
            await pooledComparison.ExecuteAsync(question, default);
            comparisonOnly.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        var measured =
            $"Refresh: fastest {whole.Min():F1} ms, median {whole.Order().ElementAt(2):F1} ms ({Join(whole)}); " +
            $"the comparison alone: median {comparisonOnly.Order().ElementAt(2):F1} ms ({Join(comparisonOnly)}).";
        output.WriteLine(measured);
        Assert.True(whole.Min() < 500, measured);
        static string Join(IEnumerable<double> values) => string.Join(", ", values.Select(value => value.ToString("F1")));
    }

    private static Guid SeedMarket(FinancialIngestionDbContext db, DateTimeOffset now, DateOnly today, DateOnly expiry)
    {
        var underlying = Instrument(db, 1001, "اخابر", "IRO1MKBT0001", now);
        db.LatestMarketQuotes.Add(new LatestMarketQuoteRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, TradingInstrumentId = underlying,
            LatestPrice = 1654, SourceKind = "Intraday", TradingDate = today, AsOf = now
        });

        Guid first = default;
        for (var index = 0; index < Contracts; index++)
        {
            var instrument = Instrument(db, 200_000 + index, $"ضمخا{9000 + index}", $"IRO9MKBT{index:D4}", now);
            if (index == 0) first = instrument;
            db.OptionContracts.Add(new OptionContractRow
            {
                Id = Guid.NewGuid(), TradingInstrumentId = instrument, UnderlyingInstrumentId = underlying, Side = "Call",
                StrikePrice = 500 + index * 10, ExpiryDate = expiry, BeginDate = expiry.AddDays(-90), ContractSize = 1000,
                OpenInterest = 100, PreviousOpenInterest = 90, OpenInterestObservedAt = now, FirstSeenAt = now, LastSynchronizedAt = now
            });
            for (short level = 1; level <= 5; level++)
                db.OptionOrderBookLevels.Add(new OptionOrderBookLevelRow
                {
                    TradingInstrumentId = instrument, Level = level, BidPrice = 300 - level, BidVolume = 10, BidOrderCount = 1,
                    AskPrice = 310 + level, AskVolume = 10, AskOrderCount = 1, ProviderTime = new TimeOnly(10, 0), ObservedAt = now
                });
        }

        db.StockMarketSyncStates.Add(new StockMarketSyncStateRow
        {
            Dataset = "Tsetmc_OptionOrderBook", Watermark = now, LastRunStartedAt = now, LastRunCompletedAt = now
        });
        return first;
    }

    private static Guid Instrument(FinancialIngestionDbContext db, long code, string symbol, string isin, DateTimeOffset now)
    {
        var row = new TradingInstrumentRow
        {
            Id = Guid.NewGuid(), ProviderName = Provider, ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code, Symbol = symbol, InstrumentIsin = isin, IsActive = true, LastSynchronizedAt = now
        };
        db.TradingInstruments.Add(row);
        return row.Id;
    }

    private sealed class CommandLog : DbCommandInterceptor
    {
        private readonly List<string> commands = [];

        public IReadOnlyList<string> Commands { get { lock (commands) return [.. commands]; } }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            lock (commands) commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            lock (commands) commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
