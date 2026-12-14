using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

// Feature 206: «نگاشت صندوق‌ها» — one list of funds and one list of the security names inside fund portfolios, each with
// its symbol mapping; an admin changes or takes a mapping off and the stored lines follow.

public enum FundMappingStatus
{
    /// <summary>Linked to an instrument whose name agrees with the fund's.</summary>
    Mapped,

    /// <summary>Linked, but the fund name and the instrument name share no core word (a hint, like IME «Conflict»).</summary>
    NameDiffers,

    /// <summary>No instrument (change «unlisted-funds»).</summary>
    Unlisted
}

/// <summary>Where a portfolio name's current symbol comes from.</summary>
public enum FundSecuritySource
{
    /// <summary>No saved decision; the matching rules gave the lines an instrument.</summary>
    Automatic,

    /// <summary>Saved by an admin (import choice, «انتخاب دستی», this page).</summary>
    Manual,

    /// <summary>Saved by «تطبیق اقلام بی‌نماد» (actor <see cref="BackfillFundSecuritySymbolsUseCase.ActorId"/>).</summary>
    Backfill,

    /// <summary>«نماد بورسی ندارد».</summary>
    NoListedSymbol,

    /// <summary>An admin took the mapping off (OQ-531).</summary>
    Unmapped,

    /// <summary>No decision and no instrument: still «بی‌نماد».</summary>
    None
}

public enum FundSecurityDecisionKind
{
    Instrument,
    Unmapped,
    NoListedSymbol,

    /// <summary>Delete the saved decision; the matching rules decide again.</summary>
    Automatic
}

public static class FundMappingRules
{
    /// <summary>The fund's mapping state; names agree when the fund-unit cores of the fund and the instrument share a word.</summary>
    public static FundMappingStatus StatusOf(FundIdentity fund, string? instrumentName)
    {
        if (fund.TradingInstrumentId is null) return FundMappingStatus.Unlisted;
        if (string.IsNullOrWhiteSpace(instrumentName)) return FundMappingStatus.Mapped;
        var instrument = FundUnitName.Core(instrumentName);
        if (instrument.Count == 0) return FundMappingStatus.Mapped;
        var names = new[] { fund.NameInReports, fund.OfficialName }.Where(name => !string.IsNullOrWhiteSpace(name));
        return names.Any(name => FundUnitName.Core(name).Overlaps(instrument)) ? FundMappingStatus.Mapped : FundMappingStatus.NameDiffers;
    }

    /// <summary>
    /// Unlinking a fund (FR-3): no instrument and no symbol; the old symbol stays as the Codal symbol when that is empty,
    /// else as an alias, so Codal letters and chat by name still find the fund.
    /// </summary>
    public static FundIdentity Unlink(FundIdentity fund)
    {
        var symbol = fund.Symbol?.Trim();
        var codal = string.IsNullOrWhiteSpace(fund.CodalSymbol) ? symbol : fund.CodalSymbol;
        var aliases = fund.Aliases.ToList();
        if (!string.IsNullOrEmpty(symbol) && !string.Equals(codal, symbol, StringComparison.Ordinal) &&
            !aliases.Any(alias => string.Equals(FundSecurityName.Normalize(alias), FundSecurityName.Normalize(symbol), StringComparison.Ordinal)))
            aliases.Add(symbol);
        return fund with { Symbol = null, TradingInstrumentId = null, CodalSymbol = codal, Aliases = aliases };
    }

    /// <summary>The source of a name's symbol from its saved decision (own or inherited) and whether its lines carry an instrument.</summary>
    public static FundSecuritySource SourceOf(FundSecurityMapping? decision, string? decidedBy, bool hasInstrument)
    {
        if (decision is null) return hasInstrument ? FundSecuritySource.Automatic : FundSecuritySource.None;
        if (decision.Unmapped) return FundSecuritySource.Unmapped;
        if (decision.NoListedSymbol) return FundSecuritySource.NoListedSymbol;
        return string.Equals(decidedBy, BackfillFundSecuritySymbolsUseCase.ActorId, StringComparison.Ordinal)
            ? FundSecuritySource.Backfill
            : FundSecuritySource.Manual;
    }

    /// <summary>The optimistic version of a decision: its time in ticks, 0 when there is none.</summary>
    public static long VersionOf(DateTimeOffset? decidedAtUtc) => decidedAtUtc?.UtcTicks ?? 0;
}

public sealed record FundMappingFundRow(
    Guid FundId,
    string NameInReports,
    string? OfficialName,
    string? Symbol,
    string? CodalSymbol,
    Guid? TradingInstrumentId,
    string? InstrumentName,
    string? Isin,
    FundMappingStatus Status,
    int MonthsOnFile,
    string? LastPeriodEndJalali,
    IReadOnlyList<string> Aliases);

public sealed record FundMappingFundsQuery(FundMappingStatus? Status, string? Search, int Page, int PageSize);

public sealed record FundMappingFundsPage(
    IReadOnlyList<FundMappingFundRow> Items,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyDictionary<string, int> StatusCounts);

/// <summary>One saved security-name decision as stored (own row only, not inherited).</summary>
public sealed record FundSecurityDecisionRecord(FundSecurityMapping Mapping, string DecidedBy, DateTimeOffset DecidedAtUtc);

/// <summary>Stored lines of one name grouped by the instrument they carry.</summary>
public sealed record FundSecurityLineGroup(
    string NormalizedName,
    string RawSample,
    Guid? TradingInstrumentId,
    FundEquitySecurityType Kind,
    int Lines,
    DateOnly? LatestPeriodEnd,
    string? LatestPeriodEndJalali);

public sealed record FundSecurityRow(
    string NormalizedName,
    string RawSample,
    Guid? TradingInstrumentId,
    string? Symbol,
    string? InstrumentName,
    FundSecuritySource Source,
    int InstrumentCount,
    int Funds,
    int Lines,
    string? LatestPeriodEndJalali,
    long Version,
    bool InheritedDecision);

public sealed record FundSecuritiesQuery(FundSecuritySource? Source, bool MultipleOnly, string? Search, int Page, int PageSize);

public sealed record FundSecuritiesPage(
    IReadOnlyList<FundSecurityRow> Items,
    int Total,
    int Page,
    int PageSize,
    IReadOnlyDictionary<string, int> SourceCounts);

public sealed record FundSecurityHolder(
    Guid FundId,
    string FundName,
    string? FundSymbol,
    Guid ReportId,
    string? PeriodEndJalali,
    bool ReportIsActive,
    Guid? TradingInstrumentId,
    string? Symbol,
    int Lines);

public sealed record FundSecurityDetail(
    FundSecurityRow Row,
    string? DecidedBy,
    DateTimeOffset? DecidedAtUtc,
    IReadOnlyList<FundSecurityHolder> Holders,
    IReadOnlyList<string> Variants);

/// <summary>What a decision would change: rows whose instrument differs from the new one.</summary>
public sealed record FundSecurityChangeCounts(int Lines, int Snapshots, int Reports, int Funds);

public sealed record FundSecurityChangeGroup(Guid? FromInstrumentId, string? FromSymbol, Guid? ToInstrumentId, string? ToSymbol, int Lines);

public sealed record FundSecurityPreview(
    IReadOnlyList<string> Names,
    FundSecurityChangeCounts Counts,
    IReadOnlyList<FundSecurityChangeGroup> Groups);

public sealed record FundSecurityDecisionRequest(
    string Name,
    FundSecurityDecisionKind Kind,
    Guid? TradingInstrumentId,
    long ExpectedVersion,
    string ActorId,
    string CorrelationId);

/// <summary>
/// The one write of a decision: the instrument each affected name's rows get (null: none), the decision to save on the
/// target name (null: delete it), and the audit text.
/// </summary>
public sealed record FundSecurityDecisionWrite(
    string Name,
    long ExpectedVersion,
    IReadOnlyDictionary<string, Guid?> Targets,
    FundSecurityMapping? Decision,
    string ActorId,
    string CorrelationId,
    string AuditSummary,
    DateTimeOffset NowUtc);

public enum FundMappingFailure
{
    None,
    NotFound,
    InstrumentNotFound,
    Invalid,
    VersionConflict,
    Busy,
    NotLinked
}

public sealed record FundMappingResult<T>(T? Value, FundMappingFailure Failure, string? Message = null)
{
    public static FundMappingResult<T> Ok(T value) => new(value, FundMappingFailure.None);
    public static FundMappingResult<T> Fail(FundMappingFailure failure, string message) => new(default, failure, message);
}

/// <summary>Thrown by the store when the decision was changed since the admin read it.</summary>
public sealed class FundSecurityDecisionConflictException(string message) : Exception(message);

/// <summary>Feature 206: persistence of «نگاشت صندوق‌ها» (FinancialProviderDbContext).</summary>
public interface IFundMappingAdminStore
{
    /// <summary>Lines of monthly-import reports (active revisions) grouped by name and instrument; one name when given.</summary>
    Task<IReadOnlyList<FundSecurityLineGroup>> GetLineGroupsAsync(string? name, CancellationToken cancellationToken);

    /// <summary>Distinct funds per name over the same lines.</summary>
    Task<IReadOnlyDictionary<string, int>> GetFundCountsAsync(string? name, CancellationToken cancellationToken);

    /// <summary>Every saved security-name decision (own rows).</summary>
    Task<IReadOnlyDictionary<string, FundSecurityDecisionRecord>> GetDecisionsAsync(CancellationToken cancellationToken);

    /// <summary>The funds and months whose lines carry the name, latest first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<FundSecurityHolder>> GetHoldersAsync(string name, int limit, CancellationToken cancellationToken);

    /// <summary>Stored names that start with <paramref name="prefix"/> (candidates for base-name variants).</summary>
    Task<IReadOnlyList<string>> GetNamesStartingWithAsync(string prefix, CancellationToken cancellationToken);

    /// <summary>Rows (all monthly-import revisions) whose instrument differs from the target of their name.</summary>
    Task<(FundSecurityChangeCounts Counts, IReadOnlyList<(Guid? From, Guid? To, int Lines)> Groups)> CountChangesAsync(
        IReadOnlyDictionary<string, Guid?> targets, CancellationToken cancellationToken);

    /// <summary>
    /// One transaction under the backfill lock: checks the version, writes the rows, saves or deletes the decision and
    /// writes the audit row. Throws <see cref="FundSymbolBackfillBusyException"/> or <see cref="FundSecurityDecisionConflictException"/>.
    /// </summary>
    Task<FundSecurityChangeCounts> ApplyDecisionAsync(FundSecurityDecisionWrite write, CancellationToken cancellationToken);

    Task WriteAuditAsync(string eventType, string actorId, string correlationId, string summary, DateTimeOffset nowUtc, CancellationToken cancellationToken);
}

public interface IFundMappingAdmin
{
    Task<FundMappingFundsPage> ListFundsAsync(FundMappingFundsQuery query, CancellationToken cancellationToken);
    Task<FundMappingResult<FundMappingFundRow>> UnlinkFundAsync(Guid fundId, string actorId, string correlationId, CancellationToken cancellationToken);
    Task<FundSecuritiesPage> ListSecuritiesAsync(FundSecuritiesQuery query, CancellationToken cancellationToken);
    Task<FundSecurityDetail?> GetSecurityAsync(string name, CancellationToken cancellationToken);
    Task<FundMappingResult<FundSecurityPreview>> PreviewAsync(FundSecurityDecisionRequest request, CancellationToken cancellationToken);
    Task<FundMappingResult<FundSecurityPreview>> DecideAsync(FundSecurityDecisionRequest request, CancellationToken cancellationToken);
}

public sealed class FundMappingAdmin(
    IFundMappingAdminStore store,
    IFundPortfolioImportStore importStore,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IFundMappingAdmin
{
    public const int MaxPageSize = 100;
    public const int MaxSearchLength = 100;
    public const int MaxHolders = 200;

    public async Task<FundMappingFundsPage> ListFundsAsync(FundMappingFundsQuery query, CancellationToken cancellationToken)
    {
        var summaries = await importStore.ListFundSummariesAsync(cancellationToken);
        var ids = summaries.Select(item => item.Fund.TradingInstrumentId).OfType<Guid>().Distinct().ToArray();
        var instruments = ids.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(ids, cancellationToken);
        var rows = summaries.Select(summary => RowOf(summary, instruments)).ToArray();

        var counts = rows.GroupBy(row => row.Status).ToDictionary(group => group.Key.ToString(), group => group.Count(), StringComparer.Ordinal);
        var search = Search(query.Search);
        var filtered = rows
            .Where(row => query.Status is null || row.Status == query.Status)
            .Where(row => search is null || Matches(search, row.NameInReports, row.OfficialName, row.Symbol, row.CodalSymbol, row.InstrumentName) ||
                          row.Aliases.Any(alias => Matches(search, alias)))
            .OrderBy(row => row.NameInReports, StringComparer.Ordinal)
            .ToArray();
        var (page, size) = Paging(query.Page, query.PageSize);
        return new(filtered.Skip((page - 1) * size).Take(size).ToArray(), filtered.Length, page, size, counts);
    }

    public async Task<FundMappingResult<FundMappingFundRow>> UnlinkFundAsync(Guid fundId, string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var fund = await importStore.GetFundAsync(fundId, cancellationToken);
        if (fund is null) return FundMappingResult<FundMappingFundRow>.Fail(FundMappingFailure.NotFound, "صندوق پیدا نشد.");
        if (fund.TradingInstrumentId is null)
            return FundMappingResult<FundMappingFundRow>.Fail(FundMappingFailure.NotLinked, "این صندوق نماد معاملاتی ندارد.");

        var now = clock.GetUtcNow();
        var unlinked = FundMappingRules.Unlink(fund);
        await importStore.UpdateFundIdentityAsync(unlinked, now, cancellationToken);
        await store.WriteAuditAsync("fund-unlinked", actorId, correlationId,
            $"fund={fund.FundId:D}; symbol={fund.Symbol}; instrument={fund.TradingInstrumentId:D}; codal={unlinked.CodalSymbol}", now, cancellationToken);
        notifier.FundsChanged();

        var summary = (await importStore.ListFundSummariesAsync(cancellationToken)).First(item => item.Fund.FundId == fundId);
        return FundMappingResult<FundMappingFundRow>.Ok(RowOf(summary, new Dictionary<Guid, FundInstrumentRef>()));
    }

    public async Task<FundSecuritiesPage> ListSecuritiesAsync(FundSecuritiesQuery query, CancellationToken cancellationToken)
    {
        var rows = await RowsAsync(null, cancellationToken);
        var counts = rows.GroupBy(row => row.Source).ToDictionary(group => group.Key.ToString(), group => group.Count(), StringComparer.Ordinal);
        counts["Multiple"] = rows.Count(row => row.InstrumentCount > 1);
        var search = Search(query.Search);
        var filtered = rows
            .Where(row => query.Source is null || row.Source == query.Source)
            .Where(row => !query.MultipleOnly || row.InstrumentCount > 1)
            .Where(row => search is null || Matches(search, row.NormalizedName, row.RawSample, row.Symbol, row.InstrumentName))
            .OrderByDescending(row => row.Funds).ThenByDescending(row => row.Lines).ThenBy(row => row.NormalizedName, StringComparer.Ordinal)
            .ToArray();
        var (page, size) = Paging(query.Page, query.PageSize);
        return new(filtered.Skip((page - 1) * size).Take(size).ToArray(), filtered.Length, page, size, counts);
    }

    public async Task<FundSecurityDetail?> GetSecurityAsync(string name, CancellationToken cancellationToken)
    {
        var normalized = FundSecurityName.Normalize(name);
        if (normalized.Length == 0) return null;
        var row = (await RowsAsync(normalized, cancellationToken)).FirstOrDefault();
        if (row is null) return null;
        var decisions = await store.GetDecisionsAsync(cancellationToken);
        decisions.TryGetValue(normalized, out var own);
        var holders = await store.GetHoldersAsync(normalized, MaxHolders, cancellationToken);
        var ids = holders.Select(holder => holder.TradingInstrumentId).OfType<Guid>().Distinct().ToArray();
        var instruments = ids.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(ids, cancellationToken);
        holders = holders.Select(holder => holder with
        {
            Symbol = holder.TradingInstrumentId is { } id && instruments.TryGetValue(id, out var instrument) ? instrument.Symbol : null
        }).ToArray();
        var variants = (await VariantsAsync(normalized, decisions, cancellationToken)).ToArray();
        return new FundSecurityDetail(row, own?.DecidedBy, own?.DecidedAtUtc, holders, variants);
    }

    public Task<FundMappingResult<FundSecurityPreview>> PreviewAsync(FundSecurityDecisionRequest request, CancellationToken cancellationToken) =>
        RunAsync(request, apply: false, cancellationToken);

    public Task<FundMappingResult<FundSecurityPreview>> DecideAsync(FundSecurityDecisionRequest request, CancellationToken cancellationToken) =>
        RunAsync(request, apply: true, cancellationToken);

    private async Task<FundMappingResult<FundSecurityPreview>> RunAsync(FundSecurityDecisionRequest request, bool apply, CancellationToken cancellationToken)
    {
        var name = FundSecurityName.Normalize(request.Name);
        if (name.Length == 0 || name.Length > 1000) return Fail(FundMappingFailure.Invalid, "نام قلم معتبر نیست.");
        if (request.Kind == FundSecurityDecisionKind.Instrument != request.TradingInstrumentId is not null)
            return Fail(FundMappingFailure.Invalid, "برای «تغییر نماد» یک نماد انتخاب کنید.");

        var groups = await store.GetLineGroupsAsync(name, cancellationToken);
        if (groups.Count == 0) return Fail(FundMappingFailure.NotFound, "این نام در گزارش‌های ذخیره‌شده نیست.");
        var decisions = await store.GetDecisionsAsync(cancellationToken);
        decisions.TryGetValue(name, out var own);
        if (FundMappingRules.VersionOf(own?.DecidedAtUtc) != request.ExpectedVersion)
            return Fail(FundMappingFailure.VersionConflict, "این نگاشت را مدیر دیگری تغییر داده است؛ صفحه را تازه کنید.");

        FundInstrumentRef? instrument = null;
        if (request.TradingInstrumentId is { } id)
        {
            var found = await catalog.GetManyAsync([id], cancellationToken);
            if (!found.TryGetValue(id, out instrument)) return Fail(FundMappingFailure.InstrumentNotFound, "نماد پیدا نشد.");
        }

        // OQ-533: the decision also reaches the variant names that take this name's decision today.
        var names = new[] { name }.Concat(await VariantsAsync(name, decisions, cancellationToken)).ToArray();
        var targets = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        FundSecurityMapping? decision;
        switch (request.Kind)
        {
            case FundSecurityDecisionKind.Instrument:
                decision = new FundSecurityMapping(name, instrument!.TradingInstrumentId, instrument.Symbol, null);
                foreach (var item in names) targets[item] = instrument.TradingInstrumentId;
                break;
            case FundSecurityDecisionKind.Unmapped:
                decision = FundSecurityMapping.UnmappedOf(name);
                foreach (var item in names) targets[item] = null;
                break;
            case FundSecurityDecisionKind.NoListedSymbol:
                decision = new FundSecurityMapping(name, null, null, null, NoListedSymbol: true);
                foreach (var item in names) targets[item] = null;
                break;
            default:
                decision = null;
                var kinds = new Dictionary<string, FundEquitySecurityType?>(StringComparer.Ordinal);
                foreach (var item in names)
                    kinds[item] = item == name ? MainKind(groups) : MainKind(await store.GetLineGroupsAsync(item, cancellationToken));
                var matched = await FundLineResolution.MatchByRulesAsync(
                    names.Select(item => (item, kinds[item])).ToArray(), importStore, catalog, cancellationToken);
                foreach (var item in names) targets[item] = matched.TryGetValue(item, out var auto) ? auto : null;
                break;
        }

        var (counts, changeGroups) = await store.CountChangesAsync(targets, cancellationToken);
        var symbolIds = changeGroups.SelectMany(group => new[] { group.From, group.To }).OfType<Guid>().Distinct().ToArray();
        var symbols = symbolIds.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(symbolIds, cancellationToken);
        var preview = new FundSecurityPreview(names, counts, changeGroups.Select(group => new FundSecurityChangeGroup(
            group.From, SymbolOf(group.From, symbols), group.To, SymbolOf(group.To, symbols), group.Lines)).ToArray());
        if (!apply) return FundMappingResult<FundSecurityPreview>.Ok(preview);

        var summary = $"name={name}; kind={request.Kind}; instrument={instrument?.Symbol}; previous={DescribeDecision(own)}; names={names.Length}";
        try
        {
            var written = await store.ApplyDecisionAsync(new FundSecurityDecisionWrite(
                name, request.ExpectedVersion, targets, decision, request.ActorId, request.CorrelationId, summary, clock.GetUtcNow()), cancellationToken);
            notifier.FundsChanged();
            return FundMappingResult<FundSecurityPreview>.Ok(preview with { Counts = written });
        }
        catch (FundSymbolBackfillBusyException exception)
        {
            return Fail(FundMappingFailure.Busy, exception.Message);
        }
        catch (FundSecurityDecisionConflictException exception)
        {
            return Fail(FundMappingFailure.VersionConflict, exception.Message);
        }
    }

    /// <summary>Rows for every stored name (or one), with the decision that applies to each, own or inherited from its base name.</summary>
    private async Task<IReadOnlyList<FundSecurityRow>> RowsAsync(string? name, CancellationToken cancellationToken)
    {
        var groups = await store.GetLineGroupsAsync(name, cancellationToken);
        if (groups.Count == 0) return [];
        var funds = await store.GetFundCountsAsync(name, cancellationToken);
        var decisions = await store.GetDecisionsAsync(cancellationToken);
        var names = groups.Select(group => group.NormalizedName).Distinct(StringComparer.Ordinal).ToArray();
        var applied = await importStore.GetMappingsAsync(names, cancellationToken);

        var byName = groups.GroupBy(group => group.NormalizedName, StringComparer.Ordinal).ToArray();
        var current = byName.ToDictionary(group => group.Key, Current, StringComparer.Ordinal);
        var ids = current.Values.Select(group => group.TradingInstrumentId).OfType<Guid>().Distinct().ToArray();
        var instruments = ids.Length == 0 ? new Dictionary<Guid, FundInstrumentRef>() : await catalog.GetManyAsync(ids, cancellationToken);

        return byName.Select(group =>
        {
            var latest = current[group.Key];
            applied.TryGetValue(group.Key, out var decision);
            decisions.TryGetValue(group.Key, out var own);
            var decidedBy = own?.DecidedBy ?? (decision is null ? null : decisions.GetValueOrDefault(FundSecurityName.BaseName(group.Key))?.DecidedBy);
            var instrument = latest.TradingInstrumentId is { } id ? instruments.GetValueOrDefault(id) : null;
            return new FundSecurityRow(
                group.Key,
                group.OrderByDescending(item => item.Lines).First().RawSample,
                latest.TradingInstrumentId,
                instrument?.Symbol,
                instrument?.Name,
                FundMappingRules.SourceOf(decision, decidedBy, latest.TradingInstrumentId is not null),
                group.Select(item => item.TradingInstrumentId).OfType<Guid>().Distinct().Count(),
                funds.GetValueOrDefault(group.Key),
                group.Sum(item => item.Lines),
                group.OrderByDescending(item => item.LatestPeriodEnd).First().LatestPeriodEndJalali,
                FundMappingRules.VersionOf(own?.DecidedAtUtc),
                decision is not null && own is null);
        }).ToArray();

        // The instrument of the latest month; on a tie the one with an instrument.
        static FundSecurityLineGroup Current(IEnumerable<FundSecurityLineGroup> items) =>
            items.OrderByDescending(item => item.LatestPeriodEnd).ThenByDescending(item => item.TradingInstrumentId is not null).ThenByDescending(item => item.Lines).First();
    }

    /// <summary>Stored names that take <paramref name="name"/>'s decision as their base name and have none of their own.</summary>
    private async Task<IEnumerable<string>> VariantsAsync(
        string name, IReadOnlyDictionary<string, FundSecurityDecisionRecord> decisions, CancellationToken cancellationToken) =>
        (await store.GetNamesStartingWithAsync(name, cancellationToken))
        .Where(item => !string.Equals(item, name, StringComparison.Ordinal) && !decisions.ContainsKey(item) &&
                       string.Equals(FundSecurityName.BaseName(item), name, StringComparison.Ordinal) &&
                       FundSecurityNameRules.Clean(item) is { IsRights: false, IsRetiredSymbol: false })
        .Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal);

    private static FundMappingFundRow RowOf(FundAdminSummary summary, IReadOnlyDictionary<Guid, FundInstrumentRef> instruments)
    {
        var fund = summary.Fund;
        var instrument = fund.TradingInstrumentId is { } id ? instruments.GetValueOrDefault(id) : null;
        return new FundMappingFundRow(fund.FundId, fund.NameInReports, fund.OfficialName, fund.Symbol, fund.CodalSymbol, fund.TradingInstrumentId,
            instrument?.Name, instrument?.Isin, FundMappingRules.StatusOf(fund, instrument?.Name), summary.MonthsOnFile, summary.LastPeriodEndJalali, fund.Aliases);
    }

    private static FundEquitySecurityType? MainKind(IEnumerable<FundSecurityLineGroup> groups) =>
        groups.GroupBy(group => group.Kind).OrderByDescending(group => group.Sum(item => item.Lines)).Select(group => (FundEquitySecurityType?)group.Key).FirstOrDefault();

    private static string? SymbolOf(Guid? id, IReadOnlyDictionary<Guid, FundInstrumentRef> instruments) =>
        id is { } value && instruments.TryGetValue(value, out var instrument) ? instrument.Symbol : null;

    private static string DescribeDecision(FundSecurityDecisionRecord? record) => record?.Mapping switch
    {
        null => "none",
        { Unmapped: true } => "unmapped",
        { NoListedSymbol: true } => "no-listed-symbol",
        { TradingInstrumentId: { } id } => $"instrument:{record.Mapping.Symbol}:{id:D}",
        { LinkedName: { } linked } => $"linked:{linked}",
        _ => "other"
    };

    private static string? Search(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return FundSecurityName.Normalize(trimmed.Length > MaxSearchLength ? trimmed[..MaxSearchLength] : trimmed);
    }

    private static bool Matches(string search, params string?[] values) =>
        values.Any(value => !string.IsNullOrEmpty(value) && FundSecurityName.Normalize(value).Contains(search, StringComparison.Ordinal));

    private static (int Page, int Size) Paging(int page, int pageSize) => (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));

    private static FundMappingResult<FundSecurityPreview> Fail(FundMappingFailure failure, string message) =>
        FundMappingResult<FundSecurityPreview>.Fail(failure, message);
}
