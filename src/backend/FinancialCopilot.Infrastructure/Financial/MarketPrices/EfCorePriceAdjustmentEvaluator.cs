using FinancialCopilot.Application.FinancialData.MarketPrices;
using FinancialCopilot.Domain.Financial.MarketPrices.Adjustments;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FinancialCopilot.Infrastructure.Financial.MarketPrices;

/// <summary>
/// Evaluates stored adjustment events with <see cref="PriceAdjustmentEventRules"/> (Feature 169 stage 2)
/// and stores status, ex-date and note. Trades are read per batch of instrument codes across every catalog
/// row of a code; raw rows are never written. One save at the end, so a failed run changes nothing.
/// </summary>
public sealed class EfCorePriceAdjustmentEvaluator(
    FinancialIngestionDbContext dbContext,
    TimeProvider timeProvider,
    ILogger<EfCorePriceAdjustmentEvaluator> logger) : IPriceAdjustmentEvaluator
{
    /// <summary>Instrument codes whose trades are loaded in one query.</summary>
    public const int InstrumentBatchSize = 200;

    private static readonly string[] NotEvaluated =
    [
        nameof(PriceAdjustmentEventStatus.Superseded),
        nameof(PriceAdjustmentEventStatus.MissingFromSource)
    ];

    public async Task<PriceAdjustmentEvaluationResult> EvaluateAsync(CancellationToken cancellationToken)
    {
        var started = timeProvider.GetUtcNow();
        var rows = await dbContext.PriceAdjustmentEvents
            .Where(row => !NotEvaluated.Contains(row.Status) && row.AdjustedPrice > 0 && row.UnadjustedPrice > 0)
            .ToListAsync(cancellationToken);
        var instruments = rows.GroupBy(row => row.InsCode).ToArray();

        var changed = 0;
        foreach (var batch in instruments.Chunk(InstrumentBatchSize))
        {
            var codes = batch.Select(group => group.Key).ToArray();
            var trades = (await (
                    from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                    join instrument in dbContext.TradingInstruments.AsNoTracking()
                        on trade.TradingInstrumentId equals instrument.Id
                    where codes.Contains(instrument.InstrumentCode) && trade.ClosingPrice > 0
                    select new { instrument.InstrumentCode, trade.TradingDate, trade.ClosingPrice, trade.PriceYesterday })
                .ToListAsync(cancellationToken))
                .ToLookup(
                    trade => trade.InstrumentCode,
                    trade => new DailyPricePoint(
                        trade.TradingDate, trade.ClosingPrice, trade.PriceYesterday > 0 ? trade.PriceYesterday : null));

            foreach (var group in batch)
            {
                var byId = group.ToDictionary(row => row.Id);
                var evaluations = PriceAdjustmentEventRules.EvaluateInstrument(
                    group.Select(row => new PriceAdjustmentCandidate(
                        row.Id, row.SourceDate, row.GroupOrdinal, row.AdjustedPrice, row.UnadjustedPrice)).ToArray(),
                    trades[group.Key].ToArray());

                foreach (var evaluation in evaluations)
                {
                    var row = byId[evaluation.Id];
                    var status = evaluation.Status.ToString();
                    if (row.Status == status && row.ExDate == evaluation.ExDate && row.VerificationNote == evaluation.Note)
                        continue;
                    row.Status = status;
                    row.ExDate = evaluation.ExDate;
                    row.VerificationNote = evaluation.Note;
                    changed++;
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var counts = await dbContext.PriceAdjustmentEvents.AsNoTracking()
            .GroupBy(row => row.Status)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var result = new PriceAdjustmentEvaluationResult(
            instruments.Length, rows.Count, changed, counts, timeProvider.GetUtcNow() - started);
        logger.LogInformation(
            "Price adjustment events evaluated ({Rule}): {Instruments} instruments, {Rows} rows, {Changed} changed in {Duration}; statuses {Statuses}.",
            AdjustmentBoundaryRule.Name, result.InstrumentsEvaluated, result.RowsEvaluated, result.RowsChanged, result.Duration,
            string.Join(", ", counts.OrderBy(pair => pair.Key).Select(pair => $"{pair.Key} {pair.Value}")));
        return result;
    }
}
