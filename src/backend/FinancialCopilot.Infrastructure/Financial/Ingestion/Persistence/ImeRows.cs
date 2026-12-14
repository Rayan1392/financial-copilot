using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;

/// <summary>One call to IME «آمار معاملات فیزیکی» (Feature 140/205): what was asked, what came back, what was stored.</summary>
public sealed class ImeImportRequestRow
{
    public Guid Id { get; set; }
    /// <summary><c>Physical</c> or <c>Export</c> (Feature 205 export statistics).</summary>
    public string Market { get; set; } = "Physical";
    public string Kind { get; set; } = string.Empty;
    public DateOnly FromDate { get; set; }
    public DateOnly ToDate { get; set; }

    /// <summary>Tehran market date the request started on (schedule bookkeeping).</summary>
    public DateOnly TehranStartDate { get; set; }

    public string Status { get; set; } = string.Empty;
    public string RequestedBy { get; set; } = string.Empty;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public int Attempts { get; set; }
    public int? HttpStatus { get; set; }
    public int DurationMs { get; set; }
    public int RowsReceived { get; set; }
    public int RowsRejected { get; set; }
    public int RowsInserted { get; set; }
    public int RowsExisting { get; set; }
    public int MappedRows { get; set; }
    public int UnmappedRows { get; set; }
    public int ConflictRows { get; set; }
    public int MismatchRows { get; set; }
    public int NewProducers { get; set; }
    public int NewConflicts { get; set; }
    public string? Error { get; set; }

    /// <summary>The response body, gzip-compressed; dropped 90 days after a successful parse (OQ-526).</summary>
    public byte[]? RawBodyGzip { get; set; }

    public long? RawBodyBytes { get; set; }
    public string? RawBodySha256 { get; set; }
    public DateTimeOffset? RawBodyPurgedAt { get; set; }
}

/// <summary>
/// One IME trade row: the 34 source fields unchanged, plus derived identity (fingerprint, producer code) and linkage
/// (producer, resolved company). Only linkage columns ever change after insert (re-resolution).
/// </summary>
public sealed class ImeTradeRow
{
    public Guid Id { get; set; }
    public Guid ImportRequestId { get; set; }
    /// <summary><c>Physical</c> or <c>Export</c>.</summary>
    public string Market { get; set; } = "Physical";
    public DateOnly TradeDate { get; set; }
    public string SourceFingerprint { get; set; } = string.Empty;

    public string? GoodsName { get; set; }
    public string Symbol { get; set; } = string.Empty;
    public string? ProducerName { get; set; }
    public string? ContractType { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? Price { get; set; }
    public decimal? MaxPrice { get; set; }
    public decimal? Arze { get; set; }
    public decimal? ArzeBasePrice { get; set; }
    public decimal? ArzeMinPrice { get; set; }
    public decimal? Taghaza { get; set; }
    public decimal? TaghazaVoroudi { get; set; }
    public decimal? TaghazaMaxPrice { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? TotalPrice { get; set; }
    public string? Date { get; set; }
    public string? DeliveryDate { get; set; }
    public string? Warehouse { get; set; }
    public string? ArzehKonandeh { get; set; }
    public string? SettlementDate { get; set; }
    public string? Category { get; set; }
    public long? XTalarReportPk { get; set; }
    public string? BArzehRadifTarSarresid { get; set; }
    public string? CBrokerSpcName { get; set; }
    public string? ModeDescription { get; set; }
    public string? MethodDescription { get; set; }
    public decimal? MinPrice1 { get; set; }
    public decimal? Price1 { get; set; }
    public string? Currency { get; set; }
    public string? Unit { get; set; }
    public string? ArzehPk { get; set; }
    public string? Talar { get; set; }
    public string? PacketName { get; set; }
    public string? Tasvieh { get; set; }

    /// <summary>Export rows only: the source row id (<c>ID</c>).</summary>
    public long? SourceId { get; set; }
    /// <summary>Export rows only: settlement rate, rial per currency unit (<c>NerkhArz</c>).</summary>
    public decimal? ExchangeRate { get; set; }
    /// <summary>Derived at import: the trade value in thousand rial whatever the market and currency.</summary>
    public decimal? ValueThousandRial { get; set; }
    public string? ProducerCode { get; set; }
    public bool PriceTotalMismatch { get; set; }
    public Guid? ImeProducerId { get; set; }
    public Guid? ResolvedCompanyId { get; set; }
    public DateTimeOffset? MappingResolvedAtUtc { get; set; }
    public DateTimeOffset InsertedAt { get; set; }
}

/// <summary>Registry entry of one producer code (aggregate root <c>ImeProducer</c>).</summary>
public sealed class ImeProducerRow
{
    public Guid Id { get; set; }
    public string ProducerCode { get; set; } = string.Empty;
    public string ProducerName { get; set; } = string.Empty;
    public string NormalizedProducerName { get; set; } = string.Empty;

    /// <summary>Unmapped, Mapped or Conflict; derived from names and mappings, stored for filtering.</summary>
    public string Status { get; set; } = string.Empty;

    public string? LastObservedSymbol { get; set; }
    public DateTimeOffset FirstSeenAtUtc { get; set; }
    public DateTimeOffset LastSeenAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public sealed class ImeProducerNameRow
{
    public long Id { get; set; }
    public Guid ImeProducerId { get; set; }
    public string NormalizedName { get; set; } = string.Empty;
    public string SourceName { get; set; } = string.Empty;
    public bool Accepted { get; set; }
    public DateTimeOffset FirstSeenAtUtc { get; set; }
    public DateTimeOffset LastSeenAtUtc { get; set; }
}

/// <summary>Manual producer → company row mapping; history kept (disabled rows stay).</summary>
public sealed class ImeProducerCompanyMappingRow
{
    public Guid Id { get; set; }
    public Guid ImeProducerId { get; set; }
    public Guid CompanyId { get; set; }
    public string MappingStatus { get; set; } = string.Empty;
    public string MappingSource { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public string MappedBy { get; set; } = string.Empty;
    public DateTimeOffset MappedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public DateTimeOffset? UpdatedAtUtc { get; set; }
}

/// <summary>Append-only log of conflict reviews.</summary>
public sealed class ImeProducerReviewRow
{
    public long Id { get; set; }
    public Guid ImeProducerId { get; set; }
    public string Decision { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public string? Note { get; set; }
    public string AcceptedNames { get; set; } = string.Empty;
    public DateTimeOffset ReviewedAtUtc { get; set; }
}

public sealed class ImeBackfillRunRow
{
    public Guid Id { get; set; }
    public string Market { get; set; } = "Physical";
    public string Status { get; set; } = string.Empty;
    public int FromYearMonth { get; set; }
    public int ToYearMonth { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset? RetryAfter { get; set; }
    public int RowsInserted { get; set; }
    public string? Error { get; set; }
}

/// <summary>Backfill state of one Shamsi month, shared by every run (a Done month is not read again).</summary>
public sealed class ImeBackfillMonthRow
{
    public string Market { get; set; } = "Physical";
    public int YearMonth { get; set; }
    public string Status { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public Guid? LastRunId { get; set; }
    public Guid? LastImportRequestId { get; set; }
    public int RowsReceived { get; set; }
    public int RowsInserted { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? Error { get; set; }
}

public sealed class ImeImportRequestRowConfiguration : IEntityTypeConfiguration<ImeImportRequestRow>
{
    public void Configure(EntityTypeBuilder<ImeImportRequestRow> builder)
    {
        builder.ToTable("ImeImportRequests");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Market).HasMaxLength(16).HasDefaultValue("Physical");
        builder.Property(row => row.Kind).HasMaxLength(32);
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.RequestedBy).HasMaxLength(256);
        builder.Property(row => row.Error).HasMaxLength(2000);
        builder.Property(row => row.RawBodySha256).HasMaxLength(64);
        builder.HasIndex(row => new { row.Market, row.Kind, row.TehranStartDate });
        builder.HasIndex(row => row.StartedAt);
    }
}

public sealed class ImeTradeRowConfiguration : IEntityTypeConfiguration<ImeTradeRow>
{
    public void Configure(EntityTypeBuilder<ImeTradeRow> builder)
    {
        builder.ToTable("ImeTrades");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.SourceFingerprint).HasMaxLength(64);
        builder.Property(row => row.Market).HasMaxLength(16).HasDefaultValue("Physical");
        builder.HasIndex(row => row.SourceFingerprint).IsUnique();
        builder.HasIndex(row => row.TradeDate);
        builder.HasIndex(row => new { row.ResolvedCompanyId, row.TradeDate });
        builder.HasIndex(row => new { row.ImeProducerId, row.TradeDate });

        foreach (var name in new[]
                 {
                     nameof(ImeTradeRow.GoodsName), nameof(ImeTradeRow.ProducerName), nameof(ImeTradeRow.Warehouse),
                     nameof(ImeTradeRow.ArzehKonandeh), nameof(ImeTradeRow.CBrokerSpcName)
                 })
            builder.Property(name).HasMaxLength(512);
        foreach (var name in new[]
                 {
                     nameof(ImeTradeRow.ContractType), nameof(ImeTradeRow.Date), nameof(ImeTradeRow.DeliveryDate),
                     nameof(ImeTradeRow.SettlementDate), nameof(ImeTradeRow.Category), nameof(ImeTradeRow.BArzehRadifTarSarresid),
                     nameof(ImeTradeRow.ModeDescription), nameof(ImeTradeRow.MethodDescription), nameof(ImeTradeRow.Currency),
                     nameof(ImeTradeRow.Unit), nameof(ImeTradeRow.ArzehPk), nameof(ImeTradeRow.Talar), nameof(ImeTradeRow.PacketName),
                     nameof(ImeTradeRow.Tasvieh)
                 })
            builder.Property(name).HasMaxLength(128);
        builder.Property(row => row.Symbol).HasMaxLength(64);
        builder.Property(row => row.ProducerCode).HasMaxLength(16);
        foreach (var name in new[]
                 {
                     nameof(ImeTradeRow.MinPrice), nameof(ImeTradeRow.Price), nameof(ImeTradeRow.MaxPrice), nameof(ImeTradeRow.Arze),
                     nameof(ImeTradeRow.ArzeBasePrice), nameof(ImeTradeRow.ArzeMinPrice), nameof(ImeTradeRow.Taghaza),
                     nameof(ImeTradeRow.TaghazaVoroudi), nameof(ImeTradeRow.TaghazaMaxPrice), nameof(ImeTradeRow.Quantity),
                     nameof(ImeTradeRow.TotalPrice), nameof(ImeTradeRow.MinPrice1), nameof(ImeTradeRow.Price1),
                     nameof(ImeTradeRow.ExchangeRate), nameof(ImeTradeRow.ValueThousandRial)
                 })
            builder.Property(name).HasPrecision(28, 6);

        builder.HasOne<ImeImportRequestRow>().WithMany().HasForeignKey(row => row.ImportRequestId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ImeProducerRow>().WithMany().HasForeignKey(row => row.ImeProducerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<NormalizedCompanyRow>().WithMany().HasForeignKey(row => row.ResolvedCompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ImeProducerRowConfiguration : IEntityTypeConfiguration<ImeProducerRow>
{
    public void Configure(EntityTypeBuilder<ImeProducerRow> builder)
    {
        builder.ToTable("ImeProducers");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.ProducerCode).HasMaxLength(16);
        builder.Property(row => row.ProducerName).HasMaxLength(512);
        builder.Property(row => row.NormalizedProducerName).HasMaxLength(512);
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.LastObservedSymbol).HasMaxLength(64);
        builder.HasIndex(row => row.ProducerCode).IsUnique();
        builder.HasIndex(row => row.Status);
    }
}

public sealed class ImeProducerNameRowConfiguration : IEntityTypeConfiguration<ImeProducerNameRow>
{
    public void Configure(EntityTypeBuilder<ImeProducerNameRow> builder)
    {
        builder.ToTable("ImeProducerNames");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.NormalizedName).HasMaxLength(512);
        builder.Property(row => row.SourceName).HasMaxLength(512);
        builder.HasIndex(row => new { row.ImeProducerId, row.NormalizedName }).IsUnique();
        builder.HasOne<ImeProducerRow>().WithMany().HasForeignKey(row => row.ImeProducerId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class ImeProducerCompanyMappingRowConfiguration : IEntityTypeConfiguration<ImeProducerCompanyMappingRow>
{
    public void Configure(EntityTypeBuilder<ImeProducerCompanyMappingRow> builder)
    {
        builder.ToTable("ImeProducerCompanyMappings");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.MappingStatus).HasMaxLength(16);
        builder.Property(row => row.MappingSource).HasMaxLength(16);
        builder.Property(row => row.MappedBy).HasMaxLength(256);
        builder.Property(row => row.UpdatedBy).HasMaxLength(256);
        builder.HasIndex(row => row.ImeProducerId).IsUnique().HasFilter("\"IsActive\"");
        builder.HasIndex(row => row.CompanyId);
        builder.HasOne<ImeProducerRow>().WithMany().HasForeignKey(row => row.ImeProducerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<NormalizedCompanyRow>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ImeProducerReviewRowConfiguration : IEntityTypeConfiguration<ImeProducerReviewRow>
{
    public void Configure(EntityTypeBuilder<ImeProducerReviewRow> builder)
    {
        builder.ToTable("ImeProducerReviews");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Decision).HasMaxLength(32);
        builder.Property(row => row.Actor).HasMaxLength(256);
        builder.Property(row => row.Note).HasMaxLength(1000);
        builder.Property(row => row.AcceptedNames).HasMaxLength(4000);
        builder.HasIndex(row => new { row.ImeProducerId, row.ReviewedAtUtc });
        builder.HasOne<ImeProducerRow>().WithMany().HasForeignKey(row => row.ImeProducerId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class ImeBackfillRunRowConfiguration : IEntityTypeConfiguration<ImeBackfillRunRow>
{
    public void Configure(EntityTypeBuilder<ImeBackfillRunRow> builder)
    {
        builder.ToTable("ImeBackfillRuns");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Market).HasMaxLength(16).HasDefaultValue("Physical");
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.RequestedBy).HasMaxLength(256);
        builder.Property(row => row.Error).HasMaxLength(2000);
        builder.HasIndex(row => row.Status);
    }
}

public sealed class ImeBackfillMonthRowConfiguration : IEntityTypeConfiguration<ImeBackfillMonthRow>
{
    public void Configure(EntityTypeBuilder<ImeBackfillMonthRow> builder)
    {
        builder.ToTable("ImeBackfillMonths");
        builder.HasKey(row => new { row.Market, row.YearMonth });
        builder.Property(row => row.Market).HasMaxLength(16).HasDefaultValue("Physical");
        builder.Property(row => row.YearMonth).ValueGeneratedNever();
        builder.Property(row => row.Status).HasMaxLength(16);
        builder.Property(row => row.Error).HasMaxLength(2000);
    }
}

/// <summary>Feature 205 Slice B: a company's IME figures for one Shamsi month and group (FR-6), recomputed from trades.</summary>
public sealed class ImeCompanyMonthlySalesRow
{
    public Guid CompanyId { get; set; }
    public int YearMonth { get; set; }
    /// <summary><c>Spot</c>, <c>Forward</c>, <c>Export</c> or <c>Other</c>.</summary>
    public string SalesGroup { get; set; } = string.Empty;
    public decimal ValueThousandRial { get; set; }
    public decimal MatchingValueThousandRial { get; set; }
    public decimal Quantity { get; set; }
    public string? Unit { get; set; }
    public decimal? AveragePriceThousandRial { get; set; }
    public int TradingDays { get; set; }
    public int Trades { get; set; }
    public decimal OfferedQuantity { get; set; }
    public DateOnly? FirstTradeDate { get; set; }
    public DateOnly? LastTradeDate { get; set; }
    public DateTimeOffset ComputedAtUtc { get; set; }
}

public sealed class ImeCompanyMonthlySalesRowConfiguration : IEntityTypeConfiguration<ImeCompanyMonthlySalesRow>
{
    public void Configure(EntityTypeBuilder<ImeCompanyMonthlySalesRow> builder)
    {
        builder.ToTable("ImeCompanyMonthlySales");
        builder.HasKey(row => new { row.CompanyId, row.YearMonth, row.SalesGroup });
        builder.Property(row => row.SalesGroup).HasMaxLength(16);
        builder.Property(row => row.Unit).HasMaxLength(128);
        foreach (var name in new[]
                 {
                     nameof(ImeCompanyMonthlySalesRow.ValueThousandRial), nameof(ImeCompanyMonthlySalesRow.MatchingValueThousandRial),
                     nameof(ImeCompanyMonthlySalesRow.Quantity), nameof(ImeCompanyMonthlySalesRow.AveragePriceThousandRial),
                     nameof(ImeCompanyMonthlySalesRow.OfferedQuantity)
                 })
            builder.Property(name).HasPrecision(28, 6);
        builder.HasIndex(row => row.YearMonth);
        builder.HasOne<NormalizedCompanyRow>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Cascade);
    }
}
