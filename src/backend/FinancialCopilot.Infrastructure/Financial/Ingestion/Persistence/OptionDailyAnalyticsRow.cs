using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>
/// The figures of one option contract on one trading date (Feature 172): the daily snapshot behind the screener and
/// the implied volatility history. Figures are the rounded ones of the Feature 170 answer; a figure that could not be
/// computed is null (with its reason code where one exists), never zero. Rebuilt idempotently from source rows.
/// </summary>
public sealed class OptionDailyAnalyticsRow
{
    public const string EndOfDaySource = "EndOfDay";

    /// <summary>Computed later from the day's closing prices: no order book of that day exists.</summary>
    public const string BackfillSource = "Backfill";

    public Guid Id { get; set; }

    /// <summary>The contract's own instrument.</summary>
    public Guid TradingInstrumentId { get; set; }

    public Guid UnderlyingInstrumentId { get; set; }

    public DateOnly TradingDate { get; set; }

    // Terms as of the trading date, so a later exchange adjustment does not rewrite history.

    /// <summary>"Call" or "Put".</summary>
    public string Side { get; set; } = string.Empty;

    public decimal StrikePrice { get; set; }

    public int ContractSize { get; set; }

    public DateOnly ExpiryDate { get; set; }

    public decimal UnderlyingPrice { get; set; }

    /// <summary><c>mid</c>, <c>last_trade</c>, <c>close</c> (backfill) or <c>none</c>.</summary>
    public string PriceBasisKind { get; set; } = string.Empty;

    /// <summary>The market price of the basis; null when there is none.</summary>
    public decimal? Price { get; set; }

    public decimal? Bid { get; set; }

    public decimal? Ask { get; set; }

    public decimal? RelativeSpread { get; set; }

    public long? BidDepth { get; set; }

    public long? AskDepth { get; set; }

    /// <summary>Null on a backfilled row: no history of open interest exists.</summary>
    public long? OpenInterest { get; set; }

    public decimal? Volume { get; set; }

    public decimal? TradeValue { get; set; }

    public decimal? TheoreticalValue { get; set; }

    /// <summary>Reason code when <see cref="TheoreticalValue"/> is null.</summary>
    public string? TheoreticalMissing { get; set; }

    /// <summary>(theoretical − market) ÷ market.</summary>
    public decimal? DifferenceFromMarket { get; set; }

    public decimal? ImpliedVolatility { get; set; }

    /// <summary>Reason code when <see cref="ImpliedVolatility"/> is null; a solver reason follows a colon.</summary>
    public string? ImpliedVolatilityMissing { get; set; }

    public decimal? ImpliedVolatilityBid { get; set; }

    public decimal? ImpliedVolatilityAsk { get; set; }

    public decimal? HistoricalVolatility30 { get; set; }

    public decimal? HistoricalVolatility60 { get; set; }

    public decimal? HistoricalVolatility90 { get; set; }

    // Greeks per share in display units: theta per calendar day, vega per volatility point, rho per rate point.

    public decimal? Delta { get; set; }

    public decimal? Gamma { get; set; }

    public decimal? ThetaPerDay { get; set; }

    public decimal? VegaPerPoint { get; set; }

    public decimal? RhoPerPoint { get; set; }

    /// <summary>Reason code when the Greeks are null.</summary>
    public string? GreeksMissing { get; set; }

    /// <summary>Effective leverage at the market price basis; null without one.</summary>
    public decimal? EffectiveLeverage { get; set; }

    public decimal? RiskFreeRate { get; set; }

    /// <summary>Effective date of the governed rate used; null when the configured fallback rate was used.</summary>
    public DateOnly? RiskFreeEffectiveFrom { get; set; }

    /// <summary>Comma-separated snake_case data-quality flags, in the calculator's fixed order.</summary>
    public string Flags { get; set; } = string.Empty;

    public int ModelVersion { get; set; }

    /// <summary><see cref="EndOfDaySource"/> or <see cref="BackfillSource"/>.</summary>
    public string Source { get; set; } = string.Empty;

    public DateTimeOffset ComputedAt { get; set; }
}

public sealed class OptionDailyAnalyticsRowConfiguration : IEntityTypeConfiguration<OptionDailyAnalyticsRow>
{
    public void Configure(EntityTypeBuilder<OptionDailyAnalyticsRow> builder)
    {
        builder.ToTable("OptionDailyAnalytics", table =>
        {
            table.HasCheckConstraint("CK_OptionDailyAnalytics_Side", "\"Side\" IN ('Call', 'Put')");
            table.HasCheckConstraint("CK_OptionDailyAnalytics_Source", "\"Source\" IN ('EndOfDay', 'Backfill')");
            table.HasCheckConstraint("CK_OptionDailyAnalytics_Terms",
                "\"StrikePrice\" > 0 AND \"ContractSize\" > 0 AND \"UnderlyingPrice\" > 0");
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Side).HasMaxLength(8).IsRequired();
        builder.Property(row => row.PriceBasisKind).HasMaxLength(16).IsRequired();
        builder.Property(row => row.TheoreticalMissing).HasMaxLength(64);
        builder.Property(row => row.ImpliedVolatilityMissing).HasMaxLength(96);
        builder.Property(row => row.GreeksMissing).HasMaxLength(64);
        builder.Property(row => row.Flags).HasMaxLength(512).IsRequired();
        builder.Property(row => row.Source).HasMaxLength(16).IsRequired();
        // One row per contract and trading date: the job is idempotent on this key.
        builder.HasIndex(row => new { row.TradingInstrumentId, row.TradingDate }).IsUnique();
        // The screener reads one date; the volatility answer reads one underlying's history.
        builder.HasIndex(row => row.TradingDate);
        builder.HasIndex(row => new { row.UnderlyingInstrumentId, row.TradingDate });
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.TradingInstrumentId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<TradingInstrumentRow>()
            .WithMany()
            .HasForeignKey(row => row.UnderlyingInstrumentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
