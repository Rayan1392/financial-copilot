using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;
using FinancialCopilot.Infrastructure.Financial.Ingestion.Persistence;
using FinancialCopilot.Infrastructure.Financial.Technical;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.UnitTests;

/// <summary>Feature 199 B10 (InsCode continuity) and B9 (latest base volume flag).</summary>
public sealed class InsCodeContinuity199Tests
{
    private static readonly DateOnly D = new(2024, 1, 1);
    private static readonly InsCodeContinuitySettings Settings = new();

    private static InstrumentHistorySpan Span(long code, string symbol, int firstOffset, int lastOffset, decimal firstClose, decimal? firstYesterday, decimal lastClose, HistorySpanSource source = HistorySpanSource.Catalogue) =>
        new(code, symbol, source, D.AddDays(firstOffset), D.AddDays(lastOffset), 10, firstClose, firstYesterday, lastClose);

    [Fact]
    public void Proposes_a_renumbered_code_when_the_base_price_carries_the_old_close()
    {
        var result = InsCodeContinuityRules.Find(
        [
            Span(1, "فولاد", 0, 100, 1000, 1000, 1200),
            Span(2, "فولاد", 130, 400, 1230, 1200, 1500, HistorySpanSource.Catalogue)
        ], Settings);

        var proposal = Assert.Single(result.Proposals);
        Assert.Equal((1L, 2L), (proposal.Old.InsCode, proposal.New.InsCode));
        Assert.Equal(ContinuityEvidence.BasePriceMatches, proposal.Evidence);
        Assert.Equal(30, proposal.GapCalendarDays);
        Assert.Equal(0m, proposal.BaseChangePercent);
        Assert.Equal(1, result.SymbolsWithSeveralCodes);
    }

    [Fact]
    public void Normalizes_arabic_letters_and_accepts_a_close_within_the_jump_when_no_base_matches()
    {
        var result = InsCodeContinuityRules.Find(
        [
            Span(1, "كيمياتك", 0, 50, 100, 100, 200, HistorySpanSource.Orphan),
            Span(2, "کیمیاتک", 60, 90, 215, 260, 220)
        ], Settings);

        var proposal = Assert.Single(result.Proposals);
        Assert.Equal(ContinuityEvidence.PriceWithinJump, proposal.Evidence);
        Assert.Equal(7.5m, proposal.FirstCloseChangePercent);
    }

    [Fact]
    public void Skips_overlapping_long_gaps_and_price_breaks_and_compares_only_neighbours()
    {
        var result = InsCodeContinuityRules.Find(
        [
            Span(1, "الف", 0, 100, 100, 100, 100),
            Span(2, "الف", 50, 150, 100, 100, 100),      // overlaps 1
            Span(3, "الف", 500, 600, 100, 100, 100),     // 350 days after 2
            Span(4, "الف", 610, 700, 300, 300, 300),     // price break from 3
            Span(5, "ب", 0, 10, 100, 100, 100)           // alone
        ], Settings);

        Assert.Empty(result.Proposals);
        Assert.Equal(1, result.Skipped[ContinuitySkipReason.Overlapping]);
        Assert.Equal(1, result.Skipped[ContinuitySkipReason.GapTooLong]);
        Assert.Equal(1, result.Skipped[ContinuitySkipReason.PriceDiscontinuous]);
        Assert.Equal(1, result.SymbolsWithSeveralCodes);
    }

    [Fact]
    public void Settings_out_of_range_are_rejected() =>
        Assert.Throws<ArgumentException>(() => InsCodeContinuityRules.Find([], new InsCodeContinuitySettings(MaxGapCalendarDays: -1)));

    [Fact]
    public void Latest_base_volume_flags_days_traded_below_it_in_todays_share_terms()
    {
        var bars = new[]
        {
            new RawDailyBar(D, 100, 101, 99, 100, 100, 100, 400, 5),
            new RawDailyBar(D.AddDays(1), 100, 101, 99, 100, 100, 100, 600, 5),
            new RawDailyBar(D.AddDays(2), null, null, null, 100, null, 100, 0, 0)
        };
        var context = TechnicalBarContext.Without() with { BaseVolume = 500 };

        var built = TechnicalBarBuilder.Build(bars, [], D.AddDays(2), context);

        Assert.True(built[0].Facts.HasFlag(BarFactFlags.BelowBaseVolume));
        Assert.False(built[1].Facts.HasFlag(BarFactFlags.BelowBaseVolume));
        Assert.False(built[2].Facts.HasFlag(BarFactFlags.BelowBaseVolume)); // zero-trade day
        Assert.All(TechnicalBarBuilder.Build(bars, [], D.AddDays(2), TechnicalBarContext.Without()),
            bar => Assert.False(bar.Facts.HasFlag(BarFactFlags.BelowBaseVolume)));
        Assert.NotEqual(AdjustedBarRefresher.DataVersion(built), AdjustedBarRefresher.DataVersion(built, 500));
    }

    [Fact]
    public async Task Scan_stores_proposals_keeps_decisions_and_logs_them()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new FinancialIngestionDbContext(new DbContextOptionsBuilder<FinancialIngestionDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var now = new DateTimeOffset(2026, 12, 14, 6, 0, 0, TimeSpan.Zero);
        var clock = new FixedClock(now);
        Guid oldId = Guid.NewGuid(), newId = Guid.NewGuid(), otherId = Guid.NewGuid();
        db.TradingInstruments.AddRange(
            new TradingInstrumentRow { Id = oldId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 11, Symbol = "وتجارت", IsActive = false, LastSynchronizedAt = now },
            new TradingInstrumentRow { Id = newId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 12, Symbol = "وتجارت", IsActive = true, LastSynchronizedAt = now },
            new TradingInstrumentRow { Id = otherId, ExternalInstrumentId = Guid.NewGuid(), ProviderName = "TsetmcWebService", InstrumentCode = 13, Symbol = "خودرو", IsActive = true, LastSynchronizedAt = now });

        void Trade(Guid instrument, DateOnly day, decimal close, decimal yesterday) => db.DailyInstrumentTrades.Add(new DailyInstrumentTradeRow
        {
            Id = Guid.NewGuid(), ProviderName = "p", ExternalTradeId = Guid.NewGuid(), TradingInstrumentId = instrument,
            TradingDate = day, ClosingPrice = close, LastTradedPrice = close, PriceYesterday = yesterday, SourceInsertedAt = now
        });
        Trade(oldId, D, 90, 90);
        Trade(oldId, D.AddDays(10), 100, 98);
        Trade(newId, D.AddDays(40), 104, 100);
        Trade(newId, D.AddDays(41), 105, 104);
        Trade(otherId, D, 50, 50);
        // An orphan with the same symbol, overlapping the new code: never proposed.
        db.HistoricalOrphanDailyBars.Add(new HistoricalOrphanDailyBarRow { Kind = "Trade", InsCode = 99, TradingDate = D.AddDays(40), Symbol = "وتجارت", ClosingPrice = 100, ProviderName = "p", ObservedAt = now });
        await db.SaveChangesAsync();

        var spans = await new EfCoreInstrumentHistorySpans(db).ListSharedSymbolSpansAsync(CancellationToken.None);
        Assert.Equal([11L, 12L, 99L], spans.Select(span => span.InsCode).Order());
        var old = spans.Single(span => span.InsCode == 11);
        Assert.Equal((D, D.AddDays(10), 2, 90m, 100m), (old.FirstDay, old.LastDay, old.Bars, old.FirstClose, old.LastClose));

        var store = new EfCoreInsCodeLinkStore(db);
        var service = new InsCodeContinuityService(new EfCoreInstrumentHistorySpans(db), store, Settings, clock);
        var scan = await service.ScanAsync(CancellationToken.None);
        Assert.Equal(1, scan.Proposals);
        Assert.Equal(1, scan.Saved.Added);
        Assert.Equal(1, scan.SkippedOverlapping);

        var link = Assert.Single(await store.ListAsync(InsCodeLinkStatus.Proposed, CancellationToken.None));
        Assert.Equal((11L, 12L, ContinuityEvidence.BasePriceMatches), (link.OldInsCode, link.NewInsCode, link.Evidence));

        Assert.Equal(InsCodeLinkDecisionOutcome.Invalid, (await service.DecideAsync(link.Id, true, "admin", new string('x', 501), CancellationToken.None)).Outcome);
        Assert.Equal(InsCodeLinkDecisionOutcome.NotFound, (await service.DecideAsync(Guid.NewGuid(), true, "admin", null, CancellationToken.None)).Outcome);
        Assert.Equal(InsCodeLinkDecisionOutcome.Saved, (await service.DecideAsync(link.Id, true, "admin@x", "checked on TSETMC", CancellationToken.None)).Outcome);

        var rescan = await service.ScanAsync(CancellationToken.None);
        Assert.Equal((0, 0, 1), (rescan.Saved.Added, rescan.Saved.Refreshed, rescan.Saved.DecidedUnchanged));

        var detail = (await store.GetAsync(link.Id, CancellationToken.None))!;
        Assert.Equal(InsCodeLinkStatus.Confirmed, detail.Link.Status);
        Assert.Equal("admin@x", detail.Link.DecidedBy);
        var decision = Assert.Single(detail.Decisions);
        Assert.Equal(("checked on TSETMC", now), (decision.Note, decision.At));
    }

    [Fact]
    public void A_code_may_continue_into_one_code_and_receive_one_predecessor()
    {
        static InsCodeLink Link(long old, long next) => new(
            Guid.NewGuid(), "x", old, HistorySpanSource.Catalogue, D, D, 1, 1, next, HistorySpanSource.Catalogue, D, D, 1, 1, 1,
            1, 0, 0, ContinuityEvidence.BasePriceMatches, InsCodeLinkStatus.Confirmed, default, default, true, null, null, null);

        var confirmed = new[] { Link(1, 2) };
        Assert.NotNull(InsCodeContinuityService.ConflictWith(Link(1, 3), confirmed));
        Assert.NotNull(InsCodeContinuityService.ConflictWith(Link(4, 2), confirmed));
        Assert.Null(InsCodeContinuityService.ConflictWith(Link(2, 3), confirmed)); // chain 1 → 2 → 3
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
