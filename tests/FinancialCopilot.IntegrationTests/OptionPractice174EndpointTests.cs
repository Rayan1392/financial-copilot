using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.OptionPractice;
using FinancialCopilot.Domain.OptionPractice;
using FinancialCopilot.Infrastructure.Authentication.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 174: who may call the practice API, what it answers and which code says why it refused.</summary>
public sealed class OptionPractice174EndpointTests
{
    private const string Me = "/api/v1/option-practice/me";
    private const string EndOfDay = "/api/v1/admin/option-practice/end-of-day";
    private const string Summary = "/api/v1/admin/option-practice/summary";
    private static readonly string Id = Guid.NewGuid().ToString();

    /// <summary>Every user route, with a body that is valid.</summary>
    private static readonly (HttpMethod Method, string Path, object? Body)[] Routes =
    [
        (HttpMethod.Get, Me, null),
        (HttpMethod.Post, Me + "/account", null),
        (HttpMethod.Get, Me + "/quote?contract=x", null),
        (HttpMethod.Post, Me + "/orders", Body()),
        (HttpMethod.Delete, $"{Me}/orders/{Id}", null),
        (HttpMethod.Put, $"{Me}/positions/{Id}/exercise-request", new { acceptLoss = false }),
        (HttpMethod.Delete, $"{Me}/positions/{Id}/exercise-request", null),
        (HttpMethod.Get, Me + "/history?kind=orders", null),
        (HttpMethod.Post, Me + "/reset", new { cycle = 1 }),
        (HttpMethod.Delete, Me, new { confirmation = "حذف" }),
        (HttpMethod.Get, Me + "/underlyings", null),
        (HttpMethod.Get, Me + "/chain?underlying=" + Uri.EscapeDataString("اخابر"), null)
    ];

    /// <summary>Routes that read shared market data and belong to no account: the quote, the underlyings, the chain.</summary>
    private const int SharedRoutes = 3;

    [Fact]
    public async Task SwitchedOff_EveryUserRouteAnswers503()
    {
        using var factory = new Factory(enabled: false);
        using var client = User(factory);
        foreach (var route in Routes)
        {
            using var response = await SendAsync(client, route);
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "option_practice_off"), (response.StatusCode, await CodeAsync(response)));
        }

        Assert.Empty(factory.Practice.Actors);
    }

    [Fact]
    public async Task AnonymousAndApiClient_AreRefusedEverywhere()
    {
        using var factory = new Factory(enabled: true);
        using var anonymous = factory.CreateClient();
        using var api = factory.CreateClient();
        api.DefaultRequestHeaders.Add("X-Api-Key", AuthenticationApiFactory.ApiKey);
        foreach (var route in Routes)
        {
            using var first = await SendAsync(anonymous, route);
            using var second = await SendAsync(api, route);
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (first.StatusCode, second.StatusCode));
        }

        Assert.Empty(factory.Practice.Actors);
    }

    [Fact]
    public async Task EveryRoute_ActsOnTheCallersOwnAccount_AndIsNeverCached()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        foreach (var route in Routes)
        {
            using var response = await SendAsync(client, route);
            Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        }

        Assert.All(factory.Practice.Actors, actor =>
            Assert.Equal((AuthenticationApiFactory.TenantId, AuthenticationApiFactory.UserId), actor));
        // Every route except those of shared market data, which belong to nobody.
        Assert.Equal(Routes.Length - SharedRoutes, factory.Practice.Actors.Count);
    }

    [Fact]
    public async Task User_StartsAndOrders()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);

        using var missing = await client.GetAsync(Me);
        Assert.Equal((HttpStatusCode.NotFound, "not_started"), (missing.StatusCode, await CodeAsync(missing)));
        using var started = await client.PostAsync(Me + "/account", null);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        using var placed = await client.PostAsJsonAsync(Me + "/orders", Body());
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var order = await placed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("pending", "buy"), (order.GetProperty("status").GetString(), order.GetProperty("action").GetString()));
        Assert.Equal(JsonValueKind.Null, order.GetProperty("outcome").ValueKind);

        factory.Practice.Replayed = true;
        using var again = await client.PostAsJsonAsync(Me + "/orders", Body());
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(PracticeOrderAction.Buy, factory.Practice.Placed!.Action);
        using var sell = await client.PostAsJsonAsync(Me + "/orders", Body(action: "sell"));
        Assert.Equal(PracticeOrderAction.Sell, factory.Practice.Placed!.Action);
    }

    [Theory]
    [InlineData(PracticeRejection.QuantityOutOfRange, 422, "quantity_out_of_range")]
    [InlineData(PracticeRejection.InsufficientCash, 422, "insufficient_cash")]
    [InlineData(PracticeRejection.UnderlyingNotQuoted, 422, "underlying_not_quoted")]
    [InlineData(PracticeRejection.ResetTooSoon, 422, "reset_too_soon")]
    [InlineData(PracticeRejection.LossNotAccepted, 422, "loss_not_accepted")]
    [InlineData(PracticeRejection.OrderNotFound, 404, "order_not_found")]
    [InlineData(PracticeRejection.NoOpenPosition, 404, "no_open_position")]
    [InlineData(PracticeRejection.OrderDecided, 409, "order_decided")]
    [InlineData(PracticeRejection.AwaitingJudgement, 409, "awaiting_judgement")]
    [InlineData(PracticeRejection.ExerciseClosed, 409, "exercise_closed")]
    public async Task Refusals_CarryTheirStatusAndCode_OnEveryWrite(PracticeRejection rejection, int status, string code)
    {
        using var factory = new Factory(enabled: true);
        factory.Practice.Refuse = rejection;
        using var client = User(factory);
        foreach (var route in Routes.Where(route =>
                     route.Path.Contains("/orders", StringComparison.Ordinal) || route.Path.Contains("/positions", StringComparison.Ordinal) ||
                     route.Path.EndsWith("/reset", StringComparison.Ordinal)))
        {
            using var response = await SendAsync(client, route);
            Assert.Equal((status, code), ((int)response.StatusCode, await CodeAsync(response)));
        }
    }

    [Fact]
    public async Task LossNotAccepted_CarriesTheEstimate()
    {
        using var factory = new Factory(enabled: true);
        factory.Practice.Refuse = PracticeRejection.LossNotAccepted;
        using var client = User(factory);
        using var response = await client.PutAsJsonAsync($"{Me}/positions/{Id}/exercise-request", new { acceptLoss = false });
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(-100_700m, problem.GetProperty("estimate").GetDecimal());
    }

    [Fact]
    public async Task Conflicts_OfTheKeyAndOfTwoWriters_Answer409()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        factory.Practice.Fail = PracticeFailure.IdempotencyKeyReused;
        using var reused = await client.PostAsJsonAsync(Me + "/orders", Body());
        Assert.Equal((HttpStatusCode.Conflict, "idempotency_key_reused"), (reused.StatusCode, await CodeAsync(reused)));
        factory.Practice.Conflict = true;
        using var conflict = await client.PostAsJsonAsync(Me + "/orders", Body());
        Assert.Equal((HttpStatusCode.Conflict, "try_again"), (conflict.StatusCode, await CodeAsync(conflict)));
    }

    [Fact]
    public async Task InvalidRequests_AreRefusedBeforeTheUseCase()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        object[] orders =
        [
            Body(key: "short"), Body(reason: new string('x', 501)), Body(action: "short"), Body(contract: new string('x', 65)), new { }
        ];
        foreach (var order in orders)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Me + "/orders", order)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(Me + "/reset", new { cycle = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(Me + "/orders/not-an-id")).StatusCode);
        using var unknown = await client.GetAsync(Me + "/quote?contract=" + new string('x', 65));
        Assert.Equal((HttpStatusCode.NotFound, "unknown_contract"), (unknown.StatusCode, await CodeAsync(unknown)));
        foreach (var query in new[] { "kind=accounts", "kind=1", "kind=orders&cursor=" + new string('x', 65) })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(Me + "/history?" + query)).StatusCode);
        using var erase = await SendAsync(client, (HttpMethod.Delete, Me, new { confirmation = "delete" }));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "confirmation_needed"), (erase.StatusCode, await CodeAsync(erase)));
        Assert.Empty(factory.Practice.Actors);
    }

    [Fact]
    public async Task Chain_AnswersTheSharedChain_WithMissingFiguresAsNull()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);

        var chain = await client.GetFromJsonAsync<JsonElement>(Me + "/chain?underlying=" + Uri.EscapeDataString("اخابر") + "&expiry=2026-12-09");

        Assert.Equal(("اخابر", "2026-12-09", 1400m, false), (chain.GetProperty("underlyingSymbol").GetString(),
            chain.GetProperty("expiry").GetString(), chain.GetProperty("atTheMoneyStrike").GetDecimal(),
            chain.GetProperty("figuresAvailable").GetBoolean()));
        var row = chain.GetProperty("rows")[0];
        Assert.Equal(JsonValueKind.Null, row.GetProperty("put").ValueKind);
        var call = row.GetProperty("call");
        Assert.Equal(("ضمخا9001", "call", 100m, 5.26m, 101m), (call.GetProperty("symbol").GetString(), call.GetProperty("side").GetString(),
            call.GetProperty("lastPrice").GetDecimal(), call.GetProperty("lastChangePercent").GetDecimal(), call.GetProperty("ask").GetDecimal()));
        Assert.Equal(JsonValueKind.Null, call.GetProperty("theoreticalValue").ValueKind);
        Assert.Equal(JsonValueKind.Null, call.GetProperty("closingPrice").ValueKind);
        Assert.Equal(("اخابر", (DateOnly?)new DateOnly(2026, 12, 9)), factory.Chains.Asked[^1]);
    }

    [Theory]
    [InlineData("", "", HttpStatusCode.BadRequest, "bad_chain_request")]
    [InlineData("x", "2026-13-01", HttpStatusCode.BadRequest, "bad_chain_request")]
    [InlineData("x", "1405/09/18", HttpStatusCode.BadRequest, "bad_chain_request")]
    [InlineData("ناشناخته", "", HttpStatusCode.NotFound, "unknown_underlying")]
    [InlineData("اخابر", "2027-01-01", HttpStatusCode.NotFound, "unknown_expiry")]
    [InlineData("کند", "", HttpStatusCode.ServiceUnavailable, "chain_unavailable")]
    public async Task Chain_Failures_CarryTheirStatusAndCode(string underlying, string expiry, HttpStatusCode status, string code)
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);

        using var response = await client.GetAsync(
            $"{Me}/chain?underlying={Uri.EscapeDataString(underlying)}&expiry={Uri.EscapeDataString(expiry)}");

        Assert.Equal((status, code), (response.StatusCode, await CodeAsync(response)));
    }

    [Fact]
    public async Task Chain_RefusesAnOverlongSymbolBeforeTheUseCase()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);

        using var response = await client.GetAsync($"{Me}/chain?underlying={Uri.EscapeDataString(new string('ا', 65))}");

        Assert.Equal((HttpStatusCode.BadRequest, "bad_chain_request"), (response.StatusCode, await CodeAsync(response)));
        Assert.Empty(factory.Chains.Asked);
    }

    [Fact]
    public async Task Underlyings_ListTheSymbolsAndTheSuggestedOne()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);

        var answer = await client.GetFromJsonAsync<JsonElement>(Me + "/underlyings");

        Assert.Equal(["اخابر", "فملی"], answer.GetProperty("symbols").EnumerateArray().Select(item => item.GetString()));
        Assert.Equal("فملی", answer.GetProperty("suggested").GetString());
        // The names are keyed by the symbol as it is, not camel-cased; a symbol without a name is left out.
        var names = answer.GetProperty("names").EnumerateObject().Select(item => (item.Name, item.Value.GetString())).ToArray();
        Assert.Equal([("اخابر", "مخابرات ایران")], names);
    }

    [Fact]
    public async Task Erase_AnswersNoContent()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        using var erased = await SendAsync(client, (HttpMethod.Delete, Me, new { confirmation = " حذف " }));
        Assert.Equal(HttpStatusCode.NoContent, erased.StatusCode);
    }

    [Fact]
    public async Task Writes_HaveTheirOwnRateLimit()
    {
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < 31; i++) answers.Add((await client.PostAsync(Me + "/account", null)).StatusCode);
        Assert.Equal(30, answers.TakeWhile(status => status == HttpStatusCode.OK).Count());
        Assert.Equal(HttpStatusCode.TooManyRequests, answers[^1]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Me)).StatusCode);
    }

    [Fact]
    public async Task Admin_NeedsDataAdmin_AndWorksWhileThePageIsOff()
    {
        using var factory = new Factory(enabled: false);
        using var user = User(factory);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsync(EndOfDay, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Summary)).StatusCode);
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true, dataAdmin: true));
        using var run = await admin.PostAsync(EndOfDay + "?date=2026-12-01", null);
        Assert.Equal(HttpStatusCode.OK, run.StatusCode);
        Assert.Equal(1, (await run.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("orders").GetProperty("depth_too_small").GetInt32());
        var summary = await admin.GetFromJsonAsync<JsonElement>(Summary);
        Assert.Equal((3, true), (summary.GetProperty("accounts").GetInt32(), summary.GetProperty("isBehind").GetBoolean()));
    }

    [Fact]
    public async Task ReasonText_IsInNoLogAndInNoAdminAnswer()
    {
        const string reason = "دلیل-خصوصی-کاربر";
        using var factory = new Factory(enabled: true);
        using var client = User(factory);
        await client.PostAsync(Me + "/account", null);
        using var placed = await client.PostAsJsonAsync(Me + "/orders", Body(reason: reason));
        Assert.Contains(reason, (await placed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("reason").GetString());
        factory.Practice.Conflict = true;
        await client.PostAsJsonAsync(Me + "/orders", Body(reason: reason));

        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true, dataAdmin: true));
        Assert.DoesNotContain(reason, (await admin.GetFromJsonAsync<JsonElement>(Summary)).ToString(), StringComparison.Ordinal);
        Assert.NotEmpty(factory.Log.Lines);
        Assert.DoesNotContain(factory.Log.Lines, line => line.Contains(reason, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Availability_SaysWhetherTheEntryPointsAreShown(bool enabled)
    {
        using var factory = new Factory(enabled);
        using var client = User(factory);
        var answer = await client.GetAsync("/api/ai/v1/capabilities/availability");
        // The route of the composer's availability; the practice flag travels with it.
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(enabled, (await answer.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("optionPractice").GetBoolean());
    }

    /// <summary>Task 6.1: the user role existed before the deploy and the user is already signed in.</summary>
    [Fact]
    public async Task UserFromBeforeTheDeploy_ReceivesThePermissions()
    {
        using var identity = new IdentityFactory();
        using var factory = identity.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<OptionPracticeOptions>();
            services.AddSingleton(new OptionPracticeOptions { Enabled = true });
            services.RemoveAll<IOptionPracticeUseCases>();
            services.AddSingleton<IOptionPracticeUseCases>(new FakePractice());
        }));
        using var client = factory.CreateClient();
        var email = $"practice-{Guid.NewGuid():N}@example.test";
        (await client.PostAsJsonAsync("/api/auth/v1/register", new { email, password = "StrongPassword!123" })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync("/api/auth/v1/email/verify", new { token = identity.EmailSender.LatestToken })).EnsureSuccessStatusCode();

        // As before the deploy: the role exists without the two permissions, and a session was made from it.
        string[] added = [FinancialCopilotPermissions.OptionPracticeReadSelf, FinancialCopilotPermissions.OptionPracticeWriteSelf];
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            var ids = await db.Permissions.Where(item => added.Contains(item.Code)).Select(item => item.Id).ToArrayAsync();
            Assert.Equal(2, ids.Length);
            await db.RolePermissions.Where(item => ids.Contains(item.PermissionId)).ExecuteDeleteAsync();
        }

        // The first sign-in of anybody after the deploy completes the role.
        using var login = await client.PostAsJsonAsync("/api/auth/v1/login", new { email, password = "StrongPassword!123" });
        var session = await login.Content.ReadFromJsonAsync<JsonElement>();
        var permissions = session.GetProperty("user").GetProperty("permissions").EnumerateArray().Select(item => item.GetString());
        Assert.Superset(added.ToHashSet(), permissions.OfType<string>().ToHashSet());
        Assert.Equal(HttpStatusCode.OK, await StartAsync(session.GetProperty("accessToken").GetString()!));

        // A token made before the deploy carries neither of them; a web user's defaults are added when it is read.
        Assert.Equal(HttpStatusCode.OK, await StartAsync(identity.CreateWebAppToken(
            includeTenant: true, permissions: [FinancialCopilotPermissions.WatchlistReadSelf])));

        async Task<HttpStatusCode> StartAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Me + "/account");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return (await client.SendAsync(request)).StatusCode;
        }
    }

    private static object Body(
        int quantity = 2, string key = "key-00001", string? reason = null, string action = "buy", string contract = "ضمخا9025") =>
        new { action, contractSymbol = contract, quantity, limitPrice = 150, reason, idempotencyKey = key };

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, (HttpMethod Method, string Path, object? Body) route)
    {
        using var request = new HttpRequestMessage(route.Method, route.Path);
        if (route.Body is not null) request.Content = JsonContent.Create(route.Body);
        return await client.SendAsync(request);
    }

    private static HttpClient User(Factory factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true));
        return client;
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private sealed class Factory(bool enabled) : AuthenticationApiFactory
    {
        public FakePractice Practice { get; } = new();
        public FakeChains Chains { get; } = new();
        public LineLog Log { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                // Serilog takes no providers; this host's log goes to the test instead.
                services.RemoveAll<ILoggerFactory>();
                services.AddSingleton<ILoggerFactory>(new LoggerFactory([Log]));
                services.RemoveAll<OptionPracticeOptions>();
                services.AddSingleton(new OptionPracticeOptions { Enabled = enabled });
                services.RemoveAll<IOptionPracticeUseCases>();
                services.AddSingleton<IOptionPracticeUseCases>(Practice);
                services.RemoveAll<IRunPracticeEndOfDayUseCase>();
                services.AddSingleton<IRunPracticeEndOfDayUseCase>(new FakeRun());
                services.RemoveAll<IGetPracticeAdminSummaryUseCase>();
                services.AddSingleton<IGetPracticeAdminSummaryUseCase>(new FakeSummary());
                services.RemoveAll<IGetPracticeChainUseCase>();
                services.AddSingleton<IGetPracticeChainUseCase>(Chains);
                services.RemoveAll<IGetPracticeUnderlyingsUseCase>();
                services.AddSingleton<IGetPracticeUnderlyingsUseCase>(new FakeUnderlyings());
            });
        }
    }

    /// <summary>The fixture leaves the local machine's mail password in place, which is not valid without its user name.</summary>
    private sealed class IdentityFactory : OwnedIdentityApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Authentication:Smtp:UserName"] = "", ["Authentication:Smtp:Password"] = "" }));
        }
    }

    private sealed class LineLog : ILoggerProvider, ILogger
    {
        private readonly List<string> _lines = [];

        public string[] Lines
        {
            get
            {
                lock (_lines) return [.. _lines];
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines) _lines.Add(formatter(state, exception) + exception);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeUnderlyings : IGetPracticeUnderlyingsUseCase
    {
        public Task<PracticeUnderlyings> ExecuteAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PracticeUnderlyings(
                ["اخابر", "فملی"], "فملی", new Dictionary<string, string> { ["اخابر"] = "مخابرات ایران" }));
    }

    private sealed class FakeChains : IGetPracticeChainUseCase
    {
        public List<(string Underlying, DateOnly? Expiry)> Asked { get; } = [];

        public Task<PracticeChainOutcome> ExecuteAsync(string underlyingSymbol, DateOnly? expiry, CancellationToken cancellationToken)
        {
            var key = PracticeChainKey.Of(underlyingSymbol, expiry);
            lock (Asked) Asked.Add((key.Underlying, key.Expiry));
            if (key.Underlying == "کند") throw new TimeoutException("test");
            if (key.Underlying != "اخابر") return Task.FromResult(new PracticeChainOutcome(null, PracticeChainFailure.UnknownUnderlying));
            var listed = new DateOnly(2026, 12, 9);
            if (expiry is { } wanted && wanted != listed)
                return Task.FromResult(new PracticeChainOutcome(null, PracticeChainFailure.UnknownExpiry));
            var call = new PracticeChainContract(
                Guid.NewGuid(), "ضمخا9001", PracticeOptionSide.Call, 1_400m, 1_000, new PracticeLevel(99m, 10, 101m, 12),
                new PracticeSessionPrices(new DateOnly(2026, 12, 1), 100m, null, 95m), 40);
            return Task.FromResult(new PracticeChainOutcome(
                new PracticeChain(
                    "اخابر", 1_480m, new DateOnly(2026, 12, 1), null, listed, [listed], [new PracticeChainRow(1_400m, call, null)], 1_400m,
                    DateTimeOffset.Parse("2026-12-01T08:00:00Z"), false, DateTimeOffset.Parse("2026-12-01T08:01:00Z")),
                PracticeChainFailure.None));
        }
    }

    private sealed class FakeRun : IRunPracticeEndOfDayUseCase
    {
        public Task<PracticeEndOfDayResult> ExecuteAsync(DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(new PracticeEndOfDayResult(
                date, date, 1, 0, new Dictionary<PracticeOrderOutcome, int> { [PracticeOrderOutcome.DepthTooSmall] = 1 }, 0, 0, false,
                TimeSpan.Zero));
    }

    private sealed class FakeSummary : IGetPracticeAdminSummaryUseCase
    {
        public Task<PracticeAdminSummary> ExecuteAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new PracticeAdminSummary(
                new PracticeCounts(3, 2, 1, 1, 4, 5), new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 2), true, new OptionPracticeOptions(),
                []));
    }

    private sealed class FakePractice : IOptionPracticeUseCases
    {
        private PracticeAccount? _account;

        public List<(Guid Tenant, Guid Actor)> Actors { get; } = [];
        public PlacePracticeOrderCommand? Placed { get; private set; }
        public PracticeRejection Refuse { get; set; }
        public PracticeFailure Fail { get; set; }
        public bool Replayed { get; set; }
        public bool Conflict { get; set; }

        public Task<PracticeAccountView?> GetAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.FromResult(_account is null ? null : View(_account));
        }

        public Task<PracticeAccountView> StartAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            _account ??= PracticeAccount.Start(Guid.NewGuid(), tenantId, actorId, new Rial(1_000_000_000m), Now);
            return Task.FromResult(View(_account));
        }

        public Task<PracticeQuoteView?> QuoteAsync(string contractSymbol, CancellationToken cancellationToken) =>
            Task.FromResult<PracticeQuoteView?>(null);

        public Task<PracticeOrderOutcomeView> PlaceAsync(PlacePracticeOrderCommand command, CancellationToken cancellationToken)
        {
            Actors.Add((command.TenantId, command.ActorId));
            Placed = command;
            if (Conflict) throw new PracticeConcurrencyException("test conflict");
            return Task.FromResult(Outcome(command));
        }

        public Task<PracticeOrderOutcomeView> CancelAsync(
            Guid tenantId, Guid actorId, Guid orderId, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.FromResult(Outcome(null));
        }

        public Task<PracticeExerciseOutcome> RequestExerciseAsync(
            Guid tenantId, Guid actorId, Guid positionId, bool acceptLoss, CancellationToken cancellationToken) =>
            WithdrawExerciseAsync(tenantId, actorId, positionId, cancellationToken);

        public Task<PracticeExerciseOutcome> WithdrawExerciseAsync(
            Guid tenantId, Guid actorId, Guid positionId, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.FromResult(Refuse == PracticeRejection.None
                ? new PracticeExerciseOutcome(null, PracticeFailure.None)
                : new PracticeExerciseOutcome(null, PracticeFailure.Rejected, Refuse, new Rial(-100_700m)));
        }

        public Task<PracticeHistoryPage?> HistoryAsync(
            Guid tenantId, Guid actorId, PracticeHistoryKind kind, string? cursor, int take, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.FromResult<PracticeHistoryPage?>(null);
        }

        public Task<PracticeResetOutcome> ResetAsync(Guid tenantId, Guid actorId, int expectedCycle, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.FromResult(Refuse != PracticeRejection.None
                ? new PracticeResetOutcome(null, PracticeFailure.Rejected, Refuse)
                : new PracticeResetOutcome(null, PracticeFailure.NotStarted));
        }

        public Task EraseAsync(Guid tenantId, Guid actorId, CancellationToken cancellationToken)
        {
            Actors.Add((tenantId, actorId));
            return Task.CompletedTask;
        }

        private static PracticeMoment Now => new(
            DateTimeOffset.Parse("2026-12-01T06:30:00Z"), new DateOnly(2026, 12, 1), new TimeOnly(10, 0));

        private static PracticeAccountView View(PracticeAccount account) =>
            new(account, Now.Date, Now.Date, [], [], new HashSet<Guid>(), new HashSet<Guid>(), true, false, false);

        private PracticeOrderOutcomeView Outcome(PlacePracticeOrderCommand? command)
        {
            if (Refuse != PracticeRejection.None) return new PracticeOrderOutcomeView(null, PracticeFailure.Rejected, Refuse);
            if (Fail != PracticeFailure.None) return new PracticeOrderOutcomeView(null, Fail);
            var account = PracticeAccount.Start(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new Rial(1_000_000_000m), Now);
            var contract = new PracticeContract(
                Guid.NewGuid(), "ضمخا9025", Guid.NewGuid(), "اخابر", false, PracticeOptionSide.Call, 1_400m, 1_000, new DateOnly(2027, 3, 1));
            return new PracticeOrderOutcomeView(
                account.PlaceBuy(
                    contract, command?.Quantity ?? 1, command?.LimitPrice ?? 1m, command?.Reason, "key-00001", Now.Date,
                    new PracticeFees(0.001m, 0.0005m, 0.005m), Now).Order,
                PracticeFailure.None, Replayed: Replayed);
        }
    }
}
