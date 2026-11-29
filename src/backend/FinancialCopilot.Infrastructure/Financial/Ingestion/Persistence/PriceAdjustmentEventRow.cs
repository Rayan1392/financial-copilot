using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// One row of a provider's price-adjustment history and its state (Feature 169). Rows are never
/// deleted: a changed row is superseded by a new revision, a vanished one is marked missing.
/// Raw trade rows are never touched by adjustments; adjusted prices are computed on read.
/// </summary>
public sealed class PriceAdjustmentEventRow
{
    public const string TsetmcAdjPriceSource = "TsetmcAdjPrice";

    public Guid Id { get; set; }

    /// <summary>Source of the row; only <see cref="TsetmcAdjPriceSource"/> today.</summary>
    public string Source { get; set; } = TsetmcAdjPriceSource;

    /// <summary>Provider flow the row came from (AdjPrice: 1 TSE, 2 IFB, 3 futures, 4 IFB base market).</summary>
    public short Flow { get; set; }

    public long InsCode { get; set; }

    /// <summary>Null until the instrument catalog knows the code; resolved by a later sync.</summary>
    public Guid? TradingInstrumentId { get; set; }

    /// <summary>Provider's date of the row (AdjPrice DEven).</summary>
    public DateOnly SourceDate { get; set; }

    /// <summary>Position of the row inside its (InsCode, SourceDate) group, from 0.</summary>
    public int GroupOrdinal { get; set; }

    /// <summary>First trading day whose prices reflect the event; null until the boundary rule is coded.</summary>
    public DateOnly? ExDate { get; set; }

    /// <summary>AdjPrice PClosing.</summary>
    public decimal AdjustedPrice { get; set; }

    /// <summary>AdjPrice PClosingNoAdj.</summary>
    public decimal UnadjustedPrice { get; set; }

    /// <summary>AdjustedPrice ÷ UnadjustedPrice (12 significant digits); null when a price is not positive.</summary>
    public decimal? Factor { get; set; }

    /// <summary>Name of <c>PriceAdjustmentEventStatus</c>.</summary>
    public string Status { get; set; } = string.Empty;

    public int Revision { get; set; }

    public Guid? SupersedesId { get; set; }

    public string? VerificationNote { get; set; }

    public DateTimeOffset FirstSeenAt { get; set; }

    public DateTimeOffset LastSeenAt { get; set; }
}

public sealed class PriceAdjustmentEventRowConfiguration : IEntityTypeConfiguration<PriceAdjustmentEventRow>
{
    public void Configure(EntityTypeBuilder<PriceAdjustmentEventRow> builder)
    {
        builder.ToTable("PriceAdjustmentEvents", table =>
        {
            table.HasCheckConstraint("CK_PriceAdjustmentEvents_Status",
                "\"Status\" IN ('Pending', 'Verified', 'PartiallyVerified', 'Unverified', 'Mismatch', 'Conflict', 'Rejected', 'Superseded', 'MissingFromSource')");
            table.HasCheckConstraint("CK_PriceAdjustmentEvents_Revision", "\"Revision\" >= 1 AND \"GroupOrdinal\" >= 0");
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Source).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(24).IsRequired();
        builder.Property(row => row.VerificationNote).HasMaxLength(512);
        builder.Property(row => row.AdjustedPrice).HasPrecision(24, 4);
        builder.Property(row => row.UnadjustedPrice).HasPrecision(24, 4);
        builder.Property(row => row.Factor).HasPrecision(24, 12);
        // Flow is part of the natural key: an instrument that moves between markets may be reported
        // by two flows, and each flow is reconciled on its own.
        builder.HasIndex(row => new
            {
                row.Source, row.Flow, row.InsCode, row.SourceDate, row.GroupOrdinal, row.Revision
            })
            .IsUnique();
        builder.HasIndex(row => new { row.TradingInstrumentId, row.ExDate });
        builder.HasIndex(row => row.Status);
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.TradingInstrumentId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
