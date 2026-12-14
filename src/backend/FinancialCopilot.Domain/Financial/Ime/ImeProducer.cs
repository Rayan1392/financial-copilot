namespace FinancialCopilot.Domain.Financial.Ime;

/// <summary>Registry state of an IME producer (Feature 140 §5).</summary>
public enum ImeProducerStatus
{
    /// <summary>Known names agree and no company is mapped: trades are stored without a company.</summary>
    Unmapped,

    /// <summary>Known names agree and one company row is mapped: new trades are linked to it.</summary>
    Mapped,

    /// <summary>A materially different name appeared for the code: no trade is linked until an administrator reviews it.</summary>
    Conflict
}

/// <summary>An administrator's answer to a name conflict.</summary>
public enum ImeConflictDecision
{
    /// <summary>The new names belong to the same producer; the mapping (if any) stays.</summary>
    SameProducer,

    /// <summary>The code now names another business: the names are accepted, the mapping is disabled.</summary>
    DifferentProducer
}

/// <summary>One observed name of a producer code, in comparison form, with the latest source spelling.</summary>
public sealed class ImeProducerNameVariant
{
    public ImeProducerNameVariant(string normalizedName, string sourceName, bool accepted, DateTimeOffset firstSeenAt, DateTimeOffset lastSeenAt)
    {
        if (string.IsNullOrWhiteSpace(normalizedName)) throw new ArgumentException("Normalized name is required.", nameof(normalizedName));
        NormalizedName = normalizedName;
        SourceName = sourceName ?? string.Empty;
        Accepted = accepted;
        FirstSeenAt = firstSeenAt;
        LastSeenAt = lastSeenAt;
    }

    public string NormalizedName { get; }
    public string SourceName { get; private set; }
    public bool Accepted { get; private set; }
    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    internal void Seen(string sourceName, DateTimeOffset at)
    {
        if (at >= LastSeenAt)
        {
            LastSeenAt = at;
            SourceName = sourceName;
        }

        if (at < FirstSeenAt)
            FirstSeenAt = at;
    }

    internal void Accept() => Accepted = true;
}

/// <summary>A manual association of a producer with one provider-scoped company row (Feature 140 §6). Never deleted.</summary>
public sealed class ImeProducerMapping
{
    public ImeProducerMapping(
        Guid id, Guid companyId, bool isActive, string mappedBy, DateTimeOffset mappedAt, string? updatedBy, DateTimeOffset? updatedAt)
    {
        if (id == Guid.Empty) throw new ArgumentException("Mapping id is required.", nameof(id));
        if (companyId == Guid.Empty) throw new ArgumentException("Company id is required.", nameof(companyId));
        Id = id;
        CompanyId = companyId;
        IsActive = isActive;
        MappedBy = mappedBy;
        MappedAt = mappedAt;
        UpdatedBy = updatedBy;
        UpdatedAt = updatedAt;
    }

    public const string ManualSource = "Manual";

    public Guid Id { get; }
    public Guid CompanyId { get; }
    public bool IsActive { get; private set; }
    public string Source => ManualSource;
    public string MappedBy { get; }
    public DateTimeOffset MappedAt { get; }
    public string? UpdatedBy { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }

    internal void Disable(string actor, DateTimeOffset at)
    {
        IsActive = false;
        UpdatedBy = actor;
        UpdatedAt = at;
    }
}

/// <summary>An audited conflict review (who, when, what, why).</summary>
public sealed record ImeProducerReview(ImeConflictDecision Decision, string Actor, string? Note, DateTimeOffset At, IReadOnlyList<string> AcceptedNames);

/// <summary>
/// Aggregate root of one IME producer code: its observed names, its manual company mapping and its conflict state
/// (Feature 140 §5–6). Ingestion only calls <see cref="Observe"/>; every mapping or review is an administrator's act.
/// </summary>
public sealed class ImeProducer
{
    private readonly List<ImeProducerNameVariant> _names;
    private readonly List<ImeProducerMapping> _mappings;
    private readonly List<ImeProducerReview> _newReviews = [];

    private ImeProducer(
        Guid id, ImeProducerCode code, string displayName, DateTimeOffset firstSeenAt, DateTimeOffset lastSeenAt, string? lastSymbol,
        IEnumerable<ImeProducerNameVariant> names, IEnumerable<ImeProducerMapping> mappings)
    {
        if (id == Guid.Empty) throw new ArgumentException("Producer id is required.", nameof(id));
        Id = id;
        Code = code ?? throw new ArgumentNullException(nameof(code));
        DisplayName = displayName ?? string.Empty;
        FirstSeenAt = firstSeenAt;
        LastSeenAt = lastSeenAt;
        LastSymbol = lastSymbol;
        _names = names.ToList();
        _mappings = mappings.ToList();
        if (_mappings.Count(mapping => mapping.IsActive) > 1)
            throw new InvalidOperationException($"Producer {code} has more than one active mapping.");
    }

    public Guid Id { get; }
    public ImeProducerCode Code { get; }

    /// <summary>Latest accepted source spelling, for display only.</summary>
    public string DisplayName { get; private set; }

    public DateTimeOffset FirstSeenAt { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public string? LastSymbol { get; private set; }
    public IReadOnlyList<ImeProducerNameVariant> Names => _names;
    public IReadOnlyList<ImeProducerMapping> Mappings => _mappings;

    /// <summary>Reviews made since the aggregate was loaded; the repository appends them to the log.</summary>
    public IReadOnlyList<ImeProducerReview> NewReviews => _newReviews;

    public ImeProducerMapping? ActiveMapping => _mappings.SingleOrDefault(mapping => mapping.IsActive);

    public ImeProducerStatus Status =>
        _names.Any(name => !name.Accepted) ? ImeProducerStatus.Conflict
        : ActiveMapping is null ? ImeProducerStatus.Unmapped
        : ImeProducerStatus.Mapped;

    /// <summary>The company row new trades are linked to; null when unmapped or in conflict.</summary>
    public Guid? ResolvedCompanyId => Status == ImeProducerStatus.Mapped ? ActiveMapping!.CompanyId : null;

    public static ImeProducer Discover(Guid id, ImeProducerCode code, string sourceName, string? symbol, DateTimeOffset seenAt)
    {
        var producer = new ImeProducer(id, code, sourceName.Trim(), seenAt, seenAt, symbol, [], []);
        producer.Observe(sourceName, symbol, seenAt);
        return producer;
    }

    public static ImeProducer Restore(
        Guid id, ImeProducerCode code, string displayName, DateTimeOffset firstSeenAt, DateTimeOffset lastSeenAt, string? lastSymbol,
        IEnumerable<ImeProducerNameVariant> names, IEnumerable<ImeProducerMapping> mappings) =>
        new(id, code, displayName, firstSeenAt, lastSeenAt, lastSymbol, names, mappings);

    /// <summary>
    /// Records one observation of the code. A name whose comparison form is new becomes a conflict, except the very
    /// first name, which is accepted. Returns true when this observation raised a new conflict.
    /// </summary>
    public bool Observe(string sourceName, string? symbol, DateTimeOffset seenAt)
    {
        var normalized = ImeNameNormalizer.Normalize(sourceName);
        if (seenAt >= LastSeenAt)
        {
            LastSeenAt = seenAt;
            if (!string.IsNullOrWhiteSpace(symbol)) LastSymbol = symbol.Trim();
        }

        if (seenAt < FirstSeenAt) FirstSeenAt = seenAt;
        if (normalized.Length == 0)
            return false;

        var variant = _names.FirstOrDefault(name => name.NormalizedName == normalized);
        if (variant is not null)
        {
            variant.Seen(sourceName.Trim(), seenAt);
            if (variant.Accepted && variant.LastSeenAt == seenAt) DisplayName = sourceName.Trim();
            return false;
        }

        var first = _names.Count == 0;
        _names.Add(new ImeProducerNameVariant(normalized, sourceName.Trim(), first, seenAt, seenAt));
        if (first) DisplayName = sourceName.Trim();
        return !first;
    }

    /// <summary>Maps the producer to one company row, replacing an active mapping to another row. Not allowed in conflict.</summary>
    public ImeProducerMapping MapTo(Guid companyId, Guid mappingId, string actor, DateTimeOffset at)
    {
        RequireActor(actor);
        if (Status == ImeProducerStatus.Conflict)
            throw new InvalidOperationException("Review the producer's name conflict before mapping it.");

        var active = ActiveMapping;
        if (active is not null && active.CompanyId == companyId)
            return active;

        active?.Disable(actor, at);
        var mapping = new ImeProducerMapping(mappingId, companyId, true, actor, at, null, null);
        _mappings.Add(mapping);
        return mapping;
    }

    /// <summary>Disables the active mapping; returns false when there was none.</summary>
    public bool DisableMapping(string actor, DateTimeOffset at)
    {
        RequireActor(actor);
        var active = ActiveMapping;
        if (active is null) return false;
        active.Disable(actor, at);
        return true;
    }

    /// <summary>Settles a name conflict. <see cref="ImeConflictDecision.DifferentProducer"/> needs a note.</summary>
    public void ReviewConflict(ImeConflictDecision decision, string actor, string? note, DateTimeOffset at)
    {
        RequireActor(actor);
        if (Status != ImeProducerStatus.Conflict)
            throw new InvalidOperationException("The producer has no name conflict to review.");
        if (decision == ImeConflictDecision.DifferentProducer && string.IsNullOrWhiteSpace(note))
            throw new ArgumentException("Explain why the code now names a different producer.", nameof(note));

        var accepted = _names.Where(name => !name.Accepted).ToList();
        foreach (var name in accepted) name.Accept();
        if (decision == ImeConflictDecision.DifferentProducer)
            ActiveMapping?.Disable(actor, at);

        var latest = _names.OrderByDescending(name => name.LastSeenAt).First();
        DisplayName = latest.SourceName;
        _newReviews.Add(new ImeProducerReview(decision, actor, note?.Trim(), at, accepted.Select(name => name.SourceName).ToList()));
    }

    private static void RequireActor(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new ArgumentException("Actor is required.", nameof(actor));
    }
}

/// <summary>How an IME contract type is grouped for monthly figures (Feature 205 FR-6).</summary>
public enum ImeContractGroup
{
    /// <summary>نقدی، نسیه and their matching rows: delivery within days.</summary>
    Spot,

    /// <summary>سلف and سلف (مچینگ): forward contracts delivered in a later month.</summary>
    Forward,

    Other
}

public static class ImeContractTypes
{
    public static ImeContractGroup GroupOf(string? contractType)
    {
        if (string.IsNullOrWhiteSpace(contractType)) return ImeContractGroup.Other;
        var value = contractType.Trim();
        if (value.StartsWith("سلف", StringComparison.Ordinal)) return ImeContractGroup.Forward;
        if (value.StartsWith("نقدی", StringComparison.Ordinal) || value.StartsWith("نسیه", StringComparison.Ordinal)) return ImeContractGroup.Spot;
        return ImeContractGroup.Other;
    }

    /// <summary>True for «(مچینگ)» rows, kept apart until OQ-530 decides whether they add to the main session's trades.</summary>
    public static bool IsMatching(string? contractType) =>
        contractType is not null && contractType.Contains("مچینگ", StringComparison.Ordinal);
}
