using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Application.FinancialData.FundCatalog;

/// <summary>Feature 187 switches. Both are off by default; with both off nothing a user sees changes.</summary>
public sealed class FundCategoriesOptions
{
    public const string SectionName = "FundCategories";

    /// <summary>The automatic classification runs after the daily TSETMC instrument sync.</summary>
    public bool ClassificationEnabled { get; set; }

    /// <summary>«فهرست صندوق‌های درآمد ثابت» is answered in chat.</summary>
    public bool ChatEnabled { get; set; }

    /// <summary>How long one read of the category catalog with prices is kept.</summary>
    public int ListCacheSeconds { get; set; } = 300;
}

/// <summary>
/// One fund of the universe (requirement 2): a traded fund unit («IRT…», board copies folded into the main symbol) or a
/// Sapio fund with no exchange symbol.
/// </summary>
/// <param name="ProviderTitle">The provider's fund type title, as written («سهامی»), or null.</param>
/// <param name="ProviderCategory">That title mapped at the boundary, or null when unmapped.</param>
/// <param name="GoldShareOfCommodities">Gold certificates ÷ all commodity certificates in the latest Sapio report, or null.</param>
/// <param name="SilverShareOfCommodities">The same for silver certificates.</param>
/// <param name="EquityShareOfAssets">Shares and rights ÷ total assets in the latest Sapio report, or null.</param>
/// <param name="OfficialName">The fund's official (Codal) name when it differs from the exchange name, or null.</param>
public sealed record FundUniverseEntry(
    FundListingKey Key,
    string? Symbol,
    string Name,
    string? ProviderTitle,
    FundCategory? ProviderCategory,
    decimal? GoldShareOfCommodities,
    decimal? SilverShareOfCommodities = null,
    string? OfficialName = null,
    decimal? EquityShareOfAssets = null);

/// <summary>The universe of funds the catalog classifies (read only over existing tables).</summary>
public interface IFundUniverseReader
{
    Task<IReadOnlyList<FundUniverseEntry>> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>One audit line of an admin action on the category catalog.</summary>
public sealed record FundCategoryAuditEntry(string EventType, string ActorId, string CorrelationId, string Summary);

/// <summary>The stored classifications (aggregate repository).</summary>
public interface IFundClassificationStore
{
    Task<IReadOnlyList<FundClassification>> LoadAllAsync(CancellationToken cancellationToken);

    /// <summary>Saves the given classifications (insert or update by key) and the audit line in one transaction.</summary>
    Task SaveAsync(IReadOnlyCollection<FundClassification> classifications, FundCategoryAuditEntry? audit, CancellationToken cancellationToken);
}

/// <summary>One fund as the chat list shows it: its category, and today's quote when there is one.</summary>
public sealed record FundCategoryMember(
    FundListingKey Key,
    FundCategory Category,
    string? Symbol,
    string Name,
    bool HasPortfolio,
    decimal? LastPrice,
    decimal? ChangePercent,
    decimal? Units,
    DateOnly? TradingDate)
{
    /// <summary>Units × last price, in rial; null without both.</summary>
    public decimal? MarketValue => LastPrice is > 0 && Units is > 0 ? LastPrice * Units : null;

    /// <summary>Feature 209: total assets of the fund's latest Codal monthly report, rial; null without a report.</summary>
    public decimal? TotalAssets { get; init; }

    /// <summary>Feature 209: the period end of that report.</summary>
    public DateOnly? TotalAssetsPeriodEnd { get; init; }
}

/// <summary>The classified funds with their quotes, read once and kept for <see cref="FundCategoriesOptions.ListCacheSeconds"/>.</summary>
public interface IFundCategoryCatalogReader
{
    Task<IReadOnlyList<FundCategoryMember>> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>Dropped when an admin action changes the catalog, so the next read is fresh.</summary>
public interface IFundCategoryCatalogCache
{
    void Invalidate();
}
