using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Options.Selection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FinancialCopilot.Infrastructure.Conversations.Persistence;

/// <summary>
/// Feature 196 task 6.1: one stored selection snapshot (design §8.7): every contract of the answer's side and expiries
/// with its book, the quote, HV, rate, fees and settlement terms, as compressed JSON. Owner ids only; no question text.
/// </summary>
public sealed class OptionSelectionSnapshotRow
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ActorId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public int PayloadVersion { get; set; }
    public byte[] Payload { get; set; } = [];
}

public sealed class OptionSelectionSnapshotRowConfiguration : IEntityTypeConfiguration<OptionSelectionSnapshotRow>
{
    public void Configure(EntityTypeBuilder<OptionSelectionSnapshotRow> builder)
    {
        builder.ToTable("OptionSelectionSnapshots");
        builder.HasKey(row => row.Id);
        builder.HasIndex(row => row.ExpiresAt);
        builder.HasIndex(row => new { row.TenantId, row.ActorId });
        builder.Property(row => row.Payload).IsRequired();
    }
}

/// <summary>The EF store behind <see cref="IOptionSelectionSnapshotStore"/>; a row is found only by its owner.</summary>
public sealed class EfCoreOptionSelectionSnapshotStore(ConversationDbContext dbContext) : IOptionSelectionSnapshotStore
{
    public const int CurrentPayloadVersion = 1;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        NumberHandling = JsonNumberHandling.Strict
    };

    public async Task SaveAsync(OptionSelectionSnapshot snapshot, CancellationToken cancellationToken)
    {
        dbContext.Set<OptionSelectionSnapshotRow>().Add(new OptionSelectionSnapshotRow
        {
            Id = snapshot.Id,
            TenantId = snapshot.TenantId,
            ActorId = snapshot.ActorId,
            CreatedAt = snapshot.CreatedAt,
            ExpiresAt = snapshot.ExpiresAt,
            PayloadVersion = CurrentPayloadVersion,
            Payload = Compress(snapshot.Data)
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<OptionSelectionSnapshot?> FindAsync(Guid snapshotId, Guid tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        var row = await dbContext.Set<OptionSelectionSnapshotRow>().AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == snapshotId && item.TenantId == tenantId && item.ActorId == actorId, cancellationToken);
        return row is null || row.PayloadVersion != CurrentPayloadVersion
            ? null
            : new OptionSelectionSnapshot(row.Id, row.TenantId, row.ActorId, row.CreatedAt, row.ExpiresAt, Decompress(row.Payload));
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.Set<OptionSelectionSnapshotRow>().Where(row => row.ExpiresAt < now).ExecuteDeleteAsync(cancellationToken);

    internal static byte[] Compress(OptionSelectionSnapshotData data)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            JsonSerializer.Serialize(gzip, data, Json);
        return buffer.ToArray();
    }

    internal static OptionSelectionSnapshotData Decompress(byte[] payload)
    {
        using var gzip = new GZipStream(new MemoryStream(payload), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<OptionSelectionSnapshotData>(gzip, Json)
               ?? throw new InvalidDataException("Empty option selection snapshot.");
    }
}
