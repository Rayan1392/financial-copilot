using FinancialCopilot.Application.AI.HelpAssistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.AI.HelpAssistant;

/// <summary>
/// Feature 194 FR-10: deletes helper exchanges older than <see cref="HelpAssistantOptions.RetentionDays"/>, once an
/// hour after start and then every six hours. Runs even while the helper is off, so turning it off never keeps old rows.
/// </summary>
public sealed class HelpAssistantRetentionService(
    IServiceScopeFactory scopes,
    HelpAssistantOptions options,
    TimeProvider time,
    ILogger<HelpAssistantRetentionService> logger) : BackgroundService
{
    private static readonly TimeSpan FirstRun = TimeSpan.FromHours(1);
    private static readonly TimeSpan Every = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstRun, time, stoppingToken);
            using var timer = new PeriodicTimer(Every, time);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var log = scope.ServiceProvider.GetRequiredService<IHelpAssistantInteractionLog>();
            var deleted = await log.DeleteOlderThanAsync(time.GetUtcNow().AddDays(-options.RetentionDays), cancellationToken);
            if (deleted > 0)
                logger.LogInformation("Help assistant retention deleted {Deleted} interactions older than {RetentionDays} days.", deleted, options.RetentionDays);
            // Feature 197 FR-19: Telegram support chats idle for the same period go too.
            var conversations = scope.ServiceProvider.GetService<FinancialCopilot.Domain.HelpAssistant.ISupportConversationRepository>();
            if (conversations is not null)
            {
                var idle = await conversations.DeleteIdleSinceAsync(time.GetUtcNow().AddDays(-options.RetentionDays), cancellationToken);
                if (idle > 0)
                    logger.LogInformation("Help assistant retention deleted {Deleted} Telegram support conversations idle for {RetentionDays} days.", idle, options.RetentionDays);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Help assistant retention run failed; it runs again in {Hours} hours.", Every.TotalHours);
        }
    }
}
