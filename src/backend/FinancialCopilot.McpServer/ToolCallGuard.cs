using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using FinancialCopilot.Application.DataTools;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace FinancialCopilot.McpServer;

/// <summary>
/// Wraps every tool call (design §9): daily quota, time limit, one audit row, metrics and one structured log line.
/// Audit failures are logged and never fail the call (the per-minute limiter still bounds use).
/// </summary>
public sealed class ToolCallGuard(
    IHttpContextAccessor accessor,
    IServiceScopeFactory scopeFactory,
    IOptions<McpHostOptions> options,
    TimeProvider timeProvider,
    ILogger<ToolCallGuard> logger)
{
    public const string MeterName = "FinancialCopilot.DataTools";
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Calls = Meter.CreateCounter<long>("data_tools.calls");
    private static readonly Histogram<double> Latency = Meter.CreateHistogram<double>("data_tools.latency_ms");
    private static readonly TimeSpan TehranOffset = TimeSpan.FromHours(3.5);

    public McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, cancellationToken) =>
        {
            var tool = context.Params?.Name ?? "?";
            var clientId = McpClaims.ClientIdOf(context.User);
            var clientName = context.User?.FindFirst(McpClaims.ClientName)?.Value ?? "?";
            var correlationId = accessor.HttpContext?.TraceIdentifier ?? Activity.Current?.Id ?? Guid.NewGuid().ToString("N");
            var startedAt = timeProvider.GetUtcNow();
            var stopwatch = Stopwatch.StartNew();
            string outcome;
            string? errorCode = null;
            CallToolResult result;

            if (clientId is null)
                return Error("[unauthorized] No MCP client.");

            var perDay = McpClaims.IntOf(context.User, McpClaims.CallsPerDay, 2_000);
            var profile = context.User?.FindFirst(McpClaims.Profile)?.Value;
            if (DataToolCatalog.Find(tool) is { } descriptor && !McpProfiles.Allows(profile, descriptor.DataSource))
            {
                outcome = "error";
                errorCode = "forbidden_data_class";
                result = Error($"[forbidden_data_class] This client's profile does not allow {tool}.");
            }
            else if (await UsedTodayAsync(clientId.Value, startedAt, cancellationToken) >= perDay)
            {
                outcome = "throttled";
                errorCode = "daily_quota_exceeded";
                result = Error($"[daily_quota_exceeded] The daily limit of {perDay} tool calls is used up; it resets at midnight Tehran time.");
            }
            else
            {
                var seconds = TimeoutSeconds(tool, options.Value);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
                try
                {
                    result = await next(context, timeout.Token);
                    outcome = result.IsError == true ? "error" : "ok";
                    if (result.IsError == true)
                        errorCode = accessor.HttpContext?.Items[ToolCallFacts.ErrorCodeKey] as string ?? "tool_error";
                }
                catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    outcome = "timeout";
                    errorCode = "timeout";
                    result = Error(tool == DataToolCatalog.ScreenMarket
                        ? $"[timeout] The tool did not finish within {seconds} s. Narrow the expression or the universe."
                        : $"[timeout] The tool did not finish within {seconds} s. Try once more; the first call after a restart is slower.");
                }
                catch (McpException exception)
                {
                    // A Data Tool refusal (bad expression, unknown symbol): the adapters throw it with the code in Items.
                    outcome = "error";
                    errorCode = accessor.HttpContext?.Items[ToolCallFacts.ErrorCodeKey] as string ?? "tool_error";
                    result = Error(exception.Message);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    outcome = "failed";
                    errorCode = "internal_error";
                    logger.LogError(exception, "MCP tool {Tool} failed.", tool);
                    result = Error("[internal_error] The tool failed; the call was logged.");
                }
            }

            stopwatch.Stop();
            var rows = accessor.HttpContext?.Items[ToolCallFacts.RowsKey] as int?;
            Calls.Add(1, new KeyValuePair<string, object?>("tool", tool), new KeyValuePair<string, object?>("outcome", outcome));
            Latency.Record(stopwatch.Elapsed.TotalMilliseconds, new KeyValuePair<string, object?>("tool", tool));
            logger.LogInformation(
                "MCP tool call. Client={Client} Tool={Tool} Outcome={Outcome} Error={ErrorCode} Ms={Ms} Rows={Rows} CorrelationId={CorrelationId}",
                clientName, tool, outcome, errorCode, stopwatch.ElapsedMilliseconds, rows, correlationId);
            await AuditAsync(new McpToolCallRecord(clientId.Value, tool, Summarize(context.Params), startedAt,
                (int)Math.Min(int.MaxValue, stopwatch.ElapsedMilliseconds), rows, outcome, errorCode, correlationId));
            return result;
        };

    /// <summary>Argument summary for the audit: the arguments as JSON, cut to 1,000 characters. No personal data is sent to tools.</summary>
    internal static string Summarize(CallToolRequestParams? request)
    {
        if (request?.Arguments is not { Count: > 0 } arguments)
            return string.Empty;
        var text = JsonSerializer.Serialize(arguments);
        return text.Length <= 1_000 ? text : text[..1_000];
    }

    private async Task<int> UsedTodayAsync(Guid clientId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tehran = now.ToOffset(TehranOffset);
        // Npgsql writes only UTC offsets to timestamptz.
        var midnight = new DateTimeOffset(tehran.Date, TehranOffset).ToUniversalTime();
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<IMcpCallAudit>().CountSinceAsync(clientId, midnight, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "MCP daily quota count failed; the call is allowed.");
            return 0;
        }
    }

    private async Task AuditAsync(McpToolCallRecord record)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await scope.ServiceProvider.GetRequiredService<IMcpCallAudit>().WriteAsync(record, timeout.Token);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "MCP audit write failed for tool {Tool}.", record.Tool);
        }
    }

    /// <summary>Per-call time limit: screens, Codal / Noavaran tools (heavier chat use cases) and the rest.</summary>
    internal static int TimeoutSeconds(string? tool, McpHostOptions options) =>
        tool == DataToolCatalog.ScreenMarket ? options.ScreenTimeoutSeconds
        : DataToolCatalog.Find(tool ?? string.Empty)?.DataSource == DataSourceClass.LicensedNoavaran ? options.CodalTimeoutSeconds
        : options.ToolTimeoutSeconds;

    private static CallToolResult Error(string message) => new()
    {
        IsError = true,
        Content = [new TextContentBlock { Text = message }]
    };
}

/// <summary>Deletes audit rows past the retention period once a day.</summary>
public sealed class McpAuditRetentionService(
    IServiceScopeFactory scopeFactory,
    IOptions<McpHostOptions> options,
    TimeProvider timeProvider,
    ILogger<McpAuditRetentionService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), timeProvider);
        try
        {
            await RunAsync(timer, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutdown.
        }
    }

    private async Task RunAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        do
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var cutoff = timeProvider.GetUtcNow().AddDays(-Math.Max(1, options.Value.AuditRetentionDays));
                var deleted = await scope.ServiceProvider.GetRequiredService<IMcpCallAudit>().PurgeOlderThanAsync(cutoff, stoppingToken);
                logger.LogInformation("MCP audit retention removed {Count} calls older than {Cutoff:O}.", deleted, cutoff);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "MCP audit retention failed; it runs again in 24 h.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
