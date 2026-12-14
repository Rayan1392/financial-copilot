using FinancialCopilot.Infrastructure.Authentication.Persistence;
using FinancialCopilot.Infrastructure.Billing.Persistence;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using FinancialCopilot.Infrastructure.Financial.Semantics.Persistence;
using FinancialCopilot.Infrastructure.Memory.Persistence;
using FinancialCopilot.Infrastructure.OptionPractice.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.API;

internal static class DatabaseMigrationExtensions
{
    /// <summary>
    /// BUG-154: a data step inside a migration (e.g. filling a new column on a large table) can run longer than the
    /// 30-second default command timeout; the migration then rolls back and the API restarts in a loop. Migrations get
    /// their own limit (<c>Database:MigrationCommandTimeoutSeconds</c>, default 1800).
    /// </summary>
    private const int DefaultMigrationCommandTimeoutSeconds = 1800;

    public static async Task ApplyPendingDatabaseMigrationsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var configured = app.Configuration.GetValue<int?>("Database:MigrationCommandTimeoutSeconds");
        var timeout = TimeSpan.FromSeconds(configured is > 0 ? configured.Value : DefaultMigrationCommandTimeoutSeconds);

        await MigrateAsync<AuthDbContext>(services, timeout);
        await MigrateAsync<BillingDbContext>(services, timeout);
        await MigrateAsync<SemanticCatalogDbContext>(services, timeout);
        await MigrateAsync<FinancialProviderDbContext>(services, timeout);
        await MigrateAsync<FinancialIngestionDbContext>(services, timeout);
        await MigrateAsync<ConversationDbContext>(services, timeout);
        await MigrateAsync<MemoryDbContext>(services, timeout);
        await MigrateAsync<OptionPracticeDbContext>(services, timeout);
        await MigrateAsync<FinancialCopilot.Infrastructure.DataTools.Persistence.DataToolsDbContext>(services, timeout);
    }

    private static async Task MigrateAsync<TDbContext>(IServiceProvider services, TimeSpan commandTimeout)
        where TDbContext : DbContext
    {
        var dbContext = services.GetService<TDbContext>();
        if (dbContext is null || !dbContext.Database.IsRelational())
        {
            return;
        }

        var pending = await dbContext.Database.GetPendingMigrationsAsync();
        if (!pending.Any())
        {
            return;
        }

        var logger = services.GetRequiredService<ILogger<TDbContext>>();
        logger.LogInformation(
            "Applying {Count} pending migrations for {DbContext}: {Migrations}.",
            pending.Count(),
            typeof(TDbContext).Name,
            string.Join(", ", pending));

        dbContext.Database.SetCommandTimeout(commandTimeout);
        var started = System.Diagnostics.Stopwatch.StartNew();
        await dbContext.Database.MigrateAsync();
        logger.LogInformation(
            "Applied pending migrations for {DbContext} in {ElapsedSeconds:F1} s.",
            typeof(TDbContext).Name,
            started.Elapsed.TotalSeconds);
    }
}
