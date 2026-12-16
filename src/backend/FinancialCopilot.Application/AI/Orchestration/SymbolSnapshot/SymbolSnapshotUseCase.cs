using System.Diagnostics;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.Scanner;
using FinancialCopilot.Domain.Financial.ValueObjects;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Composes the card from the same use cases that serve the full capabilities, so a card number equals the number
/// the user sees after pressing its button. Each section is isolated: a failure in one never fails the turn.
/// </summary>
public sealed class SymbolSnapshotUseCase(
    IEligibleSymbolResolver eligibleSymbols,
    IMarketQuoteResolver quotes,
    IMonthlyActivityTrendQueryUseCase monthlyTrend,
    IQuarterlyFinancialReportsQueryUseCase quarterlyReports,
    SymbolSnapshotOptions options,
    IChatCapabilityAvailability? availability = null,
    ISymbolSnapshotSectionObserver? observer = null,
    ITechnicalDailyGaugesReader? technical = null,
    ISymbolShareCountReader? shareCounts = null,
    IValuationGaugeCardsUseCase? gauges = null,
    ICanonicalQueryEntityResolver? entities = null) : ISymbolSnapshotUseCase
{
    private const string NoPriceFa = "قیمتی برای این نماد ثبت نشده است.";
    private const string NoMonthlyFa = "گزارش ماهانه‌ای برای این نماد ثبت نشده است.";
    private const string NoQuarterlyFa = "گزارش فصلی‌ای برای این نماد ثبت نشده است.";
    private const string UnavailableFa = "این بخش فعلاً در دسترس نیست.";
    private const string UnavailableForProviderFa = "این بخش در منبع دادهٔ فعال در دسترس نیست.";

    private const int SalesItem = 15;
    private const int GrossProfitItem = 139;
    public const int NetProfitItem = 143;
    public const int EpsItem = 160;
    private const int NetInterestIncomeItem = 306;
    private const int NetFeeIncomeItem = 307;
    private const string BankingTemplate = "BankingIncomeStatement";

    // The same fiscal quarter of the previous year is the fifth column when no quarter is missing.
    private const int QuartersForYearOverYear = 5;

    /// <summary>Change «card-v2»: quarterly amounts are stored in million rials; the card shows billion toman.</summary>
    public const string BillionTomanLabelFa = "میلیارد تومان";
    private const decimal MillionRialsPerBillionToman = 10_000m;

    private static readonly IReadOnlyList<ValuationGaugeKind> ValuationKinds =
        [ValuationGaugeKind.Pe, ValuationGaugeKind.Ps, ValuationGaugeKind.Equilibrium];

    private static readonly int[] GeneralRowItems = [SalesItem, GrossProfitItem, NetProfitItem, EpsItem];
    private static readonly int[] BankingRowItems = [NetInterestIncomeItem, NetFeeIncomeItem, NetProfitItem, EpsItem];
    private static readonly string[] QuarterOrdinals = ["اول", "دوم", "سوم", "چهارم"];
    private static readonly string[] MonthNames =
        ["فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور", "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"];

    public async Task<SymbolSnapshotResult?> ExecuteAsync(string symbol, string correlationId, CancellationToken cancellationToken)
    {
        var company = await eligibleSymbols.ResolveAsync(SymbolSnapshotIntentRules.CompactKey(symbol), cancellationToken);
        if (company is null)
            return null;

        using var turn = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        turn.CancelAfter(options.TurnBudgetMilliseconds);

        var price = await RunSectionAsync(
            "price", correlationId, turn.Token, cancellationToken,
            token => ReadPriceAsync(company.Symbol, token),
            result => result.Status,
            status => new SymbolSnapshotPrice(status, UnavailableFa));
        price = await WithMarketValueAsync(price, company, correlationId, turn.Token, cancellationToken);
        var monthly = IsAvailable(CapabilityExecutionRoutes.MonthlyActivityTrend)
            ? await RunSectionAsync(
                "monthly", correlationId, turn.Token, cancellationToken,
                token => ReadMonthlyAsync(company.Symbol, token),
                result => result.Status,
                status => new SymbolSnapshotMonthlySales(status, UnavailableFa))
            : new SymbolSnapshotMonthlySales(SymbolSnapshotSectionStatus.UnavailableForProvider, UnavailableForProviderFa);
        var quarterly = await RunSectionAsync(
            "quarterly", correlationId, turn.Token, cancellationToken,
            token => ReadQuarterlyAsync(company.Symbol, token),
            result => result.Status,
            status => new SymbolSnapshotQuarterlyReport(status, UnavailableFa));

        // Change «symbol-card-enrich»: an extra, never a reason to call the card partial; hidden unless Available.
        var technicalSection = technical is not null && IsAvailable(CapabilityExecutionRoutes.TechnicalOverview)
            ? await RunSectionAsync(
                "technical", correlationId, turn.Token, cancellationToken,
                token => ReadTechnicalAsync(company.Symbol, token),
                result => result.Status,
                status => new SymbolSnapshotTechnical(status))
            : null;

        // Change «card-v2»: own section timeout from the caller's token, so a slow price never cuts the valuation lines.
        var valuation = gauges is not null && IsAvailable(CapabilityExecutionRoutes.ValuationGauges)
            ? await RunSectionAsync(
                "valuation", correlationId, cancellationToken, cancellationToken,
                token => ReadValuationAsync(company, token),
                result => result.Status,
                status => new SymbolSnapshotValuation(status))
            : null;

        var hasData = price.Status == SymbolSnapshotSectionStatus.Available ||
                      monthly.Status == SymbolSnapshotSectionStatus.Available ||
                      quarterly.Status == SymbolSnapshotSectionStatus.Available;
        var intro = hasData
            ? $"خلاصهٔ آخرین داده‌های «{company.Symbol}». برای جزئیات یکی از گزینه‌های زیر را انتخاب کنید."
            : $"برای «{company.Symbol}» فعلاً داده‌ای برای نمایش وجود ندارد.";
        return new SymbolSnapshotResult(
            company.Symbol, company.CompanyName, company.MarketName, company.GroupName, intro, price, monthly, quarterly,
            technicalSection, valuation);
    }

    private bool IsAvailable(string route) => availability?.Evaluate(route).IsAvailable ?? true;

    private async Task<TSection> RunSectionAsync<TSection>(
        string section,
        string correlationId,
        CancellationToken turnToken,
        CancellationToken callerToken,
        Func<CancellationToken, Task<TSection>> read,
        Func<TSection, SymbolSnapshotSectionStatus> statusOf,
        Func<SymbolSnapshotSectionStatus, TSection> unavailable)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            using var sectionTimeout = CancellationTokenSource.CreateLinkedTokenSource(turnToken);
            sectionTimeout.CancelAfter(options.SectionTimeoutMilliseconds);
            var result = await read(sectionTimeout.Token);
            Report(section, correlationId, statusOf(result), started, null);
            return result;
        }
        catch (Exception exception) when (!callerToken.IsCancellationRequested)
        {
            Report(section, correlationId, SymbolSnapshotSectionStatus.Unavailable, started, exception);
            return unavailable(SymbolSnapshotSectionStatus.Unavailable);
        }
    }

    private void Report(string section, string correlationId, SymbolSnapshotSectionStatus status, long started, Exception? failure)
    {
        var elapsed = Stopwatch.GetElapsedTime(started);
        Activity.Current?.SetTag($"symbol_snapshot.{section}.status", status.ToString());
        Activity.Current?.SetTag($"symbol_snapshot.{section}.elapsed_ms", elapsed.TotalMilliseconds);
        observer?.Record(correlationId, section, status, elapsed, failure);
    }

    private async Task<SymbolSnapshotPrice> ReadPriceAsync(string symbol, CancellationToken cancellationToken)
    {
        var result = await quotes.ResolveAsync([new SymbolCode(symbol)], cancellationToken);
        var quote = result.Observations.FirstOrDefault();
        if (quote is null)
            return new SymbolSnapshotPrice(SymbolSnapshotSectionStatus.NoData, NoPriceFa);

        var tradingDate = quote.TradingDate != default ? quote.TradingDate : DateOnly.FromDateTime(quote.AsOf.UtcDateTime);
        return new SymbolSnapshotPrice(
            SymbolSnapshotSectionStatus.Available,
            null,
            quote.LatestPrice,
            quote.PriceChangePercentage,
            FiscalCalendarPolicy.ToJalali(tradingDate));
    }

    /// <summary>
    /// Change «market-value»: the card's own last price × the main instrument's share count. Read only when the price is
    /// there; any failure or a missing count leaves the price as it is.
    /// </summary>
    private async Task<SymbolSnapshotPrice> WithMarketValueAsync(
        SymbolSnapshotPrice price, EligibleSymbol company, string correlationId, CancellationToken turnToken,
        CancellationToken callerToken)
    {
        if (shareCounts is null || company.CompanyId is not { } companyId ||
            price is not { Status: SymbolSnapshotSectionStatus.Available, LatestPrice: > 0m })
            return price;

        var shares = await RunSectionAsync<decimal?>(
            "market_value", correlationId, turnToken, callerToken,
            token => shareCounts.FindAsync(companyId, token),
            count => count is > 0m ? SymbolSnapshotSectionStatus.Available : SymbolSnapshotSectionStatus.NoData,
            _ => null);
        return shares is > 0m ? price with { MarketValueRials = price.LatestPrice!.Value * shares.Value } : price;
    }

    private async Task<SymbolSnapshotTechnical> ReadTechnicalAsync(string symbol, CancellationToken cancellationToken)
    {
        var daily = await technical!.GetDailyAsync(symbol, cancellationToken);
        return daily is null
            ? new SymbolSnapshotTechnical(SymbolSnapshotSectionStatus.NoData)
            : new SymbolSnapshotTechnical(
                SymbolSnapshotSectionStatus.Available,
                FiscalCalendarPolicy.ToJalali(daily.TradingDate),
                daily.Summary,
                daily.Oscillators,
                daily.MovingAverages);
    }

    /// <summary>
    /// Change «card-v2»: P/E, P/S and the equilibrium range in one read of the stored gauge snapshot, the same values the
    /// gauge card shows. The company is found as the gauge answer finds it (canonical entity, else the card's own name).
    /// </summary>
    private async Task<SymbolSnapshotValuation> ReadValuationAsync(EligibleSymbol company, CancellationToken cancellationToken)
    {
        var entity = entities is null
            ? null
            : await entities.ResolveMentionAsync(company.Symbol, cancellationToken) is EntityResolutionResult.Resolved resolved
                ? resolved.Entity
                : null;
        var security = new ValuationGaugeSecurity(
            entity?.DisplaySymbol ?? company.Symbol,
            entity?.CanonicalId is { } id && id != Guid.Empty ? id : null,
            entity?.ExternalCompanyId,
            entity?.CompanyName ?? company.CompanyName);
        var result = await gauges!.ExecuteAsync(new ValuationGaugeCardsQuery(security, ValuationKinds), cancellationToken);

        var pe = Ratio(result, ValuationGaugeKind.Pe);
        var ps = Ratio(result, ValuationGaugeKind.Ps);
        var equilibriumCard = result.Cards.FirstOrDefault(card => card.Kind == ValuationGaugeKind.Equilibrium);
        var equilibrium = equilibriumCard is { Equilibrium: { } facts } && equilibriumCard.IsDisplayable()
            ? new SymbolSnapshotEquilibrium(facts.Lower, facts.Midpoint, facts.Upper, facts.Position)
            : null;
        return pe is null && ps is null && equilibrium is null
            ? new SymbolSnapshotValuation(SymbolSnapshotSectionStatus.NoData)
            : new SymbolSnapshotValuation(SymbolSnapshotSectionStatus.Available, pe, ps, equilibrium);
    }

    private static SymbolSnapshotRatio? Ratio(ValuationGaugeCardsResult result, ValuationGaugeKind kind)
    {
        var card = result.Cards.FirstOrDefault(item => item.Kind == kind);
        return card is { Ratio.Current: { } current } && card.IsDisplayable()
            ? new SymbolSnapshotRatio(current, card.Insights?.DistanceToAveragePercent, card.Ratio.Position)
            : null;
    }

    private async Task<SymbolSnapshotMonthlySales> ReadMonthlyAsync(string symbol, CancellationToken cancellationToken)
    {
        var trend = await monthlyTrend.ExecuteAsync(
            new MonthlyActivityTrendQuery(symbol, symbol, IncludeChartPayload: false),
            cancellationToken);
        if (trend?.LatestMonthlySalesAmount is not { } amount)
            return new SymbolSnapshotMonthlySales(SymbolSnapshotSectionStatus.NoData, NoMonthlyFa);

        return new SymbolSnapshotMonthlySales(
            SymbolSnapshotSectionStatus.Available,
            null,
            $"{MonthNames[trend.LatestReportMonth - 1]} {trend.LatestReportYear}",
            trend.UnitLabelFa,
            amount,
            trend.SalesAmountMomGrowthPercent,
            trend.SalesAmountYoYGrowthPercent);
    }

    private async Task<SymbolSnapshotQuarterlyReport> ReadQuarterlyAsync(string symbol, CancellationToken cancellationToken)
    {
        var report = await quarterlyReports.ExecuteAsync(
            new QuarterlyFinancialReportTableQuery(string.Empty, symbol, QuartersForYearOverYear),
            cancellationToken);
        var latest = report.PeriodsNewestFirst.FirstOrDefault();
        if (latest is null ||
            report.Outcome is not (QuarterlyFinancialReportOutcome.SuccessfulTable or QuarterlyFinancialReportOutcome.PartialTable))
            return new SymbolSnapshotQuarterlyReport(SymbolSnapshotSectionStatus.NoData, NoQuarterlyFa);

        var isBanking = report.TemplateId == BankingTemplate;
        var sameQuarterLastYear = report.PeriodsNewestFirst.FirstOrDefault(period =>
            period.FiscalYear == latest.FiscalYear - 1 && period.Quarter == latest.Quarter);
        var rows = (isBanking ? BankingRowItems : GeneralRowItems)
            .Select(item => report.Rows.FirstOrDefault(row => row.SourceItemId == item))
            .Where(row => row is not null)
            .Select(row => ToSummaryRow(row!, latest, sameQuarterLastYear, isBanking))
            .ToArray();
        if (rows.All(row => row.Value is null))
            return new SymbolSnapshotQuarterlyReport(SymbolSnapshotSectionStatus.NoData, NoQuarterlyFa);

        var latestReport = report.SelectedReports?.FirstOrDefault(selected =>
            selected.PeriodEnd == latest.End && selected.PeriodMonths == latest.Quarter * 3);
        return new SymbolSnapshotQuarterlyReport(
            SymbolSnapshotSectionStatus.Available,
            null,
            $"فصل {QuarterOrdinals[latest.Quarter - 1]} {latest.FiscalYear}",
            latestReport?.IsAudited,
            rows);
    }

    private static SymbolSnapshotQuarterlyRow ToSummaryRow(
        QuarterlyFinancialRow row,
        QuarterlyFiscalPeriod latest,
        QuarterlyFiscalPeriod? sameQuarterLastYear,
        bool isBanking)
    {
        var current = row.Cells.GetValueOrDefault(latest.Label);
        var value = current is { State: QuarterlyCellState.Available } ? current.Value : null;
        var baseCell = sameQuarterLastYear is null ? null : row.Cells.GetValueOrDefault(sameQuarterLastYear.Label);
        var yearOverYear = current is not null && baseCell is not null
            ? QuarterlyFinancialReportsNormalizer.Compare(row.RowId, latest, sameQuarterLastYear!, current, baseCell, isBanking)
            : null;
        var perShare = row.Unit == "rial_per_share";
        return new SymbolSnapshotQuarterlyRow(
            row.LabelFa,
            perShare ? "ریال" : BillionTomanLabelFa,
            perShare || value is null ? value : ToBillionToman(value.Value),
            yearOverYear is { State: QuarterlyComparisonState.Available } ? yearOverYear.RelativeChangePercent : null,
            row.SourceItemId);
    }

    /// <summary>
    /// Change «card-v2» (owner, 2026-12-16): million rials ÷ 10,000. Whole billions from ten upward, one decimal from one,
    /// two below one, so a small amount does not show as zero.
    /// </summary>
    public static decimal ToBillionToman(decimal millionRials)
    {
        var billionToman = millionRials / MillionRialsPerBillionToman;
        var magnitude = Math.Abs(billionToman);
        var decimals = magnitude >= 10m ? 0 : magnitude >= 1m ? 1 : 2;
        return Math.Round(billionToman, decimals, MidpointRounding.AwayFromZero);
    }
}
