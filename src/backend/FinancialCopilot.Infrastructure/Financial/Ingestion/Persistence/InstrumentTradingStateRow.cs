using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Price band and trading status of one instrument on one market day (Feature 169). Kept for option
/// contracts and their underlyings; the day's row is updated while the market is open. Kept for two years.
/// </summary>
public sealed class InstrumentTradingStateRow
{
    public const int RetentionDays = 730;

    public Guid Id { get; set; }

    public Guid TradingInstrumentId { get; set; }

    /// <summary>Market (Tehran) date the row was observed for.</summary>
    public DateOnly TradingDate { get; set; }

    public decimal? LowerLimit { get; set; }

    public decimal? UpperLimit { get; set; }

    /// <summary>Provider's date of the band (StaticThresholds DEven).</summary>
    public DateOnly? BandDate { get; set; }

    /// <summary>Provider's state code (InstrumentsState CEtaval).</summary>
    public string? StatusCode { get; set; }

    /// <summary>Name of <c>InstrumentTradingStatus</c>.</summary>
    public string? Status { get; set; }

    /// <summary>Provider's date of the last status change (InstrumentsState DEven).</summary>
    public DateOnly? StatusSince { get; set; }

    public DateTimeOffset ObservedAt { get; set; }
}

public sealed class InstrumentTradingStateRowConfiguration : IEntityTypeConfiguration<InstrumentTradingStateRow>
{
    public void Configure(EntityTypeBuilder<InstrumentTradingStateRow> builder)
    {
        builder.ToTable("InstrumentTradingStates", table =>
            table.HasCheckConstraint("CK_InstrumentTradingStates_Band",
                "\"LowerLimit\" IS NULL OR \"UpperLimit\" IS NULL OR (\"LowerLimit\" > 0 AND \"UpperLimit\" >= \"LowerLimit\")"));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.StatusCode).HasMaxLength(8);
        builder.Property(row => row.Status).HasMaxLength(24);
        builder.HasIndex(row => new { row.TradingInstrumentId, row.TradingDate }).IsUnique();
        builder.HasIndex(row => row.TradingDate);
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.TradingInstrumentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
