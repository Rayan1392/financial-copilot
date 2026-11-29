namespace FinancialCopilot.Domain.Financial.Options.RiskFreeRates;

public enum RiskFreeRateRejection
{
    None,
    RateOutOfRange,
    MissingEffectiveDate,
    MissingSource,
    SourceTooLong,
    NoteTooLong
}

/// <summary>
/// The annual effective (compounded) risk-free rate in force from a date (Feature 169). The pricing
/// kernel works with the continuously compounded rate ln(1 + annual rate).
/// </summary>
public sealed record RiskFreeRate
{
    public const decimal MaximumAnnualRate = 2m;
    public const int MaximumSourceLength = 128;
    public const int MaximumNoteLength = 512;

    private RiskFreeRate(decimal annualEffectiveRate, DateOnly effectiveFrom, string source, string? note)
    {
        AnnualEffectiveRate = annualEffectiveRate;
        EffectiveFrom = effectiveFrom;
        Source = source;
        Note = note;
    }

    /// <summary>As a fraction: 0.415 is 41.5% a year.</summary>
    public decimal AnnualEffectiveRate { get; }

    public DateOnly EffectiveFrom { get; }

    public string Source { get; }

    public string? Note { get; }

    public double ContinuouslyCompoundedRate => Math.Log(1 + (double)AnnualEffectiveRate);

    public static RiskFreeRateRejection TryCreate(
        decimal annualEffectiveRate,
        DateOnly effectiveFrom,
        string? source,
        string? note,
        out RiskFreeRate? rate)
    {
        rate = null;
        var trimmedSource = source?.Trim() ?? string.Empty;
        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        var rejection =
            annualEffectiveRate is < 0 or > MaximumAnnualRate ? RiskFreeRateRejection.RateOutOfRange
            : effectiveFrom == default ? RiskFreeRateRejection.MissingEffectiveDate
            : trimmedSource.Length == 0 ? RiskFreeRateRejection.MissingSource
            : trimmedSource.Length > MaximumSourceLength ? RiskFreeRateRejection.SourceTooLong
            : trimmedNote?.Length > MaximumNoteLength ? RiskFreeRateRejection.NoteTooLong
            : RiskFreeRateRejection.None;
        if (rejection == RiskFreeRateRejection.None)
            rate = new RiskFreeRate(annualEffectiveRate, effectiveFrom, trimmedSource, trimmedNote);
        return rejection;
    }

    /// <summary>Rebuilds a stored rate; stored rows passed the same rules when they were written.</summary>
    public static RiskFreeRate FromStored(decimal annualEffectiveRate, DateOnly effectiveFrom, string source, string? note) =>
        new(annualEffectiveRate, effectiveFrom, source, note);
}
