using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Application.FinancialData.FundCatalog;

/// <summary>One row of the admin tab.</summary>
public sealed record FundCategoryAdminRow(
    string Key,
    string? Symbol,
    string Name,
    string Category,
    string CategoryLabel,
    string? Suggested,
    string Source,
    string Evidence,
    string? ReviewedBy,
    string? ReviewReason,
    DateTimeOffset UpdatedAtUtc);

public sealed record FundCategoryCountRow(string Category, string Label, int Count);

public sealed record FundCategorySourceCountRow(string Source, int Count);

public sealed record FundCategoryAdminOverview(
    int Universe,
    int Classified,
    int NotYetClassified,
    IReadOnlyList<FundCategoryCountRow> Categories,
    IReadOnlyList<FundCategorySourceCountRow> Sources,
    IReadOnlyList<FundCategoryAdminRow> Rows,
    int TotalRows);

/// <summary>One change an automatic run would make (or made).</summary>
public sealed record FundCategoryChange(
    string Key,
    string? Symbol,
    string Name,
    string? FromCategory,
    string ToCategory,
    string? Suggested,
    string Source,
    string Evidence);

/// <summary>The result of a dry run or an apply: counts after the run, and every change.</summary>
public sealed record FundCategoryRunResult(
    bool Applied,
    int Universe,
    int Added,
    int Changed,
    int Unchanged,
    int KeptAdminDecisions,
    int ProviderTitlesSeen,
    int ProviderTitlesMapped,
    IReadOnlyList<FundCategoryCountRow> CategoriesAfter,
    IReadOnlyList<FundCategorySourceCountRow> SourcesAfter,
    IReadOnlyList<FundCategoryChange> Changes);

public enum FundCategoryOverrideFailure
{
    None,
    UnknownFund,
    InvalidCategory,
    ReasonRequired
}

public sealed record FundCategoryOverrideResult(FundCategoryOverrideFailure Failure, FundCategoryAdminRow? Row);

/// <summary>Feature 187 requirements 5–7: the admin tab and the automatic run.</summary>
public interface IFundCategoryAdminUseCases
{
    Task<FundCategoryAdminOverview> GetAsync(string? category, string? source, int page, int pageSize, CancellationToken cancellationToken);

    Task<FundCategoryRunResult> RunAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken);

    Task<FundCategoryOverrideResult> OverrideAsync(string key, string category, string? reason, string actorId, string correlationId,
        CancellationToken cancellationToken);
}

public sealed class FundCategoryAdminUseCases(
    IFundUniverseReader universe,
    IFundClassificationStore store,
    TimeProvider clock,
    IFundCategoryCatalogCache? cache = null) : IFundCategoryAdminUseCases
{
    public const int MaxPageSize = 200;
    public const string ApplyEventType = "FundCategoriesApplied";
    public const string OverrideEventType = "FundCategoryOverridden";

    public async Task<FundCategoryAdminOverview> GetAsync(string? category, string? source, int page, int pageSize,
        CancellationToken cancellationToken)
    {
        var funds = await universe.ReadAsync(cancellationToken);
        var stored = await store.LoadAllAsync(cancellationToken);
        var byKey = stored.ToDictionary(item => item.Key);
        var rows = funds.Where(fund => byKey.ContainsKey(fund.Key)).Select(fund => Row(fund, byKey[fund.Key])).ToList();

        var filtered = rows
            .Where(row => category is null || string.Equals(row.Category, category, StringComparison.OrdinalIgnoreCase))
            .Where(row => source is null || string.Equals(row.Source, source, StringComparison.OrdinalIgnoreCase))
            .OrderBy(row => row.Category == FundCategories.Code(FundCategory.Unknown) ? 0 : 1)
            .ThenBy(row => row.Symbol ?? row.Name, StringComparer.Ordinal)
            .ToList();
        var size = Math.Clamp(pageSize, 1, MaxPageSize);
        var skip = Math.Max(0, page - 1) * size;
        var inUniverse = funds.Select(fund => fund.Key).ToHashSet();
        var current = stored.Where(item => inUniverse.Contains(item.Key)).ToList();
        return new FundCategoryAdminOverview(
            funds.Count,
            current.Count,
            funds.Count - current.Count,
            CountCategories(current),
            CountSources(current),
            filtered.Skip(skip).Take(size).ToList(),
            filtered.Count);
    }

    public async Task<FundCategoryRunResult> RunAsync(bool apply, string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var funds = await universe.ReadAsync(cancellationToken);
        var stored = (await store.LoadAllAsync(cancellationToken)).ToDictionary(item => item.Key);
        var toSave = new List<FundClassification>();
        var changes = new List<FundCategoryChange>();
        int added = 0, changed = 0, unchanged = 0, kept = 0;

        foreach (var fund in funds)
        {
            var decision = FundAutomaticClassifier.Decide(
                FundNameCategoryRules.ClassifyNames(fund.Name, fund.OfficialName), fund.ProviderCategory, fund.ProviderTitle,
                fund.GoldShareOfCommodities, fund.SilverShareOfCommodities, fund.EquityShareOfAssets);
            if (!stored.TryGetValue(fund.Key, out var existing))
            {
                added++;
                var created = FundClassification.FromAutomatic(fund.Key, decision, now);
                stored[fund.Key] = created;
                toSave.Add(created);
                changes.Add(Change(fund, null, decision));
                continue;
            }

            if (existing.IsAdminDecision)
            {
                kept++;
                continue;
            }

            if (!existing.WouldChange(decision))
            {
                unchanged++;
                continue;
            }

            changed++;
            changes.Add(Change(fund, existing.Category, decision));
            if (apply)
            {
                existing.ApplyAutomatic(decision, now);
                toSave.Add(existing);
            }
            else
            {
                // A dry run counts the result as if applied, without touching the stored aggregate.
                stored[fund.Key] = FundClassification.FromAutomatic(fund.Key, decision, now);
            }
        }

        var inUniverse = funds.Select(fund => fund.Key).ToHashSet();
        var after = stored.Values.Where(item => inUniverse.Contains(item.Key)).ToList();
        if (apply)
        {
            var summary = $"universe={funds.Count} added={added} changed={changed} unchanged={unchanged} admin={kept}";
            await store.SaveAsync(toSave, new FundCategoryAuditEntry(ApplyEventType, actorId, correlationId, summary), cancellationToken);
            cache?.Invalidate();
        }

        return new FundCategoryRunResult(
            apply,
            funds.Count,
            added,
            changed,
            unchanged,
            kept,
            funds.Count(fund => fund.ProviderTitle is not null),
            funds.Count(fund => fund.ProviderCategory is not null),
            CountCategories(after),
            CountSources(after),
            changes.OrderBy(change => change.ToCategory == FundCategories.Code(FundCategory.Unknown) ? 0 : 1)
                .ThenBy(change => change.Symbol ?? change.Name, StringComparer.Ordinal).ToList());
    }

    public async Task<FundCategoryOverrideResult> OverrideAsync(string key, string category, string? reason, string actorId,
        string correlationId, CancellationToken cancellationToken)
    {
        if (FundListingKey.Parse(key) is not { } listingKey) return new(FundCategoryOverrideFailure.UnknownFund, null);
        if (FundCategories.FromCode(category) is not { } chosen) return new(FundCategoryOverrideFailure.InvalidCategory, null);
        if (string.IsNullOrWhiteSpace(reason)) return new(FundCategoryOverrideFailure.ReasonRequired, null);

        var fund = (await universe.ReadAsync(cancellationToken)).FirstOrDefault(item => item.Key == listingKey);
        if (fund is null) return new(FundCategoryOverrideFailure.UnknownFund, null);
        var now = clock.GetUtcNow();
        var classification = (await store.LoadAllAsync(cancellationToken)).FirstOrDefault(item => item.Key == listingKey)
                             ?? FundClassification.FromAutomatic(listingKey, FundAutomaticClassifier.Decide(
                                 FundNameCategoryRules.ClassifyNames(fund.Name, fund.OfficialName), fund.ProviderCategory, fund.ProviderTitle,
                                 fund.GoldShareOfCommodities, fund.SilverShareOfCommodities, fund.EquityShareOfAssets), now);
        var before = classification.Category;
        classification.Override(chosen, actorId, reason, now);
        var summary = $"{fund.Symbol ?? fund.Name}: {FundCategories.Code(before)} → {FundCategories.Code(chosen)}; {reason.Trim()}";
        await store.SaveAsync([classification], new FundCategoryAuditEntry(OverrideEventType, actorId, correlationId,
            summary.Length > 1000 ? summary[..1000] : summary), cancellationToken);
        cache?.Invalidate();
        return new(FundCategoryOverrideFailure.None, Row(fund, classification));
    }

    private static FundCategoryAdminRow Row(FundUniverseEntry fund, FundClassification item) =>
        new(item.Key.ToString(), fund.Symbol, fund.Name, FundCategories.Code(item.Category), FundCategories.Label(item.Category),
            item.Suggested is { } suggested ? FundCategories.Code(suggested) : null, item.Source.ToString(), item.Evidence,
            item.ReviewedBy, item.ReviewReason, item.UpdatedAtUtc);

    private static FundCategoryChange Change(FundUniverseEntry fund, FundCategory? from, FundAutomaticClassification to) =>
        new(fund.Key.ToString(), fund.Symbol, fund.Name, from is { } value ? FundCategories.Code(value) : null,
            FundCategories.Code(to.Category), to.Suggested is { } suggested ? FundCategories.Code(suggested) : null,
            to.Source.ToString(), to.Evidence);

    private static IReadOnlyList<FundCategoryCountRow> CountCategories(IEnumerable<FundClassification> items)
    {
        var counts = items.GroupBy(item => item.Category).ToDictionary(group => group.Key, group => group.Count());
        return FundCategories.Listed.Append(FundCategory.Unknown)
            .Select(category => new FundCategoryCountRow(FundCategories.Code(category), FundCategories.Label(category),
                counts.GetValueOrDefault(category)))
            .ToList();
    }

    private static IReadOnlyList<FundCategorySourceCountRow> CountSources(IEnumerable<FundClassification> items) =>
        items.GroupBy(item => item.Source).OrderBy(group => group.Key)
            .Select(group => new FundCategorySourceCountRow(group.Key.ToString(), group.Count())).ToList();
}
