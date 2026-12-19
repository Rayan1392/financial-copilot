using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.Evaluation;
using FinancialCopilot.Application.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 217 host with the eval endpoint switched on and the runner replaced by a recorder.</summary>
public class FrontDoorEvalOnApiFactory : AuthenticationApiFactory
{
    public RecordingFrontDoorRunner Runner { get; } = new();

    protected virtual bool Enabled => true;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("SemanticFrontDoor:EvalEnabled", Enabled ? "true" : "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFrontDoorEvalRunner>();
            services.AddSingleton<IFrontDoorEvalRunner>(Runner);
        });
    }

    public sealed class RecordingFrontDoorRunner : IFrontDoorEvalRunner
    {
        public int Starts { get; private set; }
        public bool Running { get; set; }

        public FrontDoorEvalStatus Status => new(Running, null, null);

        public (FrontDoorEvalStartOutcome Outcome, string? Reason, string? RunId) Start(FrontDoorEvalRequest request, Guid tenantId, string actor)
        {
            if (FrontDoorEvalRequestRules.Validate(request, 600) is { } invalid)
                return (FrontDoorEvalStartOutcome.Invalid, invalid, null);
            if (Running)
                return (FrontDoorEvalStartOutcome.AlreadyRunning, null, null);
            Starts++;
            Running = true;
            return (FrontDoorEvalStartOutcome.Started, null, "fd-test");
        }

        public bool Cancel()
        {
            var was = Running;
            Running = false;
            return was;
        }
    }
}

/// <summary>The same host with the switch at its default (off).</summary>
public sealed class FrontDoorEvalOffApiFactory : FrontDoorEvalOnApiFactory
{
    protected override bool Enabled => false;
}

/// <summary>Feature 217 phase 0 (AC-6): the eval endpoint is off by default, admin-only, validated and one run at a time.</summary>
public sealed class AdminFrontDoorEval217EndpointTests(FrontDoorEvalOnApiFactory on, FrontDoorEvalOffApiFactory off)
    : IClassFixture<FrontDoorEvalOnApiFactory>, IClassFixture<FrontDoorEvalOffApiFactory>
{
    private const string Route = "/api/v1/admin/front-door/eval";

    [Fact]
    public async Task SwitchedOff_EveryVerbAnswers404()
    {
        using var admin = Client(off, FinancialCopilotPermissions.DataSyncManage);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync(Route, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(Route)).StatusCode);
        Assert.Equal(0, off.Runner.Starts);
    }

    [Fact]
    public async Task OnlyDataAdminsMayCallIt()
    {
        using var anonymous = on.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(Route, ValidRequest())).StatusCode);

        using var user = Client(on, FinancialCopilotPermissions.AdminUsersRead);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync(Route, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync(Route)).StatusCode);
    }

    [Fact]
    public async Task StartsOnce_RefusesASecondRun_RejectsBadRequests_AndCancels()
    {
        on.Runner.Running = false;
        using var admin = Client(on, FinancialCopilotPermissions.DataSyncManage);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Route, new FrontDoorEvalRequest("dev", Items: []))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Route, ValidRequest() with { Dataset = "prod" })).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsJsonAsync(Route, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync(Route, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await admin.DeleteAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(Route)).StatusCode);
    }

    [Fact]
    public void TheRealWiring_BuildsTheReaderAndThePrompt()
    {
        using var scope = off.Services.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<FrontDoorEvaluation>());
        var prompt = scope.ServiceProvider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.IFrontDoorPromptSource>().Current;
        Assert.Contains(prompt.Intents, intent => intent.Definition.Code == "market.sales_growth_screen" && intent.Executable);
        Assert.Contains(prompt.Intents, intent => intent.Definition.Code == "market.value" && !intent.Executable);
        Assert.False(scope.ServiceProvider.GetRequiredService<FinancialCopilot.Application.AI.SemanticIntent.FrontDoor.SemanticFrontDoorOptions>().EvalEnabled);
    }

    private static FrontDoorEvalRequest ValidRequest() => new("smoke", Items:
    [
        new FrontDoorEvalItem("q1", "ارزش معاملات اخابر؟", new FrontDoorEvalSnapshot(new DateOnly(2026, 12, 18)),
            new FrontDoorGold(FrontDoorEvalOutcomes.Unsupported, "market"))
    ]);

    private static HttpClient Client(AuthenticationApiFactory factory, params string[] permissions)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", factory.CreateWebAppToken(includeTenant: true, permissions: permissions));
        return client;
    }
}
