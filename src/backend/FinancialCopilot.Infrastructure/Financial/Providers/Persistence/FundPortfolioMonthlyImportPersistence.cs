using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence;

/// <summary>Feature 179: an uploaded monthly disclosure workbook, kept by content hash (RawStorageKey «db:&lt;sha256&gt;»).</summary>
public sealed class FundPortfolioWorkbookFileRow
{
    public string FileSha256 { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
    public long SizeBytes { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}

/// <summary>Feature 179: a preview the admin may confirm within its lifetime (30 minutes).</summary>
public sealed class FundPortfolioImportPreviewRow
{
    public Guid Id { get; set; }
    public string FileSha256 { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string ActorId { get; set; } = string.Empty;
    public string ParserProfileVersion { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public FundImportPreviewStatus Status { get; set; }
    public Guid? ConfirmedReportId { get; set; }
    public string? ConfirmedOutcome { get; set; }
}

public sealed class FundPortfolioWorkbookFileRowConfiguration : IEntityTypeConfiguration<FundPortfolioWorkbookFileRow>
{
    public void Configure(EntityTypeBuilder<FundPortfolioWorkbookFileRow> builder)
    {
        builder.ToTable("FundPortfolioWorkbookFiles");
        builder.HasKey(x => x.FileSha256);
        builder.Property(x => x.FileSha256).HasMaxLength(64);
        builder.Property(x => x.Content).IsRequired();
        builder.Property(x => x.ContentType).HasMaxLength(256).IsRequired();
        builder.Property(x => x.OriginalFileName).HasMaxLength(512).IsRequired();
    }
}

public sealed class FundPortfolioImportPreviewRowConfiguration : IEntityTypeConfiguration<FundPortfolioImportPreviewRow>
{
    public void Configure(EntityTypeBuilder<FundPortfolioImportPreviewRow> builder)
    {
        builder.ToTable("FundPortfolioImportPreviews");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.FileSha256).HasMaxLength(64).IsRequired();
        builder.Property(x => x.OriginalFileName).HasMaxLength(512).IsRequired();
        builder.Property(x => x.ActorId).HasMaxLength(256).IsRequired();
        builder.Property(x => x.ParserProfileVersion).HasMaxLength(128).IsRequired();
        builder.Property(x => x.ConfirmedOutcome).HasMaxLength(32);
        builder.HasOne<FundPortfolioWorkbookFileRow>().WithMany().HasForeignKey(x => x.FileSha256).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.ExpiresAtUtc);
    }
}
