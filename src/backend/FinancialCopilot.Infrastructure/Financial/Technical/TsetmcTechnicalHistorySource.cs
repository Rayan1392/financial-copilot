using FinancialCopilot.Application.FinancialData.Technical.HistoryProbe;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Feature 199 phase 0: summarises TSETMC responses for the history probe. Keeps no rows.</summary>
public sealed class TsetmcTechnicalHistorySource(
    ITsetmcWebServiceClient client,
    ITsetmcResponseSchemaClient schemaClient) : ITechnicalHistorySource
{
    public async Task<DailyTradeSample> GetDailyTradeSampleAsync(DateOnly date, byte flow, CancellationToken cancellationToken) =>
        Summarise(await client.GetDailyTradesAsync(date, flow, cancellationToken));

    public async Task<DailyIndexSample> GetDailyIndexSampleAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var rows = await client.GetDailyIndicesAsync(date, cancellationToken);
        return new DailyIndexSample(rows.Count, rows.Count(row => row.High is > 0 && row.Low is > 0));
    }

    public Task<IReadOnlyList<string>> GetResponseColumnsAsync(string method, byte flow, CancellationToken cancellationToken) =>
        schemaClient.GetResponseColumnsAsync(method, flow, cancellationToken);

    internal static DailyTradeSample Summarise(IReadOnlyList<TsetmcDailyTradeRecord> rows) =>
        new(
            rows.Count,
            rows.Select(row => row.InsCode).Distinct().Count(),
            rows.Count(row => row.PriceFirst > 0 && row.PriceMin > 0 && row.PriceMax > 0),
            rows.Count(row => row.ClosingPrice > 0),
            rows.Count(row => row.LastTradedPrice > 0));
}
