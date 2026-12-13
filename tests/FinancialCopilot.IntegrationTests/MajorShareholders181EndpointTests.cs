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
        foreach (var (method, path) in new[]
                 {
                     (HttpMethod.Post, Root + "/sync"), (HttpMethod.Get, Root + "/status"), (HttpMethod.Get, $"{Root}/{Foolad}"),
                     (HttpMethod.Post, Root + "/backfill"), (HttpMethod.Post, $"{Root}/backfill/{Guid.NewGuid()}/stop"),
                     (HttpMethod.Post, $"{Root}/backfill/{Guid.NewGuid()}/resume"), (HttpMethod.Post, Root + "/repair-sessions"),
                     (HttpMethod.Post, Root + "/repair-individuals")
                 })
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
    public async Task RepairSessions_IsQueuedAsADryRunByDefault_RefusesBadSessionsAndASecondRun()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);

        using var bad = await admin.PostAsJsonAsync(Root + "/repair-sessions", new { sessions = new[] { "2026-12-06", "2026-12-05" } });
        using var none = await admin.PostAsJsonAsync(Root + "/repair-sessions", new { sessions = Array.Empty<string>() });
        using var first = await admin.PostAsJsonAsync(Root + "/repair-sessions",
            new { sessions = new[] { "2026-12-05", "2026-12-06", "2026-12-07" }, checkInstrumentCodes = new[] { "44153164692325703" } });
        using var second = await admin.PostAsJsonAsync(Root + "/repair-sessions", new { sessions = new[] { "2026-12-07" }, dryRun = false });
        var queued = await first.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest), (bad.StatusCode, none.StatusCode));
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        Assert.Equal(("Queued", "Repair"), (queued.GetProperty("status").GetString(), queued.GetProperty("trigger").GetString()));
        var repair = queued.GetProperty("repair");
        Assert.True(repair.GetProperty("dryRun").GetBoolean());
        Assert.Equal(3, repair.GetProperty("sessions").GetArrayLength());
        Assert.Empty(factory.Source.Reads);                                  // the worker reads, not the request
    }

    [Fact]
    public async Task RepairIndividuals_IsQueuedAsADryRunByDefault_OneAtATime()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);

        using var tooMany = await admin.PostAsJsonAsync(Root + "/repair-individuals", new { checkInstrumentCodes = new[] { 1, 2, 3, 4, 5, 6 } });
        using var first = await admin.PostAsJsonAsync(Root + "/repair-individuals", new { checkInstrumentCodes = new[] { "32821908911812078" } });
        using var second = await admin.PostAsJsonAsync(Root + "/repair-individuals", new { dryRun = false });
        var queued = await first.Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Conflict), (first.StatusCode, second.StatusCode));
        Assert.Equal(("Queued", "Repair"), (queued.GetProperty("status").GetString(), queued.GetProperty("trigger").GetString()));
        var repair = queued.GetProperty("repair");
        Assert.True(repair.GetProperty("dryRun").GetBoolean());
        Assert.True(repair.GetProperty("individuals").GetBoolean());
        Assert.Equal(0, repair.GetProperty("sessions").GetArrayLength());
        Assert.Empty(factory.Source.Reads);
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
    public async Task AListTheLatestSessionLeftUnchanged_IsDatedByThatSession_AndShowsNoChange()
    {
        // Change 181 «latest-session-date» (BUG-102, AC-04): «اخابر»-like, the list of 2 December was read the same after 3 December.
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);
        var earlier = ShareholderList.From([new("سازمان توسعه", 1_000, 10m), new("رفاه", 500, 5m)]);
        var newest = ShareholderList.From([new("سازمان توسعه", 1_000, 10m), new("رفاه", 600, 6m)]);
        factory.Snapshots.Seed(new StoredShareholdingList(new(2026, 12, 1), DateTimeOffset.UtcNow, earlier.Holdings, null,
            new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 1)), earlier.Fingerprint);
        factory.Snapshots.Seed(new StoredShareholdingList(new(2026, 12, 2), DateTimeOffset.UtcNow, newest.Holdings, null,
            new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 3)), newest.Fingerprint);

        var instrument = await admin.GetFromJsonAsync<JsonElement>($"{Root}/{Foolad}");

        Assert.Equal(("2026-12-03", true, "2026-12-02", false),
            (instrument.GetProperty("asOf").GetString(), instrument.GetProperty("asOfAfterSession").GetBoolean(),
             instrument.GetProperty("listSince").GetString(), instrument.GetProperty("changedOnLatestSession").GetBoolean()));
        // Existing fields keep their meaning.
        Assert.Equal(("2026-12-02", "2026-12-01"),
            (instrument.GetProperty("observedOn").GetString(), instrument.GetProperty("previousObservedOn").GetString()));
        Assert.All(instrument.GetProperty("changes").EnumerateArray(), change => Assert.Equal("Unchanged", change.GetProperty("kind").GetString()));
        Assert.Empty(factory.Source.Reads);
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

    [Fact]
    public async Task Backfill_IsQueuedOnce_ForAllSymbolsOrOne_AndShownInTheStatus()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);
        var idle = await admin.GetFromJsonAsync<JsonElement>(Root + "/status");

        using var first = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 45 });
        using var second = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 90, instrumentCode = Foolad.ToString(System.Globalization.CultureInfo.InvariantCulture) });
        var queued = await first.Content.ReadFromJsonAsync<JsonElement>();
        var active = await second.Content.ReadFromJsonAsync<JsonElement>();
        var status = await admin.GetFromJsonAsync<JsonElement>(Root + "/status");

        Assert.Equal(JsonValueKind.Null, idle.GetProperty("backfill").ValueKind);
        Assert.Equal((1, 400), (idle.GetProperty("ordinaryShares").GetInt32(), idle.GetProperty("backfillMaxDays").GetInt32()));
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.OK), (first.StatusCode, second.StatusCode));
        Assert.Equal(("Queued", "Backfill", "Manual"), (queued.GetProperty("run").GetProperty("status").GetString(),
            queued.GetProperty("run").GetProperty("scope").GetString(), queued.GetProperty("run").GetProperty("trigger").GetString()));
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(ShareholderAttemptSchedule.TehranOffset).DateTime);
        Assert.InRange(DateOnly.Parse(queued.GetProperty("from").GetString()!), today.AddDays(-46), today.AddDays(-45));
        Assert.Equal(queued.GetProperty("run").GetProperty("id").GetGuid(), active.GetProperty("run").GetProperty("id").GetGuid());
        Assert.Equal(queued.GetProperty("run").GetProperty("id").GetGuid(), status.GetProperty("backfill").GetProperty("run").GetProperty("id").GetGuid());
        Assert.StartsWith("User:", queued.GetProperty("run").GetProperty("requestedBy").GetString(), StringComparison.Ordinal);
        Assert.Empty(factory.Source.Reads);                                  // the worker reads, not the request
    }

    [Fact]
    public async Task Backfill_RefusesABadDepthAnUnknownSymbolAndASwitchedOffFeature()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);
        using var noBody = await admin.PostAsync(Root + "/backfill", null);
        using var zero = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 0 });
        using var tooDeep = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 401 });
        using var notAShare = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 45, instrumentCode = 123 });
        using var negative = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 45, instrumentCode = -1 });

        using var offFactory = new Factory(enabled: false);
        using var offAdmin = Client(offFactory);
        using var off = await offAdmin.PostAsJsonAsync(Root + "/backfill", new { days = 45 });

        Assert.Equal(HttpStatusCode.BadRequest, zero.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooDeep.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, notAShare.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, off.StatusCode);
        Assert.True(noBody.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.UnsupportedMediaType);
        Assert.Empty(factory.Backfills.Rows);
        Assert.Empty(offFactory.Backfills.Rows);
    }

    [Fact]
    public async Task Backfill_StopAndResume()
    {
        using var factory = new Factory(enabled: true);
        using var admin = Client(factory);
        using var started = await admin.PostAsJsonAsync(Root + "/backfill", new { days = 45 });
        var id = (await started.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("run").GetProperty("id").GetGuid();

        using var resumeQueued = await admin.PostAsync($"{Root}/backfill/{id}/resume", null);
        using var stop = await admin.PostAsync($"{Root}/backfill/{id}/stop", null);
        var stopped = await stop.Content.ReadFromJsonAsync<JsonElement>();
        using var stopAgain = await admin.PostAsync($"{Root}/backfill/{id}/stop", null);
        using var resume = await admin.PostAsync($"{Root}/backfill/{id}/resume", null);
        var resumed = await resume.Content.ReadFromJsonAsync<JsonElement>();
        using var unknownStop = await admin.PostAsync($"{Root}/backfill/{Guid.NewGuid()}/stop", null);
        using var unknownResume = await admin.PostAsync($"{Root}/backfill/{Guid.NewGuid()}/resume", null);

        Assert.Equal(HttpStatusCode.Conflict, resumeQueued.StatusCode);       // only a stopped or abandoned backfill continues
        Assert.Equal(HttpStatusCode.OK, stop.StatusCode);
        Assert.Equal("Aborted", stopped.GetProperty("run").GetProperty("status").GetString());
        Assert.StartsWith("Stopped by User:", stopped.GetProperty("run").GetProperty("lastError").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Conflict, stopAgain.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, resume.StatusCode);
        Assert.Equal("Queued", resumed.GetProperty("run").GetProperty("status").GetString());
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (unknownStop.StatusCode, unknownResume.StatusCode));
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
        public FakeBackfills Backfills { get; } = new();
        public FakeSnapshots Snapshots { get; } = new();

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
                services.AddSingleton<IShareholdingSnapshotStore>(Snapshots);
                services.RemoveAll<IShareholderSyncRunStore>();
                services.AddSingleton<IShareholderSyncRunStore>(Runs);
                services.RemoveAll<IShareholderBackfillRunStore>();
                services.AddSingleton<IShareholderBackfillRunStore>(Backfills);
            });
        }
    }

    private sealed class FakeSource : IMajorShareholdersSource, IShareholderDatedListSource
    {
        public Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
        {
            lock (Reads) Reads.Add(instrumentCode);
            return Task.FromResult(Fails
                ? ShareholderDatedListsResult.Failed("status 403")
                : ShareholderDatedListsResult.Ok([new DatedShareholderRows(date,
                    [new("سازمان توسعه ونوسازي معادن", 323_334_093_547, 16.709m), new("رفاه", 1_000, 10.519m)])]));
        }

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
        public Task<IReadOnlySet<long>> ListHeldThroughAsync(DateOnly session, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(new HashSet<long>());

        public Task<IReadOnlySet<long>> ListListedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(new HashSet<long>());

        private readonly List<StoredShareholdingList> _lists = [];
        private readonly List<string> _fingerprints = [];

        /// <summary>Stores a list as a run with a session would have, for the as-of fields of the page.</summary>
        public void Seed(StoredShareholdingList list, string fingerprint)
        {
            _lists.Add(list);
            _fingerprints.Add(fingerprint);
        }

        public Task ConfirmAsync(long instrumentCode, DateOnly observedOn, DateOnly session, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task<bool> RewriteIndividualsAsync(long instrumentCode, DateOnly observedOn, ShareholderList list, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<IReadOnlyList<StoredIndividualSnapshot>> ListIndividualSnapshotsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StoredIndividualSnapshot>>([]);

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

        public Task<bool> HasCompletedScheduledRunSinceAsync(DateTimeOffset slot, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<ShareholderSyncRun?> GetLastCompletedAllSymbolsRunAsync(CancellationToken cancellationToken) =>
            Task.FromResult<ShareholderSyncRun?>(null);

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

        public Task<DateTimeOffset?> GetFirstSightingAsync(DateOnly publishedFor, CancellationToken cancellationToken) =>
            Task.FromResult<DateTimeOffset?>(null);

        public Task<bool> HasCompletedVerifyRunAsync(DateOnly publishedFor, CancellationToken cancellationToken) => Task.FromResult(false);

        public async Task<ShareholderSyncRun?> QueueRepairAsync(
            string requestedBy, ShareholderRepairRequest request, CancellationToken cancellationToken)
        {
            if (Rows.Any(run => run.Scope == ShareholderSyncScope.AllSymbols && run.IsActive)) return null;
            var run = (await AddAsync(new NewShareholderSyncRun(ShareholderSyncTrigger.Repair, ShareholderSyncScope.AllSymbols, null, null,
                requestedBy, ShareholderSyncStatus.Queued, null), null, TimeSpan.Zero, cancellationToken))! with { Repair = request };
            Rows[^1] = run;
            return run;
        }

        public Task RecordRepairResultsAsync(
            Guid runId, IReadOnlyList<ShareholderRepairSessionResult> results, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>Keeps the database rules: one active backfill, and status changes only from the expected status.</summary>
    private sealed class FakeBackfills : IShareholderBackfillRunStore
    {
        public List<ShareholderBackfillRun> Rows { get; } = [];

        public Task<ShareholderBackfillRun?> GetActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Run.IsActive));

        public Task<ShareholderBackfillRun?> GetLatestAsync(CancellationToken cancellationToken) => Task.FromResult(Rows.LastOrDefault());

        public Task<ShareholderBackfillRun?> FindAsync(Guid runId, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(run => run.Id == runId));

        public Task<ShareholderBackfillRun?> QueueAsync(DateOnly from, long? instrumentCode, string requestedBy, CancellationToken cancellationToken)
        {
            if (Rows.Any(run => run.Run.IsActive)) return Task.FromResult<ShareholderBackfillRun?>(null);
            var run = new ShareholderBackfillRun(
                new ShareholderSyncRun(Guid.NewGuid(), ShareholderSyncTrigger.Manual, ShareholderSyncScope.Backfill, instrumentCode, null,
                    requestedBy, ShareholderSyncStatus.Queued, null, ShareholderRunCounts.None, DateTimeOffset.UtcNow, null, null, null),
                from, null, 0, 0);
            Rows.Add(run);
            return Task.FromResult<ShareholderBackfillRun?>(run);
        }

        public Task<ShareholderBackfillRun?> ClaimQueuedAsync(string owner, TimeSpan lease, CancellationToken cancellationToken) =>
            Task.FromResult<ShareholderBackfillRun?>(null);

        public Task<bool> SaveProgressAsync(Guid runId, ShareholderBackfillProgress progress, TimeSpan lease, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task RequeueAsync(Guid runId, ShareholderBackfillProgress progress, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> CompleteAsync(Guid runId, ShareholderSyncStatus status, ShareholderBackfillProgress progress, CancellationToken cancellationToken) =>
            Task.FromResult(false);

        public Task<bool> StopAsync(Guid runId, string stoppedBy, CancellationToken cancellationToken) =>
            Task.FromResult(Change(runId, run => run.Run.IsActive, run => run with
            {
                Run = run.Run with { Status = ShareholderSyncStatus.Aborted, LastError = $"Stopped by {stoppedBy}." }
            }));

        public Task<bool> ResumeAsync(Guid runId, CancellationToken cancellationToken) =>
            Task.FromResult(!Rows.Any(run => run.Run.IsActive) && Change(runId,
                run => run.Run.Status is ShareholderSyncStatus.Aborted or ShareholderSyncStatus.Abandoned,
                run => run with { Attempts = 0, Run = run.Run with { Status = ShareholderSyncStatus.Queued, LastError = null } }));

        private bool Change(Guid id, Func<ShareholderBackfillRun, bool> when, Func<ShareholderBackfillRun, ShareholderBackfillRun> change)
        {
            var index = Rows.FindIndex(run => run.Id == id && when(run));
            if (index < 0) return false;
            Rows[index] = change(Rows[index]);
            return true;
        }
    }
}
