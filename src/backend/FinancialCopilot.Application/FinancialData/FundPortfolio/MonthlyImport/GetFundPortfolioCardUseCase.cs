using System.Globalization;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>«1405/08/30» → (1405, 8).</summary>
public static class FundJalaliMonth
{
    public static (int Year, int Month)? Parse(string? jalali)
    {
        var parts = jalali?.Split('/');
        return parts is { Length: 3 } &&
               int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var year) &&
               int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var month) &&
               month is >= 1 and <= 12
            ? (year, month)
            : null;
    }
}

public sealed class GetFundPortfolioCardUseCase(
    IFundPortfolioCardStore store,
    IFundSecurityCatalog catalog) : IGetFundPortfolioCardUseCase
{
    public async Task<FundPortfolioCardResult> ExecuteAsync(
        Guid fundId,
        DateOnly? periodEnd,
        FundPortfolioMonthQuery? month,
        CancellationToken cancellationToken)
    {
        var fund = await store.GetFundAsync(fundId, cancellationToken);
        if (fund is null) return new(null, FundPortfolioCardFailure.FundNotFound);

        var months = await store.GetActiveMonthsAsync(fundId, cancellationToken);
        var onFile = months.Select(item => new FundPortfolioCardMonth(item.PeriodEndDate, item.PeriodEndJalali)).ToArray();
        if (months.Count == 0) return new(null, FundPortfolioCardFailure.NoReport, fund, onFile);

        var chosen = Choose(months, periodEnd, month);
        if (chosen is null) return new(null, FundPortfolioCardFailure.MonthNotOnFile, fund, onFile);

        var source = await store.GetReportSourceAsync(chosen.ReportId, cancellationToken);
        if (source is null) return new(null, FundPortfolioCardFailure.NoReport, fund, onFile);

        // Mappings of names without an instrument, then of the main names they are linked to.
        var unresolved = source.Lines.Where(line => line.TradingInstrumentId is null)
            .Select(line => line.NormalizedName).Distinct(StringComparer.Ordinal).ToArray();
        var mappings = new Dictionary<string, FundSecurityMapping>(
            await store.GetMappingsAsync(unresolved, cancellationToken), StringComparer.Ordinal);
        var linked = mappings.Values.Select(mapping => mapping.LinkedName).OfType<string>()
            .Select(FundSecurityName.Normalize).Where(name => !mappings.ContainsKey(name)).Distinct(StringComparer.Ordinal).ToArray();
        if (linked.Length > 0)
            foreach (var (name, mapping) in await store.GetMappingsAsync(linked, cancellationToken))
                mappings[name] = mapping;

        var instrumentIds = source.Lines.Select(line => line.TradingInstrumentId)
            .Concat(mappings.Values.Select(mapping => mapping.TradingInstrumentId))
            .OfType<Guid>().Distinct().ToArray();
        var instruments = instrumentIds.Length == 0
            ? new Dictionary<Guid, FundInstrumentRef>()
            : await catalog.GetManyAsync(instrumentIds, cancellationToken);

        return new(FundPortfolioCardBuilder.Build(fund, source, months, mappings, instruments), FundPortfolioCardFailure.None, fund, onFile);
    }

    private static FundPortfolioMonthRef? Choose(
        IReadOnlyList<FundPortfolioMonthRef> months,
        DateOnly? periodEnd,
        FundPortfolioMonthQuery? month)
    {
        if (periodEnd is { } exact) return months.FirstOrDefault(item => item.PeriodEndDate == exact);
        if (month is null) return months[0];
        return months.FirstOrDefault(item => FundJalaliMonth.Parse(item.PeriodEndJalali) is { } parsed &&
                                             parsed.Month == month.Month && (month.Year is null || parsed.Year == month.Year));
    }
}

/// <summary>
/// Feature 179: the one computation of the card from the stored lines of a report (requirements 18–19), as changed by
/// change portfolio-accuracy (BUG-107):
/// <list type="bullet">
/// <item>lines of one instrument and kind, and partly paid lines linked to their main name (OQ-310), are one holding;
/// a rights line is never added to a share line (a collision is a data-quality item);</item>
/// <item>each holding's month is a <see cref="FundPositionMovement"/>: trades, corporate actions (the report's capital
/// increase column, and zero-cost purchases per OQ-310) and identifier transfers apart;</item>
/// <item>a line whose name says it is the old, removed symbol, and that leaves with exactly the quantity another line of
/// the same name enters with, is a transfer to that line; so is such a pair linked by an admin mapping. Without that
/// evidence the two lines stay apart and are only marked as a possible transfer;</item>
/// <item>holdings traded within the month but held at neither end are «closed within the period»;</item>
/// <item>concentration is given per instrument and per issuer, both over total assets.</item>
/// </list>
/// Month purchases and sales are the sums of every source line (bonus shares left out), as in the report.
/// </summary>
public static class FundPortfolioCardBuilder
{
    public const int TopHoldings = 10;
    public const int LargestTrades = 5;
    public const string RetiredSymbolEvidence = "retired-symbol-marker";
    public const string SavedMappingEvidence = "saved-mapping";
    public const string SameInstrumentEvidence = "same-instrument";

    public static FundPortfolioCard Build(
        FundIdentity fund,
        FundPortfolioCardSource source,
        IReadOnlyList<FundPortfolioMonthRef> months,
        IReadOnlyDictionary<string, FundSecurityMapping> mappings,
        IReadOnlyDictionary<Guid, FundInstrumentRef> instruments)
    {
        var byName = source.Lines.GroupBy(line => line.NormalizedName, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

        (string Key, Guid? InstrumentId, string? MappedSymbol) KeyOf(FundPortfolioStoredLine line)
        {
            if (line.TradingInstrumentId is { } stored) return ($"i:{stored:N}", stored, null);
            if (!mappings.TryGetValue(line.NormalizedName, out var mapping)) return ($"n:{line.NormalizedName}", null, null);
            if (mapping.TradingInstrumentId is { } mapped) return ($"i:{mapped:N}", mapped, mapping.Symbol);
            // BUG-095: «نماد بورسی ندارد» keeps the line under its own report name.
            if (mapping.NoListedSymbol || mapping.Unmapped) return ($"n:{line.NormalizedName}", null, null);
            var main = FundSecurityName.Normalize(mapping.LinkedName);
            if (byName.TryGetValue(main, out var mainLine) && mainLine.TradingInstrumentId is { } mainId)
                return ($"i:{mainId:N}", mainId, null);
            if (mappings.TryGetValue(main, out var mainMapping) && mainMapping.TradingInstrumentId is { } mainMapped)
                return ($"i:{mainMapped:N}", mainMapped, mainMapping.Symbol);
            return ($"n:{main}", null, null);
        }

        var dataQuality = new List<FundPortfolioDataQualityItem>();
        var keyed = source.Lines.Select(line => (Line: line, Key: KeyOf(line))).ToList();

        // A rights line is a different instrument from the share: never add the two together, even under one key.
        var collisions = keyed.Where(item => item.Key.InstrumentId is not null)
            .GroupBy(item => item.Key.Key, StringComparer.Ordinal)
            .Where(group => group.Any(item => IsRights(item.Line)) && group.Any(item => !IsRights(item.Line)))
            .Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var key in collisions)
            dataQuality.Add(new(keyed.First(item => item.Key.Key == key && IsRights(item.Line)).Line.RawName, "KIND_COLLISION", 0m));
        var groups = keyed
            .Select(item => (item.Line, Key: collisions.Contains(item.Key.Key) && IsRights(item.Line) ? item.Key.Key + "|rights" : item.Key.Key,
                item.Key.InstrumentId, item.Key.MappedSymbol))
            .GroupBy(item => item.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        // Identifier transfers: a retired-symbol line moves into the line of the same name that takes over its quantity.
        var transfers = new Dictionary<FundPortfolioStoredLine, (FundPortfolioStoredLine From, string Evidence)>(ReferenceEqualityComparer.Instance);
        var possible = new HashSet<FundPortfolioStoredLine>(ReferenceEqualityComparer.Instance);
        foreach (var exit in source.Lines.Where(IsFullTransferExit))
        {
            var exitGroup = groups.First(pair => pair.Value.Any(item => ReferenceEquals(item.Line, exit))).Key;
            var linked = groups[exitGroup].Select(item => item.Line)
                .Where(line => !ReferenceEquals(line, exit) && IsTransferEntryFor(line, exit)).ToArray();
            if (linked.Length == 1 && !transfers.ContainsKey(linked[0]))
            {
                transfers[linked[0]] = (exit, exit.TradingInstrumentId is null ? SavedMappingEvidence : SameInstrumentEvidence);
                continue;
            }

            var sameName = source.Lines.Where(line => !ReferenceEquals(line, exit) && IsTransferEntryFor(line, exit) &&
                                                      string.Equals(FundSecurityName.BaseName(line.NormalizedName),
                                                          FundSecurityName.BaseName(exit.NormalizedName), StringComparison.Ordinal))
                .ToArray();
            if (sameName.Length != 1) continue;
            if (FundSecurityNameRules.Clean(exit.NormalizedName).IsRetiredSymbol && !transfers.ContainsKey(sameName[0]))
            {
                var entryGroup = groups.First(pair => pair.Value.Any(item => ReferenceEquals(item.Line, sameName[0]))).Key;
                var moved = groups[exitGroup].First(item => ReferenceEquals(item.Line, exit));
                groups[exitGroup].Remove(moved);
                if (groups[exitGroup].Count == 0) groups.Remove(exitGroup);
                groups[entryGroup].Add(moved);
                transfers[sameName[0]] = (exit, RetiredSymbolEvidence);
            }
            else
            {
                // Same name and same quantity alone are not evidence: both stay as they are, marked.
                possible.Add(exit);
                possible.Add(sameName[0]);
            }
        }

        var transferredOut = new HashSet<FundPortfolioStoredLine>(transfers.Values.Select(value => value.From), ReferenceEqualityComparer.Instance);
        var holdings = groups
            .Select(group => ToHolding(group.Key, group.Value.Select(item => item.Line).ToArray(),
                group.Value.Select(item => item.InstrumentId).FirstOrDefault(id => id is not null),
                group.Value.Select(item => item.MappedSymbol).FirstOrDefault(symbol => symbol is not null),
                instruments, transfers, transferredOut, possible))
            .ToArray();
        foreach (var holding in holdings.Where(item => item.UnexplainedQuantity != 0m))
            dataQuality.Add(new(holding.Name, "QUANTITY_NOT_RECONCILED", holding.UnexplainedQuantity));

        // BUG-110 (OQ-369): commodity certificates are an asset class of their own, outside the equity counts,
        // concentration and movements; the card lists them apart.
        var commodities = holdings.Where(IsCommodity).Where(item => item.EndingQuantity > 0 || item.BeginningQuantity > 0)
            .OrderByDescending(item => item.EndingWeight ?? 0m).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        holdings = holdings.Where(item => !IsCommodity(item)).ToArray();
        var held = holdings.Where(item => item.EndingQuantity > 0)
            .OrderByDescending(item => item.EndingWeight ?? 0m).ThenByDescending(item => item.EndingValue ?? 0m)
            .ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        bool Is(FundPortfolioHolding item, FundPositionEndState state) => item.EndState == state.ToString();
        bool Is2(FundPortfolioHolding item, FundPositionChangeCause cause) => item.Cause == cause.ToString();
        bool NotTraded(FundPortfolioHolding item) => Is2(item, FundPositionChangeCause.CorporateAction) || Is2(item, FundPositionChangeCause.Transfer);
        var counts = new FundPortfolioChangeCounts(
            holdings.Count(item => Is(item, FundPositionEndState.NewEntry)),
            holdings.Count(item => Is(item, FundPositionEndState.FullExit)),
            holdings.Count(item => Is(item, FundPositionEndState.Increase) && !NotTraded(item)),
            holdings.Count(item => Is(item, FundPositionEndState.Decrease) && !NotTraded(item)),
            holdings.Count(item => Is(item, FundPositionEndState.Unchanged) && !NotTraded(item)),
            holdings.Count(item => Is2(item, FundPositionChangeCause.CorporateAction)),
            holdings.Count(item => Is(item, FundPositionEndState.ClosedWithinPeriod)),
            holdings.Count(item => Is2(item, FundPositionChangeCause.Transfer)),
            holdings.Count(item => Is2(item, FundPositionChangeCause.Unknown)));

        var closed = holdings.Where(item => Is(item, FundPositionEndState.ClosedWithinPeriod))
            .OrderByDescending(item => item.PurchaseAmount + item.SaleAmount).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        var instrumentLevel = new FundPortfolioConcentration(
            held.Count(item => IsEquitySection(item.Kind)), Math.Round(held.Take(TopHoldings).Sum(item => item.EndingWeight ?? 0m), 6));
        var issuers = held.GroupBy(item => item.IssuerKey ?? item.Key, StringComparer.Ordinal)
            .Select(group => (Weight: group.Sum(item => item.EndingWeight ?? 0m), Equity: group.Any(item => IsEquitySection(item.Kind))))
            .OrderByDescending(item => item.Weight).ToArray();
        var issuerLevel = new FundPortfolioConcentration(
            issuers.Count(item => item.Equity), Math.Round(issuers.Take(TopHoldings).Sum(item => item.Weight), 6));

        var earlier = months.Any(item => item.PeriodEndDate < source.PeriodEndDate);
        // Lines the admin marked «نماد بورسی ندارد» are not «without a symbol yet» (BUG-095).
        var noListedSymbol = source.Lines
            .Where(line => line.TradingInstrumentId is null && mappings.TryGetValue(line.NormalizedName, out var mapping) && mapping.NoListedSymbol)
            .Select(line => $"n:{line.NormalizedName}")
            .ToHashSet(StringComparer.Ordinal);
        return new FundPortfolioCard(
            fund.FundId,
            source.ReportId,
            fund.NameInReports,
            fund.Symbol,
            fund.OfficialName,
            source.PeriodEndDate,
            source.PeriodEndJalali,
            source.PeriodStartJalali,
            source.ImportedAtUtc,
            months.Select(item => new FundPortfolioCardMonth(item.PeriodEndDate, item.PeriodEndJalali)).ToArray(),
            source.TotalAssets,
            Mix(source),
            instrumentLevel.Count,
            instrumentLevel.TopTenWeight,
            source.Lines.Where(line => !IsBonus(line)).Sum(line => line.PurchaseCost ?? 0m),
            source.Lines.Sum(line => line.SaleProceeds ?? 0m),
            source.Lines.Count(IsBonus),
            counts,
            held.Where(item => Is(item, FundPositionEndState.NewEntry)).ToArray(),
            holdings.Where(item => Is(item, FundPositionEndState.FullExit))
                .OrderByDescending(item => item.SaleAmount).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray(),
            holdings.Where(item => item.PurchaseAmount > 0).OrderByDescending(item => item.PurchaseAmount).Take(LargestTrades).ToArray(),
            holdings.Where(item => item.SaleAmount > 0).OrderByDescending(item => item.SaleAmount).Take(LargestTrades).ToArray(),
            held,
            holdings.Count(item => !item.IsResolved && !noListedSymbol.Contains(item.Key)),
            new FundPortfolioPreviousMonthCheck(
                !earlier ? "none" : source.PreviousMonthMismatches == 0 ? "ok" : "mismatch",
                earlier ? source.PreviousMonthMismatches : 0),
            instrumentLevel,
            issuerLevel,
            new FundPortfolioClosedTrades(closed.Length, closed.Sum(item => item.PurchaseAmount), closed.Sum(item => item.SaleAmount), closed),
            dataQuality,
            transfers.Keys.Where(line => !IsBonus(line)).Sum(line => line.PurchaseCost ?? 0m),
            transferredOut.Sum(line => line.SaleProceeds ?? 0m),
            commodities,
            source.CompletenessIssueCodes ?? []);
    }

    private static bool IsCommodity(FundPortfolioHolding item) => item.Kind == nameof(FundEquitySecurityType.CommodityCertificate);

    private static FundPortfolioHolding ToHolding(
        string key,
        IReadOnlyList<FundPortfolioStoredLine> lines,
        Guid? instrumentId,
        string? mappedSymbol,
        IReadOnlyDictionary<Guid, FundInstrumentRef> instruments,
        IReadOnlyDictionary<FundPortfolioStoredLine, (FundPortfolioStoredLine From, string Evidence)> transfers,
        IReadOnlySet<FundPortfolioStoredLine> transferredOut,
        IReadOnlySet<FundPortfolioStoredLine> possible)
    {
        // The main line names the holding: not a retired symbol, not marked partly paid, else the largest.
        var main = lines.OrderBy(line => FundSecurityNameRules.Clean(line.NormalizedName).IsRetiredSymbol ? 1 : 0)
            .ThenBy(line => line.NormalizedName.Contains("تادیه", StringComparison.Ordinal) ? 1 : 0)
            .ThenByDescending(line => line.EndingQuantity + line.BeginningQuantity).First();
        var beginning = lines.Sum(line => line.BeginningQuantity);
        var ending = lines.Sum(line => line.EndingQuantity);
        var transferIn = lines.Where(transfers.ContainsKey).ToArray();
        var transferOut = lines.Where(transferredOut.Contains).ToArray();
        var traded = lines.Where(line => !transfers.ContainsKey(line) && !transferredOut.Contains(line)).ToArray();
        var movement = FundPositionMovement.Create(
            beginning,
            traded.Where(line => !IsBonus(line)).Sum(line => line.PurchasedQuantity),
            lines.Where(line => !transferredOut.Contains(line)).Sum(line => line.SoldQuantity),
            lines.Sum(line => line.CapitalIncreaseQuantity) + lines.Where(IsBonus).Sum(line => line.PurchasedQuantity),
            ending,
            transferIn.Where(line => !IsBonus(line)).Sum(line => line.PurchasedQuantity),
            transferOut.Sum(line => line.SoldQuantity));
        var instrument = instrumentId is { } id && instruments.TryGetValue(id, out var found) ? found : null;
        var transfer = transferIn.Length == 0
            ? null
            : new FundPortfolioTransfer(
                string.Join("، ", transferIn.Select(line => transfers[line].From.RawName)),
                transferIn.Sum(line => line.PurchasedQuantity),
                transferIn.Sum(line => line.PurchaseCost ?? 0m),
                transferOut.Sum(line => line.SaleProceeds ?? 0m),
                transfers[transferIn[0]].Evidence);
        return new FundPortfolioHolding(
            key,
            main.RawName,
            instrument?.Symbol ?? mappedSymbol,
            instrumentId is not null,
            main.Kind.ToString(),
            FundHoldingChange.Classify(beginning, ending).ToString(),
            beginning,
            ending,
            movement.TotalChangePercent,
            SumOrNull(lines.Select(line => line.EndingWeight)) is { } weight ? Math.Round(weight, 6) : null,
            SumOrNull(lines.Select(line => line.EndingValue)),
            traded.Where(line => !IsBonus(line)).Sum(line => line.PurchaseCost ?? 0m),
            lines.Where(line => !transferredOut.Contains(line)).Sum(line => line.SaleProceeds ?? 0m),
            lines.Any(IsBonus),
            movement.PurchasedQuantity,
            movement.SoldQuantity,
            movement.CorporateActionQuantity,
            movement.TradeChangePercent,
            movement.EndState.ToString(),
            movement.Cause.ToString(),
            movement.Events.Select(item => item.ToString()).ToArray(),
            movement.UnexplainedQuantity,
            FundIssuerKey.Of(instrument?.Isin, null, key),
            transfer,
            lines.Any(possible.Contains));
    }

    /// <summary>A line that hands over its whole position: held at the start, nothing bought, all of it sold.</summary>
    private static bool IsFullTransferExit(FundPortfolioStoredLine line) =>
        line.BeginningQuantity > 0 && line.EndingQuantity == 0 && line.PurchasedQuantity == 0 && line.CapitalIncreaseQuantity == 0 &&
        line.SoldQuantity == line.BeginningQuantity;

    /// <summary>A line that takes over exactly <paramref name="exit"/>'s quantity: not held at the start, nothing sold.</summary>
    private static bool IsTransferEntryFor(FundPortfolioStoredLine line, FundPortfolioStoredLine exit) =>
        line.BeginningQuantity == 0 && line.SoldQuantity == 0 && line.CapitalIncreaseQuantity == 0 &&
        line.PurchasedQuantity == exit.SoldQuantity && line.EndingQuantity == line.PurchasedQuantity && line.Kind == exit.Kind;

    private static FundPortfolioMix Mix(FundPortfolioCardSource source)
    {
        decimal Weight(params FundEquitySecurityType[] kinds) =>
            source.Lines.Where(line => kinds.Contains(line.Kind)).Sum(line => line.EndingWeight ?? 0m);

        var equity = Weight(FundEquitySecurityType.OrdinaryEquity, FundEquitySecurityType.PreemptiveRight, FundEquitySecurityType.Unresolved);
        var options = Weight(FundEquitySecurityType.Option);
        var fundUnits = Weight(FundEquitySecurityType.InvestmentFundUnit);
        var fixedIncome = Weight(FundEquitySecurityType.FixedIncomeSecurity);
        var commodities = Weight(FundEquitySecurityType.CommodityCertificate);
        var deposits = source.DepositWeights.Sum(weight => weight ?? 0m);
        var other = Math.Max(0m, 1m - equity - options - fundUnits - fixedIncome - commodities - deposits);
        return new FundPortfolioMix(
            Math.Round(equity, 6), Math.Round(options, 6), Math.Round(fundUnits, 6),
            Math.Round(fixedIncome, 6), Math.Round(deposits, 6), Math.Round(other, 6),
            source.Lines.Any(IsRights), Math.Round(commodities, 6));
    }

    private static bool IsRights(FundPortfolioStoredLine line) => line.Kind == FundEquitySecurityType.PreemptiveRight;

    private static bool IsBonus(FundPortfolioStoredLine line) =>
        FundHoldingChange.IsBonusShares(line.PurchasedQuantity, line.PurchaseCost ?? 0m);

    private static bool IsEquitySection(string kind) =>
        kind != nameof(FundEquitySecurityType.InvestmentFundUnit) && kind != nameof(FundEquitySecurityType.FixedIncomeSecurity) &&
        kind != nameof(FundEquitySecurityType.CommodityCertificate);

    private static decimal? SumOrNull(IEnumerable<decimal?> values)
    {
        decimal? total = null;
        foreach (var value in values)
            if (value is { } amount) total = (total ?? 0m) + amount;
        return total;
    }
}
