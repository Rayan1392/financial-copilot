using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 196 host: the recalculation use case replaced by a recorder; every log line captured.</summary>
public class OptionSelection196ApiFactory : AuthenticationApiFactory
{
    public ScriptedRecalculation UseCase { get; } = new();
    public ConcurrentQueue<string> Logs { get; } = new();
    protected virtual int PerMinute => 50;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("OptionSelection:RecalculationsPerMinute", PerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IOptionSelectionRecalculationUseCase>();
            services.AddSingleton<IOptionSelectionRecalculationUseCase>(UseCase);
            // The host logs through Serilog; the controller's own logger is captured here.
            services.AddSingleton<ILogger<FinancialCopilot.API.Controllers.OptionSelectionRecalculationController>>(
                new Capture.Logger<FinancialCopilot.API.Controllers.OptionSelectionRecalculationController>(Logs));
        });
    }

    public sealed class ScriptedRecalculation : IOptionSelectionRecalculationUseCase
    {
        public ConcurrentQueue<OptionSelectionRecalculationQuery> Queries { get; } = new();
        public OptionSelectionRecalculationFailure Next { get; set; } = OptionSelectionRecalculationFailure.NotFound;

        public Task<OptionSelectionRecalculationResult> ExecuteAsync(OptionSelectionRecalculationQuery query, CancellationToken cancellationToken)
        {
            Queries.Enqueue(query);
            return Task.FromResult(new OptionSelectionRecalculationResult(Next));
        }
    }

    private static class Capture
    {
        public sealed class Logger<T>(ConcurrentQueue<string> lines) : ILogger<T>
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue(formatter(state, exception));
        }
    }
}

public sealed class OptionSelection196LimitedApiFactory : OptionSelection196ApiFactory
{
    protected override int PerMinute => 2;
}

/// <summary>Feature 196 task 8.2: route, owner identity from the token, status codes, rate limit and no inputs in logs.</summary>
public sealed class OptionSelection196RecalculateEndpointTests(OptionSelection196ApiFactory factory, OptionSelection196LimitedApiFactory limited)
    : IClassFixture<OptionSelection196ApiFactory>, IClassFixture<OptionSelection196LimitedApiFactory>
{
    private static string Route(Guid conversation, Guid message) =>
        $"/api/ai/v1/conversations/{conversation}/messages/{message}/option-selection/recalculate";

    [Fact]
    public async Task Guests_are_refused()
    {
        using var guest = factory.CreateClient();

        var response = await guest.PostAsJsonAsync(Route(Guid.NewGuid(), Guid.NewGuid()), new { allocationRial = 1_000_000 });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData(OptionSelectionRecalculationFailure.NotFound, HttpStatusCode.NotFound)]
    [InlineData(OptionSelectionRecalculationFailure.InvalidInput, HttpStatusCode.BadRequest)]
    [InlineData(OptionSelectionRecalculationFailure.SnapshotExpired, HttpStatusCode.Gone)]
    [InlineData(OptionSelectionRecalculationFailure.NoSelectionAnswer, HttpStatusCode.Conflict)]
    [InlineData(OptionSelectionRecalculationFailure.SwitchedOff, HttpStatusCode.ServiceUnavailable)]
    public async Task Outcomes_map_to_status_codes(OptionSelectionRecalculationFailure failure, HttpStatusCode expected)
    {
        factory.UseCase.Next = failure;
        using var client = Client(factory);

        var response = await client.PostAsJsonAsync(Route(Guid.NewGuid(), Guid.NewGuid()), new { allocationRial = 987_654_321 });

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task The_body_reaches_the_use_case_and_never_the_logs()
    {
        factory.UseCase.Next = OptionSelectionRecalculationFailure.SnapshotExpired;
        using var client = Client(factory);
        var conversation = Guid.NewGuid();

        await client.PostAsJsonAsync(Route(conversation, Guid.NewGuid()), new { allocationRial = 765_432_109, scenarioMove = 0.137 });

        var query = factory.UseCase.Queries.Last(item => item.ConversationId == conversation);
        Assert.Equal(765_432_109m, query.AllocationRial);
        Assert.Equal(0.137m, query.ScenarioMove);
        Assert.NotEqual(Guid.Empty, query.ActorId);
        Assert.DoesNotContain(factory.Logs, line => line.Contains("765432109") || line.Contains("765,432,109") || line.Contains("0.137"));
        Assert.Contains(factory.Logs, line => line.Contains("Option selection recalculation: outcome snapshot_expired"));
    }

    [Fact]
    public async Task The_card_has_its_own_rate_limit()
    {
        limited.UseCase.Next = OptionSelectionRecalculationFailure.NotFound;
        using var client = Client(limited);
        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < 3; call++)
            statuses.Add((await client.PostAsJsonAsync(Route(Guid.NewGuid(), Guid.NewGuid()), new { allocationRial = 1_000_000 })).StatusCode);

        Assert.Equal([HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.TooManyRequests], statuses);
    }

    private static HttpClient Client(OptionSelection196ApiFactory host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", host.CreateWebAppToken(includeTenant: true));
        return client;
    }
}
