using System.Globalization;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Infrastructure.Financial.Ingestion;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Infrastructure.Notifications;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 175, AC-01: the rules exist twice on purpose — as C# in the Domain and as SQL in
/// <c>docs/sql-queries/monthly-production-sales-alert-backtest.sql</c>, the script the thresholds were measured
/// with. This test runs both on one fixture and requires the same signals, so neither can drift unnoticed.
/// </summary>
[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class MonthlyActivityAlerts175BacktestParityTests(PostgreSqlIntegrationFixture fixture)
{
    private const string Provider = ProviderSources.NoavaranCurrentApiName;
    private const int Companies = 36;
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly ReportMonth Checked = new(1405, 7);
    private static readonly ReportMonth Newest = new(1405, 8);

    [SkippableFact]
    public async Task StoredSignalsOfAMonth_EqualTheBacktestScript()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        await using var db = database.CreateContext();
        Seed(db);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // The newest month is live; the checked month is evaluated as a complete past month, which is what the
        // script does for every month: all of its reports, measured against the month's own median.
        var result = await Runner(db).RunAsync(default);
        Assert.Equal((Companies, Companies), (result.ReportsEvaluated, result.ReportsBackfilled));

        var stored = (await db.MonthlyActivityEvaluations.AsNoTracking()
                .Include(row => row.Signals)
                .Where(row => row.MonthOrdinal == Checked.Ordinal)
                .ToListAsync())
            .SelectMany(row => row.Signals.Select(signal => new SignalRow(
                row.ExternalCompanyId,
                signal.Kind,
                signal.Level,
                signal.ProductTitle ?? string.Empty,
                Math.Round(
                    (signal.Kind == nameof(MonthlyActivitySignalKind.NewProduct) ? signal.Ratio : signal.Ratio - 1m) * 100m,
                    1, MidpointRounding.AwayFromZero))))
            .OrderBy(row => row.ToString(), StringComparer.Ordinal)
            .ToArray();

        var expected = (await RunBacktestAsync(db))
            .OrderBy(row => row.ToString(), StringComparer.Ordinal)
            .ToArray();

        // The fixture must exercise every kind, both levels and both directions, or equality proves little.
        foreach (var kind in Enum.GetNames<MonthlyActivitySignalKind>())
        {
            Assert.Contains(expected, row => row.Kind == kind);
        }

        Assert.Contains(expected, row => row.Level == 1 && row.ChangePercent < 0m);
        Assert.Contains(expected, row => row.Level == 2 && row.ChangePercent < 0m);
        Assert.Contains(expected, row => row.Level == 2 && row.ChangePercent > 0m);
        Assert.True(expected.Length >= 40, $"Only {expected.Length} signals in the fixture.");
        Assert.Equal(expected.Select(row => row.ToString()), stored.Select(row => row.ToString()));
    }

    /// <summary>
    /// Runs the script as written and reads its signals of the checked month. A new product the script marks as
    /// a possible rename is left out: the script only flags it, the application raises nothing (OQ-253).
    /// </summary>
    private static async Task<List<SignalRow>> RunBacktestAsync(FinancialIngestionDbContext db)
    {
        var script = await File.ReadAllTextAsync(ScriptPath());
        await db.Database.OpenConnectionAsync();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using (var run = new NpgsqlCommand(script, connection) { CommandTimeout = 120 })
        {
            await run.ExecuteNonQueryAsync();
        }

        var (_, periodEnd) = JalaliDateResolver.ResolveMonth(Checked.Year, (byte)Checked.Month);
        var rows = new List<SignalRow>();
        await using var read = new NpgsqlCommand(
            """
            SELECT company, signal, level, coalesce(product, ''), change_pct, possible_rename
            FROM bt_signal WHERE period_end = @period_end
            """, connection);
        read.Parameters.AddWithValue("period_end", periodEnd);
        await using var reader = await read.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (reader.GetBoolean(5)) continue;
            rows.Add(new SignalRow(
                reader.GetString(0),
                reader.GetString(1) switch
                {
                    "company_amount" => nameof(MonthlyActivitySignalKind.CompanySalesAmount),
                    "production_qty" => nameof(MonthlyActivitySignalKind.ProductionQuantity),
                    "sales_qty" => nameof(MonthlyActivitySignalKind.SalesQuantity),
                    "new_product" => nameof(MonthlyActivitySignalKind.NewProduct),
                    var other => throw new InvalidOperationException($"Unknown backtest signal '{other}'.")
                },
                reader.GetInt32(2),
                reader.GetString(3),
                reader.GetDecimal(4)));
        }

        return rows;
    }

    /// <summary>
    /// Thirty-six companies, fifteen months. Every month is flat except the checked one, where the company
    /// index decides which figures move, so the cases combine: amount (2.5x, 1.6x, 0.4x, 0.65x), production
    /// (4x, 1.6x, 0.3x), sales quantity (2x), a minor product that swings, a new product, a renamed product
    /// and a service-income line that must count for nothing.
    /// </summary>
    private static void Seed(FinancialIngestionDbContext db)
    {
        for (var index = 0; index < Companies; index++)
        {
            var company = $"c{index:00}";
            for (var month = Newest.AddMonths(-14); month.Ordinal <= Newest.Ordinal; month = month.AddMonths(1))
            {
                var isChecked = month == Checked;
                var amount = !isChecked ? 1000m : (index % 6) switch { 0 => 2500m, 1 => 1600m, 2 => 400m, 3 => 650m, _ => 1000m };
                var production = !isChecked ? 100m : (index % 5) switch { 0 => 400m, 1 => 160m, 2 => 30m, _ => 100m };
                var salesQuantity = isChecked && index % 4 == 0 ? 200m : 100m;
                var lines = new List<(string Title, string Unit, decimal Production, decimal Sales, decimal Amount)>
                {
                    ("محصول اصلی", "تن", production, salesQuantity, amount),
                    ("سود سرمایه گذاریها درآمد ارائه خدمات", "تن", 0m, 1m, 50_000m)
                };
                if (index % 7 == 0)
                {
                    lines.Add(("محصول فرعی", "تن", isChecked ? 900m : 10m, 10m, 50m));
                }

                if (index % 9 == 0 && isChecked)
                {
                    lines.Add(("محصول تازه", "عدد", 5m, 5m, 300m));
                }

                if (index % 9 == 1)
                {
                    lines.Add((month.Ordinal < Checked.Ordinal ? "نام قدیم" : "نام جدید", "کیلوگرم", 20m, 20m, 200m));
                }

                AddReport(db, company, month, lines);
            }
        }
    }

    private static void AddReport(
        FinancialIngestionDbContext db, string company, ReportMonth month,
        IEnumerable<(string Title, string Unit, decimal Production, decimal Sales, decimal Amount)> lines)
    {
        var (start, end) = JalaliDateResolver.ResolveMonth(month.Year, (byte)month.Month);
        var id = Guid.NewGuid();
        db.MonthlyReports.Add(new NormalizedMonthlyReportRow
        {
            Id = id, ProviderName = Provider, ExternalCompanyId = company, ExternalReportId = id.ToString("N"),
            PeriodStart = start, PeriodEnd = end, SourcePayloadChecksum = id.ToString("N"),
            LastSynchronizedAt = month == Newest ? Now.AddHours(-1) : Now.AddDays(-40),
            LogicalReportKey = $"{company}:{month}", RevisionFingerprint = id.ToString("N"), IsAccepted = true,
            RevisionStatus = "Accepted", ReportType = "ProductSales", OutputType = 0
        });
        var row = 0;
        foreach (var line in lines)
        {
            db.MonthlyReportLineItems.Add(new NormalizedMonthlyReportLineItemRow
            {
                Id = Guid.NewGuid(), MonthlyReportId = id,
                SourceRowFingerprint = string.Create(CultureInfo.InvariantCulture, $"{id:N}:{row++}"), ProductCode = "P",
                Title = line.Title, Unit = line.Unit, ProductionQuantity = line.Production,
                SalesQuantity = line.Sales, SalesAmount = line.Amount
            });
        }
    }

    private static MonthlyActivityAlertRunner Runner(FinancialIngestionDbContext db)
    {
        var time = new FixedTime(Now);
        return new MonthlyActivityAlertRunner(
            new EfCoreMonthlyActivityReportReader(db),
            new EfCoreMonthlyActivityEvaluationStore(db),
            new EfCoreMonthlyActivityAlertAudienceReader(db, new NoTelegram()),
            new EfCoreMonthlyActivityAlertSubscriptionRepository(db, time),
            new EfCoreMonthlyActivityAlertDeliveryStore(db),
            new NoCredits(),
            new EfCoreNotificationIntentPublisher(db, time),
            // The script's numbers are the option defaults; a changed default must fail this test.
            new MonthlyActivityAlertOptions { Enabled = true, DeliveryEnabled = false, BackfillMonths = 1 },
            time);
    }

    private static string ScriptPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "docs", "sql-queries", "monthly-production-sales-alert-backtest.sql");
            if (File.Exists(path)) return path;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("The backtest script was not found above the test directory.");
    }

    private sealed record SignalRow(string Company, string Kind, int Level, string Product, decimal ChangePercent);

    private sealed class NoCredits : IAlertCreditGateway
    {
        public Task<bool> CanAffordAsync(AlertActor actor, int credits, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<AlertChargeResult> ChargeAsync(AlertActor actor, int credits, string idempotencyKey, CancellationToken cancellationToken) =>
            Task.FromResult(AlertChargeResult.InsufficientCredits);
    }

    private sealed class NoTelegram : ITelegramIdentityLinkReader, FinancialCopilot.Application.Notifications.INotificationRecipientResolver
    {
        public Task<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>> ResolveAsync(
            FinancialCopilot.Application.Notifications.NotificationActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FinancialCopilot.Application.Notifications.MessengerNotificationRecipient>>([]);

        public Task<TelegramLinkView?> GetCurrentAsync(CurrentActor actor, CancellationToken cancellationToken) =>
            Task.FromResult<TelegramLinkView?>(null);

        public Task<CurrentActor?> ResolveActorAsync(long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult<CurrentActor?>(null);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
