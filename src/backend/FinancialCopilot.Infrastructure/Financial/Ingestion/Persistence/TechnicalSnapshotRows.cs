using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Feature 199 phase 1 C1: one instrument's technical state on one bar, timeframe and basis. A new algorithm or data
/// version supersedes the current row (generation + 1); rows are never edited or deleted, so "as published" stays
/// reproducible (design §13.1). Rating columns are copied out of the payload for the scanner.
/// </summary>
public sealed class TechnicalDailySnapshotRow
{
    public Guid Id { get; set; }
    public long InsCode { get; set; }
    public DateOnly TradingDate { get; set; }
    public string Timeframe { get; set; } = string.Empty;
    public string Basis { get; set; } = string.Empty;
    public string AlgorithmVersion { get; set; } = string.Empty;
    public string DataVersion { get; set; } = string.Empty;
    public int Generation { get; set; }
    public int Bars { get; set; }
    public bool Eligible { get; set; }
    public int HaltMarketDays { get; set; }
    public double? Summary { get; set; }
    public string? SummaryLabel { get; set; }
    public bool SummaryNeedle { get; set; }
    public double? Oscillators { get; set; }
    public int OscillatorsPresent { get; set; }
    public int OscillatorsApplicable { get; set; }
    public bool OscillatorsNeedle { get; set; }
    public double? MovingAverages { get; set; }
    public int MovingAveragesPresent { get; set; }
    public int MovingAveragesApplicable { get; set; }
    public bool MovingAveragesNeedle { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
}

/// <summary>Feature 199 phase 1 C1: an MA crossing (append-only; a state change supersedes the row).</summary>
public sealed class TechnicalSignalRow
{
    public Guid Id { get; set; }
    public long InsCode { get; set; }
    public string Timeframe { get; set; } = string.Empty;
    public string Basis { get; set; } = string.Empty;
    public string SignalType { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public DateOnly OccurredOn { get; set; }
    public DateOnly? ConfirmedOn { get; set; }
    public bool Failed { get; set; }
    public double DistancePercent { get; set; }
    public string AlgorithmVersion { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
}

/// <summary>Feature 199 phase 1 C1: one snapshot job run (nightly or admin).</summary>
public sealed class TechnicalSnapshotRunRow
{
    /// <summary>BUG-155: admin triggers carry the actor id ("admin:{guid}:history60" is 52 chars); 32 rejected every admin run.</summary>
    public const int TriggerMaxLength = 128;

    public Guid Id { get; set; }
    public DateOnly AsOf { get; set; }
    public string Trigger { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int Instruments { get; set; }
    public int Written { get; set; }
    public int Unchanged { get; set; }
    public int NoBars { get; set; }
    public int Failed { get; set; }
    public int SignalsWritten { get; set; }
    public string FailuresJson { get; set; } = "[]";
    public string? Error { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
}

public sealed class TechnicalDailySnapshotRowConfiguration : IEntityTypeConfiguration<TechnicalDailySnapshotRow>
{
    public void Configure(EntityTypeBuilder<TechnicalDailySnapshotRow> builder)
    {
        builder.ToTable("TechnicalDailySnapshots");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Timeframe).HasMaxLength(8);
        builder.Property(row => row.Basis).HasMaxLength(8);
        builder.Property(row => row.AlgorithmVersion).HasMaxLength(16);
        builder.Property(row => row.DataVersion).HasMaxLength(32);
        builder.Property(row => row.SummaryLabel).HasMaxLength(16);
        // One current row per key: a concurrent writer (nightly job and an admin rebuild) fails instead of doubling it.
        builder.HasIndex(row => new { row.InsCode, row.TradingDate, row.Timeframe, row.Basis }).IsUnique().HasFilter("\"SupersededAt\" IS NULL");
        builder.HasIndex(row => new { row.InsCode, row.TradingDate, row.Timeframe, row.Basis, row.Generation }).IsUnique();
        builder.HasIndex(row => new { row.TradingDate, row.Timeframe, row.Basis, row.SupersededAt });
    }
}

public sealed class TechnicalSignalRowConfiguration : IEntityTypeConfiguration<TechnicalSignalRow>
{
    public void Configure(EntityTypeBuilder<TechnicalSignalRow> builder)
    {
        builder.ToTable("TechnicalSignals");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Timeframe).HasMaxLength(8);
        builder.Property(row => row.Basis).HasMaxLength(8);
        builder.Property(row => row.SignalType).HasMaxLength(32);
        builder.Property(row => row.Direction).HasMaxLength(8);
        builder.Property(row => row.AlgorithmVersion).HasMaxLength(16);
        builder.HasIndex(row => new { row.InsCode, row.Timeframe, row.Basis, row.SignalType, row.Direction, row.OccurredOn })
            .IsUnique().HasFilter("\"SupersededAt\" IS NULL");
        builder.HasIndex(row => new { row.OccurredOn, row.SignalType, row.SupersededAt });
    }
}

public sealed class TechnicalSnapshotRunRowConfiguration : IEntityTypeConfiguration<TechnicalSnapshotRunRow>
{
    public void Configure(EntityTypeBuilder<TechnicalSnapshotRunRow> builder)
    {
        builder.ToTable("TechnicalSnapshotRuns");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Trigger).HasMaxLength(TechnicalSnapshotRunRow.TriggerMaxLength);
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.Error).HasMaxLength(2000);
        builder.HasIndex(row => row.StartedAt);
    }
}
