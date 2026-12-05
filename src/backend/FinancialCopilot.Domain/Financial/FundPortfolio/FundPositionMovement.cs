namespace FinancialCopilot.Domain.Financial.FundPortfolio;

/// <summary>Change portfolio-accuracy: where one holding stands at the end of the month, compared with its start.</summary>
public enum FundPositionEndState
{
    NewEntry,
    FullExit,
    Increase,
    Decrease,
    Unchanged,
    /// <summary>Not held at the start nor at the end, but traded (or otherwise moved) during the month.</summary>
    ClosedWithinPeriod,
    NotHeld
}

/// <summary>Change portfolio-accuracy: what happened to a holding during the month; a holding can have several.</summary>
public enum FundPositionEvent
{
    Purchase,
    Sale,
    CapitalIncrease,
    IdentifierTransferIn,
    IdentifierTransferOut,
    UnexplainedDifference
}

/// <summary>Change portfolio-accuracy: what moved the holding's quantity during the month.</summary>
public enum FundPositionChangeCause
{
    /// <summary>Nothing moved.</summary>
    None,
    Trading,
    CorporateAction,
    Transfer,
    /// <summary>More than one of trading, corporate actions and transfers.</summary>
    Mixed,
    /// <summary>The quantities of the report do not add up; the cause is not guessed.</summary>
    Unknown
}

/// <summary>
/// Change portfolio-accuracy (BUG-107): the one decomposition of a holding's month. Quantities are share counts (or
/// units), never negative. The report's identity is
/// <c>end = begin + purchased − sold + corporate action + transfer in − transfer out</c>; whatever it leaves is
/// <see cref="UnexplainedQuantity"/>, and a holding with an unexplained quantity has cause
/// <see cref="FundPositionChangeCause.Unknown"/> (no cause is invented).
/// </summary>
public sealed record FundPositionMovement
{
    private FundPositionMovement(
        decimal beginning, decimal purchased, decimal sold, decimal corporateAction, decimal transferIn, decimal transferOut, decimal ending)
    {
        BeginningQuantity = beginning;
        PurchasedQuantity = purchased;
        SoldQuantity = sold;
        CorporateActionQuantity = corporateAction;
        TransferInQuantity = transferIn;
        TransferOutQuantity = transferOut;
        EndingQuantity = ending;
    }

    public decimal BeginningQuantity { get; }
    public decimal PurchasedQuantity { get; }
    public decimal SoldQuantity { get; }

    /// <summary>Shares received from a capital increase or bonus issue (not bought).</summary>
    public decimal CorporateActionQuantity { get; }

    public decimal TransferInQuantity { get; }
    public decimal TransferOutQuantity { get; }
    public decimal EndingQuantity { get; }

    public static FundPositionMovement Create(
        decimal beginning,
        decimal purchased,
        decimal sold,
        decimal corporateAction,
        decimal ending,
        decimal transferIn = 0m,
        decimal transferOut = 0m)
    {
        foreach (var value in new[] { beginning, purchased, sold, corporateAction, ending, transferIn, transferOut })
            if (value < 0m) throw new ArgumentOutOfRangeException(nameof(beginning), "A movement quantity cannot be negative.");
        return new(beginning, purchased, sold, corporateAction, transferIn, transferOut, ending);
    }

    /// <summary>End minus what the report explains; zero when the row reconciles.</summary>
    public decimal UnexplainedQuantity =>
        EndingQuantity - (BeginningQuantity + PurchasedQuantity - SoldQuantity + CorporateActionQuantity + TransferInQuantity - TransferOutQuantity);

    public bool HasTrades => PurchasedQuantity > 0m || SoldQuantity > 0m;
    public bool HasCorporateAction => CorporateActionQuantity != 0m;
    public bool HasTransfer => TransferInQuantity > 0m || TransferOutQuantity > 0m;

    public FundPositionEndState EndState => (BeginningQuantity, EndingQuantity) switch
    {
        ( <= 0m, <= 0m) => HasTrades || HasCorporateAction || HasTransfer ? FundPositionEndState.ClosedWithinPeriod : FundPositionEndState.NotHeld,
        ( <= 0m, > 0m) => FundPositionEndState.NewEntry,
        ( > 0m, <= 0m) => FundPositionEndState.FullExit,
        var (begin, end) when end > begin => FundPositionEndState.Increase,
        var (begin, end) when end < begin => FundPositionEndState.Decrease,
        _ => FundPositionEndState.Unchanged
    };

    public IReadOnlyList<FundPositionEvent> Events
    {
        get
        {
            var events = new List<FundPositionEvent>();
            if (PurchasedQuantity > 0m) events.Add(FundPositionEvent.Purchase);
            if (SoldQuantity > 0m) events.Add(FundPositionEvent.Sale);
            if (HasCorporateAction) events.Add(FundPositionEvent.CapitalIncrease);
            if (TransferInQuantity > 0m) events.Add(FundPositionEvent.IdentifierTransferIn);
            if (TransferOutQuantity > 0m) events.Add(FundPositionEvent.IdentifierTransferOut);
            if (UnexplainedQuantity != 0m) events.Add(FundPositionEvent.UnexplainedDifference);
            return events;
        }
    }

    public FundPositionChangeCause Cause
    {
        get
        {
            if (UnexplainedQuantity != 0m) return FundPositionChangeCause.Unknown;
            var drivers = (HasTrades ? 1 : 0) + (HasCorporateAction ? 1 : 0) + (HasTransfer ? 1 : 0);
            if (drivers > 1) return FundPositionChangeCause.Mixed;
            if (HasTrades) return FundPositionChangeCause.Trading;
            if (HasCorporateAction) return FundPositionChangeCause.CorporateAction;
            return HasTransfer ? FundPositionChangeCause.Transfer : FundPositionChangeCause.None;
        }
    }

    /// <summary>(end − begin) / begin in percent, two decimals; null when the fund did not hold it at the start.</summary>
    public decimal? TotalChangePercent =>
        BeginningQuantity > 0m ? Math.Round((EndingQuantity - BeginningQuantity) / BeginningQuantity * 100m, 2) : null;

    /// <summary>(purchased − sold) / begin in percent, two decimals: the part of the change the fund traded.</summary>
    public decimal? TradeChangePercent =>
        BeginningQuantity > 0m ? Math.Round((PurchasedQuantity - SoldQuantity) / BeginningQuantity * 100m, 2) : null;
}

/// <summary>
/// Change portfolio-accuracy (OQ-364): the key that makes the lines of one issuing company one issuer. The issuer code
/// of an Iranian ISIN (characters 5–8: «IRO1GOLG0001» and «IRR1GOLG0101» are both «GOLG»), else the catalog company,
/// else the holding itself (it is never grouped with another).
/// </summary>
public static class FundIssuerKey
{
    public static string Of(string? isin, Guid? companyId, string holdingKey)
    {
        var code = isin?.Trim() ?? string.Empty;
        if (code.Length >= 8 && code.StartsWith("IR", StringComparison.OrdinalIgnoreCase))
            return "issuer:" + code.Substring(4, 4).ToUpperInvariant();
        return companyId is { } company ? "company:" + company.ToString("N") : "holding:" + holdingKey;
    }
}
