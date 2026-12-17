using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

public sealed class EfCoreTechnicalStructureStore(FinancialIngestionDbContext db) : ITechnicalStructureStore
{
    public Task<bool> ExistsAsync(StructureRevision revision, CancellationToken cancellationToken) =>
        db.Set<StructureRevisionRow>().AnyAsync(x => x.InsCode == revision.InsCode &&
            x.TradingDate == revision.TradingDate && x.AlgorithmVersion == revision.AlgorithmVersion &&
            x.DataVersion == revision.DataVersion, cancellationToken);

    public async Task SaveAsync(StructureRevision revision, StructureResult result, IReadOnlyList<ZoneSummary> zones,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var json = EfCoreTechnicalSnapshotStore.PayloadJson;
        var id = Guid.NewGuid();
        var header = new StructureRevisionRow
        {
            Id = id, InsCode = revision.InsCode, TradingDate = revision.TradingDate,
            AlgorithmVersion = revision.AlgorithmVersion, DataVersion = revision.DataVersion,
            CreatedAt = now, Trend = result.Trend.ToString(), SwingsJson = JsonSerializer.Serialize(result.Swings, json)
        };

        // One database transaction publishes the complete revision, including an empty result.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({revision.InsCode})", cancellationToken);
        }
        if (await ExistsAsync(revision, cancellationToken)) return;
        db.Add(header);
        var summaries = zones.ToDictionary(x => x.Zone);
        for (var ordinal = 0; ordinal < result.Shapes.Count; ordinal++)
        {
            var shape = result.Shapes[ordinal];
            summaries.TryGetValue(shape, out var zone);
            db.Add(new StructureObjectRow
            {
                RevisionId = id, Ordinal = ordinal, Kind = shape.Kind.ToString(), Confirmed = shape.Confirmed,
                State = shape.Events.LastOrDefault()?.Kind.ToString() ?? "Confirmed",
                GeometryJson = JsonSerializer.Serialize(shape with { Events = [] }, json),
                Resistance = zone?.Resistance, DistancePercent = zone?.DistancePercent,
                Strength = zone?.Strength, Rejections = zone?.Rejections
            });
            foreach (var occurrence in shape.Events)
                db.Add(new StructureEventRow
                {
                    RevisionId = id, Ordinal = ordinal, OccurredOn = occurrence.Date, Kind = occurrence.Kind.ToString()
                });
        }
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
