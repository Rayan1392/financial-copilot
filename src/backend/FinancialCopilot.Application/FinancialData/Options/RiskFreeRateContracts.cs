using FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

namespace FinancialCopilot.Application.FinancialData.Options;

/// <summary>Reads the governed risk-free rate history (Feature 169).</summary>
public interface IRiskFreeRateProvider
{
    /// <summary>
    /// The rate in force on <paramref name="valuationDate"/>: the latest row effective on or before it
    /// (a later correction for the same date wins). Null when the history has no such row.
    /// </summary>
    Task<RiskFreeRate?> GetEffectiveRateAsync(DateOnly valuationDate, CancellationToken cancellationToken);
}

/// <summary>Appends to the risk-free rate history; rows are never changed.</summary>
public interface IRiskFreeRateStore
{
    Task<StoredRiskFreeRate> AddAsync(RiskFreeRate rate, string setBy, CancellationToken cancellationToken);
}

public sealed record StoredRiskFreeRate(
    Guid Id,
    decimal AnnualEffectiveRate,
    DateOnly EffectiveFrom,
    string Source,
    string? Note,
    string SetBy,
    DateTimeOffset CreatedAt);

/// <summary>An operator sets the rate in force from a date.</summary>
public sealed class SetRiskFreeRateUseCase(IRiskFreeRateStore store)
{
    public async Task<(StoredRiskFreeRate? Stored, RiskFreeRateRejection Rejection)> ExecuteAsync(
        decimal annualEffectiveRate,
        DateOnly effectiveFrom,
        string? source,
        string? note,
        string setBy,
        CancellationToken cancellationToken)
    {
        var rejection = RiskFreeRate.TryCreate(annualEffectiveRate, effectiveFrom, source, note, out var rate);
        if (rejection != RiskFreeRateRejection.None || rate is null) return (null, rejection);

        var actor = string.IsNullOrWhiteSpace(setBy) ? "unknown" : setBy.Trim();
        return (await store.AddAsync(rate, actor[..Math.Min(actor.Length, RiskFreeRate.MaximumSourceLength)], cancellationToken),
            RiskFreeRateRejection.None);
    }
}
