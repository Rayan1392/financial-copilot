using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.Application.FinancialData.Technical.Engine;

public sealed record StructureRevision(long InsCode, DateOnly TradingDate, string AlgorithmVersion, string DataVersion);

public interface ITechnicalStructureStore
{
    Task<bool> ExistsAsync(StructureRevision revision, CancellationToken cancellationToken);
    Task SaveAsync(StructureRevision revision, StructureResult result, IReadOnlyList<ZoneSummary> zones,
        DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class TechnicalStructurePublisher(ITechnicalStructureStore store)
{
    public async Task PublishAsync(TechnicalInput input, string dataVersion, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var key = new StructureRevision(input.InsCode, input.Bars[^1].TradingDate, StructureEngine.Version, dataVersion);
        if (await store.ExistsAsync(key, cancellationToken)) return;
        var daily = TechnicalSeries.Daily(input.Bars, PriceBasis.Close);
        var result = StructureEngine.Evaluate(daily);
        await store.SaveAsync(key, result, ZoneSummary.ActiveZones(result, daily), now, cancellationToken);
    }
}
