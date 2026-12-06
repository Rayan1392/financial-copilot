using FinancialCopilot.Application.FinancialData.FundCatalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.FundCatalog;

/// <summary>
/// Feature 187 requirement 5: the automatic classification runs once a day, in the Tehran evening after the
/// instrument sync, and only while <see cref="FundCategoriesOptions.ClassificationEnabled"/> is on. Admin decisions are
/// never overwritten (the aggregate guards that). A failed run is logged and retried the next day; the chat keeps
/// answering from the stored classifications.
/// </summary>
public sealed class FundCategoryClassificationWorker(
    IServiceScopeFactory scopeFactory,
    IOptionsMonitor<FundCategoriesOptions> options,
    TimeProvider clock,
    ILogger<FundCategoryClassificationWorker> logger) : BackgroundService
{
    public const string ActorId = "system:fund-categories";

    /// <summary>20:30 Tehran time (UTC+03:30), after the evening instrument sync.</summary>
    private static readonly TimeSpan RunAtUtc = new(17, 0, 0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(DelayUntilNextRun(clock.GetUtcNow()), clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (!options.CurrentValue.ClassificationEnabled)
            {
                logger.LogInformation("Fund category classification skipped: FundCategories:ClassificationEnabled is off.");
                continue;
            }

            await RunOnceAsync(stoppingToken);
        }
    }

    internal static TimeSpan DelayUntilNextRun(DateTimeOffset nowUtc)
    {
        var today = new DateTimeOffset(nowUtc.UtcDateTime.Date, TimeSpan.Zero) + RunAtUtc;
        var next = today > nowUtc ? today : today.AddDays(1);
        return next - nowUtc;
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var correlationId = $"fund-categories-{clock.GetUtcNow():yyyyMMddHHmm}";
        try
        {
            using var scope = scopeFactory.CreateScope();
            var useCases = scope.ServiceProvider.GetRequiredService<IFundCategoryAdminUseCases>();
            var result = await useCases.RunAsync(apply: true, ActorId, correlationId, cancellationToken);
            logger.LogInformation(
                "Fund category classification applied. Universe={Universe} Added={Added} Changed={Changed} Unchanged={Unchanged} KeptAdmin={KeptAdmin} ProviderTitles={Mapped}/{Seen} CorrelationId={CorrelationId}",
                result.Universe, result.Added, result.Changed, result.Unchanged, result.KeptAdminDecisions,
                result.ProviderTitlesMapped, result.ProviderTitlesSeen, correlationId);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Fund category classification failed; next attempt tomorrow. CorrelationId={CorrelationId}", correlationId);
        }
    }
}
