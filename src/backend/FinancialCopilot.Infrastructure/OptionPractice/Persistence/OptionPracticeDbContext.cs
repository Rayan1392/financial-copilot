using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.OptionPractice.Persistence;

/// <summary>
/// The tables of the option practice (Feature 174). Separate from the market data: contracts are referenced by identity
/// only, without a foreign key, so the practice can be removed without touching them.
/// </summary>
public sealed class OptionPracticeDbContext(DbContextOptions<OptionPracticeDbContext> options) : DbContext(options)
{
    public DbSet<PracticeAccountRow> Accounts => Set<PracticeAccountRow>();

    public DbSet<PracticeOrderRow> Orders => Set<PracticeOrderRow>();

    public DbSet<PracticePositionRow> Positions => Set<PracticePositionRow>();

    public DbSet<PracticeLedgerEntryRow> LedgerEntries => Set<PracticeLedgerEntryRow>();

    public DbSet<PracticePositionEventRow> PositionEvents => Set<PracticePositionEventRow>();

    public DbSet<PracticeDailyRecordRow> DailyRecords => Set<PracticeDailyRecordRow>();

    public DbSet<PracticeRunRow> Runs => Set<PracticeRunRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(
            typeof(OptionPracticeDbContext).Assembly,
            type => type.Namespace == typeof(OptionPracticeDbContext).Namespace);
}

public sealed class OptionPracticeDbContextDesignTimeFactory : IDesignTimeDbContextFactory<OptionPracticeDbContext>
{
    public OptionPracticeDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("FINANCIAL_COPILOT_CONNECTION_STRING")
            ?? throw new InvalidOperationException(
                "FINANCIAL_COPILOT_CONNECTION_STRING is required for OptionPracticeDbContext design-time operations.");
        return new OptionPracticeDbContext(
            new DbContextOptionsBuilder<OptionPracticeDbContext>().UseNpgsql(connectionString).Options);
    }
}

public sealed class PracticeAccountRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public int Cycle { get; set; }
    public decimal Cash { get; set; }

    /// <summary>Sum of the pending orders' reserves; kept so the database can check it against the cash.</summary>
    public decimal Reserved { get; set; }

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? LastResetAt { get; set; }
    public DateOnly? LastProcessedDate { get; set; }
    public int LedgerSequence { get; set; }
    public int Version { get; set; }
}

/// <summary>The contract of an order or a position, with its terms at that moment.</summary>
public abstract class PracticeContractColumns
{
    public Guid ContractInstrumentId { get; set; }
    public string ContractSymbol { get; set; } = string.Empty;
    public Guid UnderlyingInstrumentId { get; set; }
    public string UnderlyingSymbol { get; set; } = string.Empty;
    public bool UnderlyingIsFund { get; set; }
    public string OptionSide { get; set; } = string.Empty;
    public decimal Strike { get; set; }
    public int ContractSize { get; set; }
    public DateOnly Expiry { get; set; }
}

public sealed class PracticeOrderRow : PracticeContractColumns
{
    public const string Pending = "Pending";

    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public int Cycle { get; set; }
    public string Action { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal LimitPrice { get; set; }
    public decimal Reserve { get; set; }
    public string? Reason { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateOnly TradingDate { get; set; }
    public string Status { get; set; } = Pending;
    public string Outcome { get; set; } = string.Empty;
    public DateTimeOffset? SessionCheckedAt { get; set; }
    public string SessionOutcome { get; set; } = string.Empty;
    public int DatesWithoutRow { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateOnly? DecidedOn { get; set; }
    public decimal? FillPrice { get; set; }
    public decimal? Fee { get; set; }
}

public sealed class PracticePositionRow : PracticeContractColumns
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public int Cycle { get; set; }
    public int Quantity { get; set; }

    /// <summary>Contracts promised to pending sells; kept so the database can check them against the position.</summary>
    public int ReservedQuantity { get; set; }

    public decimal Cost { get; set; }
    public DateOnly OpenedOn { get; set; }
    public DateOnly LastBuyDate { get; set; }
    public int BoughtOnLastBuyDate { get; set; }
    public decimal? LastPrice { get; set; }
    public DateOnly? LastPriceDate { get; set; }
    public DateTimeOffset? ExerciseRequestedAt { get; set; }
    public int DatesAwaitingPrice { get; set; }
    public DateOnly? ClosedOn { get; set; }
    public string? ClosingKind { get; set; }
}

public sealed class PracticeLedgerEntryRow
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public int Cycle { get; set; }
    public int Sequence { get; set; }
    public DateOnly Date { get; set; }
    public string Kind { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public Guid? ReferenceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class PracticePositionEventRow
{
    public Guid Id { get; set; }
    public Guid PositionId { get; set; }
    public DateOnly Date { get; set; }
    public string Kind { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The event's figures as JSON; never free text.</summary>
    public string Details { get; set; } = string.Empty;
}

public sealed class PracticeDailyRecordRow
{
    public Guid Id { get; set; }
    public Guid AccountId { get; set; }
    public int Cycle { get; set; }
    public DateOnly Date { get; set; }
    public decimal Cash { get; set; }
    public decimal PositionsValue { get; set; }
    public int PositionsNotCurrent { get; set; }
}

/// <summary>Counts of one run; nothing about a single account.</summary>
public sealed class PracticeRunRow
{
    public Guid Id { get; set; }
    public string Kind { get; set; } = string.Empty;
    public DateOnly? Date { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset CompletedAt { get; set; }
    public int AccountsProcessed { get; set; }
    public int AccountsSkipped { get; set; }
    public int AccountsFailed { get; set; }
    public int OrdersFilled { get; set; }
    public int OrdersUnfilled { get; set; }
    public int Expiries { get; set; }
    public bool TimedOut { get; set; }
}

public sealed class PracticeAccountRowConfiguration : IEntityTypeConfiguration<PracticeAccountRow>
{
    public void Configure(EntityTypeBuilder<PracticeAccountRow> builder)
    {
        builder.ToTable("PracticeAccounts", table => table.HasCheckConstraint(
            "CK_PracticeAccounts_Cash", "\"Reserved\" >= 0 AND \"Reserved\" <= \"Cash\""));
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Cash).HasColumnType("numeric(20,0)");
        builder.Property(row => row.Reserved).HasColumnType("numeric(20,0)");
        builder.Property(row => row.Version).IsConcurrencyToken();
        builder.HasIndex(row => new { row.TenantId, row.ActorId }).IsUnique();
    }
}

public sealed class PracticeOrderRowConfiguration : IEntityTypeConfiguration<PracticeOrderRow>
{
    public void Configure(EntityTypeBuilder<PracticeOrderRow> builder)
    {
        builder.ToTable("PracticeOrders", table =>
        {
            table.HasCheckConstraint("CK_PracticeOrders_Status", "\"Status\" IN ('Pending', 'Filled', 'Unfilled', 'Cancelled')");
            table.HasCheckConstraint("CK_PracticeOrders_Action", "\"Action\" IN ('Buy', 'Sell')");
            table.HasCheckConstraint("CK_PracticeOrders_Amounts", "\"Quantity\" > 0 AND \"LimitPrice\" > 0 AND \"Reserve\" >= 0");
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        PracticeContractMapping.Configure(builder);
        builder.Property(row => row.LimitPrice).HasColumnType("numeric(18,4)");
        builder.Property(row => row.Reserve).HasColumnType("numeric(20,0)");
        builder.Property(row => row.FillPrice).HasColumnType("numeric(18,4)");
        builder.Property(row => row.Fee).HasColumnType("numeric(20,0)");
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.IdempotencyKey).HasMaxLength(64).IsRequired();
        builder.Property(row => row.Status).HasMaxLength(16).IsRequired();
        builder.Property(row => row.Action).HasMaxLength(8).IsRequired();
        builder.Property(row => row.Outcome).HasMaxLength(32).IsRequired();
        builder.Property(row => row.SessionOutcome).HasMaxLength(32).IsRequired();
        builder.HasOne<PracticeAccountRow>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.IdempotencyKey }).IsUnique();
        builder.HasIndex(row => new { row.AccountId, row.ContractInstrumentId, row.Action })
            .IsUnique()
            .HasFilter("\"Status\" = 'Pending'")
            .HasDatabaseName("IX_PracticeOrders_Pending");
        // The two runs read pending orders over all accounts; the history reads decided ones of one account.
        builder.HasIndex(row => new { row.TradingDate, row.CreatedAt })
            .HasFilter("\"Status\" = 'Pending'")
            .HasDatabaseName("IX_PracticeOrders_ToJudge");
        builder.HasIndex(row => new { row.AccountId, row.DecidedAt });
    }
}

public sealed class PracticePositionRowConfiguration : IEntityTypeConfiguration<PracticePositionRow>
{
    public void Configure(EntityTypeBuilder<PracticePositionRow> builder)
    {
        builder.ToTable("PracticePositions", table =>
        {
            table.HasCheckConstraint("CK_PracticePositions_Amounts", "\"Quantity\" >= 0 AND \"Cost\" >= 0");
            table.HasCheckConstraint(
                "CK_PracticePositions_Reserved", "\"ReservedQuantity\" >= 0 AND \"ReservedQuantity\" <= \"Quantity\"");
        });
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        PracticeContractMapping.Configure(builder);
        builder.Property(row => row.Cost).HasColumnType("numeric(20,0)");
        builder.Property(row => row.LastPrice).HasColumnType("numeric(18,4)");
        builder.Property(row => row.ClosingKind).HasMaxLength(32);
        builder.HasOne<PracticeAccountRow>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.ContractInstrumentId })
            .IsUnique()
            .HasFilter("\"ClosedOn\" IS NULL")
            .HasDatabaseName("IX_PracticePositions_Open");
    }
}

public sealed class PracticeLedgerEntryRowConfiguration : IEntityTypeConfiguration<PracticeLedgerEntryRow>
{
    public void Configure(EntityTypeBuilder<PracticeLedgerEntryRow> builder)
    {
        builder.ToTable("PracticeLedgerEntries");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Kind).HasMaxLength(24).IsRequired();
        builder.Property(row => row.Amount).HasColumnType("numeric(20,0)");
        builder.Property(row => row.BalanceAfter).HasColumnType("numeric(20,0)");
        builder.HasOne<PracticeAccountRow>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.Sequence }).IsUnique();
        builder.HasIndex(row => row.CreatedAt).HasFilter("\"Kind\" = 'Reset'").HasDatabaseName("IX_PracticeLedgerEntries_Resets");
    }
}

public sealed class PracticePositionEventRowConfiguration : IEntityTypeConfiguration<PracticePositionEventRow>
{
    public void Configure(EntityTypeBuilder<PracticePositionEventRow> builder)
    {
        builder.ToTable("PracticePositionEvents");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Kind).HasMaxLength(32).IsRequired();
        builder.Property(row => row.Details).HasMaxLength(1_000).IsRequired();
        builder.HasOne<PracticePositionRow>().WithMany().HasForeignKey(row => row.PositionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.PositionId, row.Date });
    }
}

public sealed class PracticeRunRowConfiguration : IEntityTypeConfiguration<PracticeRunRow>
{
    public void Configure(EntityTypeBuilder<PracticeRunRow> builder)
    {
        builder.ToTable("PracticeRuns");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.Kind).HasMaxLength(16).IsRequired();
        builder.HasIndex(row => row.StartedAt);
    }
}

public sealed class PracticeDailyRecordRowConfiguration : IEntityTypeConfiguration<PracticeDailyRecordRow>
{
    public void Configure(EntityTypeBuilder<PracticeDailyRecordRow> builder)
    {
        builder.ToTable("PracticeDailyRecords");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Cash).HasColumnType("numeric(20,0)");
        builder.Property(row => row.PositionsValue).HasColumnType("numeric(20,0)");
        builder.HasOne<PracticeAccountRow>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(row => new { row.AccountId, row.Date }).IsUnique();
        builder.HasIndex(row => row.Date);
    }
}

internal static class PracticeContractMapping
{
    public static void Configure<TRow>(EntityTypeBuilder<TRow> builder) where TRow : PracticeContractColumns
    {
        builder.Property(row => row.ContractSymbol).HasMaxLength(64).IsRequired();
        builder.Property(row => row.UnderlyingSymbol).HasMaxLength(64).IsRequired();
        builder.Property(row => row.OptionSide).HasMaxLength(8).IsRequired();
        builder.Property(row => row.Strike).HasColumnType("numeric(18,4)");
    }
}
