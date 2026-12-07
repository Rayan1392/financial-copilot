namespace FinancialCopilot.Domain.Financial.Options.Hedging;

/// <summary>One ask level of a put's current order book: whole-rial price per share and depth in contracts.</summary>
public sealed record HedgeAskLevel(long PriceRial, long Contracts);

/// <summary>
/// A put of one expiry with a current order book (design B.2): symbol, strike, contract size and its ask levels.
/// Contracts without a current book or without an ask are not quotes and never reach the optimizer.
/// </summary>
public sealed record HedgePutQuote(string ContractSymbol, long StrikeRial, long ContractSize, IReadOnlyList<HedgeAskLevel> Asks);

/// <summary>
/// One item of the hedge problems: one ask level of one put (design B.2). Per contract: size w, benefit b = w·e and
/// cost k = w·p(1 + f_t), both scaled (B.4.2); depth u is the level's contracts after the aggregate position limit (B.5).
/// </summary>
public sealed record HedgeItem
{
    internal HedgeItem(string contractSymbol, int level, long strikeRial, long askRial, long size, long depth, Int128 netFloorPerShare, Int128 premiumPerShare)
    {
        ContractSymbol = contractSymbol;
        Level = level;
        StrikeRial = strikeRial;
        AskRial = askRial;
        Size = size;
        Depth = depth;
        NetFloorPerShare = netFloorPerShare;
        Benefit = checked(netFloorPerShare * size);
        Cost = checked(premiumPerShare * size);
    }

    public string ContractSymbol { get; }

    /// <summary>Book level, 1 = best ask.</summary>
    public int Level { get; }

    public long StrikeRial { get; }

    public long AskRial { get; }

    /// <summary>w: shares per contract.</summary>
    public long Size { get; }

    /// <summary>u: contracts available at this level after the aggregate position limit.</summary>
    public long Depth { get; }

    /// <summary>e: per-share net floor F − p(1 + f_t), scaled (the Feature 168 effective sale price at this level).</summary>
    public Int128 NetFloorPerShare { get; }

    /// <summary>b = w·e, scaled.</summary>
    public Int128 Benefit { get; }

    /// <summary>k = w·p(1 + f_t), scaled.</summary>
    public Int128 Cost { get; }

    /// <summary>An item can lower the loss only when it is available and its net floor is positive.</summary>
    public bool CanLowerLoss => Depth > 0 && Benefit > 0;
}

/// <summary>
/// The items of one expiry in the fixed order of design B.4.4: net floor descending, contract symbol (ordinal), level.
/// The order makes the search deterministic whatever the order of the quotes.
/// </summary>
public sealed class HedgeItemSet
{
    private HedgeItemSet(IReadOnlyList<HedgeItem> items, bool positionLimitApplied)
    {
        Items = items;
        PositionLimitApplied = positionLimitApplied;
    }

    public IReadOnlyList<HedgeItem> Items { get; }

    /// <summary>True when a configured aggregate position limit truncated the depths (B.5).</summary>
    public bool PositionLimitApplied { get; }

    /// <summary>
    /// Builds the items. Levels of one contract are merged by price and sorted ascending (the level order lemma needs
    /// strictly increasing asks). With a limit L, the cumulative depth of each contract is truncated at L across its
    /// levels: level 1 keeps min(v₁, L), level 2 min(v₂, L − kept), and so on (design B.5).
    /// </summary>
    public static HedgeItemSet Create(HedgeScale scale, IEnumerable<HedgePutQuote> quotes, long? positionLimitContracts = null)
    {
        ArgumentNullException.ThrowIfNull(scale);
        ArgumentNullException.ThrowIfNull(quotes);
        if (positionLimitContracts is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(positionLimitContracts), "A position limit must not be negative.");
        }

        var items = new List<HedgeItem>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var quote in quotes)
        {
            ArgumentNullException.ThrowIfNull(quote);
            if (string.IsNullOrWhiteSpace(quote.ContractSymbol) || !seen.Add(quote.ContractSymbol))
            {
                throw new ArgumentException("Each put needs a distinct contract symbol.", nameof(quotes));
            }

            if (quote.ContractSize <= 0 || quote.ContractSize > HedgeScale.MaxContractSize)
            {
                throw new ArgumentOutOfRangeException(nameof(quotes), "A contract size is outside the accepted range.");
            }

            var floor = scale.FloorPerShare(quote.StrikeRial);
            var levels = quote.Asks
                .Where(level => level.Contracts > 0)
                .GroupBy(level => level.PriceRial)
                .Select(group => new HedgeAskLevel(group.Key, group.Sum(level => RequireDepth(level.Contracts))))
                .OrderBy(level => level.PriceRial)
                .ToList();
            var remaining = positionLimitContracts ?? long.MaxValue;
            for (var index = 0; index < levels.Count; index++)
            {
                var depth = Math.Min(RequireDepth(levels[index].Contracts), remaining);
                remaining -= depth;
                var premium = scale.PremiumPaidPerShare(levels[index].PriceRial);
                items.Add(new HedgeItem(quote.ContractSymbol, index + 1, quote.StrikeRial, levels[index].PriceRial, quote.ContractSize, depth, floor - premium, premium));
            }
        }

        items.Sort(Compare);
        return new HedgeItemSet(items, positionLimitContracts is not null);
    }

    internal static int Compare(HedgeItem left, HedgeItem right)
    {
        var byFloor = right.NetFloorPerShare.CompareTo(left.NetFloorPerShare);
        if (byFloor != 0)
        {
            return byFloor;
        }

        var bySymbol = string.CompareOrdinal(left.ContractSymbol, right.ContractSymbol);
        return bySymbol != 0 ? bySymbol : left.Level.CompareTo(right.Level);
    }

    private static long RequireDepth(long contracts)
    {
        if (contracts < 0 || contracts > HedgeScale.MaxDepthContracts)
        {
            throw new ArgumentOutOfRangeException(nameof(contracts), "A book depth is outside the accepted range.");
        }

        return contracts;
    }
}
