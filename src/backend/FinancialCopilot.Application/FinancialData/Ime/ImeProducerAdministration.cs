using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Application.FinancialData.Ime;

/// <summary>A provider-scoped company row an administrator may map a producer to (Feature 140 §8).</summary>
public sealed record ImeCompanyCandidate(
    Guid CompanyId,
    string Name,
    string? CompanySymbol,
    string ProviderName,
    string ExternalCompanyId,
    string? TseSymbol);

/// <summary>Read port over <c>Companies</c> for candidate search and suggestions.</summary>
public interface IImeCompanyDirectory
{
    /// <summary>Rows whose name or symbols contain <paramref name="query"/>; at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<ImeCompanyCandidate>> SearchAsync(string query, int limit, CancellationToken cancellationToken);

    Task<ImeCompanyCandidate?> GetAsync(Guid companyId, CancellationToken cancellationToken);

    /// <summary>Every row that has a trading symbol (suggestion source; a few thousand rows).</summary>
    Task<IReadOnlyList<ImeCompanyCandidate>> ListWithSymbolAsync(CancellationToken cancellationToken);
}

public enum ImeAdminOutcome
{
    Done,
    NotFound,
    CompanyNotFound,
    Invalid
}

public sealed record ImeAdminResult(ImeAdminOutcome Outcome, string? Error = null, int ReResolvedTrades = 0);

/// <summary>
/// Administrator acts on producers: map to one company row, disable the mapping, review a name conflict. Each act
/// re-resolves the producer's stored trades (linkage only; source fields and fingerprints never change).
/// </summary>
public sealed class ImeProducerAdministration(
    IImeProducerRepository producers,
    IImeTradeStore trades,
    IImeCompanyDirectory companies,
    IImeMonthlySalesProjector monthlySales,
    TimeProvider timeProvider)
{
    public async Task<ImeAdminResult> MapAsync(Guid producerId, Guid companyId, string actor, CancellationToken cancellationToken)
    {
        var producer = await producers.GetAsync(producerId, cancellationToken);
        if (producer is null) return new ImeAdminResult(ImeAdminOutcome.NotFound, "Producer not found.");
        if (await companies.GetAsync(companyId, cancellationToken) is null)
            return new ImeAdminResult(ImeAdminOutcome.CompanyNotFound, "Company row not found.");
        if (producer.Status == ImeProducerStatus.Conflict)
            return new ImeAdminResult(ImeAdminOutcome.Invalid, "Review the producer's name conflict before mapping it.");

        var now = timeProvider.GetUtcNow();
        var before = producer.ResolvedCompanyId;
        producer.MapTo(companyId, Guid.NewGuid(), actor, now);
        return await SaveAndReResolveAsync(producer, before, now, cancellationToken);
    }

    /// <summary>The most mappings one bulk confirmation may carry.</summary>
    public const int MaxBulkMappings = 100;

    /// <summary>
    /// Confirms several mappings an administrator ticked; each is a normal manual mapping (same checks, same history,
    /// same actor), applied one by one so one refused row does not stop the others.
    /// </summary>
    public async Task<IReadOnlyList<(Guid ProducerId, ImeAdminResult Result)>> MapManyAsync(
        IReadOnlyList<(Guid ProducerId, Guid CompanyId)> mappings, string actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mappings);
        if (mappings.Count > MaxBulkMappings)
            throw new ArgumentException($"At most {MaxBulkMappings} mappings per request.", nameof(mappings));

        var results = new List<(Guid, ImeAdminResult)>(mappings.Count);
        foreach (var (producerId, companyId) in mappings.DistinctBy(mapping => mapping.ProducerId))
            results.Add((producerId, await MapAsync(producerId, companyId, actor, cancellationToken)));
        return results;
    }

    public async Task<ImeAdminResult> DisableMappingAsync(Guid producerId, string actor, CancellationToken cancellationToken)
    {
        var producer = await producers.GetAsync(producerId, cancellationToken);
        if (producer is null) return new ImeAdminResult(ImeAdminOutcome.NotFound, "Producer not found.");
        var now = timeProvider.GetUtcNow();
        var before = producer.ResolvedCompanyId;
        if (!producer.DisableMapping(actor, now))
            return new ImeAdminResult(ImeAdminOutcome.Invalid, "The producer has no active mapping.");
        return await SaveAndReResolveAsync(producer, before, now, cancellationToken);
    }

    public async Task<ImeAdminResult> ReviewConflictAsync(
        Guid producerId, ImeConflictDecision decision, string? note, string actor, CancellationToken cancellationToken)
    {
        var producer = await producers.GetAsync(producerId, cancellationToken);
        if (producer is null) return new ImeAdminResult(ImeAdminOutcome.NotFound, "Producer not found.");
        if (producer.Status != ImeProducerStatus.Conflict)
            return new ImeAdminResult(ImeAdminOutcome.Invalid, "The producer has no name conflict to review.");
        if (decision == ImeConflictDecision.DifferentProducer && string.IsNullOrWhiteSpace(note))
            return new ImeAdminResult(ImeAdminOutcome.Invalid, "A note is required when the code names a different producer.");

        var now = timeProvider.GetUtcNow();
        var before = producer.ActiveMapping?.CompanyId;
        producer.ReviewConflict(decision, actor, note, now);
        return await SaveAndReResolveAsync(producer, before, now, cancellationToken);
    }

    private async Task<ImeAdminResult> SaveAndReResolveAsync(
        ImeProducer producer, Guid? companyBefore, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await producers.SaveAsync(producer, now, cancellationToken);
        var changed = await trades.ReResolveAsync(producer.Id, producer.ResolvedCompanyId, now, cancellationToken);
        var touched = new[] { companyBefore, producer.ResolvedCompanyId }.OfType<Guid>().Distinct().ToList();
        if (changed > 0 && touched.Count > 0)
            await monthlySales.RecomputeCompaniesAsync(touched, cancellationToken);
        return new ImeAdminResult(ImeAdminOutcome.Done, null, changed);
    }
}

/// <summary>
/// Suggests company rows for a producer by exact equality of comparison keys (Feature 205 FR-5). A suggestion is
/// only shown; an administrator confirms it as a normal manual mapping.
/// </summary>
public static class ImeMappingSuggester
{
    public static IReadOnlyList<ImeCompanyCandidate> Suggest(
        IEnumerable<string> producerNames, IReadOnlyList<ImeCompanyCandidate> companies, int limit = 10)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in producerNames)
            keys.UnionWith(ImeNameNormalizer.SuggestionKeys(name));
        if (keys.Count == 0) return [];

        return companies
            .Where(company => ImeNameNormalizer.SuggestionKeys(company.Name).Overlaps(keys))
            .OrderBy(company => company.CompanySymbol, StringComparer.Ordinal)
            .ThenBy(company => company.ProviderName, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
    }

    /// <summary>Precomputed keys of every company, for listing many producers at once.</summary>
    public static ILookup<string, ImeCompanyCandidate> Index(IReadOnlyList<ImeCompanyCandidate> companies) =>
        companies
            .SelectMany(company => ImeNameNormalizer.SuggestionKeys(company.Name).Select(key => (key, company)))
            .ToLookup(pair => pair.key, pair => pair.company, StringComparer.Ordinal);

    public static IReadOnlyList<ImeCompanyCandidate> Suggest(IEnumerable<string> producerNames, ILookup<string, ImeCompanyCandidate> index, int limit = 10) =>
        producerNames
            .SelectMany(ImeNameNormalizer.SuggestionKeys)
            .Distinct(StringComparer.Ordinal)
            .SelectMany(key => index[key])
            .DistinctBy(company => company.CompanyId)
            .OrderBy(company => company.CompanySymbol, StringComparer.Ordinal)
            .ThenBy(company => company.ProviderName, StringComparer.Ordinal)
            .Take(limit)
            .ToList();
}
