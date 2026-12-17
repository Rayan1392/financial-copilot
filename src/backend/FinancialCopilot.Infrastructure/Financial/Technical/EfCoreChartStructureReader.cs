using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Chart;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

public sealed class EfCoreChartStructureReader(FinancialIngestionDbContext db) : IChartStructureReader
{
    public async Task<ChartStructureData?> ReadAsync(StructureRevision revision, CancellationToken cancellationToken)
    {
        var header = await db.Set<StructureRevisionRow>().AsNoTracking()
            .Where(x => x.InsCode == revision.InsCode && x.TradingDate == revision.TradingDate &&
                x.AlgorithmVersion == revision.AlgorithmVersion && x.DataVersion == revision.DataVersion)
            .Select(x => new { x.Id, x.Trend }).SingleOrDefaultAsync(cancellationToken);
        if (header is null) return null;

        var rows = await db.Set<StructureObjectRow>().AsNoTracking()
            .Where(x => x.RevisionId == header.Id)
            .OrderBy(x => x.Ordinal).ToListAsync(cancellationToken);
        var events = await db.Set<StructureEventRow>().AsNoTracking()
            .Where(x => x.RevisionId == header.Id)
            .OrderBy(x => x.OccurredOn).ThenBy(x => x.Kind).ToListAsync(cancellationToken);
        var byObject = events.ToLookup(x => x.Ordinal,
            x => new StructureEvent(x.OccurredOn, Enum.Parse<EventKind>(x.Kind)));
        var layers = rows.Select(row =>
        {
            var geometry = JsonSerializer.Deserialize<Shape>(row.GeometryJson, EfCoreTechnicalSnapshotStore.PayloadJson)
                ?? throw new InvalidDataException("Missing structure geometry.");
            return new ChartOverlay(geometry with { Events = byObject[row.Ordinal].ToArray() },
                row.Resistance, row.DistancePercent, row.Strength, row.Rejections);
        }).ToArray();
        return new ChartStructureData(revision, header.Trend, layers);
    }
}
