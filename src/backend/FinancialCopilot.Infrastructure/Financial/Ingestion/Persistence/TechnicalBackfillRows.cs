using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// One historical backfill run (Feature 199 phase 0, B2). The worker reads the active row, advances
/// <see cref="Cursor"/> after each date, and stores the counters, so a restart resumes where it stopped. At most one
/// row is <see cref="Active"/> (filtered unique index). Never purged.
/// </summary>
public sealed class HistoricalBackfillRunRow
{
    public const int MaxFailedDatesStored = 200;

    public Guid Id { get; set; }

    /// <summary>Name of <c>HistoricalBackfillStatus</c>.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>True while Queued, Running or CancelRequested.</summary>
    public bool Active { get; set; }

    public bool DryRun { get; set; }

    /// <summary>Also fill empty open/high/low on existing direct-feed rows (never changes a stored value).</summary>
    public bool FillMissingOhlc { get; set; }

    /// <summary>
    /// BUG-147: replace stored direct-feed index values that differ from IndexB2's official close (old value kept as
    /// a discrepancy row, which is then always stored).
    /// </summary>
    public bool ReplaceIndexValues { get; set; }

    public DateOnly FromDate { get; set; }

    public DateOnly ToDate { get; set; }

    /// <summary>Last date fully read (and, outside a dry run, stored); null before the first.</summary>
    public DateOnly? Cursor { get; set; }

    public string RequestedBy { get; set; } = string.Empty;

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public int Calls { get; set; }

    public int DatesProcessed { get; set; }

    public int TradingDays { get; set; }

    public int Holidays { get; set; }

    public int FailedDates { get; set; }

    /// <summary>Comma-separated yyyy-MM-dd of dates skipped after failed calls (first <see cref="MaxFailedDatesStored"/>).</summary>
    public string FailedDateList { get; set; } = string.Empty;

    public int TradeRowsFetched { get; set; }

    public int TradeRowsInserted { get; set; }

    public int TradeRowsExisting { get; set; }

    /// <summary>Existing direct-feed rows whose empty open/high/low were filled (<see cref="FillMissingOhlc"/>).</summary>
    public int TradeRowsOhlcFilled { get; set; }

    public int IndexRowsFetched { get; set; }

    public int IndexRowsInserted { get; set; }

    public int IndexRowsExisting { get; set; }

    public int IndexRowsReplaced { get; set; }

    public int OrphanRows { get; set; }

    public int Discrepancies { get; set; }

    /// <summary>Failed attempts on the date after <see cref="Cursor"/>; reset when a date is read.</summary>
    public int CurrentDateAttempts { get; set; }

    /// <summary>After a failed date, the worker waits until this instant before trying again.</summary>
    public DateTimeOffset? RetryAfter { get; set; }

    /// <summary>
    /// Set by an administrator's cancel (one-column update); the worker never writes it, so its own saves cannot lose
    /// the request. The worker stops before its next date.
    /// </summary>
    public DateTimeOffset? CancelRequestedAt { get; set; }

    public string? CancelRequestedBy { get; set; }

    public string? Error { get; set; }
}

public sealed class HistoricalBackfillRunRowConfiguration : IEntityTypeConfiguration<HistoricalBackfillRunRow>
{
    public void Configure(EntityTypeBuilder<HistoricalBackfillRunRow> builder)
    {
        builder.ToTable("HistoricalBackfillRuns", table =>
            table.HasCheckConstraint("CK_HistoricalBackfillRuns_Range", "\"FromDate\" <= \"ToDate\""));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Status).HasMaxLength(24);
        builder.Property(row => row.RequestedBy).HasMaxLength(256);
        builder.Property(row => row.FailedDateList).HasMaxLength(2400);
        builder.Property(row => row.CancelRequestedBy).HasMaxLength(256);
        builder.Property(row => row.Error).HasMaxLength(2000);
        builder.HasIndex(row => row.Active).IsUnique().HasFilter("\"Active\"");
        builder.HasIndex(row => row.RequestedAt);
    }
}

/// <summary>
/// A stored value that differs from the provider's value for the same instrument and day. The backfill never
/// overwrites; it records the difference here (capped per run). Never purged.
/// </summary>
public sealed class HistoricalBackfillDiscrepancyRow
{
    public const int FieldMaxLength = 24;

    public long Id { get; set; }

    public Guid RunId { get; set; }

    /// <summary>Trade or Index.</summary>
    public string Kind { get; set; } = string.Empty;

    public long InsCode { get; set; }

    public DateOnly TradingDate { get; set; }

    public string Field { get; set; } = string.Empty;

    /// <summary>Provider name of the stored row the value came from.</summary>
    public string ExistingProvider { get; set; } = string.Empty;

    public decimal? StoredValue { get; set; }

    public decimal? ProviderValue { get; set; }

    public DateTimeOffset ObservedAt { get; set; }
}

public sealed class HistoricalBackfillDiscrepancyRowConfiguration : IEntityTypeConfiguration<HistoricalBackfillDiscrepancyRow>
{
    public void Configure(EntityTypeBuilder<HistoricalBackfillDiscrepancyRow> builder)
    {
        builder.ToTable("HistoricalBackfillDiscrepancies");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Kind).HasMaxLength(8);
        builder.Property(row => row.Field).HasMaxLength(HistoricalBackfillDiscrepancyRow.FieldMaxLength);
        builder.Property(row => row.ExistingProvider).HasMaxLength(64);
        builder.HasIndex(row => new { row.RunId, row.TradingDate });
        builder.HasOne<HistoricalBackfillRunRow>()
            .WithMany()
            .HasForeignKey(row => row.RunId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// A historical daily row whose instrument code is not in <c>TradingInstruments</c> (delisted shares, expired
/// contracts, old funds). Kept apart so the instrument catalog (used for symbol lookups, e.g. fund portfolio
/// matching) does not fill with old, possibly duplicate symbols; phase 0 identity links (B10) and survivorship-safe
/// studies read it. Never purged.
/// </summary>
public sealed class HistoricalOrphanDailyBarRow
{
    public long Id { get; set; }

    /// <summary>Trade or Index.</summary>
    public string Kind { get; set; } = string.Empty;

    public long InsCode { get; set; }

    public DateOnly TradingDate { get; set; }

    /// <summary>Provider symbol (LVal18AFC) when the response carries one.</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>Market flow of the response (null for indices).</summary>
    public byte? Flow { get; set; }

    public decimal? ClosingPrice { get; set; }

    public decimal? LastTradedPrice { get; set; }

    public decimal? PriceYesterday { get; set; }

    public decimal? PriceFirst { get; set; }

    public decimal? PriceMin { get; set; }

    public decimal? PriceMax { get; set; }

    public decimal? Volume { get; set; }

    public decimal? TotalCapital { get; set; }

    public decimal? TotalTransactions { get; set; }

    public string ProviderName { get; set; } = string.Empty;

    public DateTimeOffset ObservedAt { get; set; }
}

public sealed class HistoricalOrphanDailyBarRowConfiguration : IEntityTypeConfiguration<HistoricalOrphanDailyBarRow>
{
    public void Configure(EntityTypeBuilder<HistoricalOrphanDailyBarRow> builder)
    {
        builder.ToTable("HistoricalOrphanDailyBars");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Kind).HasMaxLength(8);
        builder.Property(row => row.Symbol).HasMaxLength(64);
        builder.Property(row => row.ProviderName).HasMaxLength(64);
        builder.HasIndex(row => new { row.Kind, row.InsCode, row.TradingDate }).IsUnique();
        builder.HasIndex(row => row.Symbol);
    }
}

/// <summary>
/// A weekday the backfill read: whether any market flow returned trades. A weekday without trades is a market
/// holiday (Feature 199 phase 0, FR 2). Never purged.
/// </summary>
public sealed class MarketCalendarDayRow
{
    public DateOnly TradingDate { get; set; }

    public bool HasTrades { get; set; }

    public int TradeRows { get; set; }

    public int IndexRows { get; set; }

    public DateTimeOffset CheckedAt { get; set; }
}

public sealed class MarketCalendarDayRowConfiguration : IEntityTypeConfiguration<MarketCalendarDayRow>
{
    public void Configure(EntityTypeBuilder<MarketCalendarDayRow> builder)
    {
        builder.ToTable("MarketCalendarDays");
        builder.HasKey(row => row.TradingDate);
    }
}
