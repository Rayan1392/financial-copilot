using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FinancialCopilot.IntegrationTests;

/// <summary>
/// Feature 181: the admin shareholder routes need a data admin; while switched off they refuse to read TSETMC (409) but
/// still show the status; a run for all symbols is queued once (202, then 200 with the same run); one symbol is read at
/// once (200, 404 for anything but an active ordinary share, 503 when TSETMC fails).
/// </summary>
public sealed class MajorShareholders181EndpointTests
{
    private const string Root = "/api/v1/admin/tsetmc/shareholders";
    private const long Foolad = 46348559193224090;

    [Fact]
    public async Task EveryRoute_NeedsADataAdmin()
    {
        using var factory = new Factory(enabled: true);
        using var anonymous = factory.CreateClient();
        using var user = Client(factory, dataAdmin: false);
        foreach (var (method, path) in new[] { (HttpMethod.Post, Root + "/sync"), (HttpMethod.Get, Root + "/status"), (HttpMethod.Get, $"{Root}/{Foolad}") })
        {
            using var first = await anonymous.SendAsync(Request(method, path));
            using var second = await user.SendAsync(Request(method, path));
            Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden), (first.StatusCode, second.StatusCode));
        }

        Assert.Empty(factory.Source.Reads);
    }

    [Fact]
    public async Task SwitchedOff_NoReadIsStarted_TheStatusStillAnswers()
    {
        using var factory = new Factory(enabled: false);
        using var admin = Client(factory);

        using var all = await admin.PostAsJsonAsync(Root + "/sync", new { });
        using var one = await admin.PostAsJsonAsync(Root + "/sync", new { instrumentCode = Foolad });
        var status = await admin.GetFromJsonAsync<JsonElement>(Root + "/status");

        Assert.Equal((HttpStatusCode.Conflict, HttpStatusCode.Conflict), (all.StatusCode, one.StatusCode));
        Assert.False(status.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, status.GetProperty("nextAttempt").ValueKind);
        Assert.Empty(factory.Source.Reads);
        Assert.Empty(factory.Runs.Rows);
    }

    [Fact]
    public async Task AllSymbols_IsQueuedOnce()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);

        using var first = await admin.PostAsync(Root + "/sync", null);
        using var second = await admin.PostAsJsonAsync(Root + "/sync", new { });
        var queued = await first.Content.ReadFromJsonAsync<JsonElement>();
        var active = await second.Content.ReadFromJsonAsync<JsonElement>();
        var status = await admin.GetFromJsonAsync<JsonElement>(Root + "/status");

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.OK), (first.StatusCode, second.StatusCode));
        Assert.Equal(("Queued", "AllSymbols", "Manual"),
            (queued.GetProperty("status").GetString(), queued.GetProperty("scope").GetString(), queued.GetProperty("trigger").GetString()));
        Assert.Equal(queued.GetProperty("id").GetGuid(), active.GetProperty("id").GetGuid());
        Assert.Equal(queued.GetProperty("id").GetGuid(), status.GetProperty("activeRun").GetProperty("id").GetGuid());
        Assert.StartsWith("User:", queued.GetProperty("requestedBy").GetString(), StringComparison.Ordinal);
        Assert.Empty(factory.Source.Reads);                                  // the worker reads, not the request
    }

    [Fact]
    public async Task OneSymbol_IsReadNow_AndItsStoredListIsShown()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);

        using var response = await admin.PostAsJsonAsync(Root + "/sync", new { instrumentCode = Foolad.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var instrument = await admin.GetFromJsonAsync<JsonElement>($"{Root}/{Foolad}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("Changed", "Completed"), (body.GetProperty("outcome").GetString(), body.GetProperty("run").GetProperty("status").GetString()));
        var holders = body.GetProperty("instrument").GetProperty("holders");
        Assert.Equal(("سازمان توسعه ونوسازی معادن", 16.709m),
            (holders[0].GetProperty("name").GetString(), holders[0].GetProperty("percent").GetDecimal()));
        Assert.Equal("فولاد", instrument.GetProperty("symbol").GetString());
        var search = await admin.GetFromJsonAsync<JsonElement>($"{Root}/instruments?query={Uri.EscapeDataString("فولا")}");
        // Written as a string: 17-digit codes are beyond what a JavaScript number holds exactly.
        Assert.Equal(Foolad.ToString(System.Globalization.CultureInfo.InvariantCulture), search[0].GetProperty("instrumentCode").GetString());
        Assert.Equal(0, (await admin.GetFromJsonAsync<JsonElement>($"{Root}/instruments?query=ف")).GetArrayLength());
        Assert.Equal(2, instrument.GetProperty("holders").GetArrayLength());
        Assert.Equal([Foolad], factory.Source.Reads);
    }

    [Fact]
    public async Task OneSymbol_UnknownOrNotAShare_Is404_AProviderFailure503()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);

        using var unknown = await admin.PostAsJsonAsync(Root + "/sync", new { instrumentCode = 123 });
        using var notStored = await admin.GetAsync($"{Root}/123");
        using var invalid = await admin.PostAsJsonAsync(Root + "/sync", new { instrumentCode = -1 });
        factory.Source.Fails = true;
        using var failed = await admin.PostAsJsonAsync(Root + "/sync", new { instrumentCode = Foolad });

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.BadRequest),
            (unknown.StatusCode, notStored.StatusCode, invalid.StatusCode));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
        var body = await failed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(("Failed", "status 403"), (body.GetProperty("outcome").GetString(), body.GetProperty("error").GetString()));
    }

    private static HttpRequestMessage Request(HttpMethod method, string path) =>
        new(method, path) { Content = method == HttpMethod.Post ? JsonContent.Create(new { }) : null };

    private static HttpClient Client(Factory factory, bool dataAdmin = true)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", factory.CreateWebAppToken(includeTenant: true, dataAdmin: dataAdmin));
        return client;
    }

    private sealed class Factory(bool enabled) : AuthenticationApiFactory
    {
        public FakeSource Source { get; } = new();
        public FakeRuns Runs { get; } = new();
        private readonly FakeSnapshots _snapshots = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureTestServices(services =>
            {
                Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
                services.RemoveAll<ShareholderSyncSettings>();
                services.AddSingleton(new ShareholderSyncSettings(enabled, true, schedule, [Foolad], TimeSpan.Zero, 20));
                services.RemoveAll<IMajorShareholdersSource>();
                services.AddSingleton<IMajorShareholdersSource>(Source);
                services.RemoveAll<IShareholderInstrumentCatalog>();
                services.AddSingleton<IShareholderInstrumentCatalog>(new FakeCatalog());
                services.RemoveAll<IShareholdingSnapshotStore>();
                services.AddSingleton<IShareholdingSnapshotStore>(_snapshots);
                services.RemoveAll<IShareholderSyncRunStore>();
                services.AddSingleton<IShareholderSyncRunStore>(Runs);
            });
        }
    }

    private sealed class FakeSource : IMajorShareholdersSource
    {
        public bool Fails { get; set; }
        public List<long> Reads { get; } = [];

        public Task<ShareholderSourceResult> GetLatestAsync(long instrumentCode, CancellationToken cancellationToken)
        {
            lock (Reads) Reads.Add(instrumentCode);
            return Task.FromResult(Fails
                ? ShareholderSourceResult.Failed("status 403")
                : ShareholderSourceResult.Ok([new("سازمان توسعه ونوسازي معادن", 323_334_093_547, 16.709m), new("رفاه", 1_000, 10.519m)]));
        }

        public Task<ShareholderDatesResult> GetListDatesAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken) =>
            Task.FromResult(ShareholderDatesResult.Ok([date]));
    }

    private sealed class FakeCatalog : IShareholderInstrumentCatalog
    {
        private static readonly ShareholderInstrument Share = new(Guid.NewGuid(), Foolad, "فولاد", "فولاد مبارکه اصفهان", "IRO1FOLD0009");

        public Task<IReadOnlyList<ShareholderInstrument>> ListOrdinarySharesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderInstrument>>([Share]);

        public Task<ShareholderInstrument?> FindOrdinaryShareAsync(long instrumentCode, CancellationToken cancellationToken) =>
            Task.FromResult(instrumentCode == Foolad ? Share : null);

        public Task<IReadOnlyList<ShareholderInstrument>> SearchOrdinarySharesAsync(string query, int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderInstrument>>(Share.Symbol.Contains(query) ? [Share] : []);
    }

    private sealed class FakeSnapshots : IShareholdingSnapshotStore
    {
        private readonly List<StoredShareholdingList> _lists = [];
        private readonly List<string> _fingerprints = [];

        public Task<ShareholdingBaseline> GetBaselineAsync(long instrumentCode, DateOnly day, CancellationToken cancellationToken) =>
            Task.FromResult(new ShareholdingBaseline(null, _lists.Count == 0 ? null
                : new StoredShareholdingSnapshot(day, _fingerprints[^1], _lists[^1].Holdings.Count)));

        public Task ApplyAsync(ShareholdingWrite write, CancellationToken cancellationToken)
        {
            _lists.Add(new StoredShareholdingList(write.ObservedOn, write.FetchedAt, write.List.Holdings));
            _fingerprints.Add(write.List.Fingerprint);
            return Task.CompletedTask;
        }

        public Task<(IReadOnlyList<StoredShareholdingList> Latest, IReadOnlyList<DateOnly> Dates)> GetHistoryAsync(
            long instrumentCode, int maximumDates, CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<StoredShareholdingList>, IReadOnlyList<DateOnly>)>(
                (_lists.AsEnumerable().Reverse().Take(2).ToArray(), _lists.Select(list => list.ObservedOn).ToArray()));
    }

    private sealed class FakeRuns : IShareholderSyncRunStore
    {
        public List<ShareholderSyncRun> Rows { get; } = [];

        public Task<ShareholderSyncRun?> GetActiveAllSymbolsRunAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Scope == ShareholderSyncScope.AllSymbols && run.IsActive));

        public Task<ShareholderSyncRun?> QueueAllSymbolsAsync(string requestedBy, CancellationToken cancellationToken) =>
            Rows.Any(run => run.Scope == ShareholderSyncScope.AllSymbols && run.IsActive)
                ? Task.FromResult<ShareholderSyncRun?>(null)
                : AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Manual, ShareholderSyncScope.AllSymbols, null, null, requestedBy,
                    ShareholderSyncStatus.Queued, null), null, TimeSpan.Zero, cancellationToken);

        public Task<ShareholderSyncRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken) =>
            Task.FromResult<ShareholderSyncRun?>(null);

        public Task<ShareholderSyncRun?> AddAsync(NewShareholderSyncRun run, string? owner, TimeSpan lease, CancellationToken cancellationToken)
        {
            var row = new ShareholderSyncRun(Guid.NewGuid(), run.Trigger, run.Scope, run.InstrumentCode, run.Slot, run.RequestedBy, run.Status,
                run.Publication, ShareholderRunCounts.None, DateTimeOffset.UtcNow, null, null, run.LastError);
            Rows.Add(row);
            return Task.FromResult<ShareholderSyncRun?>(row);
        }

        public Task<bool> IsSlotRecordedAsync(DateTimeOffset slot, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task ReportProgressAsync(Guid runId, ShareholderRunCounts counts, string? lastError, TimeSpan lease, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task CompleteAsync(Guid runId, ShareholderSyncStatus status, ShareholderRunCounts counts, ShareholderPublication? publication,
            string? lastError, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(run => run.Id == runId);
            Rows[index] = Rows[index] with { Status = status, Counts = counts, LastError = lastError };
            return Task.CompletedTask;
        }

        public Task<int> AbandonExpiredAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<ShareholderPublication?> GetLastCompletedPublicationAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ShareholderPublication?>(null);

        public Task<IReadOnlyList<ShareholderSyncRun>> ListRecentAsync(int count, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ShareholderSyncRun>>(Rows.AsEnumerable().Reverse().Take(count).ToArray());
    }
}
