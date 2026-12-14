using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>A stored line name without an instrument: its kind and how many stored rows carry it.</summary>
public sealed record FundBackfillName(string NormalizedName, FundEquitySecurityType? Kind, int Lines, int SnapshotRows);

/// <summary>One name the apply step writes: its instrument, and the mapping to save when <c>SaveMapping</c>.</summary>
public sealed record FundBackfillWrite(string NormalizedName, Guid TradingInstrumentId, string Symbol, string? LinkedName, bool SaveMapping);

/// <summary>Rows the apply step changed for one name.</summary>
public sealed record FundBackfillWritten(int Lines, int SnapshotRows);

public sealed record FundBackfillApplyOutcome(IReadOnlyDictionary<string, FundBackfillWritten> Written, int StatusFixedRows);

/// <summary>Thrown by the store when another apply holds the backfill lock.</summary>
public sealed class FundSymbolBackfillBusyException(string message) : Exception(message);

/// <summary>Change unresolved-backfill: persistence of the backfill of stored fund lines (FinancialProviderDbContext).</summary>
public interface IFundSymbolBackfillStore
{
    /// <summary>
    /// Distinct names of monthly-import lines with no instrument (either line table), or snapshots marked Unresolved,
    /// with their kind and row counts.
    /// </summary>
    Task<IReadOnlyList<FundBackfillName>> GetUnresolvedNamesAsync(CancellationToken cancellationToken);

    /// <summary>The names of approved security-name mappings that carry no instrument (linked names, «نماد بورسی ندارد»).</summary>
    Task<IReadOnlyList<string>> GetMappingNamesWithoutInstrumentAsync(CancellationToken cancellationToken);

    /// <summary>
    /// In one transaction under an advisory lock: sets the instrument on rows of each name whose instrument is null (both
    /// line tables, every report and month), marks snapshots with an instrument Resolved, saves the mappings (a mapping that
    /// already has an instrument is kept), and writes one audit row. Throws <see cref="FundSymbolBackfillBusyException"/>
    /// when another apply runs.
    /// </summary>
    Task<FundBackfillApplyOutcome> ApplyAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        string actorId,
        string correlationId,
        string auditSummary,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken);

    /// <summary>
    /// Change manual-choices: the same transaction, lock and row writes as <see cref="ApplyAsync"/> for the admin's own
    /// choices: each write's mapping is saved with the admin as resolver, and each of <paramref name="noListedSymbolNames"/>
    /// is saved as «نماد بورسی ندارد». A mapping that already has an instrument or «نماد بورسی ندارد» is kept.
    /// </summary>
    Task<FundBackfillApplyOutcome> ApplyChoicesAsync(
        IReadOnlyList<FundBackfillWrite> writes,
        IReadOnlyList<string> noListedSymbolNames,
        string actorId,
        string correlationId,
        string auditSummary,
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken);
}

public sealed record FundBackfillMatched(string Name, string Rule, string Symbol, Guid TradingInstrumentId, int Lines, int SnapshotRows);

/// <summary>
/// A stored name left to the admin: why, the candidate symbols, one «symbol · name · ISIN» line per catalog candidate, and
/// those catalog rows so the admin can pick one (change manual-choices).
/// </summary>
public sealed record FundBackfillReview(
    string Name,
    string Reason,
    IReadOnlyList<string> Candidates,
    int Lines,
    IReadOnlyList<string>? CandidateDetails = null,
    IReadOnlyList<FundInstrumentRef>? CandidateInstruments = null);

public sealed record FundSymbolBackfillReport(
    bool Applied,
    DateTimeOffset RanAtUtc,
    IReadOnlyDictionary<string, int> RuleCounts,
    int SkippedNoListedSymbol,
    int StatusFixedRows,
    IReadOnlyList<FundBackfillMatched> Matched,
    IReadOnlyList<FundBackfillReview> NeedsReview,
    IReadOnlyList<string>? Excluded = null);

public sealed record FundSymbolBackfillResult(FundSymbolBackfillReport? Report, bool Busy, string? Message = null);

public interface IBackfillFundSecuritySymbolsUseCase
{
    /// <summary>
    /// <paramref name="excludedNames"/>: names the admin unticked on the dry run (normalized as the report gives them); they
    /// are neither written nor saved as mappings.
    /// </summary>
    Task<FundSymbolBackfillResult> ExecuteAsync(
        bool apply,
        IReadOnlyCollection<string> excludedNames,
        string actorId,
        string correlationId,
        CancellationToken cancellationToken);
}

/// <summary>
/// Change unresolved-backfill (Gate B 2026-12-05): matches the stored lines that still have no instrument with the import's
/// rules, after the admin's saved mapping (rule 0) and, for a linked name, the instrument of the name it links to (Q2).
/// A dry run reads only. Apply writes only null instruments, so running it again changes nothing.
/// </summary>
public sealed class BackfillFundSecuritySymbolsUseCase(
    IFundSymbolBackfillStore backfillStore,
    IFundPortfolioImportStore importStore,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IBackfillFundSecuritySymbolsUseCase
{
    public const string ActorId = "backfill";

    public async Task<FundSymbolBackfillResult> ExecuteAsync(
        bool apply,
        IReadOnlyCollection<string> excludedNames,
        string actorId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var excluded = excludedNames.Select(FundSecurityName.Normalize).Where(name => name.Length > 0).ToHashSet(StringComparer.Ordinal);
        var stored = await backfillStore.GetUnresolvedNamesAsync(cancellationToken);
        var work = stored.ToDictionary(item => item.NormalizedName, StringComparer.Ordinal);
        foreach (var name in await backfillStore.GetMappingNamesWithoutInstrumentAsync(cancellationToken))
            work.TryAdd(name, new FundBackfillName(name, null, 0, 0));

        var names = work.Keys.Where(name => name.Length > 0).ToArray();
        var mappings = await importStore.GetMappingsAsync(names, cancellationToken);
        var linkedNames = mappings.Values.Where(mapping => mapping.TradingInstrumentId is null && mapping.LinkedName is { Length: > 0 })
            .Select(mapping => mapping.LinkedName!).Distinct(StringComparer.Ordinal).ToArray();
        var linkedMappings = linkedNames.Length == 0
            ? new Dictionary<string, FundSecurityMapping>(StringComparer.Ordinal)
            : await importStore.GetMappingsAsync(linkedNames, cancellationToken);
        var resolver = await catalog.GetResolverAsync(await importStore.GetFundsAsync(cancellationToken), cancellationToken);

        var decisions = new List<(FundBackfillName Item, FundSecurityRule Rule, FundBackfillWrite Write)>();
        var review = new List<FundBackfillReview>();
        var unmatchedRights = new List<(FundBackfillName Item, FundSecurityResolution Result)>();
        var skipped = 0;
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            var item = work[name];
            mappings.TryGetValue(name, out var mapping);
            // Feature 206 (OQ-531): a name whose mapping an admin took off stays without an instrument, like «نماد بورسی ندارد».
            if (mapping is { NoListedSymbol: true } or { Unmapped: true }) { skipped++; continue; }

            if (mapping?.TradingInstrumentId is { } savedId)
            {
                // A rights line saved to a symbol that is not a rights symbol points at the share (2026-12-05,
                // «آریا دانا (تقدم)» → ولانا): left to the admin instead of being spread to every month.
                if (IsRightsName(name, item.Kind) && !FundSecurityResolver.IsRightsSymbol(mapping.Symbol ?? string.Empty))
                {
                    review.Add(new FundBackfillReview(name, FundSecurityReviewReasons.MappingPointsToShare,
                        string.IsNullOrEmpty(mapping.Symbol) ? [] : [mapping.Symbol], item.Lines));
                    continue;
                }

                decisions.Add((item, FundSecurityRule.SavedMapping, new FundBackfillWrite(name, savedId, mapping.Symbol ?? string.Empty, null, SaveMapping: false)));
                continue;
            }

            if (mapping?.LinkedName is { Length: > 0 } linked)
            {
                if (linkedMappings.TryGetValue(linked, out var linkedMapping) && linkedMapping.TradingInstrumentId is { } linkedId)
                {
                    decisions.Add((item, FundSecurityRule.LinkedName, new FundBackfillWrite(name, linkedId, linkedMapping.Symbol ?? string.Empty, linked, SaveMapping: true)));
                    continue;
                }

                var linkedResult = resolver.Resolve(linked, item.Kind);
                if (linkedResult.Instrument is { } linkedInstrument)
                    decisions.Add((item, FundSecurityRule.LinkedName,
                        new FundBackfillWrite(name, linkedInstrument.TradingInstrumentId, linkedInstrument.Symbol, linked, SaveMapping: true)));
                else
                    review.Add(new FundBackfillReview(name, linkedResult.Reason ?? FundSecurityReviewReasons.NoCandidate, linkedResult.Candidates, item.Lines, linkedResult.Details, linkedResult.Instruments));
                continue;
            }

            var result = resolver.Resolve(name, item.Kind);
            if (result.Instrument is { } matched)
                decisions.Add((item, result.Rule, new FundBackfillWrite(name, matched.TradingInstrumentId, matched.Symbol, null, SaveMapping: true)));
            else if (IsRightsName(name, item.Kind))
                unmatchedRights.Add((item, result));
            else
                review.Add(new FundBackfillReview(name, result.Reason ?? FundSecurityReviewReasons.NoCandidate, result.Candidates, item.Lines, result.Details, result.Instruments));
        }

        var byShareMapping = await FundRightsByShareMapping.ResolveAsync(
            unmatchedRights.Select(pending => pending.Item.NormalizedName).ToArray(), importStore, resolver, cancellationToken);
        foreach (var (item, result) in unmatchedRights)
        {
            if (byShareMapping.TryGetValue(item.NormalizedName, out var rights) && rights.Instrument is { } instrument)
                decisions.Add((item, FundSecurityRule.Rights, new FundBackfillWrite(item.NormalizedName, instrument.TradingInstrumentId, instrument.Symbol, null, SaveMapping: true)));
            else
                review.Add(new FundBackfillReview(item.NormalizedName, result.Reason ?? FundSecurityReviewReasons.NoCandidate, result.Candidates, item.Lines, result.Details, result.Instruments));
        }

        var excludedFound = decisions.Where(decision => excluded.Contains(decision.Write.NormalizedName))
            .Select(decision => decision.Write.NormalizedName).ToArray();
        decisions.RemoveAll(decision => excluded.Contains(decision.Write.NormalizedName));

        var ruleCounts = decisions.GroupBy(decision => FundSecurityRuleLabels.Of(decision.Rule), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        ruleCounts[FundSecurityRuleLabels.Of(FundSecurityRule.NeedsReview)] = review.Count;

        IReadOnlyDictionary<string, FundBackfillWritten>? written = null;
        var statusFixed = 0;
        if (apply)
        {
            var summary = string.Join("; ", ruleCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")) +
                          $"; skipped-no-listed-symbol={skipped}; excluded={excludedFound.Length}";
            try
            {
                var outcome = await backfillStore.ApplyAsync(decisions.Select(decision => decision.Write).ToArray(), actorId, correlationId, summary, now, cancellationToken);
                written = outcome.Written;
                statusFixed = outcome.StatusFixedRows;
            }
            catch (FundSymbolBackfillBusyException exception)
            {
                return new(null, true, exception.Message);
            }

            notifier.FundsChanged();
        }

        var matchedRows = decisions.Select(decision =>
        {
            var counts = written is null
                ? new FundBackfillWritten(decision.Item.Lines, decision.Item.SnapshotRows)
                : written.GetValueOrDefault(decision.Write.NormalizedName) ?? new FundBackfillWritten(0, 0);
            return new FundBackfillMatched(decision.Write.NormalizedName, FundSecurityRuleLabels.Of(decision.Rule), decision.Write.Symbol,
                decision.Write.TradingInstrumentId, counts.Lines, counts.SnapshotRows);
        }).ToArray();

        return new(new FundSymbolBackfillReport(apply, now, ruleCounts, skipped, statusFixed, matchedRows,
            review.OrderByDescending(item => item.Lines).ThenBy(item => item.Name, StringComparer.Ordinal).ToArray(), excludedFound), false);
    }

    private static bool IsRightsName(string name, FundEquitySecurityType? kind) => FundSecurityResolver.IsRightsName(name, kind);
}
