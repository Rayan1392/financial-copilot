using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

public sealed class ChartLayoutRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OwnerId { get; set; }
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Context { get; set; }
    public string? Slot { get; set; }
    public string Document { get; set; } = "{}";
    public string Evidence { get; set; } = "{}";
    public long Revision { get; set; }
    public Guid Mutation { get; set; }
    public DateTimeOffset Updated { get; set; }
    public bool Deleted { get; set; }
    public bool EditableTemplate { get; set; }
}

internal sealed class ChartLayoutMapping : IEntityTypeConfiguration<ChartLayoutRow>
{
    public void Configure(EntityTypeBuilder<ChartLayoutRow> b)
    {
        b.ToTable("ChartLayouts");
        b.HasKey(x => new { x.TenantId, x.OwnerId, x.Id });
        b.Property(x => x.Kind).HasMaxLength(12);
        b.Property(x => x.Name).HasMaxLength(80);
        b.Property(x => x.Context).HasMaxLength(64);
        b.Property(x => x.Slot).HasMaxLength(64);
        b.Property(x => x.Document).HasColumnType("jsonb");
        b.Property(x => x.Evidence).HasColumnType("jsonb");
        b.Property(x => x.Revision).IsConcurrencyToken();
        b.HasIndex(x => new { x.TenantId, x.OwnerId, x.Slot }).IsUnique();
        b.HasIndex(x => new { x.TenantId, x.OwnerId, x.Kind, x.Updated });
    }
}
