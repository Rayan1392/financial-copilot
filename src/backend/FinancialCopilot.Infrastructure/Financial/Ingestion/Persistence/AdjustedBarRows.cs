using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// One build of an instrument's adjusted bars (Feature 199 B5). The current generation has no
/// <see cref="SupersededAt"/> (at most one per instrument, filtered unique index); superseded ones are kept for
/// "as published" reads and are never edited or purged.
/// </summary>
public sealed class AdjustedBarGenerationRow
{
    public long InsCode { get; set; }

    public int Generation { get; set; }

    /// <summary>SHA-256 (hex) of the applied adjustment; see <c>AdjustedBarRefresher.DataVersion</c>.</summary>
    public string DataVersion { get; set; } = string.Empty;

    /// <summary>The as-of date of the adjustment (no event after it is applied); moves forward when days are appended.</summary>
    public DateOnly AsOf { get; set; }

    public int Bars { get; set; }

    public DateOnly FirstDate { get; set; }

    public DateOnly LastDate { get; set; }

    /// <summary>Why this generation was built (first build, adjustment changed, forced …).</summary>
    public string? Reason { get; set; }

    public DateTimeOffset BuiltAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? SupersededAt { get; set; }
}

/// <summary>An adjusted daily bar of one generation, with the raw values it was built from. Never edited.</summary>
public sealed class AdjustedDailyBarRow
{
    public long Id { get; set; }
    public long InsCode { get; set; }
    public int Generation { get; set; }
    public DateOnly TradingDate { get; set; }

    public decimal? RawOpen { get; set; }
    public decimal? RawHigh { get; set; }
    public decimal? RawLow { get; set; }
    public decimal RawClose { get; set; }
    public decimal? RawLast { get; set; }
    public decimal? RawYesterday { get; set; }
    public long RawVolume { get; set; }
    public long? RawTrades { get; set; }

    public decimal Factor { get; set; }
    public decimal VolumeFactor { get; set; }

    public decimal? Open { get; set; }
    public decimal? High { get; set; }
    public decimal? Low { get; set; }
    public decimal Close { get; set; }
    public decimal? Last { get; set; }
    public long Volume { get; set; }

    /// <summary><c>BarFactFlags</c> as an integer.</summary>
    public int FactFlags { get; set; }

    /// <summary><c>BarDefectFlags</c> as an integer.</summary>
    public int DefectFlags { get; set; }
}

public sealed class AdjustedBarGenerationRowConfiguration : IEntityTypeConfiguration<AdjustedBarGenerationRow>
{
    public void Configure(EntityTypeBuilder<AdjustedBarGenerationRow> builder)
    {
        builder.ToTable("AdjustedBarGenerations");
        builder.HasKey(row => new { row.InsCode, row.Generation });
        builder.Property(row => row.DataVersion).HasMaxLength(64).IsRequired();
        builder.Property(row => row.Reason).HasMaxLength(200);
        builder.HasIndex(row => row.InsCode).IsUnique().HasFilter("\"SupersededAt\" IS NULL");
    }
}

public sealed class AdjustedDailyBarRowConfiguration : IEntityTypeConfiguration<AdjustedDailyBarRow>
{
    public void Configure(EntityTypeBuilder<AdjustedDailyBarRow> builder)
    {
        builder.ToTable("AdjustedDailyBars");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => new { row.InsCode, row.Generation, row.TradingDate }).IsUnique();

        // Factors are long products; unconstrained numeric keeps them exact so a re-read compares equal.
        foreach (var property in new[] { nameof(AdjustedDailyBarRow.Factor), nameof(AdjustedDailyBarRow.VolumeFactor) })
            builder.Property(property).HasColumnType("numeric");
        foreach (var property in new[]
                 {
                     nameof(AdjustedDailyBarRow.RawOpen), nameof(AdjustedDailyBarRow.RawHigh), nameof(AdjustedDailyBarRow.RawLow),
                     nameof(AdjustedDailyBarRow.RawClose), nameof(AdjustedDailyBarRow.RawLast), nameof(AdjustedDailyBarRow.RawYesterday)
                 })
            builder.Property(property).HasPrecision(20, 4);
        foreach (var property in new[]
                 {
                     nameof(AdjustedDailyBarRow.Open), nameof(AdjustedDailyBarRow.High), nameof(AdjustedDailyBarRow.Low),
                     nameof(AdjustedDailyBarRow.Close), nameof(AdjustedDailyBarRow.Last)
                 })
            builder.Property(property).HasPrecision(24, 4);
    }
}
