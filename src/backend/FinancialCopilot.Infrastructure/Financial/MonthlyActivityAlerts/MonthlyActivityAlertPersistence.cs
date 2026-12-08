using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Insights;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.FinancialData.Providers;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Notifications;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Insights;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FinancialCopilot.Infrastructure.Financial.MonthlyActivityAlerts;

/// <summary>
/// Reads single-month production and sales reports for Feature 175. Translates provider rows into the
/// feature's own figures; nothing of the row model leaves this class.
/// </summary>
public sealed class EfCoreMonthlyActivityReportReader(FinancialIngestionDbContext dbContext) : IMonthlyActivityReportReader
{
    private const string Provider = ProviderSources.NoavaranCurrentApiName;
    private const string ProductSales = "ProductSales";

    public async Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetNewReportsAsync(
        DateTimeOffset sinceUtc, int take, CancellationToken cancellationToken)
    {
        // The shared freshness rule: accepted, single month, synchronised since the window start, and the
        // company's latest period — so a backfill of older months never counts as new.
        var fresh = InsightSourceFreshness.NewlyAvailableMonthlyReports(
            dbContext, new InsightDetectionContext(sinceUtc, sinceUtc));
        var rows = await fresh
            .Where(report => report.ProviderName == Provider && report.ReportType == ProductSales && report.OutputType == 0)
            .Where(report => !dbContext.MonthlyActivityEvaluations.Any(evaluation =>
                evaluation.ProviderName == report.ProviderName
                && evaluation.ExternalCompanyId == report.ExternalCompanyId
                && evaluation.PeriodEnd == report.PeriodEnd
                && evaluation.RevisionFingerprint == report.RevisionFingerprint))
            .OrderBy(report => report.LastSynchronizedAt)
            .ThenBy(report => report.ExternalCompanyId)
            .Take(take)
            .Select(report => new UnevaluatedMonthlyReport(
                report.ProviderName, report.ExternalCompanyId, report.PeriodEnd, report.RevisionFingerprint,
                report.LastSynchronizedAt))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<CodalReportPublication?> GetPublicationAsync(
        UnevaluatedMonthlyReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.ReceivedAtUtc is not { } receivedAt) return null;
        var month = ReportMonthCalendar.Of(report.PeriodEnd);
        var row = await dbContext.MonthlyReportPublications.AsNoTracking()
            .Where(letter => letter.ExternalCompanyId == report.ExternalCompanyId
                             && letter.JalaliYear == month.Year && letter.JalaliMonth == month.Month
                             && letter.PublishedAtUtc <= receivedAt)
            .OrderByDescending(letter => letter.PublishedAtUtc)
            .Select(letter => new { letter.CodalTracingNo, letter.PublishedAtUtc, letter.IsCorrection })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : new CodalReportPublication(row.CodalTracingNo, row.PublishedAtUtc, row.IsCorrection);
    }

    public async Task<IReadOnlyList<UnevaluatedMonthlyReport>> GetUnevaluatedReportsOfMonthAsync(
        ReportMonth month, int take, CancellationToken cancellationToken)
    {
        // A Jalali month ends between the 19th and the 22nd of a Gregorian month, so a 40-day window around
        // it holds exactly the candidates; the exact month is decided in memory.
        var (from, to) = GregorianWindow(month);
        var candidates = await dbContext.MonthlyReports.AsNoTracking()
            .Where(report => report.ProviderName == Provider && report.ReportType == ProductSales
                             && report.OutputType == 0 && report.IsAccepted
                             && report.PeriodEnd >= from && report.PeriodEnd <= to)
            .Where(report => !dbContext.MonthlyActivityEvaluations.Any(evaluation =>
                evaluation.ProviderName == report.ProviderName
                && evaluation.ExternalCompanyId == report.ExternalCompanyId
                && evaluation.PeriodEnd == report.PeriodEnd))
            .OrderBy(report => report.ExternalCompanyId)
            .ThenByDescending(report => report.LastSynchronizedAt)
            .Select(report => new { report.ProviderName, report.ExternalCompanyId, report.PeriodEnd, report.RevisionFingerprint })
            .ToListAsync(cancellationToken);

        return candidates
            .Where(report => ReportMonthCalendar.Of(report.PeriodEnd) == month)
            .GroupBy(report => report.ExternalCompanyId)
            .Select(group => group.First())
            .Take(take)
            .Select(report => new UnevaluatedMonthlyReport(
                report.ProviderName, report.ExternalCompanyId, report.PeriodEnd, report.RevisionFingerprint))
            .ToArray();
    }

    public async Task<CompanyReportFigures> GetFiguresAsync(
        UnevaluatedMonthlyReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var currentMonth = ReportMonthCalendar.Of(report.PeriodEnd);
        var from = report.PeriodEnd.AddMonths(-13).AddDays(-10);
        var headers = await dbContext.MonthlyReports.AsNoTracking()
            .Where(row => row.ProviderName == report.ProviderName
                          && row.ExternalCompanyId == report.ExternalCompanyId
                          && row.ReportType == ProductSales && row.OutputType == 0 && row.IsAccepted
                          && row.PeriodEnd >= from && row.PeriodEnd <= report.PeriodEnd)
            .Select(row => new { row.Id, row.PeriodEnd, row.RevisionFingerprint, row.LastSynchronizedAt })
            .ToListAsync(cancellationToken);

        // One report per month: the evaluated revision for the current month, the latest accepted one before it.
        var chosen = headers
            .GroupBy(row => ReportMonthCalendar.Of(row.PeriodEnd))
            .Select(group => new
            {
                Month = group.Key,
                Row = group
                    .OrderByDescending(row => group.Key == currentMonth && row.RevisionFingerprint == report.RevisionFingerprint)
                    .ThenByDescending(row => row.LastSynchronizedAt)
                    .First()
            })
            .ToArray();

        var reportIds = chosen.Select(item => item.Row.Id).ToArray();
        var lines = await dbContext.MonthlyReportLineItems.AsNoTracking()
            .Where(line => reportIds.Contains(line.MonthlyReportId))
            .Select(line => new
            {
                line.MonthlyReportId, line.Title, line.Unit, line.ProductionQuantity, line.SalesQuantity, line.SalesAmount
            })
            .ToListAsync(cancellationToken);
        var linesByReport = lines.ToLookup(line => line.MonthlyReportId);

        var months = chosen.ToDictionary(
            item => item.Month,
            item => MonthProductFigures.FromLines(
                item.Month,
                linesByReport[item.Row.Id]
                    .Where(line => !string.IsNullOrWhiteSpace(line.Title)
                                   && MonthlyProductComparisonNormalizer.Normalize(line.Title).Length > 0)
                    .Select(line => new ReportedProductLine(
                        new ProductLineKey(
                            MonthlyProductComparisonNormalizer.Normalize(line.Title),
                            MonthlyProductComparisonNormalizer.Unit(line.Unit)),
                        line.Title!.Trim(), line.Unit, line.ProductionQuantity, line.SalesQuantity, line.SalesAmount))));

        var company = await dbContext.Companies.AsNoTracking()
            .Where(row => row.ExternalCompanyId == report.ExternalCompanyId)
            .OrderByDescending(row => row.ProviderName == report.ProviderName)
            .ThenByDescending(row => row.CompanySymbol != null)
            .Select(row => new { row.CompanySymbol, row.Name })
            .FirstOrDefaultAsync(cancellationToken);

        return new CompanyReportFigures(
            company?.CompanySymbol,
            company?.Name,
            months.GetValueOrDefault(currentMonth) ?? MonthProductFigures.FromLines(currentMonth, []),
            months.Where(pair => pair.Key != currentMonth).Select(pair => pair.Value).ToArray());
    }

    private static (DateOnly From, DateOnly To) GregorianWindow(ReportMonth month)
    {
        // Farvardin of year Y ends around 20 April of Y + 621; later months follow one Gregorian month apart.
        var approximateEnd = new DateOnly(month.Year + 621, 4, 20).AddMonths(month.Month - 1);
        return (approximateEnd.AddDays(-20), approximateEnd.AddDays(20));
    }
}

public sealed class EfCoreMonthlyActivityEvaluationStore(FinancialIngestionDbContext dbContext) : IMonthlyActivityEvaluationStore
{
    /// <summary>Stored with every evaluation; raised when the rules change so old and new results can be told apart.</summary>
    public const string RuleVersion = "v2";

    public async Task<bool> TryAddAsync(StoredMonthlyActivityEvaluation evaluation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var row = new MonthlyActivityEvaluationRow
        {
            Id = evaluation.Id,
            ProviderName = evaluation.ProviderName,
            ExternalCompanyId = evaluation.ExternalCompanyId,
            Symbol = evaluation.Symbol,
            CompanyName = evaluation.CompanyName,
            PeriodEnd = evaluation.PeriodEnd,
            JalaliYear = evaluation.Month.Year,
            JalaliMonth = evaluation.Month.Month,
            MonthOrdinal = evaluation.Month.Ordinal,
            RevisionFingerprint = evaluation.RevisionFingerprint,
            Origin = evaluation.Origin.ToString(),
            Status = evaluation.Measure.Status.ToString(),
            SalesAmount = evaluation.Measure.SalesAmount,
            Average12MonthSalesAmount = evaluation.Measure.Average12MonthSalesAmount,
            EarlierMonths = evaluation.Measure.EarlierMonths,
            RatioToAverage = Bounded(evaluation.Measure.RatioToAverage),
            MarketMedian = Bounded(evaluation.MarketMedian.Value),
            MarketMedianSource = evaluation.MarketMedian.Source.ToString(),
            HighestLevel = (int)evaluation.HighestLevel,
            RuleVersion = RuleVersion,
            EvaluatedAtUtc = evaluation.EvaluatedAtUtc,
            CodalPublishedAtUtc = evaluation.Timeliness?.Publication?.PublishedAtUtc,
            CodalTracingNo = evaluation.Timeliness?.Publication?.TracingNo,
            BasedOnCorrection = evaluation.Timeliness?.Publication?.IsCorrection ?? false,
            LateHours = evaluation.Timeliness?.LateHours,
            Delivery = evaluation.EffectiveTimeliness.Delivery.ToString(),
            // Only a live evaluation with a signal waits for fan-out; BUG-133: a suppressed (too late) one never does.
            FanOutCompletedAtUtc = evaluation.Origin == MonthlyActivityEvaluationOrigin.Live && evaluation.Signals.Count > 0
                                   && evaluation.EffectiveTimeliness.Delivery != ReportDeliveryClass.Suppressed
                ? null
                : evaluation.EvaluatedAtUtc,
            Signals = evaluation.Signals.Select(signal => new MonthlyActivitySignalRow
            {
                Id = Guid.NewGuid(),
                EvaluationId = evaluation.Id,
                Kind = signal.Kind.ToString(),
                Level = (int)signal.Level,
                Direction = signal.Direction.ToString(),
                ProductKey = signal.Product?.ToString() ?? string.Empty,
                NormalizedTitle = signal.Product?.NormalizedTitle,
                NormalizedUnit = signal.Product?.NormalizedUnit,
                ProductTitle = signal.ProductTitle,
                ProductUnit = signal.ProductUnit,
                Ratio = Bounded(signal.Ratio)!.Value,
                PreviousMonthRatio = Bounded(signal.PreviousMonthRatio),
                LastYearRatio = Bounded(signal.LastYearRatio)
            }).ToList()
        };

        dbContext.MonthlyActivityEvaluations.Add(row);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation
                                                  })
        {
            dbContext.Entry(row).State = EntityState.Detached;
            foreach (var signal in row.Signals) dbContext.Entry(signal).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<decimal>> GetRatiosAsync(ReportMonth month, CancellationToken cancellationToken)
    {
        var rows = await dbContext.MonthlyActivityEvaluations.AsNoTracking()
            .Where(row => row.MonthOrdinal == month.Ordinal && row.RatioToAverage != null
                          && row.Status == nameof(MonthlyActivityEvaluationStatus.Evaluated))
            .Select(row => new { row.ProviderName, row.ExternalCompanyId, row.EvaluatedAtUtc, Ratio = row.RatioToAverage!.Value })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => (row.ProviderName, row.ExternalCompanyId))
            .Select(group => group.OrderByDescending(row => row.EvaluatedAtUtc).First().Ratio)
            .ToArray();
    }

    public async Task<IReadOnlyList<StoredMonthlyActivityEvaluation>> GetAwaitingFanOutAsync(
        int take, CancellationToken cancellationToken)
    {
        var rows = await dbContext.MonthlyActivityEvaluations.AsNoTracking()
            .Include(row => row.Signals)
            .Where(row => row.FanOutCompletedAtUtc == null
                          && row.Origin == nameof(MonthlyActivityEvaluationOrigin.Live)
                          && row.HighestLevel > 0)
            .OrderBy(row => row.EvaluatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
        return rows.Select(ToStored).ToArray();
    }

    public Task MarkFanOutCompletedAsync(Guid evaluationId, DateTimeOffset completedAtUtc, CancellationToken cancellationToken) =>
        dbContext.MonthlyActivityEvaluations
            .Where(row => row.Id == evaluationId && row.FanOutCompletedAtUtc == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.FanOutCompletedAtUtc, completedAtUtc), cancellationToken);

    public async Task<StoredMonthlyActivityEvaluation?> GetPreviousRevisionAsync(
        StoredMonthlyActivityEvaluation evaluation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        var row = await dbContext.MonthlyActivityEvaluations.AsNoTracking()
            .Include(item => item.Signals)
            .Where(item => item.ProviderName == evaluation.ProviderName
                           && item.ExternalCompanyId == evaluation.ExternalCompanyId
                           && item.PeriodEnd == evaluation.PeriodEnd
                           && item.Origin == nameof(MonthlyActivityEvaluationOrigin.Live)
                           && item.Id != evaluation.Id
                           && item.EvaluatedAtUtc <= evaluation.EvaluatedAtUtc)
            .OrderByDescending(item => item.EvaluatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : ToStored(row);
    }

    public async Task<AlertVolumeEstimate> EstimateVolumeAsync(
        IReadOnlyCollection<string>? externalCompanyIds, int months, int minimumReportsPerMonth,
        CancellationToken cancellationToken)
    {
        var evaluated = dbContext.MonthlyActivityEvaluations.AsNoTracking()
            .Where(row => row.Status == nameof(MonthlyActivityEvaluationStatus.Evaluated));
        var ordinals = await evaluated
            .GroupBy(row => row.MonthOrdinal)
            .Where(group => group.Select(row => row.ExternalCompanyId).Distinct().Count() >= minimumReportsPerMonth)
            .OrderByDescending(group => group.Key)
            .Select(group => group.Key)
            .Take(months)
            .ToListAsync(cancellationToken);
        if (ordinals.Count == 0 || externalCompanyIds is { Count: 0 })
        {
            return new AlertVolumeEstimate(ordinals.Count, 0m, 0m);
        }

        var scoped = evaluated.Where(row => ordinals.Contains(row.MonthOrdinal) && row.HighestLevel > 0);
        if (externalCompanyIds is not null)
        {
            scoped = scoped.Where(row => externalCompanyIds.Contains(row.ExternalCompanyId));
        }

        // A corrected report counts once: the highest level any of its revisions reached.
        var perReport = await scoped
            .GroupBy(row => new { row.MonthOrdinal, row.ExternalCompanyId })
            .Select(group => group.Max(row => row.HighestLevel))
            .ToListAsync(cancellationToken);
        return new AlertVolumeEstimate(
            ordinals.Count,
            (decimal)perReport.Count(level => level >= (int)MonthlyActivitySignalLevel.Big) / ordinals.Count,
            (decimal)perReport.Count / ordinals.Count);
    }

    private static StoredMonthlyActivityEvaluation ToStored(MonthlyActivityEvaluationRow row) =>
        new(row.Id, row.ProviderName, row.ExternalCompanyId, row.Symbol, row.CompanyName, row.PeriodEnd,
            new ReportMonth(row.JalaliYear, row.JalaliMonth), row.RevisionFingerprint,
            Enum.Parse<MonthlyActivityEvaluationOrigin>(row.Origin),
            new CompanyMonthMeasure(
                Enum.Parse<MonthlyActivityEvaluationStatus>(row.Status), row.SalesAmount,
                row.Average12MonthSalesAmount, row.EarlierMonths, row.RatioToAverage),
            new MarketMedian(row.MarketMedian, Enum.Parse<MarketMedianSource>(row.MarketMedianSource)),
            row.Signals
                .OrderBy(signal => signal.Kind, StringComparer.Ordinal).ThenBy(signal => signal.ProductKey, StringComparer.Ordinal)
                .Select(signal => new MonthlyActivitySignal(
                    Enum.Parse<MonthlyActivitySignalKind>(signal.Kind),
                    (MonthlyActivitySignalLevel)signal.Level,
                    Enum.Parse<MonthlyActivitySignalDirection>(signal.Direction),
                    signal.NormalizedTitle is null ? null : new ProductLineKey(signal.NormalizedTitle, signal.NormalizedUnit ?? string.Empty),
                    signal.ProductTitle, signal.ProductUnit, signal.Ratio, signal.PreviousMonthRatio, signal.LastYearRatio))
                .ToArray(),
            row.EvaluatedAtUtc,
            ToTimeliness(row));

    private static ReportTimeliness ToTimeliness(MonthlyActivityEvaluationRow row) =>
        row.CodalPublishedAtUtc is { } published && row.CodalTracingNo is { } tracingNo
            ? new ReportTimeliness(
                new CodalReportPublication(tracingNo, published, row.BasedOnCorrection),
                row.LateHours,
                Enum.TryParse<ReportDeliveryClass>(row.Delivery, out var delivery) ? delivery : ReportDeliveryClass.Normal)
            : ReportTimeliness.Unknown;

    /// <summary>Keeps a ratio inside numeric(18,6); a product that starts from almost nothing can exceed it.</summary>
    private static decimal? Bounded(decimal? value) =>
        value is null ? null : Math.Round(Math.Clamp(value.Value, 0m, 999_999_999_999m), 6);
}

public sealed class EfCoreMonthlyActivityAlertSubscriptionRepository(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider) : IMonthlyActivityAlertSubscriptionRepository
{
    public async Task<MonthlyActivityAlertSubscription?> FindAsync(AlertActor actor, CancellationToken cancellationToken)
    {
        var row = await dbContext.MonthlyActivityAlertSubscriptions.AsNoTracking()
            .SingleOrDefaultAsync(
                item => item.TenantId == actor.TenantId && item.ActorId == actor.ActorId && item.ActorType == actor.ActorType,
                cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<bool> SaveAsync(
        MonthlyActivityAlertSubscription subscription, int expectedVersion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var now = timeProvider.GetUtcNow();
        var row = await dbContext.MonthlyActivityAlertSubscriptions.SingleOrDefaultAsync(
            item => item.TenantId == subscription.TenantId && item.ActorId == subscription.ActorId
                    && item.ActorType == subscription.ActorType,
            cancellationToken);
        if (row is null)
        {
            if (expectedVersion != 0) return false;
            row = new MonthlyActivityAlertSubscriptionRow
            {
                Id = Guid.NewGuid(), TenantId = subscription.TenantId, ActorId = subscription.ActorId,
                ActorType = subscription.ActorType, CreatedAtUtc = now
            };
            dbContext.MonthlyActivityAlertSubscriptions.Add(row);
        }
        else if (row.Version != expectedVersion)
        {
            dbContext.Entry(row).State = EntityState.Detached;
            return false;
        }

        row.Enabled = subscription.Enabled;
        row.Scope = subscription.Scope.ToString();
        row.Mode = subscription.Mode.ToString();
        row.MonthlyCreditCap = subscription.MonthlyCreditCap;
        row.CapNoticeMonthOrdinal = subscription.CapNoticeMonth?.Ordinal;
        row.NoCreditNoticeSent = subscription.NoCreditNoticeSent;
        row.Version = subscription.Version;
        row.UpdatedAtUtc = now;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException
                                                  || exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation
                                                  })
        {
            dbContext.Entry(row).State = EntityState.Detached;
            return false;
        }
        finally
        {
            if (dbContext.Entry(row).State != EntityState.Detached) dbContext.Entry(row).State = EntityState.Detached;
        }
    }

    internal static MonthlyActivityAlertSubscription ToDomain(MonthlyActivityAlertSubscriptionRow row) =>
        MonthlyActivityAlertSubscription.Restore(
            row.TenantId, row.ActorId, row.ActorType, row.Enabled,
            Enum.Parse<MonthlyActivityAlertScope>(row.Scope), Enum.Parse<MonthlyActivityAlertMode>(row.Mode),
            row.MonthlyCreditCap,
            row.CapNoticeMonthOrdinal is { } ordinal ? new ReportMonth(ordinal / 12, ordinal % 12 + 1) : null,
            row.NoCreditNoticeSent, row.Version);
}

public sealed class EfCoreMonthlyActivityAlertAudienceReader(
    FinancialIngestionDbContext dbContext,
    ITelegramIdentityLinkReader telegramLinks) : IMonthlyActivityAlertAudienceReader
{
    public async Task<IReadOnlyList<AlertAudienceMember>> GetAudienceAsync(
        string externalCompanyId, Guid? afterActorId, int take, CancellationToken cancellationToken)
    {
        var all = nameof(MonthlyActivityAlertScope.AllCompanies);
        var query = dbContext.MonthlyActivityAlertSubscriptions.AsNoTracking()
            .Where(subscription => subscription.Enabled
                                   && (subscription.Scope == all
                                       || dbContext.FollowedSymbols.Any(followed =>
                                           followed.TenantId == subscription.TenantId
                                           && followed.ActorId == subscription.ActorId
                                           && followed.ActorType == subscription.ActorType
                                           && followed.ExternalCompanyId == externalCompanyId)));
        if (afterActorId is { } cursor)
        {
            query = query.Where(subscription => subscription.ActorId > cursor);
        }

        var rows = await query
            .OrderBy(subscription => subscription.ActorId)
            .Take(take)
            .Select(subscription => new
            {
                Subscription = subscription,
                Followed = dbContext.FollowedSymbols.Count(followed =>
                    followed.TenantId == subscription.TenantId
                    && followed.ActorId == subscription.ActorId
                    && followed.ActorType == subscription.ActorType)
            })
            .ToListAsync(cancellationToken);
        return rows
            .Select(row => new AlertAudienceMember(
                EfCoreMonthlyActivityAlertSubscriptionRepository.ToDomain(row.Subscription), row.Followed))
            .ToArray();
    }

    public async Task<AlertActorContext> GetActorContextAsync(AlertActor actor, CancellationToken cancellationToken)
    {
        var followed = await dbContext.FollowedSymbols.AsNoTracking()
            .Where(row => row.TenantId == actor.TenantId && row.ActorId == actor.ActorId && row.ActorType == actor.ActorType)
            .Select(row => row.ExternalCompanyId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var linked = false;
        if (Enum.TryParse<ActorType>(actor.ActorType, true, out var actorType) && actorType == ActorType.User)
        {
            linked = await telegramLinks.GetCurrentAsync(
                new CurrentActor(actorType, actor.ActorId, actor.TenantId, AuthenticationMode.WebAppUser, UserId: actor.ActorId),
                cancellationToken) is not null;
        }

        return new AlertActorContext(followed, linked);
    }
}

public sealed class EfCoreMonthlyActivityAlertDeliveryStore(FinancialIngestionDbContext dbContext) : IMonthlyActivityAlertDeliveryStore
{
    public async Task<AlertDelivery?> FindAsync(
        AlertActor actor, string externalCompanyId, DateOnly periodEnd, string reason, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var row = await FindRowAsync(actor, externalCompanyId, periodEnd, reason, cancellationToken);
        return row is null ? null : ToDomain(row);
    }

    public async Task<AlertDelivery> GetOrCreateAsync(AlertDelivery candidate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var existing = await FindAsync(candidate, cancellationToken);
        if (existing is not null) return ToDomain(existing);

        var row = new MonthlyActivityAlertDeliveryRow
        {
            Id = candidate.Id,
            TenantId = candidate.Actor.TenantId,
            ActorId = candidate.Actor.ActorId,
            ActorType = candidate.Actor.ActorType,
            EvaluationId = candidate.EvaluationId,
            ExternalCompanyId = candidate.ExternalCompanyId,
            PeriodEnd = candidate.PeriodEnd,
            Reason = candidate.Reason,
            Level = (int)candidate.Level,
            Credits = candidate.Credits,
            SpendingMonthOrdinal = candidate.SpendingMonth.Ordinal,
            Status = AlertDeliveryStatus.Pending.ToString(),
            CreatedAtUtc = candidate.CreatedAtUtc
        };
        dbContext.MonthlyActivityAlertDeliveries.Add(row);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.Entry(row).State = EntityState.Detached;
            return ToDomain(row);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation
                                                  })
        {
            // Another run created it first; that row is the delivery.
            dbContext.Entry(row).State = EntityState.Detached;
            return ToDomain((await FindAsync(candidate, cancellationToken))!);
        }
    }

    public Task AttachIntentAsync(Guid deliveryId, Guid notificationIntentId, CancellationToken cancellationToken) =>
        dbContext.MonthlyActivityAlertDeliveries
            .Where(row => row.Id == deliveryId && row.NotificationIntentId == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(row => row.NotificationIntentId, notificationIntentId), cancellationToken);

    public async Task<int> SumSpentAsync(AlertActor actor, ReportMonth spendingMonth, CancellationToken cancellationToken)
    {
        var counted = new[] { AlertDeliveryStatus.Pending.ToString(), AlertDeliveryStatus.Charged.ToString() };
        return await dbContext.MonthlyActivityAlertDeliveries.AsNoTracking()
            .Where(row => row.TenantId == actor.TenantId && row.ActorId == actor.ActorId && row.ActorType == actor.ActorType
                          && row.SpendingMonthOrdinal == spendingMonth.Ordinal && counted.Contains(row.Status))
            .SumAsync(row => (int?)row.Credits, cancellationToken) ?? 0;
    }

    public async Task<IReadOnlyList<UnsettledAlertDelivery>> GetUnsettledAsync(int take, CancellationToken cancellationToken)
    {
        var pending = AlertDeliveryStatus.Pending.ToString();
        var rows = await (
            from delivery in dbContext.MonthlyActivityAlertDeliveries.AsNoTracking()
            where delivery.Status == pending && delivery.NotificationIntentId != null
            join intent in dbContext.NotificationIntents.AsNoTracking()
                on delivery.NotificationIntentId equals (Guid?)intent.Id into intents
            from intent in intents.DefaultIfEmpty()
            orderby delivery.CreatedAtUtc
            select new { delivery, IntentStatus = intent == null ? null : intent.Status })
            .Take(take)
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new UnsettledAlertDelivery(ToDomain(row.delivery), Outcome(row.IntentStatus)))
            .ToArray();
    }

    public Task SettleAsync(
        Guid deliveryId, AlertDeliveryStatus status, DateTimeOffset settledAtUtc, CancellationToken cancellationToken)
    {
        var pending = AlertDeliveryStatus.Pending.ToString();
        var next = status.ToString();
        return dbContext.MonthlyActivityAlertDeliveries
            .Where(row => row.Id == deliveryId && row.Status == pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.Status, next)
                    .SetProperty(row => row.SettledAtUtc, settledAtUtc),
                cancellationToken);
    }

    /// <summary>A missing intent row was removed by retention without ever being delivered to this feature's knowledge.</summary>
    private static AlertMessageOutcome Outcome(string? intentStatus) =>
        intentStatus switch
        {
            null => AlertMessageOutcome.NotDelivered,
            nameof(NotificationIntentState.Delivered) => AlertMessageOutcome.Delivered,
            nameof(NotificationIntentState.Suppressed)
                or nameof(NotificationIntentState.Expired)
                or nameof(NotificationIntentState.DeadLettered) => AlertMessageOutcome.NotDelivered,
            _ => AlertMessageOutcome.InProgress
        };

    private Task<MonthlyActivityAlertDeliveryRow?> FindAsync(AlertDelivery candidate, CancellationToken cancellationToken) =>
        FindRowAsync(candidate.Actor, candidate.ExternalCompanyId, candidate.PeriodEnd, candidate.Reason, cancellationToken);

    private Task<MonthlyActivityAlertDeliveryRow?> FindRowAsync(
        AlertActor actor, string externalCompanyId, DateOnly periodEnd, string reason, CancellationToken cancellationToken) =>
        dbContext.MonthlyActivityAlertDeliveries.AsNoTracking().SingleOrDefaultAsync(
            row => row.TenantId == actor.TenantId && row.ActorId == actor.ActorId
                   && row.ActorType == actor.ActorType
                   && row.ExternalCompanyId == externalCompanyId
                   && row.PeriodEnd == periodEnd && row.Reason == reason,
            cancellationToken);

    private static AlertDelivery ToDomain(MonthlyActivityAlertDeliveryRow row) =>
        new(row.Id, new AlertActor(row.TenantId, row.ActorId, row.ActorType), row.EvaluationId, row.ExternalCompanyId,
            row.PeriodEnd, row.Reason, (MonthlyActivitySignalLevel)row.Level, row.Credits,
            new ReportMonth(row.SpendingMonthOrdinal / 12, row.SpendingMonthOrdinal % 12 + 1),
            Enum.Parse<AlertDeliveryStatus>(row.Status), row.NotificationIntentId, row.CreatedAtUtc);
}

/// <summary>
/// The user's mute of a company, read from the notification symbol preference. Used on the inbox path, where
/// no dispatcher stands between the alert and the user (Feature 175, slice 2).
/// </summary>
public sealed class EfCoreAlertMuteReader(FinancialIngestionDbContext dbContext) : IAlertMuteReader
{
    public Task<bool> IsMutedAsync(AlertActor actor, string externalCompanyId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return (
            from preference in dbContext.NotificationPreferences.AsNoTracking()
            join symbol in dbContext.NotificationSymbolPreferences.AsNoTracking()
                on preference.Id equals symbol.PreferenceId
            where preference.TenantId == actor.TenantId && preference.ActorId == actor.ActorId
                  && preference.ActorType == actor.ActorType
                  && symbol.ExternalCompanyId == externalCompanyId && symbol.Muted
            select symbol.Id).AnyAsync(cancellationToken);
    }
}
