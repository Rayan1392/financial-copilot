using System.Globalization;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.ValuationGauges;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>Feature 212: a message that is only two or three company tickers gets one side-by-side card.</summary>
public static class SymbolComparisonCapability
{
    public const string Code = "symbol_comparison";

    /// <summary>The most columns one card shows (owner, 2026-12-16).</summary>
    public const int MaxColumns = 3;

    /// <summary>The most tickers a message may list; more than <see cref="MaxColumns"/> gets the free chips reply (OQ-572).</summary>
    public const int MaxListedSymbols = 6;
}

/// <summary>
/// The P/E of one column: today's ratio and its distance to the company's own historical average, from the same stored
/// gauge snapshot the P/E gauge card reads.
/// </summary>
public sealed record SymbolComparisonPe(
    SymbolSnapshotSectionStatus Status,
    string? Current = null,
    string? DistanceToAveragePercent = null,
    ValuationRatioPosition? Position = null);

/// <summary>One symbol of the card: its symbol-only card read (same use case) and its P/E.</summary>
public sealed record SymbolComparisonColumn(SymbolSnapshotResult Snapshot, SymbolComparisonPe Pe)
{
    public bool HasData() => Snapshot.HasData();

    public bool IsComplete() => Snapshot.IsComplete() &&
        Pe.Status is SymbolSnapshotSectionStatus.Available or SymbolSnapshotSectionStatus.UnavailableForProvider;
}

/// <summary>
/// Feature 212 card. With two or three symbols, <see cref="Columns"/> holds one column per symbol in the order typed.
/// With more (OQ-572), <see cref="Columns"/> is empty and the reply only offers chips.
/// </summary>
public sealed record SymbolComparisonCard(
    int Version,
    string IntroFa,
    IReadOnlyList<string> Symbols,
    IReadOnlyList<SymbolComparisonColumn> Columns)
{
    public const int CurrentVersion = 1;

    [JsonIgnore]
    public bool IsOverflow => Symbols.Count > SymbolComparisonCapability.MaxColumns;

    /// <summary>Columns the user is charged for: a symbol with no data at all is free.</summary>
    public int ChargedColumns() => Columns.Count(column => column.HasData());

    public bool HasData() => ChargedColumns() > 0;
}

/// <summary>
/// Feature 212 (owner, 2026-12-16): per column with data, the price of one symbol-only card (five since change
/// «card-v2», so two symbols cost ten and three fifteen). The hold is
/// raised to the listed symbols before the read; the more-than-three reply is free.
/// </summary>
public static class SymbolComparisonBillingPolicy
{
    public const string AnsweredStatusPrefix = "SymbolComparisonAnswered.";

    public static decimal CreditsPerColumn => SymbolSnapshotBillingPolicy.CreditsPerAnswer;

    public static string AnsweredStatus(int chargedColumns)
    {
        if (chargedColumns < 1 || chargedColumns > SymbolComparisonCapability.MaxColumns)
            throw new ArgumentOutOfRangeException(nameof(chargedColumns), chargedColumns, "A comparison has 1 to 3 charged columns.");
        return AnsweredStatusPrefix + chargedColumns.ToString(CultureInfo.InvariantCulture);
    }

    public static decimal? FixedCredits(string? completionStatus)
    {
        if (completionStatus is null || !completionStatus.StartsWith(AnsweredStatusPrefix, StringComparison.OrdinalIgnoreCase))
            return null;
        return int.TryParse(completionStatus.AsSpan(AnsweredStatusPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                   out var columns) && columns is >= 1 and <= SymbolComparisonCapability.MaxColumns
            ? columns * CreditsPerColumn
            : null;
    }

    /// <summary>The hold before the read: every listed symbol; null for the free more-than-three reply and other answers.</summary>
    public static decimal? RequiredCredits(ValidatedQueryFrame frame)
    {
        if (frame.CapabilityCode != SymbolComparisonCapability.Code) return null;
        var count = SymbolComparisonIntentRules.ParseSlot(frame.Value(QuerySlotType.MetricSet)).Count;
        return count is >= 2 and <= SymbolComparisonCapability.MaxColumns ? count * CreditsPerColumn : null;
    }
}

/// <summary>Reads one column. The infrastructure implementation gives each symbol its own scope, so columns run in parallel.</summary>
public interface ISymbolComparisonColumnReader
{
    /// <summary>Null when the symbol is no longer an eligible company.</summary>
    Task<SymbolComparisonColumn?> ReadAsync(string symbol, string correlationId, CancellationToken cancellationToken);
}
