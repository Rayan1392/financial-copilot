using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Domain.Financial.MarketPrices.Technical;

/// <summary>
/// Feature 199 B11: what kind of instrument a technical analysis is offered for. Decided by the owner on 2026-12-14 from
/// the production census (OQ-477): shares of the TSE, IFB and base market, equity and leveraged funds, and gold, silver
/// and other commodity funds (energy-based funds such as «سینرژی» included), all on the normal board only. Indices
/// are a separate class read from the index store.
/// </summary>
public enum TechnicalUniverseClass
{
    /// <summary>Not offered; the reason says why.</summary>
    Excluded = 0,

    Share,

    /// <summary>Equity (active, index, sector) and leveraged funds.</summary>
    EquityFund,

    /// <summary>Gold, silver and other commodity funds, energy-based included.</summary>
    CommodityFund,

    /// <summary>A traded fund whose Feature 187 category is not known yet: listed for an administrator, not analysed.</summary>
    UnclassifiedFund,

    /// <summary>Market and sector indices (no open, no volume).</summary>
    Index
}

/// <summary>Why an instrument is <see cref="TechnicalUniverseClass.Excluded"/>.</summary>
public enum TechnicalUniverseExclusion
{
    None = 0,

    /// <summary>Not the normal board: odd-lot («X2»), block («X4»), «X3» copies of the same company.</summary>
    NotNormalBoard,

    /// <summary>Rights, bonds, options, futures, certificates, housing facilities, and any ISIN prefix not listed.</summary>
    InstrumentTypeOutOfScope,

    /// <summary>A fund whose category is out of scope: fixed income, mixed, project, real estate and the rest.</summary>
    FundCategoryOutOfScope,

    /// <summary>No ISIN or no market code on the catalogue row.</summary>
    MissingCatalogueCodes
}

/// <summary>The catalogue codes the classification reads (raw TSETMC values, translated here and nowhere else).</summary>
public sealed record TechnicalCatalogueCodes(string MarketCode, string InstrumentKind, string Isin);

public sealed record TechnicalUniverseDecision(TechnicalUniverseClass Class, TechnicalUniverseExclusion Exclusion)
{
    public bool IsAnalysed => Class is TechnicalUniverseClass.Share or TechnicalUniverseClass.EquityFund
        or TechnicalUniverseClass.CommodityFund or TechnicalUniverseClass.Index;
}

/// <summary>The one owner of the universe rules (design §4.8, OQ-477 as answered on 2026-12-14).</summary>
public static class TechnicalUniverseRules
{
    /// <summary>TSETMC market code of the normal board («فولاد»).</summary>
    public const string NormalBoard = "NO";

    /// <summary>TSETMC market code of indices.</summary>
    public const string IndexBoard = "ID";

    /// <summary>TSE shares, IFB shares, base market. IRO5 and IROT are not shares (owner, 2026-12-14).</summary>
    public static readonly IReadOnlyList<string> SharePrefixes = ["IRO1", "IRO3", "IRO7"];

    /// <summary>Traded funds: TSE and IFB funds, commodity funds, energy and project funds.</summary>
    public static readonly IReadOnlyList<string> FundPrefixes = ["IRT1", "IRT3", "IRTK", "IRTE"];

    public static TechnicalUniverseDecision Classify(TechnicalCatalogueCodes codes, FundCategory? fundCategory)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var market = codes.MarketCode.Trim().ToUpperInvariant();
        var kind = codes.InstrumentKind.Trim().ToUpperInvariant();
        if (market == IndexBoard || kind == "I")
            return new(TechnicalUniverseClass.Index, TechnicalUniverseExclusion.None);

        var prefix = IsinPrefix(codes.Isin);
        if (market.Length == 0 || prefix.Length < 4)
            return Excluded(TechnicalUniverseExclusion.MissingCatalogueCodes);
        if (market != NormalBoard)
            return Excluded(TechnicalUniverseExclusion.NotNormalBoard);
        if (SharePrefixes.Contains(prefix))
            return new(TechnicalUniverseClass.Share, TechnicalUniverseExclusion.None);
        if (!FundPrefixes.Contains(prefix))
            return Excluded(TechnicalUniverseExclusion.InstrumentTypeOutOfScope);

        return ClassOf(fundCategory ?? FundCategory.Unknown) switch
        {
            { } fundClass => new(fundClass, TechnicalUniverseExclusion.None),
            null => Excluded(TechnicalUniverseExclusion.FundCategoryOutOfScope)
        };
    }

    /// <summary>The universe class of a fund category; null when the category is out of scope.</summary>
    public static TechnicalUniverseClass? ClassOf(FundCategory category) => category switch
    {
        FundCategory.Unknown => TechnicalUniverseClass.UnclassifiedFund,
        FundCategory.EquityActive or FundCategory.EquityIndex or FundCategory.EquitySector or FundCategory.Leveraged =>
            TechnicalUniverseClass.EquityFund,
        FundCategory.Gold or FundCategory.Silver or FundCategory.OtherCommodity => TechnicalUniverseClass.CommodityFund,
        _ => null
    };

    public static string IsinPrefix(string isin)
    {
        var value = (isin ?? string.Empty).Trim().ToUpperInvariant();
        return value.Length < 4 ? value : value[..4];
    }

    private static TechnicalUniverseDecision Excluded(TechnicalUniverseExclusion reason) => new(TechnicalUniverseClass.Excluded, reason);
}

/// <summary>Why an analysed instrument is not eligible on a day (design §4.8). Several can apply.</summary>
[Flags]
public enum TechnicalIneligibility
{
    None = 0,

    /// <summary>
    /// Traded on too few of the window's market days. One closure (the longest run of untraded days, at least
    /// <see cref="TechnicalEligibilitySettings.HaltMarketDays"/> long) is left out of the count, so a liquid share that was
    /// halted for a while stays eligible while one that trades on scattered days does not (owner, 2026-12-14).
    /// </summary>
    TooFewTradingDays = 1,

    /// <summary>Median daily traded value of the window below the floor.</summary>
    LowMedianValue = 2,

    /// <summary>No trade in the last few market days (suspended or halted now).</summary>
    NotTradingNow = 4
}

/// <summary>
/// Eligibility thresholds (design §4.8 hypotheses, config). The median value floor is 0 (off) until the owner sets it from
/// the universe report's value percentiles.
/// </summary>
public sealed record TechnicalEligibilitySettings(
    int WindowMarketDays = 60,
    int MinimumTradedDays = 45,
    decimal MinimumMedianDailyValueRial = 0,
    int NotTradingAfterMarketDays = 5,
    int HaltMarketDays = 5,
    int MinimumTradedDaysAfterHalt = 20)
{
    public string? Validate() =>
        WindowMarketDays is < 5 or > 500 ? "WindowMarketDays must be between 5 and 500."
        : MinimumTradedDays < 0 || MinimumTradedDays > WindowMarketDays ? "MinimumTradedDays must be between 0 and WindowMarketDays."
        : MinimumMedianDailyValueRial < 0 ? "MinimumMedianDailyValueRial must not be negative."
        : NotTradingAfterMarketDays < 1 || NotTradingAfterMarketDays > WindowMarketDays ? "NotTradingAfterMarketDays must be between 1 and WindowMarketDays."
        : HaltMarketDays < 1 || HaltMarketDays > WindowMarketDays ? "HaltMarketDays must be between 1 and WindowMarketDays."
        : MinimumTradedDaysAfterHalt < 0 || MinimumTradedDaysAfterHalt > MinimumTradedDays ? "MinimumTradedDaysAfterHalt must be between 0 and MinimumTradedDays."
        : null;
}

/// <summary>One instrument's trading in the window: the traded value of each market day it traded (rials).</summary>
public sealed record TechnicalActivity(IReadOnlyDictionary<DateOnly, decimal> TradedValueByDay);

/// <param name="LongestHaltMarketDays">
/// Longest run of untraded market days in the window when it is at least <see cref="TechnicalEligibilitySettings.HaltMarketDays"/>
/// long, else 0. An eligible instrument with a halt carries it as a warning for its card, not as a reason.
/// </param>
public sealed record TechnicalEligibilityResult(
    TechnicalIneligibility Reasons,
    int TradedDays,
    decimal MedianDailyValueRial,
    DateOnly? LastTradedDay,
    int LongestHaltMarketDays = 0,
    int RequiredTradedDays = 0)
{
    public bool IsEligible => Reasons == TechnicalIneligibility.None;
}

public static class TechnicalEligibilityRules
{
    /// <summary>
    /// <paramref name="marketDays"/> are the market's trading days, newest last; only the newest
    /// <see cref="TechnicalEligibilitySettings.WindowMarketDays"/> are read. The median counts days without trades as 0.
    /// </summary>
    public static TechnicalEligibilityResult Evaluate(IReadOnlyList<DateOnly> marketDays, TechnicalActivity activity, TechnicalEligibilitySettings settings)
    {
        ArgumentNullException.ThrowIfNull(marketDays);
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(settings);

        var window = marketDays.Count <= settings.WindowMarketDays ? marketDays : marketDays.Skip(marketDays.Count - settings.WindowMarketDays).ToList();
        var values = window.Select(day => activity.TradedValueByDay.TryGetValue(day, out var value) && value > 0 ? value : 0m).ToList();
        var traded = values.Count(value => value > 0);
        var median = Median(values);
        DateOnly? last = window.Where(day => activity.TradedValueByDay.TryGetValue(day, out var value) && value > 0).Select(day => (DateOnly?)day).LastOrDefault();

        var halt = LongestUntradedRun(values);
        if (halt < settings.HaltMarketDays) halt = 0;
        var required = RequiredTradedDays(window.Count - halt, settings);

        var reasons = TechnicalIneligibility.None;
        if (traded < required) reasons |= TechnicalIneligibility.TooFewTradingDays;
        if (settings.MinimumMedianDailyValueRial > 0 && median < settings.MinimumMedianDailyValueRial) reasons |= TechnicalIneligibility.LowMedianValue;
        var recent = window.Skip(Math.Max(0, window.Count - settings.NotTradingAfterMarketDays)).ToList();
        if (recent.Count > 0 && recent.All(day => !(activity.TradedValueByDay.TryGetValue(day, out var value) && value > 0)))
            reasons |= TechnicalIneligibility.NotTradingNow;

        return new TechnicalEligibilityResult(reasons, traded, median, last, halt, required);
    }

    /// <summary>
    /// The traded-day minimum scaled to the market days outside the halt (same share as
    /// <see cref="TechnicalEligibilitySettings.MinimumTradedDays"/> of the window), never below
    /// <see cref="TechnicalEligibilitySettings.MinimumTradedDaysAfterHalt"/> when a halt was left out.
    /// </summary>
    public static int RequiredTradedDays(int activeMarketDays, TechnicalEligibilitySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (activeMarketDays >= settings.WindowMarketDays) return settings.MinimumTradedDays;
        var scaled = (int)Math.Ceiling((decimal)settings.MinimumTradedDays * Math.Max(0, activeMarketDays) / settings.WindowMarketDays);
        return Math.Max(scaled, settings.MinimumTradedDaysAfterHalt);
    }

    private static int LongestUntradedRun(IReadOnlyList<decimal> values)
    {
        int longest = 0, current = 0;
        foreach (var value in values)
        {
            current = value > 0 ? 0 : current + 1;
            longest = Math.Max(longest, current);
        }

        return longest;
    }

    public static decimal Median(IReadOnlyList<decimal> values)
    {
        if (values.Count == 0) return 0;
        var sorted = values.Order().ToList();
        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
