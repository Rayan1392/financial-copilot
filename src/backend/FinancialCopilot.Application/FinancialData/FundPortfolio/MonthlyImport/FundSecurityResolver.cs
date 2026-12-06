using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>The rule that decided a name (change unresolved-backfill). Labels are the report's.</summary>
public enum FundSecurityRule
{
    SavedMapping,
    LinkedName,
    ParenthesizedSymbol,
    ExactName,
    FundUnit,
    BondNumbers,
    Rights,
    NeedsReview
}

public static class FundSecurityRuleLabels
{
    public static string Of(FundSecurityRule rule) => rule switch
    {
        FundSecurityRule.SavedMapping => "saved-mapping",
        FundSecurityRule.LinkedName => "linked-name",
        FundSecurityRule.ParenthesizedSymbol => "parenthesized-symbol",
        FundSecurityRule.ExactName => "exact-name",
        FundSecurityRule.FundUnit => "fund-unit",
        FundSecurityRule.BondNumbers => "bond-numbers",
        FundSecurityRule.Rights => "rights",
        _ => "needs-review"
    };
}

/// <summary>Why a name was left to the admin.</summary>
public static class FundSecurityReviewReasons
{
    public const string NoCandidate = "no-candidate";
    public const string SeveralCandidates = "several-candidates";
    public const string FundWithoutInstrument = "fund-without-instrument";
    public const string NoNumber = "no-number";
    public const string RightsRowMissing = "rights-row-missing";
    public const string RetiredSymbol = "retired-symbol";
    public const string MappingPointsToShare = "mapping-points-to-share";
    /// <summary>BUG-114 / OQ-396 (a): a «ممتاز» fund unit is not the traded unit and is left to the admin.</summary>
    public const string PreferredUnit = "preferred-unit";
}

/// <summary>The decision for one name: the instrument when exactly one security fits, else the reason and candidates.</summary>
public sealed record FundSecurityResolution(
    string Name,
    FundSecurityRule Rule,
    FundInstrumentRef? Instrument,
    IReadOnlyList<string> Candidates,
    string? Reason,
    IReadOnlyList<FundInstrumentRef>? CandidateInstruments = null)
{
    public bool IsMatched => Instrument is not null;

    /// <summary>The catalog rows behind the candidates, when the candidates came from the catalog (the admin may pick one).</summary>
    public IReadOnlyList<FundInstrumentRef> Instruments => CandidateInstruments ?? [];

    /// <summary>One line per candidate («symbol · name · ISIN»), so the admin sees why there is more than one.</summary>
    public IReadOnlyList<string> Details => Instruments.Select(DetailOf).ToArray();

    public static string DetailOf(FundInstrumentRef candidate) =>
        string.Join(" · ", new[] { candidate.Symbol, candidate.Name, candidate.Isin }.Where(part => !string.IsNullOrWhiteSpace(part)));

    public static FundSecurityResolution Review(string name, string reason, IEnumerable<string>? candidates = null, IEnumerable<FundInstrumentRef>? instruments = null) =>
        new(name, FundSecurityRule.NeedsReview, null, (candidates ?? []).Distinct(StringComparer.Ordinal).Take(5).ToArray(), reason,
            (instruments ?? []).DistinctBy(instrument => instrument.TradingInstrumentId).Take(5).ToArray());
}

/// <summary>
/// Change unresolved-backfill (Gate A 2026-12-05): decides one normalized security name for the live import and for the
/// backfill of stored lines, so the two never disagree. The name is cleaned first (<see cref="FundSecurityNameRules.Clean"/>),
/// then only the rules of its kind run, in order. The first rule with any candidate decides; it matches only when the
/// candidates are one security, and a name it leaves is never handed to a looser rule:
/// <list type="bullet">
/// <item>rights («ح.» or a rights line): the rights row by its own name or a parenthesized «…ح» symbol, else the share by
/// rules b/c and the row whose symbol is the share's symbol + «ح» (rule f). The name rule never matches the share itself;</item>
/// <item>bonds (a bond kind word): rule b, an exact unique name, else every number of the name in one bond's name or symbol (rule e);</item>
/// <item>other names: rule b (parenthesized symbol), rule c (<see cref="FundSecurityMatchIndex.ByName"/>), and for fund
/// units rule d: a registered fund by <see cref="FundUnitName"/> core (BUG-114), else exactly one catalog fund unit by core,
/// else a registered fund by name, alias or symbol word, else a catalog fund unit whose symbol is a word (Q1). A «ممتاز»
/// unit is never matched (OQ-396 a).</item>
/// </list>
/// </summary>
public sealed class FundSecurityResolver(FundSecurityMatchIndex index, IReadOnlyList<FundIdentity> funds)
{
    private const string RightsSuffix = "ح";

    public FundSecurityResolution Resolve(string normalizedName, FundEquitySecurityType? kind = null)
    {
        var name = FundSecurityName.Normalize(normalizedName);
        var clean = FundSecurityNameRules.Clean(name);
        if (clean.Name.Length == 0) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
        // «(نماد قدیمی حذف شده)»: the old company's symbol is gone; a name match would point at another security.
        if (clean.IsRetiredSymbol) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.RetiredSymbol);

        var isFundUnit = FundSecurityNameRules.LooksLikeFundUnit(name) || kind == FundEquitySecurityType.InvestmentFundUnit;
        if (isFundUnit && FundUnitName.IsPreferredUnit(name)) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.PreferredUnit);

        if (clean.IsRights || kind == FundEquitySecurityType.PreemptiveRight) return ResolveRights(name, clean.Name);

        var bySymbol = index.ByParenthesizedSymbol(clean.Name);
        if (bySymbol.Found) return From(name, FundSecurityRule.ParenthesizedSymbol, bySymbol);

        var bondKinds = FundSecurityNameRules.BondKinds(clean.Name);
        if (bondKinds.Count > 0) return ResolveBond(name, clean.Name, bondKinds);

        var byName = index.ByName(clean.Name);
        if (byName.Found) return From(name, FundSecurityRule.ExactName, byName);

        if (isFundUnit) return ResolveFundUnit(name, clean.Name);

        return FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
    }

    private FundSecurityResolution ResolveRights(string name, string cleanName)
    {
        // The rights row itself: its instrument name is «ح . <company>», or the report puts its «…ح» symbol in parentheses.
        if (index.ByName(name) is { Instrument: { } own } && IsRightsSymbol(own.Symbol))
            return new(name, FundSecurityRule.ExactName, own, [own.Symbol], null);

        FundInstrumentRef share;
        var bySymbol = index.ByParenthesizedSymbol(cleanName);
        if (bySymbol.Found)
        {
            if (bySymbol.Instrument is not { } found)
                return FundSecurityResolution.Review(name, FundSecurityReviewReasons.SeveralCandidates, Symbols(bySymbol), bySymbol.Candidates);
            if (IsRightsSymbol(found.Symbol)) return new(name, FundSecurityRule.ParenthesizedSymbol, found, [found.Symbol], null);
            share = found;
        }
        else
        {
            var byName = index.ByName(cleanName);
            if (!byName.Found) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
            if (byName.Instrument is not { } found)
                return FundSecurityResolution.Review(name, FundSecurityReviewReasons.SeveralCandidates, Symbols(byName), byName.Candidates);
            share = found;
        }

        return RightsOfShare(name, share);
    }

    /// <summary>
    /// Rule f on a share already known, e.g. from the saved mapping of the rights name's base name («آریا دانا (تقدم)» and
    /// «آریا دانا» → ولانا gives ولاناح). A share that is itself a rights symbol gives nothing.
    /// </summary>
    public FundSecurityResolution RightsOfShare(string normalizedName, FundInstrumentRef share)
    {
        ArgumentNullException.ThrowIfNull(share);
        var name = FundSecurityName.Normalize(normalizedName);
        if (string.IsNullOrWhiteSpace(share.Symbol) || IsRightsSymbol(share.Symbol))
            return FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
        var rightsSymbol = FundSecurityName.Normalize(share.Symbol) + RightsSuffix;
        var rights = index.BySymbol(rightsSymbol);
        if (!rights.Found) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.RightsRowMissing, [rightsSymbol]);
        return From(name, FundSecurityRule.Rights, rights);
    }

    /// <summary>Whether the name is a rights line: a «ح.»/«(تقدم)» name or a line the report types as a rights line.</summary>
    public static bool IsRightsName(string normalizedName, FundEquitySecurityType? kind) =>
        kind == FundEquitySecurityType.PreemptiveRight || FundSecurityNameRules.Clean(normalizedName).IsRights;

    private FundSecurityResolution ResolveBond(string name, string cleanName, IReadOnlyList<string> kinds)
    {
        // A name equal to exactly one catalog name is as strong as the numbers; anything looser goes by the numbers.
        if (index.ByName(cleanName) is { Instrument: { } exact }) return new(name, FundSecurityRule.ExactName, exact, [exact.Symbol], null);

        var numbers = FundSecurityNameRules.Numbers(cleanName);
        if (numbers.Count == 0) return FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoNumber);
        var byNumbers = index.ByBondNumbers(kinds, numbers);
        return byNumbers.Found
            ? From(name, FundSecurityRule.BondNumbers, byNumbers)
            : FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
    }

    private FundSecurityResolution ResolveFundUnit(string name, string cleanName)
    {
        var keys = new[] { cleanName, FundSecurityNameRules.WithoutFundWord(cleanName) }
            .Select(FundSecurityName.CompactKey).Where(key => key.Length > 0).ToHashSet(StringComparer.Ordinal);
        var words = FundSecurityNameRules.Words(cleanName).Where(word => word != "صندوق").ToHashSet(StringComparer.Ordinal);

        // BUG-114: first the core of the name («اهرمی کاریزما -عادی» = «س.اهرمی کاریزما-واحد عادی»), against registered funds,
        // then against the catalog's own fund-unit names; only then the looser rules below.
        var core = FundUnitName.CoreKey(cleanName);
        bool CoreFits(string? value) => core.Length > 0 && !string.IsNullOrWhiteSpace(value) && FundUnitName.CoreKey(value) == core;
        var byCore = funds
            .Where(fund => CoreFits(fund.NameInReports) || CoreFits(fund.OfficialName) || fund.Aliases.Any(CoreFits))
            .DistinctBy(fund => fund.FundId)
            .ToArray();
        if (byCore.Length > 0) return FromFunds(name, byCore);

        var unitByCore = index.FundUnitByCore(core);
        if (unitByCore.Found) return From(name, FundSecurityRule.FundUnit, unitByCore);

        bool NameFits(string? value) => !string.IsNullOrWhiteSpace(value) && keys.Contains(FundSecurityName.CompactKey(value));
        var matched = funds
            .Where(fund => NameFits(fund.NameInReports) || NameFits(fund.OfficialName) || fund.Aliases.Any(NameFits) ||
                           (!string.IsNullOrWhiteSpace(fund.Symbol) && words.Contains(FundSecurityName.Normalize(fund.Symbol))))
            .DistinctBy(fund => fund.FundId)
            .ToArray();
        if (matched.Length > 0) return FromFunds(name, matched);

        var unit = index.FundUnitBySymbolWord(words);
        return unit.Found
            ? From(name, FundSecurityRule.FundUnit, unit)
            : FundSecurityResolution.Review(name, FundSecurityReviewReasons.NoCandidate);
    }

    private FundSecurityResolution FromFunds(string name, IReadOnlyList<FundIdentity> matched)
    {
        if (matched.Count > 1)
            return FundSecurityResolution.Review(name, FundSecurityReviewReasons.SeveralCandidates, matched.Select(fund => fund.Symbol ?? fund.NameInReports));
        var fund = matched[0];
        if (fund.TradingInstrumentId is not { } id)
            return FundSecurityResolution.Review(name, FundSecurityReviewReasons.FundWithoutInstrument, [fund.Symbol ?? fund.NameInReports]);
        var instrument = index.Instrument(id) ?? new FundInstrumentRef(id, fund.Symbol ?? string.Empty, fund.NameInReports, string.Empty);
        return new(name, FundSecurityRule.FundUnit, instrument, [instrument.Symbol], null);
    }

    private static FundSecurityResolution From(string name, FundSecurityRule rule, FundIndexMatch match) =>
        match.Instrument is { } instrument
            ? new(name, rule, instrument, [instrument.Symbol], null)
            : FundSecurityResolution.Review(name, FundSecurityReviewReasons.SeveralCandidates, Symbols(match), match.Candidates);

    private static IEnumerable<string> Symbols(FundIndexMatch match) => match.Candidates.Select(candidate => candidate.Symbol);

    /// <summary>A rights symbol: the share symbol followed by «ح».</summary>
    public static bool IsRightsSymbol(string symbol)
    {
        var normalized = FundSecurityName.Normalize(symbol);
        return normalized.Length > 1 && normalized.EndsWith(RightsSuffix, StringComparison.Ordinal);
    }
}
