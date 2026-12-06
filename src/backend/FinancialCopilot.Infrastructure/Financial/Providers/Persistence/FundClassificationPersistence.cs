using FinancialCopilot.Application.FinancialData.FundCatalog;
using FinancialCopilot.Domain.Financial.FundCatalog;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Persistence;

/// <summary>Feature 187: one fund's category (table «FundClassifications»).</summary>
public sealed class FundClassificationRow
{
    public Guid Id { get; set; }
    public Guid? TradingInstrumentId { get; set; }
    public Guid? InvestmentFundId { get; set; }
    public string Category { get; set; } = string.Empty;
    public string? SuggestedCategory { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Evidence { get; set; } = string.Empty;
    public string? ReviewedByActorId { get; set; }
    public string? ReviewReason { get; set; }
    public DateTimeOffset ClassifiedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class FundClassificationRowConfiguration : IEntityTypeConfiguration<FundClassificationRow>
{
    public void Configure(EntityTypeBuilder<FundClassificationRow> builder)
    {
        builder.ToTable("FundClassifications", table => table.HasCheckConstraint(
            "CK_FundClassifications_OneKey",
            "(\"TradingInstrumentId\" IS NULL) <> (\"InvestmentFundId\" IS NULL)"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Category).HasMaxLength(32).IsRequired();
        builder.Property(x => x.SuggestedCategory).HasMaxLength(32);
        builder.Property(x => x.Source).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Evidence).HasMaxLength(FundClassification.MaxEvidenceLength).IsRequired();
        builder.Property(x => x.ReviewedByActorId).HasMaxLength(256);
        builder.Property(x => x.ReviewReason).HasMaxLength(FundClassification.MaxReasonLength);
        builder.HasIndex(x => x.TradingInstrumentId, "UX_FundClassifications_TradingInstrumentId").IsUnique()
            .HasFilter("\"TradingInstrumentId\" IS NOT NULL");
        builder.HasIndex(x => x.InvestmentFundId, "UX_FundClassifications_InvestmentFundId").IsUnique()
            .HasFilter("\"InvestmentFundId\" IS NOT NULL");
        builder.HasIndex(x => x.Category);
    }
}

/// <summary>Aggregate repository over «FundClassifications»; the audit line goes to «FundPortfolioOperationAudits».</summary>
public sealed class EfCoreFundClassificationStore(FinancialProviderDbContext db) : IFundClassificationStore
{
    public async Task<IReadOnlyList<FundClassification>> LoadAllAsync(CancellationToken cancellationToken)
    {
        var rows = await db.FundClassifications.AsNoTracking().ToListAsync(cancellationToken);
        return rows.Select(ToDomain).Where(item => item is not null).Select(item => item!).ToList();
    }

    public async Task SaveAsync(IReadOnlyCollection<FundClassification> classifications, FundCategoryAuditEntry? audit,
        CancellationToken cancellationToken)
    {
        var instrumentIds = classifications.Select(item => item.Key.TradingInstrumentId).OfType<Guid>().ToArray();
        var fundIds = classifications.Select(item => item.Key.InvestmentFundId).OfType<Guid>().ToArray();
        var existing = await db.FundClassifications
            .Where(row => (row.TradingInstrumentId != null && instrumentIds.Contains(row.TradingInstrumentId.Value)) ||
                          (row.InvestmentFundId != null && fundIds.Contains(row.InvestmentFundId.Value)))
            .ToListAsync(cancellationToken);
        foreach (var item in classifications)
        {
            var row = existing.FirstOrDefault(candidate =>
                candidate.TradingInstrumentId == item.Key.TradingInstrumentId && candidate.InvestmentFundId == item.Key.InvestmentFundId);
            if (row is null)
            {
                row = new FundClassificationRow
                {
                    Id = Guid.NewGuid(),
                    TradingInstrumentId = item.Key.TradingInstrumentId,
                    InvestmentFundId = item.Key.InvestmentFundId,
                    ClassifiedAtUtc = item.ClassifiedAtUtc
                };
                db.FundClassifications.Add(row);
            }

            row.Category = FundCategories.Code(item.Category);
            row.SuggestedCategory = item.Suggested is { } suggested ? FundCategories.Code(suggested) : null;
            row.Source = item.Source.ToString();
            row.Evidence = item.Evidence;
            row.ReviewedByActorId = item.ReviewedBy;
            row.ReviewReason = item.ReviewReason;
            row.UpdatedAtUtc = item.UpdatedAtUtc;
        }

        if (audit is not null)
            db.FundPortfolioOperationAudits.Add(new FundPortfolioOperationAuditRow
            {
                Id = Guid.NewGuid(),
                EventType = audit.EventType,
                ActorId = audit.ActorId,
                CorrelationId = audit.CorrelationId.Length > 128 ? audit.CorrelationId[..128] : audit.CorrelationId,
                Summary = audit.Summary.Length > 1000 ? audit.Summary[..1000] : audit.Summary,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });

        await db.SaveChangesAsync(cancellationToken);
    }

    private static FundClassification? ToDomain(FundClassificationRow row)
    {
        FundListingKey key;
        if (row.TradingInstrumentId is { } instrument) key = FundListingKey.ForInstrument(instrument);
        else if (row.InvestmentFundId is { } fund) key = FundListingKey.ForUnlistedFund(fund);
        else return null;
        if (!Enum.TryParse<FundClassificationSource>(row.Source, out var source)) return null;
        return FundClassification.Restore(key, FundCategories.FromCode(row.Category) ?? FundCategory.Unknown,
            FundCategories.FromCode(row.SuggestedCategory), source, row.Evidence, row.ReviewedByActorId, row.ReviewReason,
            row.ClassifiedAtUtc, row.UpdatedAtUtc);
    }
}
