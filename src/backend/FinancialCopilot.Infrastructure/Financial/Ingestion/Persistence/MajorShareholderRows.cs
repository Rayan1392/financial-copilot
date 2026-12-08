using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Feature 181: the whole major-shareholder list of one instrument on one Tehran day, stored only when it differs from
/// the latest earlier list (owner, Gate B 2026-12-03).
/// </summary>
public sealed class MajorShareholderSnapshotRow
{
    public Guid Id { get; set; }
    public Guid TradingInstrumentId { get; set; }
    public long InstrumentCode { get; set; }

    /// <summary>Tehran date of the read; the provider's latest list carries no date.</summary>
    public DateOnly ObservedOn { get; set; }

    public DateTimeOffset FetchedAt { get; set; }
    public string Fingerprint { get; set; } = string.Empty;
    public int HolderCount { get; set; }
    public decimal TotalPercent { get; set; }
    public Guid SyncRunId { get; set; }

    /// <summary>
    /// Change «history-backfill»: the provider's own date of a list read from the dated service; null for a list read
    /// from the latest service. For such a snapshot <see cref="ObservedOn"/> is the session the list follows.
    /// </summary>
    public DateOnly? ProviderDate { get; set; }

    /// <summary>
    /// Change 181 «latest-session-date» (BUG-102): the latest Tehran session after which this list was read and found
    /// the same; null until a run with a session confirms it. It never moves backward.
    /// </summary>
    public DateOnly? ConfirmedThrough { get; set; }

    public List<MajorShareholderHoldingRow> Holdings { get; set; } = [];
}

public sealed class MajorShareholderHoldingRow
{
    public Guid Id { get; set; }
    public Guid SnapshotId { get; set; }

    /// <summary>Display form: Persian letters, single spaces.</summary>
    public string HolderName { get; set; } = string.Empty;

    /// <summary>Matching key across days (no spaces or punctuation).</summary>
    public string HolderNameKey { get; set; } = string.Empty;

    public decimal NumberOfShares { get; set; }
    public decimal Percent { get; set; }
}

/// <summary>Feature 181: one run or one scheduled moment of the major-shareholder sync.</summary>
public sealed class MajorShareholderSyncRunRow
{
    public Guid Id { get; set; }
    public string Trigger { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public long? InstrumentCode { get; set; }

    /// <summary>The scheduled moment (UTC); null for manual runs. At most one row per moment.</summary>
    public DateTimeOffset? SlotAt { get; set; }

    public string RequestedBy { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    /// <summary>Newest date the provider had a list for (dated endpoint).</summary>
    public DateOnly? PublishedFor { get; set; }

    /// <summary>The session whose trades that list follows (OQ-332).</summary>
    public DateOnly? AfterSession { get; set; }

    public int Planned { get; set; }
    public int Processed { get; set; }
    public int Changed { get; set; }
    public int Unchanged { get; set; }
    public int Empty { get; set; }
    public int Failed { get; set; }
    public int Refused { get; set; }
    public int RowsDropped { get; set; }

    /// <summary>Change «dated-daily-read»: shares whose list for the published date was not out yet.</summary>
    public int Waiting { get; set; }

    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAt { get; set; }
    public string? LastError { get; set; }

    /// <summary>
    /// Change «partial-publication» (BUG-126): a repair run's request (sessions, dry run, check shares) as JSON; null for
    /// other runs.
    /// </summary>
    public string? RepairRequest { get; set; }

    /// <summary>Change «partial-publication»: a repair run's result per session as JSON.</summary>
    public string? RepairResults { get; set; }

    /// <summary>Change «history-backfill»: the first day a backfill asks for; null for other runs.</summary>
    public DateOnly? BackfillFrom { get; set; }

    /// <summary>The cursor of a backfill: instruments up to this code are done.</summary>
    public long? LastInstrumentCode { get; set; }

    /// <summary>How often a backfill was queued again after its worker vanished.</summary>
    public int Attempts { get; set; }

    public int SnapshotsStored { get; set; }
}

public sealed class MajorShareholderSnapshotRowConfiguration : IEntityTypeConfiguration<MajorShareholderSnapshotRow>
{
    public void Configure(EntityTypeBuilder<MajorShareholderSnapshotRow> builder)
    {
        builder.ToTable("MajorShareholderSnapshots");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.InstrumentCode, row.ObservedOn }).IsUnique();
        builder.HasIndex(row => row.TradingInstrumentId);
        builder.Property(row => row.Fingerprint).HasMaxLength(64).IsRequired();
        builder.Property(row => row.TotalPercent).HasPrecision(7, 3);
        builder.Property(row => row.ConfirmedThrough).HasColumnType("date").IsRequired(false);
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.TradingInstrumentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(row => row.Holdings)
            .WithOne()
            .HasForeignKey(row => row.SnapshotId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MajorShareholderHoldingRowConfiguration : IEntityTypeConfiguration<MajorShareholderHoldingRow>
{
    public void Configure(EntityTypeBuilder<MajorShareholderHoldingRow> builder)
    {
        builder.ToTable("MajorShareholderHoldings");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.SnapshotId);
        builder.HasIndex(row => row.HolderNameKey);
        builder.Property(row => row.HolderName).HasMaxLength(300).IsRequired();
        builder.Property(row => row.HolderNameKey).HasMaxLength(300).IsRequired();
        builder.Property(row => row.NumberOfShares).HasPrecision(24, 0);
        builder.Property(row => row.Percent).HasPrecision(7, 3);
    }
}

public sealed class MajorShareholderSyncRunRowConfiguration : IEntityTypeConfiguration<MajorShareholderSyncRunRow>
{
    /// <summary>The partial unique index that allows one queued or running all-symbols run at a time.</summary>
    public const string ActiveAllSymbolsIndex = "IX_MajorShareholderSyncRuns_ActiveAllSymbols";

    /// <summary>The partial unique index that allows one queued or running backfill at a time.</summary>
    public const string ActiveBackfillIndex = "IX_MajorShareholderSyncRuns_ActiveBackfill";

    public void Configure(EntityTypeBuilder<MajorShareholderSyncRunRow> builder)
    {
        builder.ToTable("MajorShareholderSyncRuns");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Trigger).HasMaxLength(16).IsRequired();
        builder.Property(row => row.Scope).HasMaxLength(16).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(16).IsRequired();
        builder.Property(row => row.RequestedBy).HasMaxLength(200).IsRequired();
        builder.Property(row => row.LeaseOwner).HasMaxLength(200);
        builder.Property(row => row.LastError).HasMaxLength(2000);
        builder.Property(row => row.RepairRequest).HasMaxLength(1000);
        builder.HasIndex(row => row.RequestedAt);
        builder.HasIndex(row => new { row.Status, row.RequestedAt });
        builder.HasIndex(row => row.SlotAt).IsUnique().HasFilter("\"SlotAt\" IS NOT NULL");
        builder.HasIndex(row => row.Scope)
            .HasDatabaseName(ActiveAllSymbolsIndex)
            .IsUnique()
            .HasFilter("\"Scope\" = 'AllSymbols' AND \"Status\" IN ('Queued', 'Running')");
        // A second index on the same column needs its own name in the model.
        builder.HasIndex(row => row.Scope, ActiveBackfillIndex)
            .IsUnique()
            .HasFilter("\"Scope\" = 'Backfill' AND \"Status\" IN ('Queued', 'Running')");
    }
}
