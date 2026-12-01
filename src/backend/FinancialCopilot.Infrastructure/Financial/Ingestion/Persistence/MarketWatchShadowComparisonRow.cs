using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// Feature 177: one comparison of the TSETMC market watch with what the web service stored. Evidence for the
/// decision to switch the intraday source; removed after the configured retention.
/// </summary>
public sealed class MarketWatchShadowComparisonRow
{
    public const int MaximumSamples = 20;

    public Guid Id { get; set; }

    public DateTimeOffset ComparedAt { get; set; }

    /// <summary>Market (Tehran) date of the comparison.</summary>
    public DateOnly TradingDate { get; set; }

    /// <summary>The date the provider stated for its newest instrument.</summary>
    public DateOnly? ProviderDate { get; set; }

    /// <summary>"Full" or "Delta": the last read before the comparison.</summary>
    public string ReadKind { get; set; } = string.Empty;

    public int ReadDurationMs { get; set; }

    /// <summary>Instruments the session holds.</summary>
    public int InstrumentsRead { get; set; }

    /// <summary>Rows of the last read that were unreadable or implausible.</summary>
    public int RowsSkipped { get; set; }

    /// <summary>Instruments both sources report with the same time.</summary>
    public int Matched { get; set; }

    public int Equal { get; set; }

    public int Different { get; set; }

    public int MarketWatchNewer { get; set; }

    public int WebServiceNewer { get; set; }

    /// <summary>Traded today in the market watch, no row of today from the web service.</summary>
    public int OnlyMarketWatch { get; set; }

    /// <summary>In the market watch without a trade today and without a row from the web service.</summary>
    public int OnlyMarketWatchNotTraded { get; set; }

    public int OnlyWebService { get; set; }

    public int BookLevelsCompared { get; set; }

    public int BookLevelsDifferent { get; set; }

    public int BandsCompared { get; set; }

    public int BandsDifferent { get; set; }

    /// <summary>JSON array of at most <see cref="MaximumSamples"/> differences.</summary>
    public string SampleDifferences { get; set; } = "[]";
}

public sealed class MarketWatchShadowComparisonRowConfiguration : IEntityTypeConfiguration<MarketWatchShadowComparisonRow>
{
    public void Configure(EntityTypeBuilder<MarketWatchShadowComparisonRow> builder)
    {
        builder.ToTable("MarketWatchShadowComparisons");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.ComparedAt);
        builder.Property(row => row.ReadKind).HasMaxLength(16);
        builder.Property(row => row.SampleDifferences).HasColumnType("jsonb").IsRequired();
    }
}
