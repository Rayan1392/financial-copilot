using System.Security.Cryptography;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>Import requests and trade rows (Feature 205 Slice A).</summary>
public sealed class EfCoreImeTradeStore(FinancialIngestionDbContext db) : IImeTradeStore
{
    public async Task<Guid> BeginRequestAsync(
        ImeMarket market, ImeImportKind kind, ImeDateRange range, string requestedBy, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = new ImeImportRequestRow
        {
            Id = Guid.NewGuid(),
            Market = market.ToString(),
            Kind = kind.ToString(),
            FromDate = range.From,
            ToDate = range.To,
            TehranStartDate = ImeSchedule.TehranDate(at),
            Status = nameof(ImeImportStatus.Running),
            RequestedBy = Truncate(requestedBy, 256) ?? "system",
            StartedAt = at
        };
        db.ImeImportRequests.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        db.Entry(row).State = EntityState.Detached;
        return row.Id;
    }

    public async Task<IReadOnlySet<string>> ExistingFingerprintsAsync(ImeDateRange range, CancellationToken cancellationToken)
    {
        var list = await db.ImeTrades.AsNoTracking()
            .Where(row => row.TradeDate >= range.From && row.TradeDate <= range.To)
            .Select(row => row.SourceFingerprint)
            .ToListAsync(cancellationToken);
        return new HashSet<string>(list, StringComparer.Ordinal);
    }

    public async Task<int> SaveAsync(
        Guid requestId, IReadOnlyList<ImeTradeToStore> trades, IReadOnlyList<ImeProducer> producers, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await SaveOnceAsync(requestId, trades, producers, at, cancellationToken);
            }
            catch (DbUpdateException) when (attempt == 1)
            {
                // Another process stored some of the same rows or producers meanwhile: start again from the database.
                db.ChangeTracker.Clear();
            }
        }
    }

    private async Task<int> SaveOnceAsync(
        Guid requestId, IReadOnlyList<ImeTradeToStore> trades, IReadOnlyList<ImeProducer> producers, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var producerIds = new Dictionary<Guid, Guid>();
            foreach (var producer in producers)
                producerIds[producer.Id] = await ImeProducerPersistence.UpsertAsync(db, producer, at, cancellationToken);

            var fingerprints = trades.Select(trade => trade.Fingerprint).ToList();
            var stored = fingerprints.Count == 0
                ? new HashSet<string>(StringComparer.Ordinal)
                : new HashSet<string>(
                    await db.ImeTrades.AsNoTracking().Where(row => fingerprints.Contains(row.SourceFingerprint))
                        .Select(row => row.SourceFingerprint).ToListAsync(cancellationToken),
                    StringComparer.Ordinal);

            var inserted = 0;
            foreach (var trade in trades)
            {
                if (!stored.Add(trade.Fingerprint)) continue;
                db.ImeTrades.Add(ToRow(requestId, trade, trade.ProducerId is { } id && producerIds.TryGetValue(id, out var real) ? real : trade.ProducerId, at));
                inserted++;
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            db.ChangeTracker.Clear();
            return inserted;
        });
    }

    public async Task CompleteRequestAsync(
        Guid requestId, ImeFetchResult fetch, ImeImportStatus status, ImeImportCounts counts, string? error, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var row = await db.ImeImportRequests.SingleAsync(item => item.Id == requestId, cancellationToken);
        row.Status = status.ToString();
        row.FinishedAt = at;
        row.Attempts = fetch.Attempts;
        row.HttpStatus = fetch.HttpStatus;
        row.DurationMs = (int)Math.Min(int.MaxValue, fetch.Duration.TotalMilliseconds);
        row.RowsReceived = counts.RowsReceived;
        row.RowsRejected = counts.RowsRejected;
        row.RowsInserted = counts.RowsInserted;
        row.RowsExisting = counts.RowsExisting;
        row.MappedRows = counts.MappedRows;
        row.UnmappedRows = counts.UnmappedRows;
        row.ConflictRows = counts.ConflictRows;
        row.MismatchRows = counts.MismatchRows;
        row.NewProducers = counts.NewProducers;
        row.NewConflicts = counts.NewConflicts;
        row.Error = Truncate(error, 2000);
        if (fetch.RawBody is { } raw)
        {
            row.RawBodyGzip = raw;
            row.RawBodyBytes = raw.LongLength;
            row.RawBodySha256 = Convert.ToHexStringLower(SHA256.HashData(raw));
        }

        await db.SaveChangesAsync(cancellationToken);
        db.Entry(row).State = EntityState.Detached;
    }

    public async Task<IReadOnlyList<(ImeImportStatus Status, DateTimeOffset StartedAt)>> RequestsOfDayAsync(
        ImeMarket market, ImeImportKind kind, DateOnly tehranDate, CancellationToken cancellationToken)
    {
        var kindName = kind.ToString();
        var marketName = market.ToString();
        var rows = await db.ImeImportRequests.AsNoTracking()
            .Where(row => row.Market == marketName && row.Kind == kindName && row.TehranStartDate == tehranDate)
            .Select(row => new { row.Status, row.StartedAt })
            .ToListAsync(cancellationToken);
        return rows.Select(row => (Enum.Parse<ImeImportStatus>(row.Status), row.StartedAt)).ToList();
    }

    public async Task<int> PurgeRawBodiesAsync(DateTimeOffset before, int batchSize, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var succeeded = nameof(ImeImportStatus.Succeeded);
        var ids = await db.ImeImportRequests
            .Where(row => row.Status == succeeded && row.RawBodyGzip != null && row.FinishedAt != null && row.FinishedAt < before)
            .OrderBy(row => row.FinishedAt)
            .Select(row => row.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0) return 0;

        return await db.ImeImportRequests
            .Where(row => ids.Contains(row.Id))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.RawBodyGzip, (byte[]?)null)
                .SetProperty(row => row.RawBodyPurgedAt, at), cancellationToken);
    }

    public Task<int> ReResolveAsync(Guid producerId, Guid? companyId, DateTimeOffset at, CancellationToken cancellationToken) =>
        db.ImeTrades
            .Where(row => row.ImeProducerId == producerId && row.ResolvedCompanyId != companyId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(row => row.ResolvedCompanyId, companyId)
                .SetProperty(row => row.MappingResolvedAtUtc, at), cancellationToken);

    private static ImeTradeRow ToRow(Guid requestId, ImeTradeToStore trade, Guid? producerId, DateTimeOffset at)
    {
        var source = trade.Source;
        return new ImeTradeRow
        {
            Id = Guid.NewGuid(),
            ImportRequestId = requestId,
            Market = trade.Market.ToString(),
            TradeDate = trade.TradeDate,
            SourceId = trade.Source.SourceId,
            ExchangeRate = trade.Source.ExchangeRate,
            ValueThousandRial = trade.ValueThousandRial,
            SourceFingerprint = trade.Fingerprint,
            GoodsName = source.GoodsName,
            Symbol = source.Symbol ?? string.Empty,
            ProducerName = source.ProducerName,
            ContractType = source.ContractType,
            MinPrice = source.MinPrice,
            Price = source.Price,
            MaxPrice = source.MaxPrice,
            Arze = source.Arze,
            ArzeBasePrice = source.ArzeBasePrice,
            ArzeMinPrice = source.ArzeMinPrice,
            Taghaza = source.Taghaza,
            TaghazaVoroudi = source.TaghazaVoroudi,
            TaghazaMaxPrice = source.TaghazaMaxPrice,
            Quantity = source.Quantity,
            TotalPrice = source.TotalPrice,
            Date = source.Date,
            DeliveryDate = source.DeliveryDate,
            Warehouse = source.Warehouse,
            ArzehKonandeh = source.ArzehKonandeh,
            SettlementDate = source.SettlementDate,
            Category = source.Category,
            XTalarReportPk = source.XTalarReportPk,
            BArzehRadifTarSarresid = source.BArzehRadifTarSarresid,
            CBrokerSpcName = source.CBrokerSpcName,
            ModeDescription = source.ModeDescription,
            MethodDescription = source.MethodDescription,
            MinPrice1 = source.MinPrice1,
            Price1 = source.Price1,
            Currency = source.Currency,
            Unit = source.Unit,
            ArzehPk = source.ArzehPk,
            Talar = source.Talar,
            PacketName = source.PacketName,
            Tasvieh = source.Tasvieh,
            ProducerCode = trade.ProducerCode?.Value,
            PriceTotalMismatch = trade.PriceTotalMismatch,
            ImeProducerId = producerId,
            ResolvedCompanyId = trade.ResolvedCompanyId,
            MappingResolvedAtUtc = trade.ResolvedCompanyId is null ? null : at,
            InsertedAt = at
        };
    }

    internal static string? Truncate(string? value, int length) =>
        value is null ? null : value.Length <= length ? value : value[..length];
}

/// <summary>Maps the <see cref="ImeProducer"/> aggregate to its rows.</summary>
internal static class ImeProducerPersistence
{
    /// <summary>
    /// Writes the aggregate. A new producer whose code another process registered meanwhile is merged into the stored
    /// row (its id is returned instead); the caller's unique index retry covers a race on insert.
    /// </summary>
    public static async Task<Guid> UpsertAsync(FinancialIngestionDbContext db, ImeProducer producer, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var code = producer.Code.Value;
        var row = await db.ImeProducers.SingleOrDefaultAsync(item => item.Id == producer.Id, cancellationToken)
                  ?? await db.ImeProducers.SingleOrDefaultAsync(item => item.ProducerCode == code, cancellationToken);
        var isNew = row is null;
        row ??= new ImeProducerRow { Id = producer.Id, ProducerCode = code, CreatedAtUtc = at };
        if (isNew) db.ImeProducers.Add(row);

        var latestAccepted = producer.Names.Where(name => name.Accepted).OrderByDescending(name => name.LastSeenAt).FirstOrDefault();
        row.ProducerName = EfCoreImeTradeStore.Truncate(producer.DisplayName, 512) ?? string.Empty;
        row.NormalizedProducerName = EfCoreImeTradeStore.Truncate(latestAccepted?.NormalizedName ?? ImeNameNormalizer.Normalize(producer.DisplayName), 512) ?? string.Empty;
        row.Status = producer.Status.ToString();
        row.LastObservedSymbol = EfCoreImeTradeStore.Truncate(producer.LastSymbol, 64);
        row.FirstSeenAtUtc = isNew ? producer.FirstSeenAt : Min(row.FirstSeenAtUtc, producer.FirstSeenAt);
        row.LastSeenAtUtc = isNew ? producer.LastSeenAt : Max(row.LastSeenAtUtc, producer.LastSeenAt);
        row.UpdatedAtUtc = at;
        var id = row.Id;

        var names = await db.ImeProducerNames.Where(name => name.ImeProducerId == id).ToListAsync(cancellationToken);
        foreach (var variant in producer.Names)
        {
            var nameRow = names.FirstOrDefault(name => name.NormalizedName == variant.NormalizedName);
            if (nameRow is null)
            {
                db.ImeProducerNames.Add(new ImeProducerNameRow
                {
                    ImeProducerId = id,
                    NormalizedName = EfCoreImeTradeStore.Truncate(variant.NormalizedName, 512)!,
                    SourceName = EfCoreImeTradeStore.Truncate(variant.SourceName, 512)!,
                    Accepted = variant.Accepted,
                    FirstSeenAtUtc = variant.FirstSeenAt,
                    LastSeenAtUtc = variant.LastSeenAt
                });
                continue;
            }

            nameRow.Accepted |= variant.Accepted;
            if (variant.LastSeenAt >= nameRow.LastSeenAtUtc)
            {
                nameRow.LastSeenAtUtc = variant.LastSeenAt;
                nameRow.SourceName = EfCoreImeTradeStore.Truncate(variant.SourceName, 512)!;
            }

            nameRow.FirstSeenAtUtc = Min(nameRow.FirstSeenAtUtc, variant.FirstSeenAt);
        }

        // A stored name the aggregate did not know (another process added it) keeps the row in conflict until reviewed.
        if (names.Any(name => !name.Accepted && producer.Names.All(variant => variant.NormalizedName != name.NormalizedName)))
            row.Status = nameof(ImeProducerStatus.Conflict);

        var mappings = await db.ImeProducerCompanyMappings.Where(mapping => mapping.ImeProducerId == id).ToListAsync(cancellationToken);
        // Disable first so the filtered unique index never sees two active rows inside one save.
        var disabled = false;
        foreach (var mapping in producer.Mappings.Where(mapping => !mapping.IsActive))
        {
            var mappingRow = mappings.FirstOrDefault(item => item.Id == mapping.Id);
            if (mappingRow is null || !mappingRow.IsActive) continue;
            disabled = true;
            mappingRow.IsActive = false;
            mappingRow.MappingStatus = "Disabled";
            mappingRow.UpdatedBy = mapping.UpdatedBy;
            mappingRow.UpdatedAtUtc = mapping.UpdatedAt;
        }

        if (disabled)
            await db.SaveChangesAsync(cancellationToken);

        foreach (var mapping in producer.Mappings.Where(mapping => mapping.IsActive && mappings.All(item => item.Id != mapping.Id)))
        {
            db.ImeProducerCompanyMappings.Add(new ImeProducerCompanyMappingRow
            {
                Id = mapping.Id,
                ImeProducerId = id,
                CompanyId = mapping.CompanyId,
                MappingStatus = "Active",
                MappingSource = mapping.Source,
                IsActive = true,
                MappedBy = mapping.MappedBy,
                MappedAtUtc = mapping.MappedAt
            });
        }

        foreach (var review in producer.NewReviews)
        {
            db.ImeProducerReviews.Add(new ImeProducerReviewRow
            {
                ImeProducerId = id,
                Decision = review.Decision.ToString(),
                Actor = review.Actor,
                Note = EfCoreImeTradeStore.Truncate(review.Note, 1000),
                AcceptedNames = EfCoreImeTradeStore.Truncate(string.Join(" | ", review.AcceptedNames), 4000) ?? string.Empty,
                ReviewedAtUtc = review.At
            });
        }

        return id;
    }

    public static ImeProducer Restore(ImeProducerRow row, IEnumerable<ImeProducerNameRow> names, IEnumerable<ImeProducerCompanyMappingRow> mappings) =>
        ImeProducer.Restore(
            row.Id,
            ImeProducerCode.Parse(row.ProducerCode) ?? throw new InvalidOperationException($"Stored IME producer code '{row.ProducerCode}' is invalid."),
            row.ProducerName,
            row.FirstSeenAtUtc,
            row.LastSeenAtUtc,
            row.LastObservedSymbol,
            names.Select(name => new ImeProducerNameVariant(name.NormalizedName, name.SourceName, name.Accepted, name.FirstSeenAtUtc, name.LastSeenAtUtc)),
            mappings.Select(mapping => new ImeProducerMapping(
                mapping.Id, mapping.CompanyId, mapping.IsActive, mapping.MappedBy, mapping.MappedAtUtc, mapping.UpdatedBy, mapping.UpdatedAtUtc)));

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a >= b ? a : b;
}

public sealed class EfCoreImeProducerRepository(FinancialIngestionDbContext db) : IImeProducerRepository
{
    public async Task<IReadOnlyDictionary<string, ImeProducer>> GetByCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (codes.Count == 0) return new Dictionary<string, ImeProducer>(StringComparer.Ordinal);
        var rows = await db.ImeProducers.AsNoTracking().Where(row => codes.Contains(row.ProducerCode)).ToListAsync(cancellationToken);
        return await RestoreAsync(rows, cancellationToken);
    }

    public async Task<ImeProducer?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.ImeProducers.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (row is null) return null;
        return (await RestoreAsync([row], cancellationToken)).Values.Single();
    }

    public async Task SaveAsync(ImeProducer producer, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await ImeProducerPersistence.UpsertAsync(db, producer, at, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private async Task<Dictionary<string, ImeProducer>> RestoreAsync(List<ImeProducerRow> rows, CancellationToken cancellationToken)
    {
        var ids = rows.Select(row => row.Id).ToList();
        var names = await db.ImeProducerNames.AsNoTracking().Where(name => ids.Contains(name.ImeProducerId)).ToListAsync(cancellationToken);
        var mappings = await db.ImeProducerCompanyMappings.AsNoTracking().Where(mapping => ids.Contains(mapping.ImeProducerId)).ToListAsync(cancellationToken);
        return rows.ToDictionary(
            row => row.ProducerCode,
            row => ImeProducerPersistence.Restore(
                row, names.Where(name => name.ImeProducerId == row.Id), mappings.Where(mapping => mapping.ImeProducerId == row.Id)),
            StringComparer.Ordinal);
    }
}

public sealed class EfCoreImeCompanyDirectory(FinancialIngestionDbContext db) : IImeCompanyDirectory
{
    public async Task<IReadOnlyList<ImeCompanyCandidate>> SearchAsync(string query, int limit, CancellationToken cancellationToken)
    {
        var text = query?.Trim() ?? string.Empty;
        if (text.Length < 2) return [];
        var rows = await db.Companies.AsNoTracking()
            .Where(row => row.Name.Contains(text) ||
                          (row.CompanySymbol != null && row.CompanySymbol.Contains(text)) ||
                          (row.TseSymbol != null && row.TseSymbol.Contains(text)) ||
                          (row.InstrumentCode != null && row.InstrumentCode.Contains(text)))
            .OrderBy(row => row.CompanySymbol == text ? 0 : 1)
            .ThenBy(row => row.Name)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(row => new ImeCompanyCandidate(row.Id, row.Name, row.CompanySymbol, row.ProviderName, row.ExternalCompanyId, row.TseSymbol))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public Task<ImeCompanyCandidate?> GetAsync(Guid companyId, CancellationToken cancellationToken) =>
        db.Companies.AsNoTracking().Where(row => row.Id == companyId)
            .Select(row => new ImeCompanyCandidate(row.Id, row.Name, row.CompanySymbol, row.ProviderName, row.ExternalCompanyId, row.TseSymbol))
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ImeCompanyCandidate>> ListWithSymbolAsync(CancellationToken cancellationToken) =>
        await db.Companies.AsNoTracking().Where(row => row.CompanySymbol != null && row.CompanySymbol != "")
            .Select(row => new ImeCompanyCandidate(row.Id, row.Name, row.CompanySymbol, row.ProviderName, row.ExternalCompanyId, row.TseSymbol))
            .ToListAsync(cancellationToken);
}
