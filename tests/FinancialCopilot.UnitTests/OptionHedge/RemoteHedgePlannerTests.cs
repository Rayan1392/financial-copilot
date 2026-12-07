using System.Net;
using System.Net.Http.Json;
using FinancialCopilot.Application.FinancialData.Options.Hedging;
using FinancialCopilot.Domain.Financial.Options.Analytics;
using FinancialCopilot.Domain.Financial.Options.Hedging;
using FinancialCopilot.HedgeSolver.Contracts;
using FinancialCopilot.Infrastructure.Financial.Options.Hedging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinancialCopilot.UnitTests.OptionHedge;

/// <summary>
/// OQ-412: the API's adapter to the solver service. A valid answer is used; a busy, failing, slow, corrupt or mismatched
/// answer falls back to the in-process planner; repeated failures open the circuit; inputs never reach the URL or a log.
/// </summary>
public sealed class RemoteHedgePlannerTests
{
    private static readonly OptionTradingCosts Costs = new(0.001m, 0.0005m, 0.005m);
    private static readonly OptionHedgeOptions Options = new()
    {
        SolverServiceUrl = "http://hedge-solver:8080",
        SolverServiceTimeBudgetMilliseconds = 100,
        SolverServiceTimeoutMarginMilliseconds = 100
    };

    [Fact]
    public async Task AValidAnswer_IsUsed_AndTheInputTravelsOnlyInThePostBody()
    {
        var input = Input();
        var served = await Local().PlanAsync(input, default);
        var handler = new Handler(_ => Json(HedgePlanWireMapper.ToWire(served) with { NodesUsed = 123_456 }));
        var logs = new ListLogger();

        var plan = await Planner(handler, new HedgeSolverCircuit(TimeProvider.System), logs).PlanAsync(input, default);

        Assert.Equal(123_456, plan.NodesUsed);
        Assert.Equal(served.Expiries[0].MaximumProtection.Solution!.Contracts, plan.Expiries[0].MaximumProtection.Solution!.Contracts);
        var call = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, call.Method);
        Assert.Equal("/v1/hedge-plans", call.Uri.AbsolutePath);
        Assert.Empty(call.Uri.Query);
        Assert.Contains("\"holdingShares\":150000", call.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(logs.Lines, line => line.Contains("150000", StringComparison.Ordinal) || line.Contains("150,000", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task AnErrorStatus_FallsBackToTheInProcessPlanner(HttpStatusCode status)
    {
        var plan = await Planner(new Handler(_ => new HttpResponseMessage(status)), new HedgeSolverCircuit(TimeProvider.System), new ListLogger())
            .PlanAsync(Input(), default);

        Assert.Contains(plan.Expiries, expiry => expiry.HasHedge);
    }

    [Fact]
    public async Task ACorruptOrMismatchedAnswer_FallsBack()
    {
        var input = Input();
        var served = HedgePlanWireMapper.ToWire(await Local().PlanAsync(input, default));
        var mismatched = served with { Expiries = [served.Expiries[0] with { ItemsFingerprint = "AB" }, .. served.Expiries.Skip(1)] };

        foreach (var answer in new Func<HttpResponseMessage>[]
                 {
                     () => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{oops", System.Text.Encoding.UTF8, "application/json") },
                     () => Json(mismatched)
                 })
        {
            var plan = await Planner(new Handler(_ => answer()), new HedgeSolverCircuit(TimeProvider.System), new ListLogger()).PlanAsync(input, default);
            Assert.Equal(served.Expiries[0].MaximumProtection.Contracts, plan.Expiries[0].MaximumProtection.Solution!.Contracts);
        }
    }

    [Fact]
    public async Task ASlowService_IsAbandonedAfterTheBudgetPlusMargin()
    {
        var handler = new Handler(async token =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var started = TimeProvider.System.GetTimestamp();

        var plan = await Planner(handler, new HedgeSolverCircuit(TimeProvider.System), new ListLogger()).PlanAsync(Input(), default);

        Assert.True(TimeProvider.System.GetElapsedTime(started) < TimeSpan.FromSeconds(5));
        Assert.Contains(plan.Expiries, expiry => expiry.HasHedge);
    }

    [Fact]
    public async Task RepeatedFailures_OpenTheCircuit_AndABusyAnswerDoesNot()
    {
        var circuit = new HedgeSolverCircuit(TimeProvider.System);
        var busy = new Handler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        for (var i = 0; i < 5; i++)
        {
            await Planner(busy, circuit, new ListLogger()).PlanAsync(Input(), default);
        }

        Assert.Equal(5, busy.Calls.Count);

        var failing = new Handler(new Func<CancellationToken, HttpResponseMessage>(_ => throw new HttpRequestException("refused")));
        for (var i = 0; i < 5; i++)
        {
            await Planner(failing, circuit, new ListLogger()).PlanAsync(Input(), default);
        }

        Assert.Equal(HedgeSolverCircuit.FailureThreshold, failing.Calls.Count);
    }

    private static LocalHedgePlanner Local() => new(new BranchAndBoundHedgeSolver(), new OptionHedgeOptions(), TimeProvider.System);

    private static RemoteHedgePlanner Planner(Handler handler, HedgeSolverCircuit circuit, ILogger<RemoteHedgePlanner> logger) =>
        new(new HttpClient(handler) { BaseAddress = new Uri(Options.SolverServiceUrl!) }, Local(), Options, circuit, logger);

    private static HttpResponseMessage Json(HedgePlanResponseDto dto) =>
        new(HttpStatusCode.OK) { Content = JsonContent.Create(dto, options: HedgePlanWire.JsonOptions) };

    private static HedgePlanningInput Input()
    {
        HedgePutQuote Put(string symbol, long strike, params (long Price, long Contracts)[] asks) =>
            new(symbol, strike, 1_000, asks.Select(level => new HedgeAskLevel(level.Price, level.Contracts)).ToList());

        var request = new HedgeRequest(150_000, 1_600, 1_700, null, null);
        return new HedgePlanningInput(
            request,
            Costs,
            [new HedgeExpiryQuotes(new DateOnly(2027, 2, 5), 40, [Put("A", 1_500, (40, 100), (45, 200)), Put("B", 1_700, (135, 80))])],
            null);
    }

    private sealed record Call(HttpMethod Method, Uri Uri, string Body);

    private sealed class Handler(Func<CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        public Handler(Func<CancellationToken, HttpResponseMessage> answer)
            : this(token => Task.FromResult(answer(token)))
        {
        }

        public List<Call> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add(new Call(request.Method, request.RequestUri!, body));
            return await answer(cancellationToken);
        }
    }

    private sealed class ListLogger : ILogger<RemoteHedgePlanner>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => NullLogger.Instance.BeginScope(state);

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}
