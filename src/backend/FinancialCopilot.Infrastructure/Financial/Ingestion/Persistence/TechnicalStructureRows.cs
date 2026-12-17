using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

public sealed class StructureRevisionRow
{
    public Guid Id { get; set; }
    public long InsCode { get; set; }
    public DateOnly TradingDate { get; set; }
    public string DataVersion { get; set; } = "";
    public string AlgorithmVersion { get; set; } = "";
    public string Trend { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public string SwingsJson { get; set; } = "[]";
}

public sealed class StructureObjectRow
{
    public Guid RevisionId { get; set; }
    public int Ordinal { get; set; }
    public string Kind { get; set; } = "";
    public DateOnly Confirmed { get; set; }
    public string State { get; set; } = "";
    public string GeometryJson { get; set; } = "{}";
    public bool? Resistance { get; set; }
    public double? DistancePercent { get; set; }
    public double? Strength { get; set; }
    public int? Rejections { get; set; }
}

public sealed class StructureEventRow
{
    public Guid RevisionId { get; set; }
    public int Ordinal { get; set; }
    public DateOnly OccurredOn { get; set; }
    public string Kind { get; set; } = "";
}

internal sealed class StructureRevisionConfiguration : IEntityTypeConfiguration<StructureRevisionRow>
{
    public void Configure(EntityTypeBuilder<StructureRevisionRow> row)
    {
        row.ToTable("TechnicalStructureRevisions");
        row.HasKey(x => x.Id);
        row.HasIndex(x => new { x.InsCode, x.TradingDate, x.AlgorithmVersion, x.DataVersion })
            .IsUnique().HasDatabaseName("UX_StructureRevision_Input");
        row.Property(x => x.SwingsJson).HasColumnType("jsonb");
    }
}

internal sealed class StructureObjectConfiguration : IEntityTypeConfiguration<StructureObjectRow>
{
    public void Configure(EntityTypeBuilder<StructureObjectRow> row)
    {
        row.ToTable("TechnicalStructureObjects");
        row.HasKey(x => new { x.RevisionId, x.Ordinal });
        row.HasOne<StructureRevisionRow>().WithMany().HasForeignKey(x => x.RevisionId);
        row.HasIndex(x => new { x.Kind, x.State, x.Confirmed }).HasDatabaseName("IX_StructureObject_State");
        row.Property(x => x.GeometryJson).HasColumnType("jsonb");
    }
}

internal sealed class StructureEventConfiguration : IEntityTypeConfiguration<StructureEventRow>
{
    public void Configure(EntityTypeBuilder<StructureEventRow> row)
    {
        row.ToTable("TechnicalStructureEvents");
        row.HasKey(x => new { x.RevisionId, x.Ordinal, x.OccurredOn, x.Kind });
        row.HasOne<StructureObjectRow>().WithMany().HasForeignKey(x => new { x.RevisionId, x.Ordinal });
        row.HasIndex(x => new { x.Kind, x.OccurredOn });
    }
}
