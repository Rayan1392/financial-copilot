using FinancialCopilot.Application.FinancialData.Technical.Bars;
using FinancialCopilot.Application.FinancialData.Technical.Engine;
using FinancialCopilot.Application.FinancialData.Technical.Identity;
using FinancialCopilot.Domain.Financial.MarketPrices.Technical;

namespace FinancialCopilot.UnitTests;

public sealed class TechnicalInput199Tests
{
    private const long OldCode = 1, NewCode = 2, OrphanCode = 3;

    [Fact]
    public async Task Confirmed_old_code_is_joined_before_the_new_code_and_rescaled_by_its_first_factor()
    {
        var store = new FakeBars
        {
            [OldCode] = Bars(new DateOnly(2024, 1, 6), 3, close: 1000, factor: 1m),
            [NewCode] = Bars(new DateOnly(2024, 2, 3), 2, close: 1040, factor: 0.5m) // adjusted 520 after a later event halved the price
        };
        var reader = new TechnicalInputReader(store, new FakeLinks(Link(OldCode, NewCode)), new TechnicalInputSettings());

        var input = await reader.ReadAsync(NewCode, CancellationToken.None);

        Assert.NotNull(input);
        Assert.Equal(5, input.Bars.Count);
        Assert.Equal(500m, input.Bars[0].Close);      // 1000 × 0.5
        Assert.Equal(1000m, input.Bars[0].Raw.Close); // raw bar unchanged
        Assert.Equal(520m, input.Bars[^1].Close);
        var joined = Assert.Single(input.Joined);
        Assert.Equal((OldCode, 3), (joined.OldInsCode, joined.Bars));
        Assert.Empty(input.Skipped);
    }

    [Fact]
    public async Task Proposed_links_are_not_joined_and_a_price_jump_or_missing_old_bars_drops_the_join()
    {
        var store = new FakeBars
        {
            [OldCode] = Bars(new DateOnly(2024, 1, 6), 3, close: 1000, factor: 1m),
            [NewCode] = Bars(new DateOnly(2024, 2, 3), 2, close: 2000, factor: 1m)
        };
        var proposed = Link(OldCode, NewCode) with { Status = InsCodeLinkStatus.Proposed };
        var notConfirmed = await new TechnicalInputReader(store, new FakeLinks(proposed), new()).ReadAsync(NewCode, CancellationToken.None);
        Assert.Equal(2, notConfirmed!.Bars.Count);

        var jump = await new TechnicalInputReader(store, new FakeLinks(Link(OldCode, NewCode)), new()).ReadAsync(NewCode, CancellationToken.None);
        Assert.Equal(2, jump!.Bars.Count);
        Assert.Equal(HistoryJoinSkip.PriceDiscontinuity, Assert.Single(jump.Skipped).Reason);

        var orphan = await new TechnicalInputReader(store, new FakeLinks(Link(OrphanCode, NewCode)), new()).ReadAsync(NewCode, CancellationToken.None);
        Assert.Equal(HistoryJoinSkip.OldCodeNotBuilt, Assert.Single(orphan!.Skipped).Reason);
    }

    [Fact]
    public async Task Stored_view_flags_round_trip_into_domain_bars()
    {
        var store = new FakeBars { [NewCode] = Bars(new DateOnly(2024, 2, 3), 1, close: 100, factor: 1m, facts: "LimitClose, PostHalt", defects: "MissingOhlc") };
        var input = await new TechnicalInputReader(store, new FakeLinks(), new()).ReadAsync(NewCode, CancellationToken.None);
        Assert.Equal(BarFactFlags.LimitClose | BarFactFlags.PostHalt, input!.Bars[0].Facts);
        Assert.Equal(BarDefectFlags.MissingOhlc, input.Bars[0].Defects);
        Assert.Null(await new TechnicalInputReader(store, new FakeLinks(), new()).ReadAsync(99, CancellationToken.None));
    }

    private static List<AdjustedDailyBarView> Bars(DateOnly first, int count, decimal close, decimal factor, string facts = "None", string defects = "None") =>
        Enumerable.Range(0, count).Select(i => new AdjustedDailyBarView(
            first.AddDays(i), 1, close * factor, close * factor * 1.01m, close * factor * 0.99m, close * factor, close * factor, 1000, factor,
            close, close * 1.01m, close * 0.99m, close, close, 1000, facts, defects)).ToList();

    private static InsCodeLink Link(long oldCode, long newCode) => new(
        Guid.NewGuid(), "X", oldCode, HistorySpanSource.Catalogue, new DateOnly(2024, 1, 6), new DateOnly(2024, 1, 8), 3, 1000m,
        newCode, HistorySpanSource.Catalogue, new DateOnly(2024, 2, 3), new DateOnly(2024, 2, 4), 2, 1000m, 1000m, 26, 0m, 0m,
        ContinuityEvidence.BasePriceMatches, InsCodeLinkStatus.Confirmed, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, true,
        DateTimeOffset.UnixEpoch, "owner", null);

    private sealed class FakeBars : Dictionary<long, List<AdjustedDailyBarView>>, IAdjustedBarStore
    {
        public Task<IReadOnlyList<AdjustedDailyBarView>> ReadCurrentAsync(long insCode, int days, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AdjustedDailyBarView>>(TryGetValue(insCode, out var bars) ? bars.TakeLast(days).ToList() : []);

        public Task<StoredBarGeneration?> GetCurrentAsync(long insCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task AppendAsync(long insCode, int generation, DateOnly asOf, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> SaveGenerationAsync(long insCode, string dataVersion, DateOnly asOf, string? reason, IReadOnlyList<AdjustedDailyBar> bars, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<AdjustedBarStoreSummary> SummaryAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeLinks(params InsCodeLink[] links) : IInsCodeLinkStore
    {
        public Task<IReadOnlyList<InsCodeLink>> ListAsync(InsCodeLinkStatus? status, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<InsCodeLink>>(links.Where(link => status is null || link.Status == status).ToList());

        public Task<InsCodeLinkDetail?> GetAsync(Guid id, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<InsCodeLinkScanSave> SaveScanAsync(IReadOnlyList<InsCodeLinkProposal> proposals, DateTimeOffset scannedAt, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task SaveDecisionAsync(Guid id, InsCodeLinkDecision decision, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
