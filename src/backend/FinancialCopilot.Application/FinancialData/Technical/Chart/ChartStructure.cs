using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Application.AI.Orchestration;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Application.FinancialData.Technical.Backfill;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Overview;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical.Structure;

namespace FinancialCopilot.Application.FinancialData.Technical.Chart;

public sealed record TriangleResponse(string Status, string? Version = null, TriangleScan? Data = null, string? PriceSource = null, string? Timeframe = null);
public sealed record PatternResponse(string Status, string? Version = null, PatternScan? Data = null);
public sealed record StructureAccess(ChartAudience Audience);
public sealed record ChartStructureRequest(string Symbol, string Version, string PriceSource = "Close");
public sealed record ChartOverlay(Shape Geometry, bool? Resistance, double? DistancePercent,
    double? Strength, int? Rejections);
public sealed record ChartStructureData(StructureRevision Revision, string Trend, IReadOnlyList<ChartOverlay> Layers);
public enum StructureStatus { Ready, Unavailable, Processing, Stale, Empty, MissingLast }
public sealed record StructureResponse(StructureStatus Status, ChartStructureData? Data = null);

public interface IChartStructureReader
{
    Task<ChartStructureData?> ReadAsync(StructureRevision revision, CancellationToken cancellationToken);
}

public sealed class ChartStructureQuery(ITechnicalInstrumentLookup instruments, TechnicalInputReader inputs,
    IChartStructureReader reader, ChartStructureBilling billing)
{
    public async Task<TriangleResponse> TrianglesAsync(DivergenceRequest request, CurrentActor actor,
        IReadOnlySet<string> enabled, string correlationId, CancellationToken token, bool flags = false)
    {
        if (enabled.Count == 0 || request.Basis != "Adjusted") return new("Unavailable");
        var instrument = await instruments.FindAsync(request.Symbol.Trim(), token);
        if (instrument == null) return new("Unavailable");
        var input = await inputs.ReadAsync(instrument.InsCode, token);
        if (input == null || input.Bars.Count == 0) return new("Unavailable");
        var source = request.PriceSource == "Last" ? PriceBasis.Last : PriceBasis.Close;
        if (ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted, source) != request.Version) return new("Stale");
        var series = DivergenceRequest.ClosedSeries(input.Bars, !instrument.IsIndex, request.Timeframe, source);
        if (series == null) return new("InsufficientHistory");
        if (source == PriceBasis.Last && series.Defects.Any(x => (x & BarDefectFlags.MissingLast) != 0))
            return new("MissingLast");
        var result = enabled.Contains(WedgeEngine.Rising) || enabled.Contains(WedgeEngine.Falling)
            ? WedgeEngine.Scan(series, enabled, token)
            : enabled.Contains("HeadShoulders") || enabled.Contains("InverseHeadShoulders")
            ? ShoulderEngine.Scan(series, enabled, token)
            : enabled.Contains("Rectangle") ? RectangleEngine.Scan(series, token)
            : flags ? FlagEngine.Scan(series, enabled, token) : TriangleEngine.Scan(series, enabled, token);
        if (result == null) return new("InsufficientHistory");
        await billing.ChargeAsync(actor, input.InsCode, correlationId, token);
        return new(result.Events.Count == 0 ? "Empty" : "Ready", request.Version, result, request.PriceSource, request.Timeframe);
    }

    public async Task<PatternResponse> PatternsAsync(DivergenceRequest request, CurrentActor actor,
        bool tops, bool bottoms, string correlationId, CancellationToken token)
    {
        if ((!tops && !bottoms) || request.Basis != "Adjusted") return new("Unavailable");
        var instrument = await instruments.FindAsync(request.Symbol.Trim(), token);
        if (instrument == null) return new("Unavailable");
        var input = await inputs.ReadAsync(instrument.InsCode, token);
        if (input == null || input.Bars.Count == 0) return new("Unavailable");
        var source = request.PriceSource == "Last" ? PriceBasis.Last : PriceBasis.Close;
        if (ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted, source) != request.Version) return new("Stale");
        var series = DivergenceRequest.ClosedSeries(input.Bars, !instrument.IsIndex, request.Timeframe, source);
        if (series == null) return new("InsufficientHistory");
        if (source == PriceBasis.Last && series.Defects.Any(x => (x & BarDefectFlags.MissingLast) != 0))
            return new("MissingLast");
        var result = DoublePatternEngine.Scan(series, tops, bottoms, $"{input.InsCode}-{request.Version}", token);
        if (result == null) return new("InsufficientHistory");
        await billing.ChargeAsync(actor, input.InsCode, correlationId, token);
        return new(result.Events.Count == 0 ? "Empty" : "Ready", request.Version, result);
    }

    public async Task<DivergenceResponse> ScanAsync(DivergenceRequest request, CurrentActor actor,
        IReadOnlySet<string> allowed, string correlationId, CancellationToken token)
    {
        if (allowed.Count == 0 || request.Basis != "Adjusted") return new("Unavailable");
        var instrument = await instruments.FindAsync(request.Symbol.Trim(), token);
        if (instrument == null) return new("Unavailable");
        var input = await inputs.ReadAsync(instrument.InsCode, token);
        if (input == null || input.Bars.Count == 0) return new("Unavailable");
        var source = request.PriceSource == "Last" ? PriceBasis.Last : PriceBasis.Close;
        if (ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted, source) != request.Version) return new("Stale");
        var series = DivergenceRequest.ClosedSeries(input.Bars, !instrument.IsIndex, request.Timeframe, source);
        if (series == null) return new("InsufficientHistory");
        if (source == PriceBasis.Last && series.Defects.Any(x => (x & BarDefectFlags.MissingLast) != 0))
            return new("MissingLast");
        var result = DivergenceEngine.Scan(series, allowed, token);
        if (result == null) return new("InsufficientHistory");
        var reply = new DivergenceResponse(result.Events.Count == 0 ? "Empty" : "Ready", request.Version,
            result, series.Open, series.High, series.Low, series.Close);
        await billing.ChargeAsync(actor, input.InsCode, correlationId, token);
        return reply;
    }

    public async Task<StructureResponse> OpenAsync(ChartStructureRequest request, CurrentActor actor,
        string correlationId, CancellationToken token)
    {
        var instrument = await instruments.FindAsync(request.Symbol.Trim(), token);
        if (instrument is null) return new(StructureStatus.Unavailable);
        var input = await inputs.ReadAsync(instrument.InsCode, token);
        if (input is null || input.Bars.Count == 0) return new(StructureStatus.Unavailable);
        var source = request.PriceSource == "Last" ? PriceBasis.Last : PriceBasis.Close;
        if (ChartBarsQuery.Version(input, ChartPriceBasis.Adjusted, source) != request.Version)
            return new(StructureStatus.Stale);

        var key = new StructureRevision(input.InsCode, input.Bars[^1].TradingDate, StructureEngine.Version,
            TechnicalSnapshotBuilder.DataVersion(input));
        ChartStructureData? result;
        if (source == PriceBasis.Last)
        {
            // Stored revisions are published for official close only. Never reuse them for Last.
            if (input.Bars.Any(b => b.Last is not > 0)) return new(StructureStatus.MissingLast);
            token.ThrowIfCancellationRequested();
            var daily = TechnicalSeries.Daily(input.Bars, source, !instrument.IsIndex);
            var analysis = StructureEngine.EvaluateLastTrade(daily);
            var zones = ZoneSummary.ActiveZones(analysis, daily).ToDictionary(x => x.Zone);
            var layers = analysis.Shapes.Select(shape =>
            {
                zones.TryGetValue(shape, out var zone);
                return new ChartOverlay(shape, zone?.Resistance, zone?.DistancePercent, zone?.Strength, zone?.Rejections);
            }).ToArray();
            result = new(key with { DataVersion = request.Version }, analysis.Trend.ToString(), layers);
        }
        else result = await reader.ReadAsync(key, token);
        if (result is null) return new(StructureStatus.Processing);
        // Bill only when the chart has at least one active, displayable layer.
        var active = result.Layers.Where(x => x.Geometry.Kind == ShapeKind.Zone
            ? x.DistancePercent.HasValue
            : x.Geometry.Events.Count == 0).ToArray();
        if (active.Length == 0) return new(StructureStatus.Empty);
        await billing.ChargeAsync(actor, input.InsCode, correlationId, token);
        return new(StructureStatus.Ready, result with { Layers = active });
    }
}

public sealed class ChartStructureBilling(IBillingFacadeHook billing, TimeProvider clock)
{
    public const decimal Price = 1m;
    public const string Completion = "ChartStructureOpened";
    public static decimal? FixedCredits(string? status) => status == Completion ? Price : null;

    public static Guid OperationId(CurrentActor actor, long insCode, DateOnly day, int attempt)
    {
        var key = FormattableString.Invariant(
            $"chart-structure:{actor.TenantId:N}:{actor.UserId ?? actor.ActorId:N}:{insCode}:{day:yyyyMMdd}:{attempt}");
        return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
    }

    public async Task ChargeAsync(CurrentActor actor, long insCode, string correlationId, CancellationToken token)
    {
        var day = HistoricalBackfillPolicy.TehranDate(clock.GetUtcNow());
        // A released or expired hold cannot be reused. All devices follow the same chain of terminal attempts.
        for (var attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            var id = OperationId(actor, insCode, day, attempt);
            var status = await billing.FindReservationStatusAsync(id, token);
            if (status == "Committed") return;
            if (status is "Released" or "Expired") continue;

            var hold = await billing.TryReserveAsync(new BillingReservationRequest(correlationId,
                actor.TenantId, actor.ActorId, "AiQuery.Scanner", actor.UserId, actor.ApiClientId,
                BillingOperationId: id, RequestFingerprint: $"chart-structure:{id:N}"), token);
            if (hold is null) return;
            try
            {
                hold = await billing.EnsureReservedCapacityAsync(hold, Price, CancellationToken.None);
                await billing.FinalizeAsync(hold, new BillingFinalizationRequest(Completion,
                    ExecutionRoute: "chart_structure"), CancellationToken.None);
                return;
            }
            catch
            {
                var finalStatus = await billing.FindReservationStatusAsync(id, CancellationToken.None);
                if (finalStatus == "Committed") return;
                if (finalStatus == "Reserved") await billing.ReleaseAsync(hold, CancellationToken.None);
                throw;
            }
        }
    }
}
