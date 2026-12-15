using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>
/// Feature 199 phase 1 C1: versioned snapshot and signal rows. A snapshot whose algorithm and data version equal the
/// current row's is not written again; a different one supersedes it (generation + 1). Nothing is updated in place except
/// <c>SupersededAt</c>, so the stored history is the "as published" record (design §13.1).
/// </summary>
public sealed class EfCoreTechnicalSnapshotStore(FinancialIngestionDbContext dbContext) : ITechnicalSnapshotStore
{
    internal static readonly JsonSerializerOptions PayloadJson = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<SnapshotWriteOutcome> SaveAsync(TechnicalSnapshot snapshot, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var timeframe = snapshot.Timeframe.ToString();
        var basis = snapshot.Basis.ToString();
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var current = await dbContext.TechnicalDailySnapshots
            .Where(row => row.InsCode == snapshot.InsCode && row.TradingDate == snapshot.TradingDate && row.Timeframe == timeframe &&
                          row.Basis == basis && row.SupersededAt == null)
            .ToListAsync(cancellationToken);
        if (current.Count == 1 && current[0].AlgorithmVersion == snapshot.AlgorithmVersion && current[0].DataVersion == snapshot.DataVersion &&
            current[0].Eligible == snapshot.Eligible && current[0].HaltMarketDays == snapshot.HaltMarketDays)
            return SnapshotWriteOutcome.Unchanged;

        var generation = current.Count == 0
            ? await dbContext.TechnicalDailySnapshots
                .Where(row => row.InsCode == snapshot.InsCode && row.TradingDate == snapshot.TradingDate && row.Timeframe == timeframe && row.Basis == basis)
                .Select(row => (int?)row.Generation)
                .MaxAsync(cancellationToken) ?? 0
            : current.Max(row => row.Generation);
        foreach (var row in current)
            row.SupersededAt = at;
        // The filtered unique index allows one current row; clear the old one before inserting the new one.
        await dbContext.SaveChangesAsync(cancellationToken);

        var rating = snapshot.Rating;
        dbContext.TechnicalDailySnapshots.Add(new TechnicalDailySnapshotRow
        {
            Id = Guid.NewGuid(),
            InsCode = snapshot.InsCode,
            TradingDate = snapshot.TradingDate,
            Timeframe = timeframe,
            Basis = basis,
            AlgorithmVersion = snapshot.AlgorithmVersion,
            DataVersion = snapshot.DataVersion,
            Generation = generation + 1,
            Bars = snapshot.Bars,
            Eligible = snapshot.Eligible,
            HaltMarketDays = snapshot.HaltMarketDays,
            Summary = rating.Summary.Value,
            SummaryLabel = rating.Summary.Label?.ToString(),
            SummaryNeedle = rating.Summary.ShowNeedle,
            Oscillators = rating.Oscillators.Value,
            OscillatorsPresent = rating.Oscillators.Present,
            OscillatorsApplicable = rating.Oscillators.Applicable,
            OscillatorsNeedle = rating.Oscillators.ShowNeedle,
            MovingAverages = rating.MovingAverages.Value,
            MovingAveragesPresent = rating.MovingAverages.Present,
            MovingAveragesApplicable = rating.MovingAverages.Applicable,
            MovingAveragesNeedle = rating.MovingAverages.ShowNeedle,
            PayloadJson = TechnicalSnapshotPayload.From(snapshot).ToJson(),
            CreatedAt = at
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return SnapshotWriteOutcome.Written;
    }

    public async Task<int> SaveSignalsAsync(long insCode, IReadOnlyList<TechnicalSignal> signals, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signals);
        if (signals.Count == 0)
            return 0;
        await using var transaction = dbContext.Database.IsRelational()
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var since = signals.Min(signal => signal.OccurredOn);
        var stored = await dbContext.TechnicalSignals
            .Where(row => row.InsCode == insCode && row.OccurredOn >= since && row.SupersededAt == null)
            .ToListAsync(cancellationToken);
        var byKey = stored.ToLookup(row => (row.Timeframe, row.Basis, row.SignalType, row.Direction, row.OccurredOn));

        var written = 0;
        var inserts = new List<TechnicalSignalRow>();
        foreach (var signal in signals)
        {
            var key = (signal.Timeframe.ToString(), signal.Basis.ToString(), signal.SignalType, signal.Direction.ToString(), signal.OccurredOn);
            var existing = byKey[key].ToList();
            if (existing.Count == 1 && existing[0].ConfirmedOn == signal.ConfirmedOn && existing[0].Failed == signal.Failed &&
                existing[0].AlgorithmVersion == TechnicalSnapshotBuilder.AlgorithmVersion)
                continue;
            foreach (var row in existing)
                row.SupersededAt = at;
            inserts.Add(new TechnicalSignalRow
            {
                Id = Guid.NewGuid(),
                InsCode = insCode,
                Timeframe = key.Item1,
                Basis = key.Item2,
                SignalType = signal.SignalType,
                Direction = key.Item4,
                OccurredOn = signal.OccurredOn,
                ConfirmedOn = signal.ConfirmedOn,
                Failed = signal.Failed,
                DistancePercent = double.IsFinite(signal.DistancePercent) ? signal.DistancePercent : 0,
                AlgorithmVersion = TechnicalSnapshotBuilder.AlgorithmVersion,
                CreatedAt = at
            });
            written++;
        }

        if (written > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.TechnicalSignals.AddRange(inserts);
            await dbContext.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
        }

        dbContext.ChangeTracker.Clear();
        return written;
    }

    public async Task<Guid> StartRunAsync(DateOnly asOf, string trigger, int instruments, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = new TechnicalSnapshotRunRow
        {
            Id = Guid.NewGuid(),
            AsOf = asOf,
            Trigger = trigger.Length <= TechnicalSnapshotRunRow.TriggerMaxLength ? trigger : trigger[..TechnicalSnapshotRunRow.TriggerMaxLength],
            Status = "Running",
            Instruments = instruments,
            StartedAt = at
        };
        dbContext.TechnicalSnapshotRuns.Add(row);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
        return row.Id;
    }

    public async Task FinishRunAsync(Guid runId, TechnicalSnapshotRunCounts counts, string? error, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var row = await dbContext.TechnicalSnapshotRuns.SingleAsync(item => item.Id == runId, cancellationToken);
        row.Status = error is null ? "Completed" : "Failed";
        row.Written = counts.Written;
        row.Unchanged = counts.Unchanged;
        row.NoBars = counts.NoBars;
        row.Failed = counts.Failed;
        row.SignalsWritten = counts.SignalsWritten;
        row.FailuresJson = JsonSerializer.Serialize(counts.Failures.Take(50), PayloadJson);
        row.Error = error is null ? null : error.Length > 2000 ? error[..2000] : error;
        row.FinishedAt = at;
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();
    }

    public async Task<IReadOnlyList<TechnicalSnapshotRunView>> ListRunsAsync(int take, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 100);
        // Ordered by date on the server (a few runs a day at most) and by start time here, so SQLite tests work too.
        var rows = (await dbContext.TechnicalSnapshotRuns.AsNoTracking()
                .OrderByDescending(row => row.AsOf)
                .Take(take + 20)
                .ToListAsync(cancellationToken))
            .OrderByDescending(row => row.StartedAt)
            .Take(take);
        return rows.Select(row => new TechnicalSnapshotRunView(
                row.Id, row.AsOf, row.Trigger, row.Status, row.Instruments, row.Written, row.Unchanged, row.NoBars, row.Failed,
                row.SignalsWritten, row.StartedAt, row.FinishedAt, row.Error,
                JsonSerializer.Deserialize<List<string>>(row.FailuresJson, PayloadJson) ?? []))
            .ToList();
    }

    public async Task<IReadOnlyList<StoredTechnicalSnapshotView>> ListCurrentAsync(long insCode, int take, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TechnicalDailySnapshots.AsNoTracking()
            .Where(row => row.InsCode == insCode && row.SupersededAt == null)
            .OrderByDescending(row => row.TradingDate)
            .ThenBy(row => row.Timeframe)
            .Take(Math.Clamp(take, 1, 60))
            .ToListAsync(cancellationToken);
        return rows.Select(row => new StoredTechnicalSnapshotView(
                row.TradingDate, row.Timeframe, row.Basis, row.AlgorithmVersion, row.DataVersion, row.Generation, row.Summary,
                row.SummaryLabel, row.SummaryNeedle, row.OscillatorsPresent, row.OscillatorsApplicable, row.MovingAveragesPresent,
                row.MovingAveragesApplicable, row.Eligible, row.HaltMarketDays, row.CreatedAt, row.PayloadJson))
            .ToList();
    }

    public async Task<IReadOnlyList<TechnicalSignal>> ListSignalsAsync(long insCode, DateOnly since, CancellationToken cancellationToken)
    {
        var rows = await dbContext.TechnicalSignals.AsNoTracking()
            .Where(row => row.InsCode == insCode && row.OccurredOn >= since && row.SupersededAt == null)
            .OrderByDescending(row => row.OccurredOn)
            .Take(200)
            .ToListAsync(cancellationToken);
        return rows.Select(row => new TechnicalSignal(
                row.InsCode,
                Enum.Parse<FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine.TechnicalTimeframe>(row.Timeframe),
                Enum.Parse<FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine.PriceBasis>(row.Basis),
                row.SignalType,
                Enum.Parse<FinancialCopilot.Domain.Financial.MarketPrices.Technical.Engine.CrossDirection>(row.Direction),
                row.OccurredOn, row.ConfirmedOn, row.Failed, row.DistancePercent))
            .ToList();
    }
}
