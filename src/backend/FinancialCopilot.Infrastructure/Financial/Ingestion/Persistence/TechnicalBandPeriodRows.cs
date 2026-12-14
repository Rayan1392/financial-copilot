using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// A daily band percent of one market (ISIN prefix of the normal board) for a period (Feature 199 B13), derived by a
/// band sampling run and applied by an administrator. Applying again supersedes a market's rows; they are never deleted.
/// </summary>
public sealed class TechnicalBandPeriodRow
{
    public Guid Id { get; set; }
    public string Market { get; set; } = string.Empty;
    public DateOnly From { get; set; }
    public DateOnly? To { get; set; }
    public decimal Percent { get; set; }
    public string Source { get; set; } = string.Empty;
    public string AppliedBy { get; set; } = string.Empty;
    public DateTimeOffset AppliedAt { get; set; }
    public DateTimeOffset? SupersededAt { get; set; }
}

public sealed class TechnicalBandPeriodRowConfiguration : IEntityTypeConfiguration<TechnicalBandPeriodRow>
{
    public void Configure(EntityTypeBuilder<TechnicalBandPeriodRow> builder)
    {
        builder.ToTable("TechnicalBandPeriods");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Market).HasMaxLength(8);
        builder.Property(row => row.Percent).HasPrecision(6, 3);
        builder.Property(row => row.Source).HasMaxLength(128);
        builder.Property(row => row.AppliedBy).HasMaxLength(256);
        builder.HasIndex(row => new { row.Market, row.SupersededAt });
    }
}
