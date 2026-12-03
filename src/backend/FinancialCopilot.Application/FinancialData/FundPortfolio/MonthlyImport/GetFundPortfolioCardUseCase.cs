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
/// Feature 179: the one computation of the card from the stored lines of a report (requirements 18–19).
/// Lines of one instrument, and partly paid lines linked to their main name (OQ-310), are added together before
/// their change is classified. Bonus shares (zero-cost purchases) are left out of the month's purchases.
/// </summary>
public static class FundPortfolioCardBuilder
{
    public const int TopHoldings = 10;
    public const int LargestTrades = 5;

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
            if (mapping.NoListedSymbol) return ($"n:{line.NormalizedName}", null, null);
            var main = FundSecurityName.Normalize(mapping.LinkedName);
            if (byName.TryGetValue(main, out var mainLine) && mainLine.TradingInstrumentId is { } mainId)
                return ($"i:{mainId:N}", mainId, null);
            if (mappings.TryGetValue(main, out var mainMapping) && mainMapping.TradingInstrumentId is { } mainMapped)
                return ($"i:{mainMapped:N}", mainMapped, mainMapping.Symbol);
            return ($"n:{main}", null, null);
        }

        var holdings = source.Lines
            .Select(line => (Line: line, Key: KeyOf(line)))
            .GroupBy(item => item.Key.Key, StringComparer.Ordinal)
            .Select(group => ToHolding(group.Key, group.Select(item => item.Line).ToArray(), group.First().Key.InstrumentId,
                group.Select(item => item.Key.MappedSymbol).FirstOrDefault(symbol => symbol is not null), instruments))
            .ToArray();

        var held = holdings.Where(item => item.EndingQuantity > 0)
            .OrderByDescending(item => item.EndingWeight ?? 0m).ThenByDescending(item => item.EndingValue ?? 0m)
            .ThenBy(item => item.Name, StringComparer.Ordinal).ToArray();
        var counts = new FundPortfolioChangeCounts(
            holdings.Count(item => item.Change == nameof(FundHoldingChangeKind.NewEntry)),
            holdings.Count(item => item.Change == nameof(FundHoldingChangeKind.FullExit)),
            holdings.Count(item => item.Change == nameof(FundHoldingChangeKind.Increase)),
            holdings.Count(item => item.Change == nameof(FundHoldingChangeKind.Decrease)),
            holdings.Count(item => item.Change == nameof(FundHoldingChangeKind.Unchanged)));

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
            held.Count(item => IsEquitySection(item.Kind)),
            Math.Round(held.Take(TopHoldings).Sum(item => item.EndingWeight ?? 0m), 6),
            source.Lines.Where(line => !IsBonus(line)).Sum(line => line.PurchaseCost ?? 0m),
            source.Lines.Sum(line => line.SaleProceeds ?? 0m),
            source.Lines.Count(IsBonus),
            counts,
            held.Where(item => item.Change == nameof(FundHoldingChangeKind.NewEntry)).ToArray(),
            holdings.Where(item => item.Change == nameof(FundHoldingChangeKind.FullExit))
                .OrderByDescending(item => item.SaleAmount).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray(),
            holdings.Where(item => item.PurchaseAmount > 0).OrderByDescending(item => item.PurchaseAmount).Take(LargestTrades).ToArray(),
            holdings.Where(item => item.SaleAmount > 0).OrderByDescending(item => item.SaleAmount).Take(LargestTrades).ToArray(),
            held,
            holdings.Count(item => !item.IsResolved && !noListedSymbol.Contains(item.Key)),
            new FundPortfolioPreviousMonthCheck(
                !earlier ? "none" : source.PreviousMonthMismatches == 0 ? "ok" : "mismatch",
                earlier ? source.PreviousMonthMismatches : 0));
    }

    private static FundPortfolioHolding ToHolding(
        string key,
        IReadOnlyList<FundPortfolioStoredLine> lines,
        Guid? instrumentId,
        string? mappedSymbol,
        IReadOnlyDictionary<Guid, FundInstrumentRef> instruments)
    {
        // The main line names the holding: the one not marked partly paid, else the largest.
        var main = lines.OrderBy(line => line.NormalizedName.Contains("تادیه", StringComparison.Ordinal) ? 1 : 0)
            .ThenByDescending(line => line.EndingQuantity + line.BeginningQuantity).First();
        var beginning = lines.Sum(line => line.BeginningQuantity);
        var ending = lines.Sum(line => line.EndingQuantity);
        var symbol = instrumentId is { } id && instruments.TryGetValue(id, out var instrument) ? instrument.Symbol : mappedSymbol;
        return new FundPortfolioHolding(
            key,
            main.RawName,
            symbol,
            instrumentId is not null,
            main.Kind.ToString(),
            FundHoldingChange.Classify(beginning, ending).ToString(),
            beginning,
            ending,
            FundHoldingChange.QuantityChangePercent(beginning, ending),
            SumOrNull(lines.Select(line => line.EndingWeight)) is { } weight ? Math.Round(weight, 6) : null,
            SumOrNull(lines.Select(line => line.EndingValue)),
            lines.Where(line => !IsBonus(line)).Sum(line => line.PurchaseCost ?? 0m),
            lines.Sum(line => line.SaleProceeds ?? 0m),
            lines.Any(IsBonus));
    }

    private static FundPortfolioMix Mix(FundPortfolioCardSource source)
    {
        decimal Weight(params FundEquitySecurityType[] kinds) =>
            source.Lines.Where(line => kinds.Contains(line.Kind)).Sum(line => line.EndingWeight ?? 0m);

        var equity = Weight(FundEquitySecurityType.OrdinaryEquity, FundEquitySecurityType.PreemptiveRight, FundEquitySecurityType.Unresolved);
        var options = Weight(FundEquitySecurityType.Option);
        var fundUnits = Weight(FundEquitySecurityType.InvestmentFundUnit);
        var fixedIncome = Weight(FundEquitySecurityType.FixedIncomeSecurity);
        var deposits = source.DepositWeights.Sum(weight => weight ?? 0m);
        var other = Math.Max(0m, 1m - equity - options - fundUnits - fixedIncome - deposits);
        return new FundPortfolioMix(
            Math.Round(equity, 6), Math.Round(options, 6), Math.Round(fundUnits, 6),
            Math.Round(fixedIncome, 6), Math.Round(deposits, 6), Math.Round(other, 6));
    }

    private static bool IsBonus(FundPortfolioStoredLine line) =>
        FundHoldingChange.IsBonusShares(line.PurchasedQuantity, line.PurchaseCost ?? 0m);

    private static bool IsEquitySection(string kind) =>
        kind != nameof(FundEquitySecurityType.InvestmentFundUnit) && kind != nameof(FundEquitySecurityType.FixedIncomeSecurity);

    private static decimal? SumOrNull(IEnumerable<decimal?> values)
    {
        decimal? total = null;
        foreach (var value in values)
            if (value is { } amount) total = (total ?? 0m) + amount;
        return total;
    }
}
