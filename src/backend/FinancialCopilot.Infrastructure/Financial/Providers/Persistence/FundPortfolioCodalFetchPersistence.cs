using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence;

/// <summary>Change 179 «codal-fetch»: one fetch run (manual from the admin page; scheduled later).</summary>
public sealed class FundPortfolioCodalFetchRunRow
{
    public Guid Id { get; set; }
    public CodalFetchRunStatus Status { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public Guid? FundId { get; set; }
    public int MonthsBack { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? StartedAtUtc { get; set; }
    public DateTimeOffset? FinishedAtUtc { get; set; }
    public string? LeaseOwner { get; set; }
    public DateTimeOffset? LeaseExpiresAtUtc { get; set; }
    public string? FailureMessage { get; set; }
    public int LettersSeen { get; set; }
    public int AttachmentsSeen { get; set; }
    // Change «funds-table-redesign»: progress of a running run (cleared when it ends).
    public string? CurrentCodalSymbol { get; set; }
    public string? CurrentPeriodEndJalali { get; set; }
    public int SymbolsTotal { get; set; }
    public int SymbolsDone { get; set; }
    // Change «codal-fetch-skip-stored»: pages of Codal's portfolio list read, and how far the list was handled (all-funds runs).
    public int PagesRead { get; set; }
    public string? StopPointPublishedKey { get; set; }
    public int? StopPointCoversFromMonth { get; set; }
}

/// <summary>
/// Change 179 «codal-fetch»: what a run did with one workbook of a Codal letter. The key «TracingNo + AttachmentId» with a
/// settled outcome (<see cref="CodalFetchOutcomes.IsSettled"/>) keeps later runs from processing it again.
/// </summary>
public sealed class FundPortfolioCodalFetchItemRow
{
    public Guid Id { get; set; }
    public Guid RunId { get; set; }
    public long TracingNo { get; set; }
    public string AttachmentId { get; set; } = string.Empty;
    public string CodalSymbol { get; set; } = string.Empty;
    public string AttachmentDescription { get; set; } = string.Empty;
    public string PeriodEndJalali { get; set; } = string.Empty;
    public bool IsCorrection { get; set; }
    public Guid? FundId { get; set; }
    public string? FundSymbol { get; set; }
    public CodalFetchOutcome Outcome { get; set; }
    public bool IsSettled { get; set; }
    public string? Message { get; set; }
    public Guid? ReportId { get; set; }
    public int? Revision { get; set; }
    public int? UnresolvedCount { get; set; }
    public string? LetterUrl { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}

public sealed class FundPortfolioCodalFetchRunRowConfiguration : IEntityTypeConfiguration<FundPortfolioCodalFetchRunRow>
{
    public void Configure(EntityTypeBuilder<FundPortfolioCodalFetchRunRow> builder)
    {
        builder.ToTable("FundPortfolioCodalFetchRuns");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
        builder.Property(x => x.RequestedBy).HasMaxLength(256).IsRequired();
        builder.Property(x => x.LeaseOwner).HasMaxLength(256);
        builder.Property(x => x.FailureMessage).HasMaxLength(1000);
        builder.Property(x => x.CurrentCodalSymbol).HasMaxLength(64);
        builder.Property(x => x.CurrentPeriodEndJalali).HasMaxLength(10);
        builder.Property(x => x.StopPointPublishedKey).HasMaxLength(19);
        builder.HasIndex(x => x.CreatedAtUtc);
        // At most one queued or running run (the button is refused while one is active).
        builder.HasIndex(x => x.Status, "UX_FundPortfolioCodalFetchRuns_Active").IsUnique()
            .HasFilter("\"Status\" IN ('Queued', 'Running')");
    }
}

public sealed class FundPortfolioCodalFetchItemRowConfiguration : IEntityTypeConfiguration<FundPortfolioCodalFetchItemRow>
{
    public void Configure(EntityTypeBuilder<FundPortfolioCodalFetchItemRow> builder)
    {
        builder.ToTable("FundPortfolioCodalFetchItems");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AttachmentId).HasMaxLength(200).IsRequired();
        builder.Property(x => x.CodalSymbol).HasMaxLength(64).IsRequired();
        builder.Property(x => x.AttachmentDescription).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.PeriodEndJalali).HasMaxLength(10).IsRequired();
        builder.Property(x => x.FundSymbol).HasMaxLength(64);
        builder.Property(x => x.Outcome).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(x => x.Message).HasMaxLength(1000);
        builder.Property(x => x.LetterUrl).HasMaxLength(1000);
        builder.HasOne<FundPortfolioCodalFetchRunRow>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.RunId);
        builder.HasIndex(x => new { x.TracingNo, x.AttachmentId }).HasFilter("\"IsSettled\"");
    }
}
