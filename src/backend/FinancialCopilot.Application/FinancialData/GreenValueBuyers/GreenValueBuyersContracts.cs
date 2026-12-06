using FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;
using FinancialCopilot.Application.FinancialData.Shareholders.Answers;
using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.GreenValueBuyers;

/// <summary>Feature 184 requirement 13: the switches of the two answers. Off means the question is not taken.</summary>
public sealed class GreenValueBuyersOptions
{
    public const string SectionName = "GreenValueBuyers";

    /// <summary>Slice 1: funds that bought all-green shares in the latest report month.</summary>
    public bool FundsEnabled { get; set; }

    /// <summary>Slice 2: major shareholders who entered or raised their holding of all-green shares in a window.</summary>
    public bool MajorHoldersEnabled { get; set; }
}

/// <summary>Who the buyers of the answer are (requirement 9).</summary>
public static class GreenValueBuyerKinds
{
    public const string Funds = "funds";
    public const string MajorHolders = "major_holders";
}

/// <summary>
/// One fund's lines of one all-green share in the latest report month (IRO1, IRO3 and mapped lines are separate rows;
/// the builder adds them). Amounts are rial; purchases leave out zero-cost bonus lines; weight is a fraction of total assets.
/// </summary>
public sealed record GreenFundBuyLine(Guid FundId, string Isin, decimal PurchaseAmount, decimal SaleAmount, decimal? EndingWeight);

/// <summary>
/// Feature 184 requirements 3–4: what the fund answer is computed from.
/// </summary>
/// <param name="Month">The latest report month any active fund filed; null when no report is on file.</param>
/// <param name="FundsFiled">The funds with a report for that month (the only funds counted).</param>
/// <param name="UnresolvedNotCounted">Share lines of that month without a symbol or mapping: not counted for any share.</param>
public sealed record GreenFundBuyersSource(
    FundHoldersMonth? Month,
    IReadOnlyList<FundHoldersFundRef> FundsFiled,
    IReadOnlyList<GreenFundBuyLine> Lines,
    int UnresolvedNotCounted);

/// <summary>Feature 184: the latest month's lines of the given shares in the funds' monthly reports (read only).</summary>
public interface IGreenValueFundBuyersQuery
{
    /// <param name="isins">ISINs of the all-green shares; each stands for every ordinary-share board of its issuer.</param>
    Task<GreenFundBuyersSource> ReadAsync(IReadOnlyCollection<string> isins, CancellationToken cancellationToken);
}

// ---- Card payload (schema version 1). Amounts are rial; weights are fractions of total assets (0.042 = 4.2%). ----

/// <summary>The three gauges of a share today against their middles (all green on this card).</summary>
public sealed record GreenValueGauges(decimal Pe, decimal PeMean, decimal Ps, decimal PsMean, decimal Price, decimal EquilibriumMedian);

/// <summary>A buyer of one share: a fund (key = fund id) or, in slice 2, a holder (key = folded name).</summary>
/// <param name="NetAmount">Rial. Null for a holder whose change has no value: it entered the list (its holding below 1%
/// is not published) or the share's count changed (a capital increase), so only its percent is comparable.</param>
/// <param name="EndingWeight">Funds: month-end weight of total assets. Holders: the holder's percent now, as a fraction.</param>
/// <param name="Change">Holders only: <see cref="GreenValueHolderChanges"/>.</param>
/// <param name="PercentDelta">Holders only: change of the percent in percentage points; null for an entry.</param>
public sealed record GreenValueShareBuyer(
    string Key,
    string Name,
    string? Symbol,
    decimal? NetAmount,
    decimal? EndingWeight,
    string? Change = null,
    decimal? PercentDelta = null);

/// <summary>How a major holder bought (slice 2).</summary>
public static class GreenValueHolderChanges
{
    public const string Entered = "entered";
    public const string Increased = "increased";
}

public sealed record GreenValueShareRow(
    string Symbol,
    string CompanyName,
    string Isin,
    GreenValueGauges Gauges,
    int BuyerCount,
    decimal NetAmount,
    IReadOnlyList<GreenValueShareBuyer> Buyers);

/// <summary>One all-green share a buyer bought.</summary>
public sealed record GreenValueBuyerShare(
    string Symbol,
    decimal? NetAmount,
    decimal? EndingWeight,
    string? Change = null,
    decimal? PercentDelta = null);

public sealed record GreenValueBuyerRow(
    string Key,
    string Name,
    string? Symbol,
    int ShareCount,
    decimal NetAmount,
    IReadOnlyList<GreenValueBuyerShare> Shares);

/// <summary>Green shares today, green shares bought by at least one buyer, buyers, total net buy.</summary>
public sealed record GreenValueTiles(int GreenShares, int GreenSharesBought, int Buyers, decimal NetAmount);

/// <param name="BuyerKind"><see cref="GreenValueBuyerKinds"/>.</param>
/// <param name="ValuedAtUtc">«Today»: when the gauges and prices were judged.</param>
/// <param name="ValuedOnJalali">The Tehran day of <paramref name="ValuedAtUtc"/> («1405/09/14»).</param>
/// <param name="GaugesFetchedAtUtc">The newest gauge fetch time of the green shares.</param>
/// <param name="Shares">By share, biggest net buy first; at most <see cref="GreenValueBuyersCardBuilder.ListLimit"/>.</param>
/// <param name="Buyers">By buyer, biggest net buy first; at most <see cref="GreenValueBuyersCardBuilder.ListLimit"/>.</param>
/// <param name="BuyersInPeriod">Funds: the funds that filed the month. Major holders: the green shares with two lists to compare.</param>
/// <param name="Window">Major holders: the window code (<c>latest</c>, <c>d7</c>, <c>d30</c>, <c>d90</c>); null for funds.</param>
/// <param name="SharesWithoutLists">Major holders: green shares with fewer than two stored lists (not compared).</param>
/// <param name="PartialShares">Major holders: green shares tracked for less than the window (compared from their oldest list).</param>
public sealed record GreenValueBuyersCard(
    int SchemaVersion,
    string BuyerKind,
    DateOnly? PeriodEndDate,
    string? PeriodEndJalali,
    DateTimeOffset ValuedAtUtc,
    string ValuedOnJalali,
    DateTimeOffset? GaugesFetchedAtUtc,
    GreenValueTiles Tiles,
    GreenValuationCoverage Coverage,
    int BuyersInPeriod,
    int UnresolvedNotCounted,
    IReadOnlyList<GreenValueShareRow> Shares,
    int MoreShares,
    IReadOnlyList<GreenValueBuyerRow> Buyers,
    int MoreBuyers,
    string? Window = null,
    int SharesWithoutLists = 0,
    int PartialShares = 0)
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>A card is charged when it lists at least one share (requirement 13).</summary>
    public bool HasRows() => Shares.Count > 0;
}

public enum GreenValueBuyersFailure
{
    None,
    NoGreenShares,
    NoReports,
    NoBuyers,

    /// <summary>Major holders: no green share has two stored lists to compare.</summary>
    NoLists
}

/// <param name="Screen">The screen read (for the no-data sentences and the log).</param>
public sealed record GreenValueBuyersResult(
    GreenValueBuyersCard? Card,
    GreenValueBuyersFailure Failure,
    GreenValuationScreenResult? Screen = null,
    string? PeriodEndJalali = null,
    int BuyersInPeriod = 0);

/// <summary>Feature 184 slice 1: funds that bought today's all-green shares in the latest report month.</summary>
public interface IGetGreenValueFundBuyersCardUseCase
{
    Task<GreenValueBuyersResult> ExecuteAsync(CancellationToken cancellationToken);
}

public sealed class GetGreenValueFundBuyersCardUseCase(IGreenValuationScreen screen, IGreenValueFundBuyersQuery query)
    : IGetGreenValueFundBuyersCardUseCase
{
    public async Task<GreenValueBuyersResult> ExecuteAsync(CancellationToken cancellationToken)
    {
        var green = await screen.ReadAsync(cancellationToken);
        if (green.Shares.Count == 0) return new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoGreenShares, green);

        var source = await query.ReadAsync(green.Shares.Select(share => share.Isin).ToArray(), cancellationToken);
        if (source.Month is null) return new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoReports, green);

        var card = GreenValueBuyersCardBuilder.BuildForFunds(green, source);
        return card.HasRows()
            ? new GreenValueBuyersResult(card, GreenValueBuyersFailure.None, green, source.Month.PeriodEndJalali, source.FundsFiled.Count)
            : new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoBuyers, green, source.Month.PeriodEndJalali, source.FundsFiled.Count);
    }
}

// ---- Slice 2: major shareholders ----

/// <summary>
/// The stored lists of one all-green share for a window (Feature 181 data): every snapshot day (newest first, bounded)
/// and the snapshots the comparison needs (the newest and the window's base).
/// </summary>
public sealed record GreenHolderLists(
    string Isin,
    IReadOnlyList<DateOnly> SnapshotDays,
    IReadOnlyList<MajorShareholdersSnapshot> Snapshots);

/// <summary>Feature 184 requirement 7: the stored major-shareholder lists of the given shares (read only).</summary>
public interface IGreenValueMajorHolderBuyersQuery
{
    /// <param name="isins">ISINs of the all-green shares; each stands for its main trading board.</param>
    /// <returns>One entry per share with at least one stored list.</returns>
    Task<IReadOnlyList<GreenHolderLists>> ReadAsync(
        IReadOnlyCollection<string> isins, ShareholdingWindow window, CancellationToken cancellationToken);
}

/// <summary>Feature 184 slice 2: major shareholders who entered or raised their holding of today's all-green shares.</summary>
public interface IGetGreenValueMajorHolderBuyersCardUseCase
{
    Task<GreenValueBuyersResult> ExecuteAsync(ShareholdingWindow window, CancellationToken cancellationToken);
}

/// <summary>One all-green share compared over the window (pure input of the builder).</summary>
public sealed record GreenHolderComparison(GreenValuationShare Share, ShareholdingChangeSet Changes, DateOnly AsOf);

public sealed class GetGreenValueMajorHolderBuyersCardUseCase(IGreenValuationScreen screen, IGreenValueMajorHolderBuyersQuery query)
    : IGetGreenValueMajorHolderBuyersCardUseCase
{
    public async Task<GreenValueBuyersResult> ExecuteAsync(
        ShareholdingWindow window, CancellationToken cancellationToken)
    {
        var green = await screen.ReadAsync(cancellationToken);
        if (green.Shares.Count == 0) return new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoGreenShares, green);

        var lists = await query.ReadAsync(green.Shares.Select(share => share.Isin).ToArray(), window, cancellationToken);
        var comparisons = GreenValueBuyersCardBuilder.CompareHolders(green, lists, window);
        if (comparisons.Count == 0) return new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoLists, green);

        var card = GreenValueBuyersCardBuilder.BuildForHolders(green, comparisons, window);
        var asOf = card.PeriodEndJalali;
        return card.HasRows()
            ? new GreenValueBuyersResult(card, GreenValueBuyersFailure.None, green, asOf, comparisons.Count)
            : new GreenValueBuyersResult(null, GreenValueBuyersFailure.NoBuyers, green, asOf, comparisons.Count);
    }
}
