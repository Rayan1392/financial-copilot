using FinancialCopilot.Application.FinancialData.Ime;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// Feature 205 Slice A settings, section <c>ImeTrades</c>. All switches default off: nothing calls IME until the
/// owner turns them on after the reachability check from the prod host (task A0).
/// </summary>
public sealed class ImeTradesOptions
{
    public const string SectionName = "ImeTrades";

    /// <summary>Daily afternoon and morning reads and the raw-body purge.</summary>
    public bool Enabled { get; init; }

    /// <summary>Lets the backfill worker process a run an administrator started.</summary>
    public bool BackfillEnabled { get; init; }

    public string BaseUrl { get; init; } = "https://www.ime.co.ir/";

    public string TradesPath { get; init; } = "subsystems/ime/services/home/imedata.asmx/GetAmareMoamelatList";

    /// <summary>Export statistics («آمار معاملات صادراتی»), read with a GET.</summary>
    public string ExportPath { get; init; } = "subsystems/ime/fiziki/export.ashx";

    /// <summary>Whether the daily schedule also reads the export statistics.</summary>
    public bool ExportEnabled { get; init; } = true;

    public int RequestTimeoutSeconds { get; init; } = 30;

    public int MaxRetries { get; init; } = 3;

    public int RetryDelayMilliseconds { get; init; } = 2000;

    /// <summary>A month is about 4.5 MB; larger bodies are refused rather than buffered.</summary>
    public int MaxResponseBytes { get; init; } = 32 * 1024 * 1024;

    /// <summary>Tehran time of the read of today's trades (Saturday–Wednesday).</summary>
    public string AfternoonReadTehran { get; init; } = "15:00";

    /// <summary>Tehran time of the read of the three previous days (late rows and corrections).</summary>
    public string MorningReadTehran { get; init; } = "08:00";

    public int ScheduleRetryMinutes { get; init; } = 15;

    public int ScheduleMaxAttemptsPerSlot { get; init; } = 4;

    public int RawBodyRetentionDays { get; init; } = 90;

    public int BackfillEarliestYearMonth { get; init; } = 140001;

    public int BackfillPauseSeconds { get; init; } = 5;

    public int BackfillMaxAttemptsPerMonth { get; init; } = 3;

    public int BackfillRetryAfterMinutes { get; init; } = 10;

    /// <summary>Tehran windows (Saturday–Wednesday) without backfill calls: the trading session.</summary>
    public string[] BackfillQuietWindowsTehran { get; init; } = ["08:30-14:00"];

    public TimeOnly AfternoonRead => TimeOnly.ParseExact(AfternoonReadTehran, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public TimeOnly MorningRead => TimeOnly.ParseExact(MorningReadTehran, "HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    public bool IsValid =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && BaseUrl.EndsWith('/') &&
        !string.IsNullOrWhiteSpace(TradesPath) && !TradesPath.StartsWith('/') &&
        !string.IsNullOrWhiteSpace(ExportPath) && !ExportPath.StartsWith('/') && !ExportPath.Contains('?') &&
        RequestTimeoutSeconds is >= 5 and <= 120 && MaxRetries is >= 0 and <= 5 && RetryDelayMilliseconds is >= 0 and <= 60_000 &&
        MaxResponseBytes >= 1024 * 1024 && ScheduleRetryMinutes is >= 5 and <= 180 && ScheduleMaxAttemptsPerSlot is >= 1 and <= 10 &&
        RawBodyRetentionDays >= 1 && ImeShamsiDate.IsValidYearMonth(BackfillEarliestYearMonth) && BackfillEarliestYearMonth >= 138706 &&
        BackfillPauseSeconds is >= 1 and <= 600 && BackfillMaxAttemptsPerMonth is >= 1 and <= 10 && BackfillRetryAfterMinutes >= 1 &&
        IsTime(AfternoonReadTehran) && IsTime(MorningReadTehran) && QuietWindowsAreValid;

    public IReadOnlyList<(TimeOnly Start, TimeOnly End)> QuietWindows() =>
        BackfillQuietWindowsTehran.Select(ParseWindow).ToList();

    public ImeBackfillSettings ToBackfillSettings() =>
        new(BackfillEarliestYearMonth, BackfillMaxAttemptsPerMonth, TimeSpan.FromMinutes(BackfillRetryAfterMinutes), QuietWindows());

    private bool QuietWindowsAreValid
    {
        get
        {
            try
            {
                _ = QuietWindows();
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    private static bool IsTime(string value) =>
        TimeOnly.TryParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);

    private static (TimeOnly Start, TimeOnly End) ParseWindow(string window)
    {
        var parts = window.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !IsTime(parts[0]) || !IsTime(parts[1]))
            throw new FormatException($"Quiet window '{window}' must be HH:mm-HH:mm.");
        var start = TimeOnly.ParseExact(parts[0], "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        var end = TimeOnly.ParseExact(parts[1], "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        return end > start ? (start, end) : throw new FormatException($"Quiet window '{window}' ends before it starts.");
    }
}
