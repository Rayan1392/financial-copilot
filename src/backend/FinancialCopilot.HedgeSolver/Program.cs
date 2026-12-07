using FinancialCopilot.HedgeSolver;
using FinancialCopilot.HedgeSolver.Contracts;
using Microsoft.AspNetCore.Http.Features;

// Feature 188 (OQ-412): the separate hedge solver service. Internal network only; no published port.
if (args is ["--healthcheck"])
{
    // The runtime image has no curl or wget; the container healthcheck runs this mode instead.
    using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
    try
    {
        using var health = await probe.GetAsync(new Uri("http://127.0.0.1:8080" + HedgePlanWire.HealthPath));
        return health.IsSuccessStatusCode ? 0 : 1;
    }
    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
    {
        return 1;
    }
}

var builder = WebApplication.CreateBuilder(args);
var options = builder.Configuration.GetSection(HedgeSolverServiceOptions.SectionName).Get<HedgeSolverServiceOptions>()
    ?? new HedgeSolverServiceOptions();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<HedgePlanService>();
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = options.MaxRequestBytes);

var app = builder.Build();

app.MapGet(HedgePlanWire.HealthPath, () => Results.Ok(new { status = "ok", contract = HedgePlanWire.Version }));

app.MapPost(HedgePlanWire.PlanPath, async (HttpContext http, HedgePlanService service, ILogger<HedgePlanService> logger) =>
{
    HedgePlanRequestDto? request;
    try
    {
        request = await http.Request.ReadFromJsonAsync<HedgePlanRequestDto>(HedgePlanWire.JsonOptions, http.RequestAborted);
    }
    catch (Exception exception) when (exception is System.Text.Json.JsonException or BadHttpRequestException or InvalidOperationException)
    {
        logger.LogWarning("Hedge plan refused: unreadable body ({Error})", exception.GetType().Name);
        return Results.BadRequest();
    }

    if (request is null)
    {
        return Results.BadRequest();
    }

    try
    {
        var (status, response) = await service.PlanAsync(request, http.RequestAborted);
        return status == HedgePlanCallStatus.Busy
            ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
            : Results.Json(response, HedgePlanWire.JsonOptions);
    }
    catch (Exception exception) when (exception is ArgumentException or HedgePlanWireException)
    {
        // Contract or Domain validation; the message may name a value, so only the type is logged.
        logger.LogWarning("Hedge plan refused: invalid input ({Error})", exception.GetType().Name);
        return Results.BadRequest();
    }
});

await app.RunAsync();
return 0;

/// <summary>Entry point (public for the in-memory test host).</summary>
public partial class Program;
