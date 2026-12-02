namespace FinancialCopilot.Application.FinancialData.Ingestion;

// Feature 144 change «market-share-count-eps-basis»: the comparable EPS basis can come from the number of issued
// shares seen in the market when the newest statement still carries an older, smaller one.

/// <summary>Number of issued shares of a company's main instrument.</summary>
/// <param name="ObservedAt">When this value was first seen, not when it was last read.</param>
public sealed record IssuedShareCount(decimal TotalShares, DateTimeOffset? ObservedAt);

public interface IIssuedShareCountReader
{
    /// <summary>
    /// Null when no count can be attributed to the company with certainty or the read fails. Only the caller's own
    /// cancellation is thrown.
    /// </summary>
    Task<IssuedShareCount?> FindAsync(Guid companyId, CancellationToken cancellationToken = default);
}

/// <param name="ShareNominalValueRials">Used only to state the registered capital; EPS does not depend on it.</param>
public sealed record MarketShareBasisConfiguration(bool Enabled, decimal ShareNominalValueRials)
{
    public const string EnabledKey = "QuarterlyFinancialReports:MarketShareBasis:Enabled";
    public const string ShareNominalValueKey = "QuarterlyFinancialReports:ShareNominalValueRials";
    public const decimal DefaultShareNominalValueRials = 1000m;
}

/// <summary>The market share count offered to the normalizer, which decides whether it applies.</summary>
public sealed record MarketShareBasisInput(IssuedShareCount ShareCount, decimal ShareNominalValueRials);

public interface IMarketShareBasisObserver
{
    void Applied(string companySymbol, decimal? statementShareCountThousand, decimal marketShareCountThousand,
        DateTimeOffset? observedAt);
}
