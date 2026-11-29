using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.MarketPrices;

/// <summary>
/// Read-only diagnostics for Feature 169's checkpoint: the boundary check of the provider's adjustment
/// date and the price-history coverage of option underlyings. Raw daily trades are matched to events by
/// instrument code, across every catalog row that carries the code (one row per provider); when several
/// stored rows exist for one day, the highest value is used, which only matters if sources disagree.
/// PostgreSQL only (window functions).
/// </summary>
public sealed class EfCorePriceAdjustmentDiagnostics(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider) : IPriceAdjustmentDiagnostics
{
    private static readonly TimeSpan MarketOffset = TimeSpan.FromHours(3.5);

    // Every active event of every flow, with the trade rows of its source date and of the trading days
    // just before and after it. "Active" leaves out rows that were superseded, vanished or rejected.
    private const string BoundarySql = """
        WITH events AS (
            SELECT DISTINCT "InsCode", "SourceDate", "AdjustedPrice", "UnadjustedPrice"
            FROM "PriceAdjustmentEvents"
            WHERE "Status" NOT IN ('Superseded', 'MissingFromSource', 'Rejected')
              AND "AdjustedPrice" > 0 AND "UnadjustedPrice" > 0
        ),
        daily AS (
            SELECT ti."InstrumentCode" AS ins, d."TradingDate" AS day,
                   MAX(d."ClosingPrice") AS close, MAX(d."PriceYesterday") AS base_price
            FROM "DailyInstrumentTrades" d
            JOIN "TradingInstruments" ti ON ti."Id" = d."TradingInstrumentId"
            WHERE d."ClosingPrice" > 0
              AND ti."InstrumentCode" IN (SELECT DISTINCT "InsCode" FROM events)
            GROUP BY ti."InstrumentCode", d."TradingDate"
        ),
        sequenced AS (
            SELECT ins, day, close, base_price,
                   LAG(day) OVER w AS previous_day, LAG(close) OVER w AS previous_close,
                   LEAD(day) OVER w AS next_day, LEAD(base_price) OVER w AS next_base_price
            FROM daily
            WINDOW w AS (PARTITION BY ins ORDER BY day)
        )
        SELECT e."InsCode" AS "InsCode", e."SourceDate" AS "SourceDate",
               e."AdjustedPrice" AS "AdjustedPrice", e."UnadjustedPrice" AS "UnadjustedPrice",
               s.close AS "CloseOnSourceDate", s.base_price AS "PriceYesterdayOnSourceDate",
               s.previous_day AS "PreviousTradingDate", s.previous_close AS "PreviousClose",
               s.next_day AS "NextTradingDate", s.next_base_price AS "NextPriceYesterday"
        FROM events e
        LEFT JOIN sequenced s ON s.ins = e."InsCode" AND s.day = e."SourceDate"
        """;

    public async Task<AdjustmentBoundaryCheckReport> CheckBoundaryAsync(CancellationToken cancellationToken)
    {
        var rows = await dbContext.Database
            .SqlQueryRaw<BoundaryRow>(BoundarySql)
            .ToListAsync(cancellationToken);
        return AdjustmentBoundaryCheck.Evaluate(rows.Select(row => new AdjustmentBoundaryObservation(
                row.InsCode, row.SourceDate, row.AdjustedPrice, row.UnadjustedPrice,
                row.CloseOnSourceDate, row.PriceYesterdayOnSourceDate,
                row.PreviousTradingDate, row.PreviousClose,
                row.NextTradingDate, row.NextPriceYesterday))
            .ToArray());
    }

    public async Task<PriceHistoryCoverageReport> GetOptionUnderlyingCoverageAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().ToOffset(MarketOffset).DateTime);

        var underlyings = await (
                from contract in dbContext.OptionContracts.AsNoTracking()
                where contract.ExpiryDate >= today
                join instrument in dbContext.TradingInstruments.AsNoTracking()
                    on contract.UnderlyingInstrumentId equals instrument.Id
                group contract by new { instrument.InstrumentCode, instrument.Symbol } into grouped
                select new { grouped.Key.InstrumentCode, grouped.Key.Symbol, Contracts = grouped.Count() })
            .ToListAsync(cancellationToken);
        var byCode = underlyings
            .GroupBy(row => row.InstrumentCode)
            .Select(group => new
            {
                Code = group.Key,
                Symbol = group.OrderByDescending(row => row.Contracts).First().Symbol,
                Contracts = group.Sum(row => row.Contracts)
            })
            .ToArray();
        var codes = byCode.Select(row => row.Code).ToArray();

        var history = await (
                from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                join instrument in dbContext.TradingInstruments.AsNoTracking()
                    on trade.TradingInstrumentId equals instrument.Id
                where codes.Contains(instrument.InstrumentCode) && trade.ClosingPrice > 0
                group trade.TradingDate by instrument.InstrumentCode into grouped
                select new
                {
                    Code = grouped.Key,
                    Days = grouped.Distinct().Count(),
                    First = grouped.Min(),
                    Last = grouped.Max()
                })
            .ToDictionaryAsync(row => row.Code, cancellationToken);

        var inactive = new[] { "Superseded", "MissingFromSource", "Rejected" };
        var events = await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .Where(row => codes.Contains(row.InsCode) && !inactive.Contains(row.Status))
            .GroupBy(row => row.InsCode)
            .Select(group => new { Code = group.Key, Count = group.Select(row => row.SourceDate).Distinct().Count() })
            .ToDictionaryAsync(row => row.Code, row => row.Count, cancellationToken);

        var lines = byCode
            .Select(row =>
            {
                var stored = history.GetValueOrDefault(row.Code);
                var days = stored?.Days ?? 0;
                return new UnderlyingPriceHistoryCoverage(
                    row.Symbol, row.Code, row.Contracts, days, stored?.First, stored?.Last,
                    events.GetValueOrDefault(row.Code), days >= 31, days >= 61, days >= 91);
            })
            .OrderBy(line => line.Symbol, StringComparer.Ordinal)
            .ToArray();
        return new PriceHistoryCoverageReport(today, lines);
    }

    private sealed class BoundaryRow
    {
        public long InsCode { get; init; }
        public DateOnly SourceDate { get; init; }
        public decimal AdjustedPrice { get; init; }
        public decimal UnadjustedPrice { get; init; }
        public decimal? CloseOnSourceDate { get; init; }
        public decimal? PriceYesterdayOnSourceDate { get; init; }
        public DateOnly? PreviousTradingDate { get; init; }
        public decimal? PreviousClose { get; init; }
        public DateOnly? NextTradingDate { get; init; }
        public decimal? NextPriceYesterday { get; init; }
    }
}
