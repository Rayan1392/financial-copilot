using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>Feature 175: one evaluation of one accepted revision of a single-month production and sales report.</summary>
public sealed class MonthlyActivityEvaluationRow
{
    public Guid Id { get; set; }
    public string ProviderName { get; set; } = string.Empty;
    public string ExternalCompanyId { get; set; } = string.Empty;
    public string? Symbol { get; set; }
    public string? CompanyName { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public int JalaliYear { get; set; }
    public int JalaliMonth { get; set; }

    /// <summary>Jalali year * 12 + month - 1; lets a month and its neighbours be queried without a calendar.</summary>
    public int MonthOrdinal { get; set; }
    public string RevisionFingerprint { get; set; } = string.Empty;
    public string Origin { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal SalesAmount { get; set; }
    public decimal? Average12MonthSalesAmount { get; set; }
    public int EarlierMonths { get; set; }
    public decimal? RatioToAverage { get; set; }
    public decimal? MarketMedian { get; set; }
    public string MarketMedianSource { get; set; } = string.Empty;
    public int HighestLevel { get; set; }
    public string RuleVersion { get; set; } = string.Empty;
    public DateTimeOffset EvaluatedAtUtc { get; set; }
    public DateTimeOffset? FanOutCompletedAtUtc { get; set; }

    /// <summary>BUG-133: Codal publication of the report, when known.</summary>
    public DateTimeOffset? CodalPublishedAtUtc { get; set; }
    public long? CodalTracingNo { get; set; }
    public bool BasedOnCorrection { get; set; }
    public int? LateHours { get; set; }

    /// <summary>BUG-133: Normal | Late | Suppressed.</summary>
    public string Delivery { get; set; } = "Normal";
    public List<MonthlyActivitySignalRow> Signals { get; set; } = [];
}

public sealed class MonthlyActivitySignalRow
{
    public Guid Id { get; set; }
    public Guid EvaluationId { get; set; }
    public string Kind { get; set; } = string.Empty;
    public int Level { get; set; }
    public string Direction { get; set; } = string.Empty;

    /// <summary>Normalised title and unit joined by '|'; empty for the company-level signal.</summary>
    public string ProductKey { get; set; } = string.Empty;
    public string? NormalizedTitle { get; set; }
    public string? NormalizedUnit { get; set; }
    public string? ProductTitle { get; set; }
    public string? ProductUnit { get; set; }
    public decimal Ratio { get; set; }
    public decimal? PreviousMonthRatio { get; set; }
    public decimal? LastYearRatio { get; set; }
}

public sealed class MonthlyActivityAlertSubscriptionRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public string ActorType { get; set; } = string.Empty;
    public bool Enabled { get; set; }
    public string Scope { get; set; } = string.Empty;
    public string Mode { get; set; } = string.Empty;
    public int MonthlyCreditCap { get; set; }
    public int? CapNoticeMonthOrdinal { get; set; }
    public bool NoCreditNoticeSent { get; set; }
    public int Version { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class MonthlyActivityAlertDeliveryRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public string ActorType { get; set; } = string.Empty;
    public Guid EvaluationId { get; set; }
    public string ExternalCompanyId { get; set; } = string.Empty;
    public DateOnly PeriodEnd { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int Level { get; set; }
    public int Credits { get; set; }
    public int SpendingMonthOrdinal { get; set; }
    public string Status { get; set; } = string.Empty;
    public Guid? NotificationIntentId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? SettledAtUtc { get; set; }
}

public sealed class MonthlyActivityEvaluationRowConfiguration : IEntityTypeConfiguration<MonthlyActivityEvaluationRow>
{
    public void Configure(EntityTypeBuilder<MonthlyActivityEvaluationRow> builder)
    {
        builder.ToTable("MonthlyActivityEvaluations");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.ProviderName).HasMaxLength(128).IsRequired();
        builder.Property(row => row.ExternalCompanyId).HasMaxLength(64).IsRequired();
        builder.Property(row => row.Symbol).HasMaxLength(64);
        builder.Property(row => row.CompanyName).HasMaxLength(512);
        builder.Property(row => row.RevisionFingerprint).HasMaxLength(128).IsRequired();
        builder.Property(row => row.Origin).HasMaxLength(16).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(32).IsRequired();
        builder.Property(row => row.MarketMedianSource).HasMaxLength(16).IsRequired();
        builder.Property(row => row.RuleVersion).HasMaxLength(16).IsRequired();
        builder.Property(row => row.SalesAmount).HasPrecision(28, 4);
        builder.Property(row => row.Average12MonthSalesAmount).HasPrecision(28, 4);
        builder.Property(row => row.RatioToAverage).HasPrecision(18, 6);
        builder.Property(row => row.MarketMedian).HasPrecision(18, 6);
        builder.Property(row => row.Delivery).HasMaxLength(16).IsRequired().HasDefaultValue("Normal");
        builder.Property(row => row.BasedOnCorrection).HasDefaultValue(false);
        builder.HasIndex(row => new { row.ProviderName, row.ExternalCompanyId, row.PeriodEnd, row.RevisionFingerprint }).IsUnique();
        builder.HasIndex(row => row.MonthOrdinal);
        builder.HasIndex(row => row.FanOutCompletedAtUtc)
            .HasFilter("\"FanOutCompletedAtUtc\" IS NULL AND \"Origin\" = 'Live' AND \"HighestLevel\" > 0");
        builder.HasMany(row => row.Signals)
            .WithOne()
            .HasForeignKey(signal => signal.EvaluationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class MonthlyActivitySignalRowConfiguration : IEntityTypeConfiguration<MonthlyActivitySignalRow>
{
    public void Configure(EntityTypeBuilder<MonthlyActivitySignalRow> builder)
    {
        builder.ToTable("MonthlyActivitySignals");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Kind).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Direction).HasMaxLength(8).IsRequired();
        builder.Property(row => row.ProductKey).HasMaxLength(640).IsRequired();
        builder.Property(row => row.NormalizedTitle).HasMaxLength(512);
        builder.Property(row => row.NormalizedUnit).HasMaxLength(128);
        builder.Property(row => row.ProductTitle).HasMaxLength(512);
        builder.Property(row => row.ProductUnit).HasMaxLength(128);
        builder.Property(row => row.Ratio).HasPrecision(18, 6);
        builder.Property(row => row.PreviousMonthRatio).HasPrecision(18, 6);
        builder.Property(row => row.LastYearRatio).HasPrecision(18, 6);
        builder.HasIndex(row => new { row.EvaluationId, row.Kind, row.ProductKey }).IsUnique();
    }
}

public sealed class MonthlyActivityAlertSubscriptionRowConfiguration : IEntityTypeConfiguration<MonthlyActivityAlertSubscriptionRow>
{
    public void Configure(EntityTypeBuilder<MonthlyActivityAlertSubscriptionRow> builder)
    {
        builder.ToTable("MonthlyActivityAlertSubscriptions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.ActorType).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Scope).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Mode).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.ActorId, row.ActorType }).IsUnique();
        builder.HasIndex(row => new { row.Enabled, row.Scope, row.ActorId });
    }
}

public sealed class MonthlyActivityAlertDeliveryRowConfiguration : IEntityTypeConfiguration<MonthlyActivityAlertDeliveryRow>
{
    public void Configure(EntityTypeBuilder<MonthlyActivityAlertDeliveryRow> builder)
    {
        builder.ToTable("MonthlyActivityAlertDeliveries");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.ActorType).HasMaxLength(32).IsRequired();
        builder.Property(row => row.ExternalCompanyId).HasMaxLength(64).IsRequired();
        builder.Property(row => row.Reason).HasMaxLength(160).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(16).IsRequired();
        builder.HasIndex(row => new { row.TenantId, row.ActorId, row.ActorType, row.ExternalCompanyId, row.PeriodEnd, row.Reason })
            .IsUnique();
        builder.HasIndex(row => new { row.TenantId, row.ActorId, row.ActorType, row.SpendingMonthOrdinal });
        builder.HasIndex(row => row.Status).HasFilter("\"Status\" = 'Pending'");
    }
}
