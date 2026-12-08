namespace FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;

/// <summary>BUG-133: the Codal letter a monthly report belongs to — when it was published and whether it was a correction.</summary>
public sealed record CodalReportPublication(long TracingNo, DateTimeOffset PublishedAtUtc, bool IsCorrection);

/// <summary>BUG-133: how a live report is announced once its lateness is known.</summary>
public enum ReportDeliveryClass
{
    /// <summary>On time, or no Codal letter is known: announced as before.</summary>
    Normal,

    /// <summary>Received after the late limit: announced with a line that says so.</summary>
    Late,

    /// <summary>Received after the suppress limit: evaluated (the market median stays complete) but never announced or charged.</summary>
    Suppressed
}

public sealed record LateReportThresholds
{
    public LateReportThresholds(int lateAfterHours, int suppressAfterDays)
    {
        if (lateAfterHours < 1) throw new ArgumentOutOfRangeException(nameof(lateAfterHours));
        if (suppressAfterDays * 24 <= lateAfterHours) throw new ArgumentOutOfRangeException(nameof(suppressAfterDays));
        LateAfterHours = lateAfterHours;
        SuppressAfterDays = suppressAfterDays;
    }

    public int LateAfterHours { get; }

    public int SuppressAfterDays { get; }
}

/// <summary>The lateness of a report: its Codal letter (if known), the hours between publication and receipt, and the delivery class.</summary>
public sealed record ReportTimeliness(CodalReportPublication? Publication, int? LateHours, ReportDeliveryClass Delivery)
{
    public static readonly ReportTimeliness Unknown = new(null, null, ReportDeliveryClass.Normal);
}

/// <summary>
/// BUG-133 (owner decision 2026-12-08): received within <see cref="LateReportThresholds.LateAfterHours"/> of its Codal
/// publication → normal; within <see cref="LateReportThresholds.SuppressAfterDays"/> → announced as late; later → not
/// announced. A report without a known letter keeps the behaviour from before the change (normal).
/// </summary>
public static class LateReportPolicy
{
    public static ReportTimeliness Classify(
        CodalReportPublication? publication, DateTimeOffset receivedAtUtc, LateReportThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (publication is null) return ReportTimeliness.Unknown;

        var delay = receivedAtUtc - publication.PublishedAtUtc;
        var hours = delay <= TimeSpan.Zero ? 0 : (int)Math.Min(int.MaxValue, Math.Floor(delay.TotalHours));
        var delivery = delay > TimeSpan.FromDays(thresholds.SuppressAfterDays) ? ReportDeliveryClass.Suppressed
            : delay > TimeSpan.FromHours(thresholds.LateAfterHours) ? ReportDeliveryClass.Late
            : ReportDeliveryClass.Normal;
        return new ReportTimeliness(publication, hours, delivery);
    }
}
