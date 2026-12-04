using FinancialCopilot.Domain.Financial.Shareholders;

namespace FinancialCopilot.Application.FinancialData.Shareholders.Answers;

/// <summary>
/// Change 182 «holder-holdings» requirement 8: one row of the newest major-shareholder list of an active ordinary share.
/// </summary>
/// <param name="HolderKey">The stored matching key of the holder (<see cref="ShareholderName.Key"/>).</param>
/// <param name="HolderName">The display form of the holder's name.</param>
/// <param name="ListDate">The latest day the list is known to hold (<c>ConfirmedThrough ?? ObservedOn</c>).</param>
public sealed record CurrentHolding(
    string HolderKey,
    string HolderName,
    long InstrumentCode,
    string Symbol,
    string CompanyName,
    decimal Shares,
    decimal Percent,
    DateOnly ListDate);

/// <summary>The newest stored closing price of one instrument, in rial.</summary>
public sealed record InstrumentClosingPrice(long InstrumentCode, DateOnly TradingDate, decimal ClosingPriceRial);

/// <summary>Change 182 «holder-holdings» requirements 8–10: the stored lists the reverse answer reads. Read only.</summary>
public interface IShareholderHoldingsReader
{
    /// <summary>Every holding of the newest list of every active ordinary share.</summary>
    Task<IReadOnlyList<CurrentHolding>> LoadCurrentAsync(CancellationToken cancellationToken);

    /// <summary>The newest stored positive closing price, on or after <paramref name="since"/>, of each instrument that has one.</summary>
    Task<IReadOnlyList<InstrumentClosingPrice>> LoadClosingPricesAsync(
        IReadOnlyCollection<long> instrumentCodes, DateOnly since, CancellationToken cancellationToken);
}

/// <summary>One share in the card of one holder.</summary>
/// <param name="ListDate">Null when it is the holder's date line; else the row's own list date.</param>
public sealed record ShareholderHoldingRow(
    string Symbol,
    string CompanyName,
    decimal Percent,
    decimal Shares,
    decimal? ValueToman,
    MajorShareholdersDay? ListDate);

/// <param name="Key">The holder's stored key; stable across answers.</param>
/// <param name="TotalValueToman">Sum of the rows with a value; null when no row has one.</param>
/// <param name="RowsWithoutValue">Rows with no recent closing price.</param>
public sealed record ShareholderHoldingsHolder(
    string Key,
    string Name,
    MajorShareholdersDay AsOf,
    int ShareCount,
    decimal? TotalValueToman,
    int RowsWithoutValue,
    IReadOnlyList<ShareholderHoldingRow> Rows);

/// <summary>Change 182 «holder-holdings» requirement 18: the card of the reverse question.</summary>
/// <param name="Query">The holder text as the user typed it.</param>
/// <param name="Holders">Best match first; at most <see cref="ShareholderHoldingsCardBuilder.MaximumHolders"/>.</param>
/// <param name="MoreHolders">Matched holders left out of <paramref name="Holders"/>.</param>
public sealed record ShareholderHoldingsCard(
    int SchemaVersion,
    string Query,
    IReadOnlyList<ShareholderHoldingsHolder> Holders,
    int MoreHolders)
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>A card is charged when it lists at least one share (requirement 23).</summary>
    public bool HasRows() => Holders.Any(holder => holder.Rows.Count > 0);
}

public enum ShareholderHoldingsFailure
{
    None,
    QueryTooShort,
    NoLists,
    NoHolder
}

public sealed record ShareholderHoldingsResult(ShareholderHoldingsCard? Card, ShareholderHoldingsFailure Failure);

/// <summary>Change 182 «holder-holdings»: which shares a holder, named in full or in part, is a major shareholder of.</summary>
public interface IGetShareholderHoldingsCardUseCase
{
    Task<ShareholderHoldingsResult> ExecuteAsync(string holderText, CancellationToken cancellationToken);
}
