using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// A change of an option contract's terms seen by the contract sync (Feature 169): the exchange adjusts
/// strike and contract size after a capital increase or dividend of the underlying.
/// </summary>
public sealed class OptionContractTermChangeRow
{
    public Guid Id { get; set; }

    public Guid TradingInstrumentId { get; set; }

    public DateTimeOffset ObservedAt { get; set; }

    public decimal OldStrikePrice { get; set; }

    public decimal NewStrikePrice { get; set; }

    public int OldContractSize { get; set; }

    public int NewContractSize { get; set; }

    public DateOnly OldExpiryDate { get; set; }

    public DateOnly NewExpiryDate { get; set; }
}

public sealed class OptionContractTermChangeRowConfiguration : IEntityTypeConfiguration<OptionContractTermChangeRow>
{
    public void Configure(EntityTypeBuilder<OptionContractTermChangeRow> builder)
    {
        builder.ToTable("OptionContractTermChanges");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.TradingInstrumentId, row.ObservedAt });
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.TradingInstrumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// Governed history of the annual risk-free rate used to value options (Feature 169). Rows are never
/// changed: a correction for the same date is a newer row, and the latest row effective on a date wins.
/// </summary>
public sealed class RiskFreeRateRow
{
    public static readonly Guid SeedId = Guid.Parse("5b0f4d0e-3c55-4f0e-9a52-169000000001");

    public Guid Id { get; set; }

    public DateOnly EffectiveFrom { get; set; }

    /// <summary>Annual effective (compounded) rate as a fraction: 0.415 is 41.5%.</summary>
    public decimal AnnualEffectiveRate { get; set; }

    public string Source { get; set; } = string.Empty;

    public string SetBy { get; set; } = string.Empty;

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class RiskFreeRateRowConfiguration : IEntityTypeConfiguration<RiskFreeRateRow>
{
    public void Configure(EntityTypeBuilder<RiskFreeRateRow> builder)
    {
        builder.ToTable("RiskFreeRates", table =>
            table.HasCheckConstraint("CK_RiskFreeRates_Rate", "\"AnnualEffectiveRate\" >= 0 AND \"AnnualEffectiveRate\" <= 2"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.AnnualEffectiveRate).HasPrecision(9, 6);
        builder.Property(row => row.Source).HasMaxLength(128).IsRequired();
        builder.Property(row => row.SetBy).HasMaxLength(128).IsRequired();
        builder.Property(row => row.Note).HasMaxLength(512);
        builder.HasIndex(row => new { row.EffectiveFrom, row.CreatedAt });
        // OQ-178: the compounded yearly yield of fixed-income funds, the value Feature 168 used.
        builder.HasData(new RiskFreeRateRow
        {
            Id = RiskFreeRateRow.SeedId,
            EffectiveFrom = new DateOnly(2026, 11, 28),
            AnnualEffectiveRate = 0.415m,
            Source = "OQ-178 fixed-income fund yield",
            SetBy = "seed",
            Note = "Initial value, as configured for Feature 168.",
            CreatedAt = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)
        });
    }
}
