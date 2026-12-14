using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.Services;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 B10 inputs over the ingestion tables. Spans come from catalogue daily trades and from backfill orphans
/// (codes the catalogue does not know); only codes whose normalized symbol is shared with another code are returned.
/// A day stored by several sources uses the higher close and base price (the Feature 169 reader's rule).
/// </summary>
public sealed class EfCoreInstrumentHistorySpans(FinancialIngestionDbContext dbContext) : IInstrumentHistorySpans
{
    private const string TradeKind = "Trade";

    private sealed record Stat(long Code, DateOnly First, DateOnly Last, int Bars);

    public async Task<IReadOnlyList<InstrumentHistorySpan>> ListSharedSymbolSpansAsync(CancellationToken cancellationToken)
    {
        var catalogueSymbols = (await dbContext.TradingInstruments.AsNoTracking()
                .Select(row => new { row.InstrumentCode, row.Symbol, row.IsActive, row.LastSynchronizedAt })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InstrumentCode)
            .ToDictionary(
                group => group.Key,
                group => group.OrderByDescending(row => row.IsActive).ThenByDescending(row => row.LastSynchronizedAt).First().Symbol);

        var catalogueStats = (await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                                     join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                                     where trade.ClosingPrice > 0
                                     group trade.TradingDate by instrument.InstrumentCode into byCode
                                     select new { Code = byCode.Key, First = byCode.Min(), Last = byCode.Max(), Bars = byCode.Distinct().Count() })
                .ToListAsync(cancellationToken))
            .Select(item => new Stat(item.Code, item.First, item.Last, item.Bars))
            .ToList();

        var orphanStats = (await dbContext.HistoricalOrphanDailyBars.AsNoTracking()
                .Where(row => row.Kind == TradeKind && row.ClosingPrice > 0)
                .GroupBy(row => row.InsCode)
                .Select(group => new { Code = group.Key, First = group.Min(row => row.TradingDate), Last = group.Max(row => row.TradingDate), Bars = group.Count() })
                .ToListAsync(cancellationToken))
            .Where(item => !catalogueSymbols.ContainsKey(item.Code))
            .Select(item => new Stat(item.Code, item.First, item.Last, item.Bars))
            .ToList();

        var orphanSymbols = (await dbContext.HistoricalOrphanDailyBars.AsNoTracking()
                .Where(row => row.Kind == TradeKind && row.Symbol != "")
                .GroupBy(row => new { row.InsCode, row.Symbol })
                .Select(group => new { group.Key.InsCode, group.Key.Symbol, Last = group.Max(row => row.TradingDate) })
                .ToListAsync(cancellationToken))
            .GroupBy(row => row.InsCode)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.Last).First().Symbol);

        var candidates = catalogueStats
            .Select(stat => (Stat: stat, Source: HistorySpanSource.Catalogue, Symbol: catalogueSymbols.GetValueOrDefault(stat.Code, string.Empty)))
            .Concat(orphanStats.Select(stat => (Stat: stat, Source: HistorySpanSource.Orphan, Symbol: orphanSymbols.GetValueOrDefault(stat.Code, string.Empty))))
            .Select(item => (item.Stat, item.Source, item.Symbol, Key: PersianSymbolNormalizer.Normalize(item.Symbol)))
            .Where(item => item.Key.Length > 0)
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .Where(group => group.Select(item => item.Stat.Code).Distinct().Count() > 1)
            .SelectMany(group => group)
            .ToList();
        if (candidates.Count == 0)
            return [];

        var catalogueCodes = candidates.Where(item => item.Source == HistorySpanSource.Catalogue).Select(item => item.Stat.Code).ToHashSet();
        var orphanCodes = candidates.Where(item => item.Source == HistorySpanSource.Orphan).Select(item => item.Stat.Code).ToHashSet();
        var edgeDays = candidates.SelectMany(item => new[] { item.Stat.First, item.Stat.Last }).Distinct().ToList();

        var catalogueEdges = (await (from trade in dbContext.DailyInstrumentTrades.AsNoTracking()
                                     join instrument in dbContext.TradingInstruments.AsNoTracking() on trade.TradingInstrumentId equals instrument.Id
                                     where trade.ClosingPrice > 0 && catalogueCodes.Contains(instrument.InstrumentCode) && edgeDays.Contains(trade.TradingDate)
                                     select new { Code = instrument.InstrumentCode, Day = trade.TradingDate, Close = trade.ClosingPrice, Yesterday = (decimal?)trade.PriceYesterday })
                .ToListAsync(cancellationToken))
            .Select(row => (row.Code, row.Day, row.Close, row.Yesterday));

        var orphanEdges = orphanCodes.Count == 0
            ? []
            : (await dbContext.HistoricalOrphanDailyBars.AsNoTracking()
                    .Where(row => row.Kind == TradeKind && row.ClosingPrice > 0 && orphanCodes.Contains(row.InsCode) && edgeDays.Contains(row.TradingDate))
                    .Select(row => new { Code = row.InsCode, Day = row.TradingDate, Close = row.ClosingPrice!.Value, row.PriceYesterday })
                    .ToListAsync(cancellationToken))
                .Select(row => (row.Code, row.Day, row.Close, Yesterday: row.PriceYesterday));

        var edges = catalogueEdges.Concat(orphanEdges)
            .GroupBy(row => (row.Code, row.Day))
            .ToDictionary(
                group => group.Key,
                group => (Close: group.Max(row => row.Close), Yesterday: group.Max(row => row.Yesterday is > 0 ? row.Yesterday : null)));

        var spans = new List<InstrumentHistorySpan>(candidates.Count);
        foreach (var item in candidates)
        {
            if (!edges.TryGetValue((item.Stat.Code, item.Stat.First), out var first) || !edges.TryGetValue((item.Stat.Code, item.Stat.Last), out var last))
                continue;
            spans.Add(new InstrumentHistorySpan(
                item.Stat.Code, item.Symbol, item.Source, item.Stat.First, item.Stat.Last, item.Stat.Bars,
                first.Close, first.Yesterday, last.Close));
        }

        return spans;
    }
}

/// <summary>Feature 199 B10 store: proposals, decisions and their append-only log.</summary>
public sealed class EfCoreInsCodeLinkStore(FinancialIngestionDbContext dbContext) : IInsCodeLinkStore
{
    public async Task<IReadOnlyList<InsCodeLink>> ListAsync(InsCodeLinkStatus? status, CancellationToken cancellationToken)
    {
        var query = dbContext.InsCodeLinks.AsNoTracking();
        if (status is { } value)
        {
            var text = value.ToString();
            query = query.Where(row => row.Status == text);
        }

        var rows = await query.ToListAsync(cancellationToken);
        return rows.OrderBy(row => row.Symbol, StringComparer.Ordinal).ThenBy(row => row.OldFirstDay).Select(ToLink).ToList();
    }

    public async Task<InsCodeLinkDetail?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await dbContext.InsCodeLinks.AsNoTracking().SingleOrDefaultAsync(link => link.Id == id, cancellationToken);
        if (row is null)
            return null;

        var decisions = (await dbContext.InsCodeLinkDecisions.AsNoTracking()
                .Where(decision => decision.LinkId == id)
                .ToListAsync(cancellationToken))
            .OrderBy(decision => decision.Id)
            .Select(decision => new InsCodeLinkDecision(Enum.Parse<InsCodeLinkStatus>(decision.Status), decision.Actor, decision.Note, decision.DecidedAt))
            .ToList();
        return new InsCodeLinkDetail(ToLink(row), decisions);
    }

    public async Task<InsCodeLinkScanSave> SaveScanAsync(IReadOnlyList<InsCodeLinkProposal> proposals, DateTimeOffset scannedAt, CancellationToken cancellationToken)
    {
        var existing = await dbContext.InsCodeLinks.ToListAsync(cancellationToken);
        var byPair = existing.ToDictionary(row => (row.OldInsCode, row.NewInsCode));
        int added = 0, refreshed = 0, decided = 0;
        var found = new HashSet<(long, long)>();

        foreach (var proposal in proposals)
        {
            var pair = (proposal.Old.InsCode, proposal.New.InsCode);
            if (!found.Add(pair))
                continue;

            if (!byPair.TryGetValue(pair, out var row))
            {
                row = new InsCodeLinkRow
                {
                    Id = Guid.NewGuid(),
                    OldInsCode = proposal.Old.InsCode,
                    NewInsCode = proposal.New.InsCode,
                    Status = nameof(InsCodeLinkStatus.Proposed),
                    ProposedAt = scannedAt
                };
                Apply(row, proposal);
                dbContext.InsCodeLinks.Add(row);
                added++;
            }
            else if (row.Status == nameof(InsCodeLinkStatus.Proposed))
            {
                Apply(row, proposal);
                refreshed++;
            }
            else
            {
                decided++;
            }

            row.LastScannedAt = scannedAt;
            row.StillProposedByLastScan = true;
        }

        var gone = 0;
        foreach (var row in existing.Where(row => !found.Contains((row.OldInsCode, row.NewInsCode))))
        {
            if (row.StillProposedByLastScan)
                gone++;
            row.StillProposedByLastScan = false;
            row.LastScannedAt = scannedAt;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return new InsCodeLinkScanSave(added, refreshed, decided, gone);
    }

    public async Task SaveDecisionAsync(Guid id, InsCodeLinkDecision decision, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var row = await dbContext.InsCodeLinks.SingleAsync(link => link.Id == id, cancellationToken);
        row.Status = decision.Status.ToString();
        row.DecidedAt = decision.At;
        row.DecidedBy = decision.Actor;
        row.DecisionNote = decision.Note;
        dbContext.InsCodeLinkDecisions.Add(new InsCodeLinkDecisionRow
        {
            LinkId = id,
            Status = decision.Status.ToString(),
            Actor = decision.Actor,
            Note = decision.Note,
            DecidedAt = decision.At
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void Apply(InsCodeLinkRow row, InsCodeLinkProposal proposal)
    {
        row.Symbol = Truncate(proposal.New.Symbol.Length > 0 ? proposal.New.Symbol : proposal.Old.Symbol, 64);
        row.OldSource = proposal.Old.Source.ToString();
        row.OldFirstDay = proposal.Old.FirstDay;
        row.OldLastDay = proposal.Old.LastDay;
        row.OldBars = proposal.Old.Bars;
        row.OldLastClose = proposal.Old.LastClose;
        row.NewSource = proposal.New.Source.ToString();
        row.NewFirstDay = proposal.New.FirstDay;
        row.NewLastDay = proposal.New.LastDay;
        row.NewBars = proposal.New.Bars;
        row.NewFirstYesterday = proposal.New.FirstYesterday;
        row.NewFirstClose = proposal.New.FirstClose;
        row.GapCalendarDays = proposal.GapCalendarDays;
        row.BaseChangePercent = proposal.BaseChangePercent;
        row.FirstCloseChangePercent = proposal.FirstCloseChangePercent;
        row.Evidence = proposal.Evidence.ToString();
    }

    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    private static InsCodeLink ToLink(InsCodeLinkRow row) => new(
        row.Id, row.Symbol,
        row.OldInsCode, Enum.Parse<HistorySpanSource>(row.OldSource), row.OldFirstDay, row.OldLastDay, row.OldBars, row.OldLastClose,
        row.NewInsCode, Enum.Parse<HistorySpanSource>(row.NewSource), row.NewFirstDay, row.NewLastDay, row.NewBars, row.NewFirstYesterday, row.NewFirstClose,
        row.GapCalendarDays, row.BaseChangePercent, row.FirstCloseChangePercent, Enum.Parse<ContinuityEvidence>(row.Evidence),
        Enum.Parse<InsCodeLinkStatus>(row.Status), row.ProposedAt, row.LastScannedAt, row.StillProposedByLastScan,
        row.DecidedAt, row.DecidedBy, row.DecisionNote);
}

/// <summary>Configuration section <c>TechnicalInsCodeLinks</c>: thresholds of the B10 continuity check.</summary>
public sealed class TechnicalInsCodeLinksOptions
{
    public const string SectionName = "TechnicalInsCodeLinks";

    public int MaxGapCalendarDays { get; set; } = 180;

    public decimal BaseTolerancePercent { get; set; } = 0.5m;

    public decimal MaxPriceJumpPercent { get; set; } = 10m;

    public InsCodeContinuitySettings ToSettings() => new(MaxGapCalendarDays, BaseTolerancePercent, MaxPriceJumpPercent);
}
