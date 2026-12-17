using System.Globalization;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.Holders;

/// <summary>Feature 180: switch of the fund holders answer. Off means the capability answers that it is not enabled.</summary>
public sealed class FundHoldersAnswersOptions
{
    public const string SectionName = "FundHoldersAnswers";

    public bool Enabled { get; set; }
}

/// <summary>Feature 180 requirement 2: what the question asks about the funds and one share.</summary>
public enum FundHoldersMeasure
{
    Overview,
    Holders,
    TopHolders,
    Entries,
    Exits,
    Buyers,
    Sellers
}

/// <summary>How the top holders are ordered (requirement 7); weight unless the question names value or share count.</summary>
public enum FundHoldersOrder
{
    Weight,
    Value,
    Quantity
}

/// <summary>The one owner of the measure words the model returns in <c>operations</c> (requirement 1).</summary>
public static class FundHoldersMeasures
{
    private static readonly (FundHoldersMeasure Measure, string Code)[] Codes =
    [
        (FundHoldersMeasure.Holders, "holders"),
        (FundHoldersMeasure.TopHolders, "top_holders"),
        (FundHoldersMeasure.Entries, "entries"),
        (FundHoldersMeasure.Exits, "exits"),
        (FundHoldersMeasure.Buyers, "buyers"),
        (FundHoldersMeasure.Sellers, "sellers"),
        (FundHoldersMeasure.Overview, "overview")
    ];

    /// <summary>The seven operation words, in prompt order.</summary>
    public static IReadOnlyList<string> All { get; } = Codes.Select(item => item.Code).ToArray();

    public static string Code(FundHoldersMeasure measure) => Codes.First(item => item.Measure == measure).Code;

    /// <summary>The first operation that is one of the seven words; null when none is.</summary>
    public static FundHoldersMeasure? FromOperations(IEnumerable<string>? operations)
    {
        foreach (var operation in operations ?? [])
        {
            var text = operation.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
            foreach (var (measure, code) in Codes)
                if (text == code)
                    return measure;
        }

        return null;
    }

    public static FundHoldersMeasure? Parse(string? code) =>
        Codes.Where(item => string.Equals(item.Code, code, StringComparison.Ordinal)).Select(item => (FundHoldersMeasure?)item.Measure)
            .FirstOrDefault();
}

/// <summary>
/// Feature 180 requirement 5 (OQ-321): how many report months the answer covers. Holders and top holders default to the
/// latest month, the movements and the overview to the last three; a named count is used up to six and capped above.
/// </summary>
public sealed record FundHoldersWindow
{
    public const int MaximumMonths = 6;
    public const int MovementDefaultMonths = 3;

    private FundHoldersWindow(int months, int? requestedMonths)
    {
        Months = months;
        RequestedMonths = requestedMonths;
    }

    /// <summary>The number of report months read (1–6).</summary>
    public int Months { get; }

    /// <summary>The count the question named; null when it named none.</summary>
    public int? RequestedMonths { get; }

    /// <summary>The question asked for more than six months; the answer says so.</summary>
    public bool Capped => RequestedMonths > MaximumMonths;

    public static FundHoldersWindow For(FundHoldersMeasure measure, int? requestedMonths)
    {
        var requested = requestedMonths is >= 1 ? requestedMonths : null;
        var months = requested is { } count
            ? Math.Min(count, MaximumMonths)
            : measure is FundHoldersMeasure.Holders or FundHoldersMeasure.TopHolders ? 1 : MovementDefaultMonths;
        return new FundHoldersWindow(months, requested);
    }
}

/// <summary>
/// Feature 180: the request as it travels in the task state (the metricSet slot), so a clarified share keeps it.
/// Format: «measure=exits;months=3;order=weight»; months is left out when the question named none.
/// </summary>
public sealed record FundHoldersRequest(FundHoldersMeasure Measure, int? RequestedMonths, FundHoldersOrder Order = FundHoldersOrder.Weight)
{
    private const string MeasureKey = "measure=";
    private const string MonthsKey = "months=";
    private const string OrderKey = "order=";

    public FundHoldersWindow Window => FundHoldersWindow.For(Measure, RequestedMonths);

    public string SlotValue =>
        MeasureKey + FundHoldersMeasures.Code(Measure) +
        (RequestedMonths is { } months ? ";" + MonthsKey + months.ToString(CultureInfo.InvariantCulture) : string.Empty) +
        ";" + OrderKey + Order.ToString().ToLowerInvariant();

    public static FundHoldersRequest? ParseSlot(string? value)
    {
        if (value?.StartsWith(MeasureKey, StringComparison.Ordinal) != true) return null;
        FundHoldersMeasure? measure = null;
        int? months = null;
        var order = FundHoldersOrder.Weight;
        foreach (var part in value.Split(';'))
        {
            if (part.StartsWith(MeasureKey, StringComparison.Ordinal))
                measure = FundHoldersMeasures.Parse(part[MeasureKey.Length..]);
            else if (part.StartsWith(MonthsKey, StringComparison.Ordinal) &&
                     int.TryParse(part[MonthsKey.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is >= 1 and <= 120)
                months = count;
            else if (part.StartsWith(OrderKey, StringComparison.Ordinal) &&
                     Enum.TryParse<FundHoldersOrder>(part[OrderKey.Length..], ignoreCase: true, out var parsed) && Enum.IsDefined(parsed))
                order = parsed;
        }

        return measure is { } parsedMeasure ? new FundHoldersRequest(parsedMeasure, months, order) : null;
    }
}

/// <summary>The asked share: its symbol, company and the ordinary-share instruments that stand for it.</summary>
public sealed record FundShareRef(string Symbol, string CompanyName, IReadOnlyList<Guid> InstrumentIds);

/// <summary>
/// Feature 180 requirement 4: the ordinary-share instruments of a company (ISIN «IRO…», every board, IRO1 and IRO3).
/// Rights and other lines of the issuer are not included (OQ-324).
/// </summary>
public interface IFundShareInstruments
{
    /// <param name="companyId">The resolver's company id; null when the resolver gave only a symbol.</param>
    /// <returns>Null when the company has no ordinary-share instrument (a bond, a fund unit, an unlisted company).</returns>
    Task<FundShareRef?> FindAsync(Guid? companyId, string symbol, CancellationToken cancellationToken);
}

/// <summary>
/// One report month (Jalali month of the report's period end). <see cref="IsPartial"/>: fewer than half of the largest
/// month's funds filed it (BUG-169, <see cref="FundReportMonthCoverage"/>).
/// </summary>
public sealed record FundHoldersMonth(DateOnly PeriodEndDate, string? PeriodEndJalali, bool IsPartial = false);

/// <summary>
/// The lines of the asked share in one active report, added together (IRO1, IRO3 and mapped lines). Weight is a fraction
/// of the fund's total assets; amounts are rial; purchases leave out zero-cost bonus lines. <see cref="InstrumentId"/> is
/// the line's instrument (the mapping's instrument for a mapped name), so a read of many shares can tell them apart.
/// </summary>
public sealed record FundHoldersLine(
    Guid FundId,
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    decimal BeginningQuantity,
    decimal EndingQuantity,
    decimal? EndingWeight,
    decimal? EndingValue,
    decimal PurchaseAmount,
    decimal SaleAmount,
    Guid? InstrumentId = null);

/// <summary>A fund that has a report in the window.</summary>
public sealed record FundHoldersFundRef(Guid FundId, string FundName, string? Symbol, string? OfficialName);

/// <summary>
/// Everything the card is computed from (requirement 6). A report month is a Jalali month; the period end date of every
/// line and report is the date of its month in <see cref="Months"/>, so one month has one date.
/// </summary>
/// <param name="Months">
/// The report months in the window, newest first: the asked months back from the newest full month, plus any newer
/// partial month (BUG-169).
/// </param>
/// <param name="ReportsByFund">The report months each fund filed in the window.</param>
/// <param name="UnresolvedNotCounted">Share lines in the window without a symbol or mapping: not counted for any share.</param>
public sealed record FundHoldersSource(
    IReadOnlyList<FundHoldersMonth> Months,
    IReadOnlyList<FundHoldersFundRef> Funds,
    IReadOnlyDictionary<Guid, IReadOnlyList<DateOnly>> ReportsByFund,
    IReadOnlyList<FundHoldersLine> Lines,
    int UnresolvedNotCounted);

/// <summary>BUG-169: the newest full month of a window and the months up to it; months oldest first.</summary>
public static class FundHoldersWindowMonths
{
    public static FundHoldersMonth? LatestFull(IReadOnlyList<FundHoldersMonth> oldestFirst) =>
        oldestFirst.Where(month => !month.IsPartial).MaxBy(month => month.PeriodEndDate) ?? oldestFirst.MaxBy(month => month.PeriodEndDate);

    public static IReadOnlyList<FundHoldersMonth> UpToLatestFull(IReadOnlyList<FundHoldersMonth> oldestFirst) =>
        LatestFull(oldestFirst) is { } latest ? oldestFirst.Where(month => month.PeriodEndDate <= latest.PeriodEndDate).ToArray() : [];

    /// <summary>The partial months newer than the newest full month, oldest first.</summary>
    public static IReadOnlyList<FundHoldersMonth> NewerPartial(IReadOnlyList<FundHoldersMonth> oldestFirst) =>
        LatestFull(oldestFirst) is { } latest
            ? oldestFirst.Where(month => month.IsPartial && month.PeriodEndDate > latest.PeriodEndDate).ToArray()
            : [];
}

/// <summary>Feature 180: the read of the imported monthly reports for one share (FinancialProviderDbContext).</summary>
public interface IFundHoldersQuery
{
    /// <summary>Active monthly reports of the newest <paramref name="months"/> report months; empty months when none is on file.</summary>
    Task<FundHoldersSource> ReadAsync(IReadOnlyCollection<Guid> instrumentIds, int months, CancellationToken cancellationToken);
}

// ---- Card payload. Amounts are rial, weights are fractions of total assets (0.042 = 4.2%). ----

/// <summary>One fund and month of a fund row's details. <see cref="Change"/> is the <c>FundHoldingChangeKind</c> name.</summary>
public sealed record FundHoldersFundMonth(
    DateOnly PeriodEndDate,
    string? PeriodEndJalali,
    decimal BeginningQuantity,
    decimal EndingQuantity,
    decimal? EndingWeight,
    decimal? EndingValue,
    decimal PurchaseAmount,
    decimal SaleAmount,
    string Change);

/// <summary>
/// One fund row of the card. The figures are those of the fund's latest month in the window; <see cref="EventPeriodEnd"/>
/// is the month of the entry or exit for those lists; the amounts are the window totals.
/// </summary>
public sealed record FundHoldersFund(
    Guid FundId,
    string FundName,
    string? Symbol,
    string? OfficialName,
    DateOnly LatestPeriodEnd,
    string? LatestPeriodEndJalali,
    bool FiledLatestMonth,
    decimal EndingQuantity,
    decimal? EndingWeight,
    decimal? EndingValue,
    string LatestChange,
    DateOnly? EventPeriodEnd,
    string? EventPeriodEndJalali,
    decimal? EventWeight,
    decimal PurchaseAmount,
    decimal SaleAmount,
    IReadOnlyList<FundHoldersFundMonth> History);

public sealed record FundHoldersMonthCount(
    DateOnly PeriodEndDate, string? PeriodEndJalali, int Funds, int Holders, decimal NetPurchase, bool IsPartial = false);

/// <summary>BUG-169: a month and the funds whose newest report in the window is that month (the basis of the answer).</summary>
public sealed record FundHoldersBasisMonth(DateOnly PeriodEndDate, string? PeriodEndJalali, bool IsPartial, int Funds);

/// <summary>Holders now and at the start of the window, entries, exits and net purchase − sale over the window.</summary>
public sealed record FundHoldersTiles(int HoldersNow, int HoldersAtStart, int Entries, int Exits, decimal NetPurchase);

/// <summary>The full size of each list; a list in the payload holds at most <see cref="FundHoldersCardBuilder.ListLimit"/> rows.</summary>
public sealed record FundHoldersListCounts(int Holders, int Entries, int Exits, int Buyers, int Sellers);

public sealed record FundHoldersCard(
    string Symbol,
    string CompanyName,
    string Measure,
    string Order,
    IReadOnlyList<FundHoldersMonth> Months,
    int? RequestedMonths,
    bool Capped,
    int FundsOnFile,
    int FundsInLatestMonth,
    int UnresolvedNotCounted,
    FundHoldersTiles Tiles,
    IReadOnlyList<FundHoldersMonthCount> PerMonth,
    FundHoldersListCounts Counts,
    IReadOnlyList<FundHoldersFund> Holders,
    IReadOnlyList<FundHoldersFund> Entries,
    IReadOnlyList<FundHoldersFund> Exits,
    IReadOnlyList<FundHoldersFund> Buyers,
    IReadOnlyList<FundHoldersFund> Sellers,
    IReadOnlyList<FundHoldersBasisMonth>? Basis = null)
{
    /// <summary>The newest full month of the window (the newest month when none is marked full). A method, not in the JSON.</summary>
    public FundHoldersMonth? LatestFullMonth() => FundHoldersWindowMonths.LatestFull(Months);

    /// <summary>The window's months up to the newest full month: what «N ماه اخیر» counts.</summary>
    public int FullWindowMonths() => FundHoldersWindowMonths.UpToLatestFull(Months).Count;

    /// <summary>A card is charged when it lists at least one fund (requirement 11).</summary>
    public bool HasRows() => Counts.Holders + Counts.Entries + Counts.Exits + Counts.Buyers + Counts.Sellers > 0;
}

public enum FundHoldersFailure
{
    None,
    NotAListedShare,
    NoReports,
    NoFundHolds
}

/// <param name="Window">The window answered (for the no-data sentence).</param>
/// <param name="FundsOnFile">Funds with a report in the window (for the no-data sentence).</param>
/// <param name="MonthsRead">Report months read up to the newest full month: the window, or fewer when fewer are on file.</param>
/// <param name="Months">The months read, oldest first (BUG-169: names a newer partial month in the no-data sentence).</param>
public sealed record FundHoldersResult(
    FundHoldersCard? Card,
    FundHoldersFailure Failure,
    FundHoldersWindow Window,
    int FundsOnFile = 0,
    int MonthsRead = 0,
    IReadOnlyList<FundHoldersMonth>? Months = null);

/// <summary>Feature 180: which funds hold, entered, left, bought or sold one share. Computed on read; free of charge itself.</summary>
public interface IGetFundHoldersCardUseCase
{
    Task<FundHoldersResult> ExecuteAsync(Guid? companyId, string symbol, FundHoldersRequest request, CancellationToken cancellationToken);
}
