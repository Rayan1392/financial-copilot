using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.IntegrationTests;

[Collection(PostgreSqlIntegrationCollection.Name)]
public sealed class TechnicalStructure215PostgreSqlTests(PostgreSqlIntegrationFixture fixture)
{
    [SkippableFact]
    public async Task Concurrent_replays_publish_once_and_adjustments_keep_original_geometry()
    {
        await using var database = await fixture.CreateDatabaseAsync();
        var bars = Enumerable.Range(0, 84).Select(i =>
        {
            var date = new DateOnly(2025, 1, 1).AddDays(i);
            var price = 100 + 3 * Math.Abs(i % 12 - 6);
            var raw = new RawDailyBar(date, price, price + 1, price - 1, price, price, null, 1000);
            return new AdjustedDailyBar(raw, 1m, price, price + 1, price - 1, price, price, 1m, 1000,
                BarFactFlags.None, BarDefectFlags.None);
        }).ToArray();

        async Task Publish()
        {
            await using var db = database.CreateContext();
            var publisher = new TechnicalStructurePublisher(new EfCoreTechnicalStructureStore(db));
            var input = new TechnicalInput(215, bars, [], []);
            await publisher.PublishAsync(input, TechnicalSnapshotBuilder.DataVersion(input),
                DateTimeOffset.UtcNow, CancellationToken.None);
        }

        await Task.WhenAll(Publish(), Publish());
        await using var reader = database.CreateContext();
        var original = await reader.Set<StructureRevisionRow>().SingleAsync();
        var count = await reader.Set<StructureObjectRow>().CountAsync();
        Assert.True(count > 0);
        var snapshot = new TechnicalDailySnapshotRow
        {
            Id = Guid.NewGuid(), InsCode = original.InsCode, TradingDate = original.TradingDate,
            Timeframe = "Daily", Basis = "Close", DataVersion = original.DataVersion,
            AlgorithmVersion = "screen-test", CreatedAt = DateTimeOffset.UtcNow, Eligible = true
        };
        reader.Add(snapshot);
        await reader.SaveChangesAsync();
        var screen = new EfCoreTechnicalScreenReader(reader);
        var zones = await screen.ZonesAsync(original.TradingDate, CancellationToken.None);
        var chart = await new EfCoreChartStructureReader(reader).ReadAsync(
            new(original.InsCode, original.TradingDate, original.AlgorithmVersion, original.DataVersion),
            CancellationToken.None);
        var expected = chart!.Layers.Where(x => x.Geometry.Kind == ShapeKind.Zone).ToList();
        Assert.NotEmpty(expected);
        Assert.Equal(expected.Select(x => x.DistancePercent).Order(),
            zones[original.InsCode].Select(x => x.Distance).Order());
        snapshot.DataVersion = "not-published";
        await reader.SaveChangesAsync();
        Assert.Empty(await screen.ZonesAsync(original.TradingDate, CancellationToken.None));

        bars[^1] = bars[^1] with { Close = 130, High = 131 };
        await Publish();
        await Publish();
        Assert.Equal(2, await reader.Set<StructureRevisionRow>().CountAsync());
        Assert.Equal(count, await reader.Set<StructureObjectRow>().CountAsync(x => x.RevisionId == original.Id));
        Assert.True(await reader.Set<StructureEventRow>().AnyAsync(x =>
            x.RevisionId != original.Id && x.Kind == nameof(EventKind.BreakUp)));
    }
}
