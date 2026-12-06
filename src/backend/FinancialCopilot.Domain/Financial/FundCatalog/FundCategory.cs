namespace FinancialCopilot.Domain.Financial.FundCatalog;

/// <summary>
/// Feature 187 (OQ-391): Sapio's own fund categories. Vendor fund-type codes never enter the domain; they are mapped to
/// these values at the boundary.
/// </summary>
public enum FundCategory
{
    Unknown = 0,
    EquityActive,
    EquityIndex,
    EquitySector,
    Leveraged,
    Mixed,
    FixedIncome,
    CapitalProtected,
    Gold,
    Silver,
    OtherCommodity,
    RealEstate,
    VentureCapital,
    PrivateEquity,
    FundOfFunds,
    Project
}

/// <summary>The family a category belongs to («صندوق‌های سهامی» and the guide's grouping).</summary>
public enum FundCategoryFamily
{
    Unknown = 0,
    Equity,
    FixedIncome,
    Mixed,
    Commodity,
    Other
}

/// <summary>The one owner of category labels, families, codes and guide anchors.</summary>
public static class FundCategories
{
    /// <summary>Every category a fund can be listed under, in the order the guide and the admin show them.</summary>
    public static readonly IReadOnlyList<FundCategory> Listed =
    [
        FundCategory.EquityActive, FundCategory.EquityIndex, FundCategory.EquitySector, FundCategory.Leveraged,
        FundCategory.Mixed, FundCategory.FixedIncome, FundCategory.CapitalProtected, FundCategory.Gold, FundCategory.Silver,
        FundCategory.OtherCommodity, FundCategory.RealEstate, FundCategory.VentureCapital, FundCategory.PrivateEquity,
        FundCategory.FundOfFunds, FundCategory.Project
    ];

    public static string Label(FundCategory category) => category switch
    {
        FundCategory.EquityActive => "سهامی عادی",
        FundCategory.EquityIndex => "سهامی شاخصی",
        FundCategory.EquitySector => "بخشی",
        FundCategory.Leveraged => "اهرمی",
        FundCategory.Mixed => "مختلط",
        FundCategory.FixedIncome => "درآمد ثابت",
        FundCategory.CapitalProtected => "تضمین سرمایه",
        FundCategory.Gold => "طلا",
        FundCategory.Silver => "نقره",
        FundCategory.OtherCommodity => "کالایی",
        FundCategory.RealEstate => "املاک",
        FundCategory.VentureCapital => "جسورانه",
        FundCategory.PrivateEquity => "خصوصی",
        FundCategory.FundOfFunds => "فراصندوق",
        FundCategory.Project => "پروژه",
        _ => "نامشخص"
    };

    public static FundCategoryFamily Family(FundCategory category) => category switch
    {
        FundCategory.EquityActive or FundCategory.EquityIndex or FundCategory.EquitySector or FundCategory.Leveraged =>
            FundCategoryFamily.Equity,
        FundCategory.FixedIncome => FundCategoryFamily.FixedIncome,
        FundCategory.Mixed => FundCategoryFamily.Mixed,
        FundCategory.Gold or FundCategory.Silver or FundCategory.OtherCommodity => FundCategoryFamily.Commodity,
        FundCategory.Unknown => FundCategoryFamily.Unknown,
        _ => FundCategoryFamily.Other
    };

    /// <summary>The stable code stored in the database and sent to clients («fixed-income»).</summary>
    public static string Code(FundCategory category) => category switch
    {
        FundCategory.EquityActive => "equity-active",
        FundCategory.EquityIndex => "equity-index",
        FundCategory.EquitySector => "equity-sector",
        FundCategory.Leveraged => "leveraged",
        FundCategory.Mixed => "mixed",
        FundCategory.FixedIncome => "fixed-income",
        FundCategory.CapitalProtected => "capital-protected",
        FundCategory.Gold => "gold",
        FundCategory.Silver => "silver",
        FundCategory.OtherCommodity => "other-commodity",
        FundCategory.RealEstate => "real-estate",
        FundCategory.VentureCapital => "venture-capital",
        FundCategory.PrivateEquity => "private-equity",
        FundCategory.FundOfFunds => "fund-of-funds",
        FundCategory.Project => "project",
        _ => "unknown"
    };

    public static FundCategory? FromCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        foreach (var category in Listed.Append(FundCategory.Unknown))
            if (string.Equals(Code(category), code.Trim(), StringComparison.OrdinalIgnoreCase))
                return category;
        return null;
    }
}
