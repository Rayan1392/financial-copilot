using FinancialCopilot.Domain.Financial.Ime;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// Feature 205 Slice B, section <c>ImeSalesPreview</c>. <see cref="Enabled"/> gates the user surfaces of Slice C
/// (chat answer, monthly-answer row, MCP tool) and stays off; the admin preview works regardless.
/// </summary>
public sealed class ImeSalesPreviewOptions
{
    public const string SectionName = "ImeSalesPreview";

    public bool Enabled { get; init; }

    public int CalibrationMonths { get; init; } = 6;

    public int MinCalibrationMonths { get; init; } = 3;

    public decimal MaxShareSpread { get; init; } = 1.6m;

    public int MinElapsedTradingDays { get; init; } = 5;

    public int CalibrationLookbackMonths { get; init; } = 12;

    public bool IsValid =>
        CalibrationMonths is >= 1 and <= 24 && MinCalibrationMonths >= 1 && MinCalibrationMonths <= CalibrationMonths &&
        MaxShareSpread >= 1m && MinElapsedTradingDays >= 1 && CalibrationLookbackMonths >= CalibrationMonths;

    public ImeSalesPreviewThresholds ToThresholds() =>
        new(CalibrationMonths, MinCalibrationMonths, MaxShareSpread, MinElapsedTradingDays, CalibrationLookbackMonths);
}
