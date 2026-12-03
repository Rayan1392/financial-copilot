using System.Text.Json;
using FinancialCopilot.Application.FinancialData.FundPortfolio;
using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Infrastructure.Financial.Providers.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Holders;

/// <summary>
/// Feature 180: the lines of one share in the active monthly reports of the newest report months (at most six). Bounded
/// reads: the month list, the reports of the window, the share's activities and snapshots by instrument id (index
/// <c>TradingInstrumentId, PeriodEndDate</c>) or by a mapped name, the funds, and the count of unresolved names.
/// </summary>
public sealed class EfCoreFundHoldersQuery(FinancialProviderDbContext db) : IFundHoldersQuery
{
    private const string Provider = FundMonthlyDisclosureProfile.ProviderName;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<FundHoldersSource> ReadAsync(IReadOnlyCollection<Guid> instrumentIds, int months, CancellationToken cancellationToken)
    {
        var reports = db.FundPortfolioReports.AsNoTracking()
            .Where(row => row.ProviderName == Provider && row.IsActive && row.PeriodEndDate != null);

        // Report months: the Jalali month of the period end; one date stands for each month.
        var periods = await reports.Select(row => new { PeriodEndDate = row.PeriodEndDate!.Value, row.PeriodEndJalali })
            .Distinct().ToListAsync(cancellationToken);
        var window = periods
            .GroupBy(period => MonthKey(period.PeriodEndDate, period.PeriodEndJalali))
            .Select(group => group.OrderByDescending(period => period.PeriodEndDate).First())
            .OrderByDescending(period => period.PeriodEndDate)
            .Take(Math.Clamp(months, 1, FundHoldersWindow.MaximumMonths))
            .Select(period => new FundHoldersMonth(period.PeriodEndDate, period.PeriodEndJalali))
            .ToArray();
        if (window.Length == 0) return new FundHoldersSource([], [], new Dictionary<Guid, IReadOnlyList<DateOnly>>(), [], 0);

        var monthOf = window.ToDictionary(month => MonthKey(month.PeriodEndDate, month.PeriodEndJalali), month => month.PeriodEndDate);
        var since = periods.Where(period => monthOf.ContainsKey(MonthKey(period.PeriodEndDate, period.PeriodEndJalali)))
            .Min(period => period.PeriodEndDate);
        var windowReports = (await reports.Where(row => row.PeriodEndDate >= since)
                .Select(row => new { row.Id, row.FundId, PeriodEndDate = row.PeriodEndDate!.Value, row.PeriodEndJalali })
                .ToListAsync(cancellationToken))
            .Select(row => (row.Id, row.FundId, Month: monthOf.GetValueOrDefault(MonthKey(row.PeriodEndDate, row.PeriodEndJalali))))
            .Where(row => row.Month != default)
            .ToDictionary(row => row.Id);

        var ids = instrumentIds.Distinct().ToArray();
        var mappedNames = await MappedNamesAsync(ids, cancellationToken);

        var activities = (await db.FundEquityPeriodActivities.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.SecurityType != FundEquitySecurityType.PreemptiveRight &&
                              (row.TradingInstrumentId != null && ids.Contains(row.TradingInstrumentId.Value) ||
                               row.TradingInstrumentId == null && mappedNames.Contains(row.NormalizedSecurityName)))
                .Select(row => new
                {
                    row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PurchasedQuantity, row.PurchaseCostAmount,
                    row.SaleProceedsAmount
                })
                .ToListAsync(cancellationToken))
            .Where(row => windowReports.ContainsKey(row.ReportId))
            .ToArray();
        var snapshots = (await db.FundEquityPositionSnapshots.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.SecurityType != FundEquitySecurityType.PreemptiveRight &&
                              (row.TradingInstrumentId != null && ids.Contains(row.TradingInstrumentId.Value) ||
                               row.TradingInstrumentId == null && mappedNames.Contains(row.NormalizedSecurityName)))
                .Select(row => new
                {
                    row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PositionState, row.Quantity, row.MarketOrNetSaleValue,
                    row.WeightOfTotalAssetsPercentage
                })
                .ToListAsync(cancellationToken))
            .Where(row => windowReports.ContainsKey(row.ReportId))
            .GroupBy(row => (row.ReportId, row.SourceSheetId, row.SourceLogicalRow, row.PositionState))
            .ToDictionary(group => group.Key, group => group.First());

        var lines = activities.Select(row =>
        {
            var report = windowReports[row.ReportId];
            snapshots.TryGetValue((row.ReportId, row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Beginning), out var beginning);
            snapshots.TryGetValue((row.ReportId, row.SourceSheetId, row.SourceLogicalRow, FundPositionState.Ending), out var ending);
            var purchase = FundHoldingChange.IsBonusShares(row.PurchasedQuantity ?? 0m, row.PurchaseCostAmount ?? 0m) ? 0m : row.PurchaseCostAmount ?? 0m;
            return new FundHoldersLine(
                report.FundId, report.Month, window.First(month => month.PeriodEndDate == report.Month).PeriodEndJalali,
                beginning?.Quantity ?? 0m, ending?.Quantity ?? 0m, ending?.WeightOfTotalAssetsPercentage / 100m,
                ending?.MarketOrNetSaleValue, purchase, row.SaleProceedsAmount ?? 0m);
        }).ToArray();

        var fundIds = windowReports.Values.Select(row => row.FundId).Distinct().ToArray();
        var funds = await db.InvestmentFunds.AsNoTracking().Where(row => fundIds.Contains(row.Id))
            .Select(row => new FundHoldersFundRef(row.Id, row.FundName, row.FundSymbol, row.OfficialName))
            .ToListAsync(cancellationToken);
        var reportsByFund = windowReports.Values.GroupBy(row => row.FundId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<DateOnly>)group.Select(row => row.Month).Distinct().ToArray());

        return new FundHoldersSource(window, funds, reportsByFund, lines,
            await UnresolvedNotCountedAsync(since, windowReports.Keys.ToHashSet(), cancellationToken));
    }

    /// <summary>Unresolved names an admin mapped to one of the instruments after import (requirement 4).</summary>
    private async Task<string[]> MappedNamesAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ids)
        {
            var text = id.ToString("D");
            var rows = await db.FundPortfolioGovernedMappings.AsNoTracking()
                .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && row.IsApproved &&
                              row.ResolutionJson.Contains(text))
                .Select(row => new { row.RawValue, row.ResolutionJson })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
                if (MappedInstrument(row.ResolutionJson) == id)
                    names.Add(row.RawValue);
        }

        return names.ToArray();
    }

    /// <summary>Distinct share names in the window's reports without a symbol and without an approved mapping.</summary>
    private async Task<int> UnresolvedNotCountedAsync(DateOnly since, IReadOnlySet<Guid> reportIds, CancellationToken cancellationToken)
    {
        var unresolved = (await db.FundEquityPeriodActivities.AsNoTracking()
                .Where(row => row.PeriodEndDate >= since && row.TradingInstrumentId == null &&
                              (row.SecurityType == FundEquitySecurityType.OrdinaryEquity || row.SecurityType == FundEquitySecurityType.Unresolved))
                .Select(row => new { row.ReportId, row.NormalizedSecurityName })
                .ToListAsync(cancellationToken))
            .Where(row => reportIds.Contains(row.ReportId))
            .Select(row => row.NormalizedSecurityName)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (unresolved.Length == 0) return 0;

        var mapped = await db.FundPortfolioGovernedMappings.AsNoTracking()
            .Where(row => row.MappingType == FundPortfolioMappingReviewType.SecurityNameMapping && row.IsApproved && unresolved.Contains(row.RawValue))
            .Select(row => row.RawValue)
            .ToListAsync(cancellationToken);
        return unresolved.Length - mapped.Distinct(StringComparer.Ordinal).Count();
    }

    private static Guid? MappedInstrument(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<MappingJson>(json, Json)?.TradingInstrumentId;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string MonthKey(DateOnly periodEnd, string? jalali) =>
        FundJalaliMonth.Parse(jalali) is { } month ? $"j:{month.Year}/{month.Month}" : $"g:{periodEnd.Year}/{periodEnd.Month}";

    private sealed record MappingJson(Guid? TradingInstrumentId, string? Symbol, string? LinkedName);
}
