using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>One admin choice for a stored name: an instrument, or «نماد بورسی ندارد».</summary>
public sealed record FundSymbolChoice(string Name, Guid? TradingInstrumentId, bool NoListedSymbol);

public sealed record FundSymbolChoiceRejected(string Name, string Reason);

/// <summary>Stable codes of a refused choice; the admin page shows them in Persian.</summary>
public static class FundSymbolChoiceRejections
{
    public const string Invalid = "invalid-choice";
    public const string Duplicate = "duplicate-name";
    public const string UnknownInstrument = "unknown-instrument";
    public const string AlreadyMapped = "already-mapped";
    public const string RightsToShare = "rights-to-share";
}

public sealed record FundSymbolChoicesResult(
    IReadOnlyList<FundBackfillMatched> Applied,
    IReadOnlyList<string> NoListedSymbol,
    IReadOnlyList<FundSymbolChoiceRejected> Rejected,
    bool Busy,
    string? Message = null);

public interface IApplyFundSymbolChoicesUseCase
{
    Task<FundSymbolChoicesResult> ExecuteAsync(
        IReadOnlyList<FundSymbolChoice> choices,
        string actorId,
        string correlationId,
        CancellationToken cancellationToken);
}

/// <summary>
/// Change manual-choices (owner Gates A/B 2026-12-05): the admin picks the symbol of a stored «نیاز به بررسی» name, or marks
/// it «نماد بورسی ندارد». A picked symbol is saved as an approved mapping and written on the rows of that name that have
/// no instrument, in every report and month; «نماد بورسی ندارد» is saved as a mapping only. A choice is refused when the
/// name already has a saved instrument or «نماد بورسی ندارد», when the instrument is not in the catalog, or when a rights
/// name is given a symbol that is not a rights symbol (BUG-108). The other choices still go through.
/// </summary>
public sealed class ApplyFundSymbolChoicesUseCase(
    IFundSymbolBackfillStore backfillStore,
    IFundPortfolioImportStore importStore,
    IFundSecurityCatalog catalog,
    IFundPortfolioChangeNotifier notifier,
    TimeProvider clock) : IApplyFundSymbolChoicesUseCase
{
    public const int MaxChoices = 1_000;
    public const string ManualRule = "manual";

    public async Task<FundSymbolChoicesResult> ExecuteAsync(
        IReadOnlyList<FundSymbolChoice> choices,
        string actorId,
        string correlationId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count > MaxChoices) throw new ArgumentException($"At most {MaxChoices} choices per request.", nameof(choices));

        var rejected = new List<FundSymbolChoiceRejected>();
        var valid = new List<(string Name, FundSymbolChoice Choice)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var choice in choices)
        {
            var name = FundSecurityName.Normalize(choice.Name);
            if (name.Length == 0 || (choice.TradingInstrumentId is null) == !choice.NoListedSymbol)
                rejected.Add(new(choice.Name, FundSymbolChoiceRejections.Invalid));
            else if (!seen.Add(name))
                rejected.Add(new(name, FundSymbolChoiceRejections.Duplicate));
            else
                valid.Add((name, choice));
        }

        if (valid.Count == 0) return new([], [], rejected, false);

        var mappings = await importStore.GetMappingsAsync(valid.Select(item => item.Name).ToArray(), cancellationToken);
        var ids = valid.Where(item => item.Choice.TradingInstrumentId is not null).Select(item => item.Choice.TradingInstrumentId!.Value).Distinct().ToArray();
        var instruments = ids.Length == 0
            ? new Dictionary<Guid, FundInstrumentRef>()
            : await catalog.GetManyAsync(ids, cancellationToken);
        var kinds = (await backfillStore.GetUnresolvedNamesAsync(cancellationToken))
            .ToDictionary(item => item.NormalizedName, item => item.Kind, StringComparer.Ordinal);

        var writes = new List<FundBackfillWrite>();
        var noListed = new List<string>();
        foreach (var (name, choice) in valid)
        {
            if (mappings.TryGetValue(name, out var saved) && (saved.TradingInstrumentId is not null || saved.NoListedSymbol))
            {
                rejected.Add(new(name, FundSymbolChoiceRejections.AlreadyMapped));
                continue;
            }

            if (choice.NoListedSymbol)
            {
                noListed.Add(name);
                continue;
            }

            if (!instruments.TryGetValue(choice.TradingInstrumentId!.Value, out var instrument))
            {
                rejected.Add(new(name, FundSymbolChoiceRejections.UnknownInstrument));
                continue;
            }

            if (FundSecurityResolver.IsRightsName(name, kinds.GetValueOrDefault(name)) && !FundSecurityResolver.IsRightsSymbol(instrument.Symbol))
            {
                rejected.Add(new(name, FundSymbolChoiceRejections.RightsToShare));
                continue;
            }

            writes.Add(new FundBackfillWrite(name, instrument.TradingInstrumentId, instrument.Symbol, null, SaveMapping: true));
        }

        if (writes.Count == 0 && noListed.Count == 0) return new([], [], rejected, false);

        FundBackfillApplyOutcome outcome;
        try
        {
            outcome = await backfillStore.ApplyChoicesAsync(writes, noListed, actorId, correlationId,
                $"manual={writes.Count}; no-listed-symbol={noListed.Count}; rejected={rejected.Count}", clock.GetUtcNow(), cancellationToken);
        }
        catch (FundSymbolBackfillBusyException exception)
        {
            return new([], [], rejected, true, exception.Message);
        }

        notifier.FundsChanged();
        var applied = writes.Select(write =>
        {
            var counts = outcome.Written.GetValueOrDefault(write.NormalizedName) ?? new FundBackfillWritten(0, 0);
            return new FundBackfillMatched(write.NormalizedName, ManualRule, write.Symbol, write.TradingInstrumentId, counts.Lines, counts.SnapshotRows);
        }).ToArray();
        return new(applied, noListed, rejected, false);
    }
}
