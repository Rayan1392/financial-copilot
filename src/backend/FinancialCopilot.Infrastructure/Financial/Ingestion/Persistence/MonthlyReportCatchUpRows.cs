using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>BUG-133: one Codal monthly activity letter and its catch-up state.</summary>
public sealed class MonthlyReportPublicationRow
{
    public Guid Id { get; set; }
    public long CodalTracingNo { get; set; }
    public string Symbol { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string? ExternalCompanyId { get; set; }
    public int JalaliYear { get; set; }
    public int JalaliMonth { get; set; }
    public bool IsCorrection { get; set; }
    public DateTimeOffset PublishedAtUtc { get; set; }
    public string Status { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTimeOffset? NextAttemptAtUtc { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

/// <summary>BUG-133: the single row that remembers where the last complete pass of Codal's list stopped.</summary>
public sealed class MonthlyReportCatchUpStateRow
{
    public const int SingletonId = 1;

    public int Id { get; set; }
    public string? LastPublishKey { get; set; }
    public bool InitialPassDone { get; set; }
    public DateTimeOffset? LastPassAtUtc { get; set; }
}

public sealed class MonthlyReportPublicationRowConfiguration : IEntityTypeConfiguration<MonthlyReportPublicationRow>
{
    public void Configure(EntityTypeBuilder<MonthlyReportPublicationRow> builder)
    {
        builder.ToTable("MonthlyReportPublications");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Symbol).HasMaxLength(64).IsRequired();
        builder.Property(row => row.CompanyName).HasMaxLength(512).IsRequired();
        builder.Property(row => row.ExternalCompanyId).HasMaxLength(64);
        builder.Property(row => row.Status).HasMaxLength(32).IsRequired();
        builder.Property(row => row.LastError).HasMaxLength(500);
        builder.HasIndex(row => row.CodalTracingNo).IsUnique();
        builder.HasIndex(row => new { row.ExternalCompanyId, row.JalaliYear, row.JalaliMonth, row.PublishedAtUtc });
        builder.HasIndex(row => new { row.Status, row.NextAttemptAtUtc });
        builder.HasIndex(row => row.PublishedAtUtc);
    }
}

public sealed class MonthlyReportCatchUpStateRowConfiguration : IEntityTypeConfiguration<MonthlyReportCatchUpStateRow>
{
    public void Configure(EntityTypeBuilder<MonthlyReportCatchUpStateRow> builder)
    {
        builder.ToTable("MonthlyReportCatchUpState");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.LastPublishKey).HasMaxLength(32);
    }
}
