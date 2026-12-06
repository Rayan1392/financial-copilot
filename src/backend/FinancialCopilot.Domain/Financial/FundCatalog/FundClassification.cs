namespace FinancialCopilot.Domain.Financial.FundCatalog;

/// <summary>Where a classification came from. An admin decision outranks every automatic source.</summary>
public enum FundClassificationSource
{
    NameRule,
    ProviderType,
    Portfolio,
    Admin
}

/// <summary>
/// The identity of one fund in the category catalog: its main exchange instrument, or the Sapio fund id of a fund with
/// no exchange symbol (change «unlisted-funds»).
/// </summary>
public readonly record struct FundListingKey
{
    private FundListingKey(Guid? tradingInstrumentId, Guid? investmentFundId)
    {
        TradingInstrumentId = tradingInstrumentId;
        InvestmentFundId = investmentFundId;
    }

    public Guid? TradingInstrumentId { get; }
    public Guid? InvestmentFundId { get; }

    public static FundListingKey ForInstrument(Guid tradingInstrumentId) =>
        tradingInstrumentId == Guid.Empty
            ? throw new ArgumentException("An instrument id is required.", nameof(tradingInstrumentId))
            : new FundListingKey(tradingInstrumentId, null);

    public static FundListingKey ForUnlistedFund(Guid investmentFundId) =>
        investmentFundId == Guid.Empty
            ? throw new ArgumentException("A fund id is required.", nameof(investmentFundId))
            : new FundListingKey(null, investmentFundId);

    /// <summary>«i:{id}» or «f:{id}», as the admin API carries it.</summary>
    public override string ToString() =>
        TradingInstrumentId is { } instrument ? $"i:{instrument:N}" : $"f:{InvestmentFundId:N}";

    public static FundListingKey? Parse(string? value)
    {
        if (value is null || value.Length < 3 || value[1] != ':' || !Guid.TryParseExact(value[2..], "N", out var id) || id == Guid.Empty)
            return null;
        return value[0] switch
        {
            'i' => ForInstrument(id),
            'f' => ForUnlistedFund(id),
            _ => null
        };
    }
}

/// <summary>What an automatic run decided for one fund.</summary>
public sealed record FundAutomaticClassification(
    FundCategory Category,
    FundCategory? Suggested,
    FundClassificationSource Source,
    string Evidence);

/// <summary>
/// Feature 187: the category of one fund. Aggregate root; requirement 5: an admin decision is never changed by an
/// automatic run, which only fills or replaces automatic results.
/// </summary>
public sealed class FundClassification
{
    public const int MaxEvidenceLength = 512;
    public const int MaxReasonLength = 500;

    private FundClassification(FundListingKey key, FundCategory category, FundCategory? suggested, FundClassificationSource source,
        string evidence, string? reviewedBy, string? reviewReason, DateTimeOffset classifiedAt, DateTimeOffset updatedAt)
    {
        Key = key;
        Category = category;
        Suggested = suggested;
        Source = source;
        Evidence = evidence;
        ReviewedBy = reviewedBy;
        ReviewReason = reviewReason;
        ClassifiedAtUtc = classifiedAt;
        UpdatedAtUtc = updatedAt;
    }

    public FundListingKey Key { get; }
    public FundCategory Category { get; private set; }
    public FundCategory? Suggested { get; private set; }
    public FundClassificationSource Source { get; private set; }
    public string Evidence { get; private set; }
    public string? ReviewedBy { get; private set; }
    public string? ReviewReason { get; private set; }
    public DateTimeOffset ClassifiedAtUtc { get; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public bool IsAdminDecision => Source == FundClassificationSource.Admin;

    public static FundClassification FromAutomatic(FundListingKey key, FundAutomaticClassification result, DateTimeOffset now) =>
        new(key, result.Category, result.Suggested, result.Source, Trim(result.Evidence, MaxEvidenceLength), null, null, now, now);

    /// <summary>Restores a stored classification (persistence only).</summary>
    public static FundClassification Restore(FundListingKey key, FundCategory category, FundCategory? suggested,
        FundClassificationSource source, string evidence, string? reviewedBy, string? reviewReason,
        DateTimeOffset classifiedAt, DateTimeOffset updatedAt) =>
        new(key, category, suggested, source, evidence, reviewedBy, reviewReason, classifiedAt, updatedAt);

    /// <summary>Whether <see cref="ApplyAutomatic"/> would change this classification.</summary>
    public bool WouldChange(FundAutomaticClassification result) =>
        !IsAdminDecision &&
        (Category != result.Category || Suggested != result.Suggested || Source != result.Source ||
         Evidence != Trim(result.Evidence, MaxEvidenceLength));

    /// <returns>True when the classification changed.</returns>
    public bool ApplyAutomatic(FundAutomaticClassification result, DateTimeOffset now)
    {
        if (!WouldChange(result)) return false;
        Category = result.Category;
        Suggested = result.Suggested;
        Source = result.Source;
        Evidence = Trim(result.Evidence, MaxEvidenceLength);
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>The admin sets the category; a reason is required and recorded.</summary>
    public void Override(FundCategory category, string actorId, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(actorId)) throw new ArgumentException("The admin is required.", nameof(actorId));
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        Category = category;
        Suggested = null;
        Source = FundClassificationSource.Admin;
        Evidence = string.Empty;
        ReviewedBy = actorId.Trim();
        ReviewReason = Trim(reason.Trim(), MaxReasonLength);
        UpdatedAtUtc = now;
    }

    private static string Trim(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>
/// Feature 187 requirements 3–4: one automatic decision from the name, the provider's fund type and, for a «کالای» fund,
/// the gold share of its stored portfolio. Disagreeing sources leave the fund Unknown with both reasons.
/// </summary>
public static class FundAutomaticClassifier
{
    /// <summary>A gold share at or above this makes a «کالای» fund a gold fund; at or below the lower one, not gold.</summary>
    public const decimal GoldShareThreshold = 0.9m;
    public const decimal NotGoldShareThreshold = 0.1m;

    /// <summary>Shares at or above this part of total assets make a fund with a kindless name a plain equity fund.</summary>
    public const decimal EquityShareThreshold = 0.7m;

    /// <param name="providerCategory">The provider's fund type mapped to a category, or null when it had none or no mapping.</param>
    /// <param name="providerTitle">The provider's own title, for the evidence.</param>
    /// <param name="goldShareOfCommodities">Gold certificates ÷ all commodity certificates in the latest report, or null.</param>
    public static FundAutomaticClassification Decide(
        FundNameClassification name,
        FundCategory? providerCategory,
        string? providerTitle,
        decimal? goldShareOfCommodities,
        decimal? silverShareOfCommodities = null,
        decimal? equityShareOfAssets = null)
    {
        var providerEvidence = providerCategory is null ? null : $"نوع ناشر: {providerTitle}";
        if (name.Category != FundCategory.Unknown)
        {
            if (providerCategory is { } provider && provider != FundCategory.Unknown &&
                FundCategories.Family(provider) != FundCategories.Family(name.Category))
                return new FundAutomaticClassification(FundCategory.Unknown, name.Category, FundClassificationSource.NameRule,
                    $"نام: {name.Evidence}؛ {providerEvidence}");
            return new FundAutomaticClassification(name.Category, null, FundClassificationSource.NameRule, $"نام: {name.Evidence}");
        }

        if (name.IsCommodityWithoutMetal && goldShareOfCommodities is { } gold)
        {
            var silver = silverShareOfCommodities ?? 0m;
            if (gold >= GoldShareThreshold)
                return new FundAutomaticClassification(FundCategory.Gold, null, FundClassificationSource.Portfolio, "پرتفوی: گواهی طلا");
            if (silver >= GoldShareThreshold)
                return new FundAutomaticClassification(FundCategory.Silver, null, FundClassificationSource.Portfolio, "پرتفوی: گواهی نقره");
            if (gold + silver <= NotGoldShareThreshold)
                return new FundAutomaticClassification(FundCategory.OtherCommodity, null, FundClassificationSource.Portfolio,
                    "پرتفوی: گواهی کالای غیر طلا و نقره");
        }

        // The provider's own type decides only a specific category; a family-level title («سهامی») stays a suggestion.
        if (providerCategory is { } specific && specific != FundCategory.Unknown && !IsFamilyOnly(specific))
            return new FundAutomaticClassification(specific, null, FundClassificationSource.ProviderType, providerEvidence!);

        // A name with no kind word, and a portfolio that is mostly shares, is a plain equity fund: by the rules funds
        // with other kinds hold far less in shares. A leveraged, index or sector fund says so in its name or type.
        if (name.Evidence.Length == 0 && name.Suggested is null && equityShareOfAssets is { } equity &&
            equity >= EquityShareThreshold && equity <= 1.05m &&
            providerCategory is null or FundCategory.Unknown or FundCategory.EquityActive)
            return new FundAutomaticClassification(FundCategory.EquityActive, null, FundClassificationSource.Portfolio,
                $"پرتفوی: {Math.Round(equity * 100m, 0)}٪ دارایی در سهام");

        var suggestion = name.Suggested ?? providerCategory;
        var evidence = string.Join("؛ ", new[] { name.Evidence.Length > 0 ? $"نام: {name.Evidence}" : null, providerEvidence }
            .Where(part => part is not null));
        return new FundAutomaticClassification(FundCategory.Unknown, suggestion == FundCategory.Unknown ? null : suggestion,
            FundClassificationSource.NameRule, evidence);
    }

    /// <summary>A provider title that names only the family: «سهام» cannot tell a plain equity fund from a leveraged one.</summary>
    private static bool IsFamilyOnly(FundCategory category) =>
        category is FundCategory.EquityActive or FundCategory.OtherCommodity;
}

/// <summary>
/// Feature 187 requirement 2: one fund is listed on several boards with the same name and symbols «X», «X2», «X3», «X4».
/// A symbol is a copy when it is another symbol of the same name plus one digit.
/// </summary>
public static class FundBoardCopies
{
    public static bool IsCopyOf(string symbol, string mainSymbol) =>
        symbol.Length == mainSymbol.Length + 1 && char.IsDigit(symbol[^1]) &&
        symbol.StartsWith(mainSymbol, StringComparison.Ordinal);

    /// <summary>The symbols of one name that are copies of another symbol in the same set.</summary>
    public static IReadOnlySet<string> Copies(IReadOnlyCollection<string> symbolsOfOneName)
    {
        var copies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var symbol in symbolsOfOneName)
            if (symbolsOfOneName.Any(other => !ReferenceEquals(other, symbol) && other != symbol && IsCopyOf(symbol, other)))
                copies.Add(symbol);
        return copies;
    }
}
