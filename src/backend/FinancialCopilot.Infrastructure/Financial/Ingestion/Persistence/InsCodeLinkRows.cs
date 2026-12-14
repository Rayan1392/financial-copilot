using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// A proposed continuation of one TSETMC instrument code by another (Feature 199 B10). Created by a scan; only an
/// administrator's decision changes <see cref="Status"/>. Never deleted.
/// </summary>
public sealed class InsCodeLinkRow
{
    public Guid Id { get; set; }
    public string Symbol { get; set; } = string.Empty;

    public long OldInsCode { get; set; }
    public string OldSource { get; set; } = string.Empty;
    public DateOnly OldFirstDay { get; set; }
    public DateOnly OldLastDay { get; set; }
    public int OldBars { get; set; }
    public decimal OldLastClose { get; set; }

    public long NewInsCode { get; set; }
    public string NewSource { get; set; } = string.Empty;
    public DateOnly NewFirstDay { get; set; }
    public DateOnly NewLastDay { get; set; }
    public int NewBars { get; set; }
    public decimal? NewFirstYesterday { get; set; }
    public decimal NewFirstClose { get; set; }

    public int GapCalendarDays { get; set; }
    public decimal? BaseChangePercent { get; set; }
    public decimal FirstCloseChangePercent { get; set; }
    public string Evidence { get; set; } = string.Empty;

    /// <summary>Proposed, Confirmed or Rejected.</summary>
    public string Status { get; set; } = string.Empty;

    public DateTimeOffset ProposedAt { get; set; }
    public DateTimeOffset LastScannedAt { get; set; }

    /// <summary>False when the latest scan no longer found this pair (data changed); the row and its decision stay.</summary>
    public bool StillProposedByLastScan { get; set; }

    public DateTimeOffset? DecidedAt { get; set; }
    public string? DecidedBy { get; set; }
    public string? DecisionNote { get; set; }
}

/// <summary>Append-only log of decisions on <see cref="InsCodeLinkRow"/> (who, when, what, why).</summary>
public sealed class InsCodeLinkDecisionRow
{
    public long Id { get; set; }
    public Guid LinkId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTimeOffset DecidedAt { get; set; }
}

public sealed class InsCodeLinkRowConfiguration : IEntityTypeConfiguration<InsCodeLinkRow>
{
    public void Configure(EntityTypeBuilder<InsCodeLinkRow> builder)
    {
        builder.ToTable("InsCodeLinks");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Symbol).HasMaxLength(64);
        builder.Property(row => row.OldSource).HasMaxLength(16);
        builder.Property(row => row.NewSource).HasMaxLength(16);
        builder.Property(row => row.Evidence).HasMaxLength(32);
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.DecidedBy).HasMaxLength(256);
        builder.Property(row => row.DecisionNote).HasMaxLength(500);
        builder.Property(row => row.OldLastClose).HasPrecision(20, 4);
        builder.Property(row => row.NewFirstYesterday).HasPrecision(20, 4);
        builder.Property(row => row.NewFirstClose).HasPrecision(20, 4);
        builder.Property(row => row.BaseChangePercent).HasPrecision(12, 3);
        builder.Property(row => row.FirstCloseChangePercent).HasPrecision(12, 3);
        builder.HasIndex(row => new { row.OldInsCode, row.NewInsCode }).IsUnique();
        builder.HasIndex(row => row.Status);
    }
}

public sealed class InsCodeLinkDecisionRowConfiguration : IEntityTypeConfiguration<InsCodeLinkDecisionRow>
{
    public void Configure(EntityTypeBuilder<InsCodeLinkDecisionRow> builder)
    {
        builder.ToTable("InsCodeLinkDecisions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.Actor).HasMaxLength(256);
        builder.Property(row => row.Note).HasMaxLength(500);
        builder.HasIndex(row => new { row.LinkId, row.DecidedAt });
        builder.HasOne<InsCodeLinkRow>().WithMany().HasForeignKey(row => row.LinkId).OnDelete(DeleteBehavior.Restrict);
    }
}
