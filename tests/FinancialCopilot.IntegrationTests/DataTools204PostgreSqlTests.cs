extern alias McpServer;

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FinancialCopilot.Application.DataTools;
using FinancialCopilot.Infrastructure.DataTools;
using FinancialCopilot.Infrastructure.DataTools.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SapioMcpHost = McpServer::SapioMcpHost;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 204 phase 1 against a real PostgreSQL: the EF market reader (calendar, provider preference, adjustments),
/// the screen over stored bars, the MCP client store and audit, and the MCP host end to end (401, tools, 503, 429).
/// </summary>
[Collection(DataTools204PostgreSqlCollection.Name)]
public sealed class DataTools204PostgreSqlTests(DataTools204PostgreSqlFixture fixture)
{
    private static readonly DateOnly AsOf = new(2026, 12, 9);
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 4, 30, 0, TimeSpan.Zero);

    [SkippableFact]
    public async Task Screen_over_stored_bars_matches_the_owner_question_and_prefers_the_direct_feed()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var seed = await SeedMarketAsync(database.ConnectionString);

        await using var context = Ingestion(database.ConnectionString);
        var time = new FixedTime(Now);
        var options = new DataToolsOptions();
        var reader = new EfMarketDataReader(context, new MarketCalendarCache(time), options,
            new DataToolsReadSettings(new TsetmcWebServiceOptions().ProviderName), time);
        var tool = new ScreenMarketTool(reader, new MarketAsOfResolver(reader, time), options);

        var response = await tool.ExecuteAsync(
            new ScreenMarketRequest("volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9"),
            CancellationToken.None);

        Assert.Null(response.Error);
        Assert.Equal("2026-12-09", response.AsOf!.TradingDate);
        Assert.Equal(3, response.UniverseCount);
        // «ب» has a second-provider row on the as-of day with a falling price; the direct feed row wins.
        Assert.Equal(["الف", "ب"], response.Rows.Select(row => row.Symbol));
        Assert.True(response.Rows.Single(row => row.Symbol == "الف").AdjustmentInWindow);

        var bars = await reader.GetLatestBarsAsync(seed.B, AsOf, 3, CancellationToken.None);
        Assert.Equal(3, bars.Count);
        Assert.Equal(103m, bars[0].Close);

        var days = await reader.GetTradingDaysAsync(AsOf, 30, CancellationToken.None);
        Assert.Equal(22, days.Count);
        Assert.DoesNotContain(new DateOnly(2026, 12, 11), days);
    }

    [SkippableFact]
    public async Task Client_store_keeps_only_the_token_hash_and_audit_pages_and_purges()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var context = Tools(database.ConnectionString);
        var store = new EfMcpClientStore(context);
        var admin = new McpClientAdministration(store, new FixedTime(Now));

        var created = await admin.CreateAsync(new CreateMcpClientRequest("Noavaran pilot", McpProfiles.NoavaranDemo), "owner",
            CancellationToken.None);

        Assert.Null(created.Error);
        var token = created.Token!;
        Assert.StartsWith(McpTokens.Prefix, token, StringComparison.Ordinal);
        await using (var connection = new NpgsqlConnection(database.ConnectionString))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT row_to_json(c)::text FROM \"McpClients\" c";
            var json = (string)(await command.ExecuteScalarAsync())!;
            Assert.DoesNotContain(token[McpTokens.Prefix.Length..], json, StringComparison.Ordinal);
        }

        var found = await store.FindByTokenHashAsync(McpTokens.Hash(token), CancellationToken.None);
        Assert.Equal(created.Client!.Id, found!.Id);
        Assert.Null(await store.FindByTokenHashAsync(McpTokens.Hash(token + "x"), CancellationToken.None));
        Assert.True(await admin.RevokeAsync(found.Id, "owner", CancellationToken.None));
        Assert.False((await store.FindByTokenHashAsync(McpTokens.Hash(token), CancellationToken.None))!.IsUsable(Now));

        var audit = new EfMcpCallAudit(context);
        for (var i = 0; i < 3; i++)
            await audit.WriteAsync(new McpToolCallRecord(found.Id, "screen_market", "expression=volume > 1", Now.AddDays(-i * 50),
                12, 4, "ok", null, $"corr-{i}"), CancellationToken.None);
        Assert.Equal(1, await audit.CountSinceAsync(found.Id, Now.AddDays(-1), CancellationToken.None));
        var page = await audit.ListAsync(new McpCallQuery(found.Id, null, null, null, null, 1, 2), CancellationToken.None);
        Assert.Equal(3, page.Total);
        Assert.Equal(2, page.Items.Count);
        Assert.Equal("Noavaran pilot", page.Items[0].ClientName);
        Assert.Equal(2, await audit.PurgeOlderThanAsync(Now.AddDays(-10), CancellationToken.None));
    }

    [SkippableFact]
    public async Task Mcp_host_needs_a_token_lists_tools_screens_and_audits()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await SeedMarketAsync(database.ConnectionString);
        string token;
        await using (var context = Tools(database.ConnectionString))
        {
            var created = await new McpClientAdministration(new EfMcpClientStore(context), TimeProvider.System)
                .CreateAsync(new CreateMcpClientRequest("test", McpProfiles.InternalTest, RequestsPerMinute: 3), "owner",
                    CancellationToken.None);
            token = created.Token!;
        }

        await using var app = await StartHostAsync(database.ConnectionString, enabled: true);
        using var client = app.GetTestClient();

        var anonymous = await client.SendAsync(Rpc("tools/list", new JsonObject()));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var wrong = await client.SendAsync(Rpc("tools/list", new JsonObject(), McpTokens.Prefix + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var list = await ResultAsync(await client.SendAsync(Rpc("tools/list", new JsonObject(), token)));
        var names = list["tools"]!.AsArray().Select(tool => tool!["name"]!.GetValue<string>()).Order().ToArray();
        Assert.Equal(["describe_filter_language", "get_daily_bars", "get_market_day", "screen_market", "search_symbols"], names);

        var screen = await ResultAsync(await client.SendAsync(Rpc("tools/call", new JsonObject
        {
            ["name"] = "screen_market",
            ["arguments"] = new JsonObject
            {
                ["expression"] = "volume > 2*avg(volume,20) and close_pct[1] > 1 and close_pct > 0 and value > 5e9",
                ["asOf"] = "1405/09/18"
            }
        }, token)));
        Assert.False(screen["isError"]?.GetValue<bool>() == true, screen.ToJsonString());
        var payload = JsonNode.Parse(screen["content"]![0]!["text"]!.GetValue<string>())!;
        Assert.Equal("2026-12-09", payload["asOf"]!["tradingDate"]!.GetValue<string>());
        Assert.Equal(2, payload["rows"]!.AsArray().Count);

        var bad = await ResultAsync(await client.SendAsync(Rpc("tools/call", new JsonObject
        {
            ["name"] = "screen_market",
            ["arguments"] = new JsonObject { ["expression"] = "price > 1" }
        }, token)));
        Assert.True(bad["isError"]!.GetValue<bool>());
        Assert.Contains("expression_ambiguous_name", bad["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);

        // RequestsPerMinute = 3: three requests above were authenticated, the fourth is limited.
        var limited = await client.SendAsync(Rpc("tools/list", new JsonObject(), token));
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);

        await using var check = Tools(database.ConnectionString);
        var calls = await check.McpToolCalls.AsNoTracking().OrderBy(call => call.Id).ToListAsync();
        Assert.Equal(2, calls.Count);
        Assert.Equal("ok", calls[0].Outcome);
        Assert.Equal("error", calls[1].Outcome);
        Assert.Equal("expression_ambiguous_name", calls[1].ErrorCode);
        Assert.DoesNotContain(calls, call => call.ArgumentSummary.Contains(McpTokens.Prefix, StringComparison.Ordinal));
    }

    [SkippableFact]
    public async Task Mcp_host_switched_off_answers_503_but_stays_healthy()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var app = await StartHostAsync(database.ConnectionString, enabled: false);
        using var client = app.GetTestClient();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.SendAsync(Rpc("tools/list", new JsonObject()))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
    }

    private static async Task<WebApplication> StartHostAsync(string connectionString, bool enabled)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:FinancialCopilot"] = connectionString,
            ["DataTools:Mcp:Enabled"] = enabled ? "true" : "false"
        });
        builder.Services.AddSingleton<TimeProvider>(new FixedTime(Now));
        SapioMcpHost.Configure(builder);
        var app = builder.Build();
        SapioMcpHost.Map(app);
        await app.StartAsync();
        return app;
    }

    private static int rpcId;

    private static HttpRequestMessage Rpc(string method, JsonObject parameters, string? token = null)
    {
        var body = new JsonObject
        {
            ["jsonrpc"] = "2.0",
            ["id"] = Interlocked.Increment(ref rpcId),
            ["method"] = method,
            ["params"] = parameters
        };
        var request = new HttpRequestMessage(HttpMethod.Post, SapioMcpHost.McpPath)
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        request.Headers.Add("MCP-Protocol-Version", "2025-06-18");
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>The JSON-RPC result, from a JSON body or the first SSE <c>data:</c> line.</summary>
    private static async Task<JsonNode> ResultAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {text}");
        var json = text.TrimStart().StartsWith('{')
            ? text
            : text.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];
        var node = JsonNode.Parse(json)!;
        Assert.True(node["error"] is null, json);
        return node["result"]!;
    }

    private sealed record Seeded(Guid A, Guid B, Guid C);

    /// <summary>
    /// 22 trading days ending 2026-12-09 (Sat–Wed) in the calendar table; three shares and an ETF. «الف» and «ب»
    /// match the owner's question (value 9e9 / 7e9); «ج» has a small value. «ب» also has an older second-provider row
    /// on the as-of day that would fail <c>close_pct &gt; 0</c>. «الف» has an verified capital increase in the window.
    /// </summary>
    private static async Task<Seeded> SeedMarketAsync(string connectionString)
    {
        await using var context = Ingestion(connectionString);
        var days = new List<DateOnly>();
        for (var day = AsOf; days.Count < 22; day = day.AddDays(-1))
            if (day.DayOfWeek is not (DayOfWeek.Thursday or DayOfWeek.Friday))
                days.Add(day);

        foreach (var day in days)
            context.MarketCalendarDays.Add(new MarketCalendarDayRow { TradingDate = day, HasTrades = true, TradeRows = 500, CheckedAt = Now });
        // A Thursday row without trades is not a trading day.
        context.MarketCalendarDays.Add(new MarketCalendarDayRow { TradingDate = new DateOnly(2026, 12, 11), HasTrades = false, CheckedAt = Now });

        var direct = new TsetmcWebServiceOptions().ProviderName;
        var a = Instrument(context, "IRO1AAAA0001", "الف", 1);
        var b = Instrument(context, "IRO1BBBB0001", "ب", 2);
        var c = Instrument(context, "IRO1CCCC0001", "ج", 3);
        var etf = Instrument(context, "IRT1ETFX0001", "صندوق", 4);
        foreach (var (id, todayValue) in new[] { (a, 9e9m), (b, 7e9m), (c, 1e9m), (etf, 9e9m) })
        {
            for (var i = 0; i < days.Count; i++)
            {
                var close = i switch { 0 => 103m, 1 => 102m, _ => 100m };
                var yesterday = i switch { 0 => 102m, 1 => 100m, _ => 100m };
                context.DailyInstrumentTrades.Add(Trade(direct, id, days[i], close, yesterday, i == 0 ? 5_000 : 1_000,
                    i == 0 ? todayValue : 1e9m, Now.AddDays(-i)));
            }
        }

        context.DailyInstrumentTrades.Add(Trade("OtherProvider", b, days[0], 99m, 102m, 5_000, 7e9m, Now.AddHours(1)));
        context.PriceAdjustmentEvents.Add(new PriceAdjustmentEventRow
        {
            Id = Guid.NewGuid(),
            InsCode = 1,
            TradingInstrumentId = null,
            SourceDate = days[5],
            ExDate = days[5],
            Factor = 0.8m,
            Status = "Verified",
            Revision = 1,
            Flow = 1,
            AdjustedPrice = 80,
            UnadjustedPrice = 100,
            FirstSeenAt = Now,
            LastSeenAt = Now
        });
        await context.SaveChangesAsync();
        return new Seeded(a, b, c);
    }

    private static Guid Instrument(FinancialIngestionDbContext context, string isin, string symbol, long code)
    {
        var id = Guid.NewGuid();
        context.TradingInstruments.Add(new TradingInstrumentRow
        {
            Id = id,
            ProviderName = new TsetmcWebServiceOptions().ProviderName,
            ExternalInstrumentId = Guid.NewGuid(),
            InstrumentCode = code,
            InstrumentIsin = isin,
            Symbol = symbol,
            Name = symbol + " نام",
            MarketCode = "TSE",
            InstrumentKind = "A",
            IsActive = true,
            SourceChangedAt = Now,
            LastSynchronizedAt = Now
        });
        return id;
    }

    private static DailyInstrumentTradeRow Trade(string provider, Guid instrument, DateOnly day, decimal close, decimal yesterday,
        decimal volume, decimal value, DateTimeOffset insertedAt) => new()
    {
        Id = Guid.NewGuid(),
        ProviderName = provider,
        ExternalTradeId = Guid.NewGuid(),
        TradingInstrumentId = instrument,
        TradingDate = day,
        ClosingPrice = close,
        LastTradedPrice = close,
        PriceChange = close - yesterday,
        PriceYesterday = yesterday,
        PriceFirst = yesterday,
        PriceMax = close + 1,
        PriceMin = yesterday - 1,
        TotalTransactions = 50,
        Volume = volume,
        TotalCapital = value,
        SourceInsertedAt = insertedAt
    };

    private static FinancialIngestionDbContext Ingestion(string connectionString) =>
        new(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseNpgsql(connectionString).Options);

    private static DataToolsDbContext Tools(string connectionString) =>
        new(new DbContextOptionsBuilder<DataToolsDbContext>().UseNpgsql(connectionString).Options);

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

[CollectionDefinition(Name)]
public sealed class DataTools204PostgreSqlCollection : ICollectionFixture<DataTools204PostgreSqlFixture>
{
    public const string Name = "Feature 204 local PostgreSQL";
}

/// <summary>Creates one migrated database per test (ingestion, provider and Data Tools contexts).</summary>
public sealed class DataTools204PostgreSqlFixture : IAsyncLifetime
{
    private readonly FinancialStatementValueSearch131PostgreSqlFixture inner = new();

    public Task InitializeAsync() => inner.InitializeAsync();

    public Task DisposeAsync() => inner.DisposeAsync();

    public async Task<LocalPostgreSqlTestDatabase> CreateDatabaseAsync()
    {
        var database = await inner.CreateDatabaseAsync();
        await using var context = new DataToolsDbContext(new DbContextOptionsBuilder<DataToolsDbContext>()
            .UseNpgsql(database.ConnectionString).Options);
        await context.Database.MigrateAsync();
        return database;
    }
}
