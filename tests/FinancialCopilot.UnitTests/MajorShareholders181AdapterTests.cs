using System.Net;
using System.Text;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders;
using FinancialCopilot.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 181: the TSETMC CDN adapter reads the answers recorded on 2026-12-03, retries only a timeout, a 5xx or a 429,
/// and turns a refusal, malformed JSON or an oversized answer into a failure of that read; the options are validated;
/// the worker makes no request while switched off.
/// </summary>
public sealed class MajorShareholders181AdapterTests
{
    private const long Foolad = 46348559193224090;

    [Fact]
    public async Task LatestList_OfFoolad_FromTheRecordedAnswer()
    {
        var handler = new ScriptedHandler(Ok(Fixture("foolad-last.json")));
        var result = await Client(handler).GetLatestAsync(Foolad, default);

        Assert.Null(result.Error);
        var list = ShareholderList.From(result.Rows!);
        Assert.Equal(12, list.Holdings.Count);
        Assert.Equal(46.51m, decimal.Round(list.TotalPercent, 2));
        Assert.Equal("سازمان توسعه ونوسازی معادن وصنایع معدنی ایران", list.Holdings[0].Name.Display);
        Assert.Equal(323_334_093_547m, list.Holdings[0].Shares);
        Assert.Equal("https://cdn.tsetmc.com/api/Shareholder/GetInstrumentShareHolderLast/46348559193224090", handler.Urls.Single());
    }

    [Fact]
    public async Task DatedLists_GiveTheSessionAndTheNextSession()
    {
        var handler = new ScriptedHandler(Ok(Fixture("foolad-dated-20261202.json")));
        var result = await Client(handler).GetListDatesAsync(Foolad, new DateOnly(2026, 12, 2), default);

        Assert.Equal([new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 5)], result.Dates);
        Assert.EndsWith("/Shareholder/46348559193224090/20261202", handler.Urls.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatedLists_ComeWithTheirOwnDatesAndRows_OldestFirst()
    {
        // Change «history-backfill»: Saturday 28 November's answer holds that day's list and Sunday's.
        var handler = new ScriptedHandler(Ok(Fixture("foolad-dated-20261128.json")));
        var result = await ((IShareholderDatedListSource)Client(handler)).GetDatedListsAsync(Foolad, new DateOnly(2026, 11, 28), default);

        Assert.Null(result.Error);
        Assert.Equal([new DateOnly(2026, 11, 28), new DateOnly(2026, 11, 29)], result.Lists!.Select(list => list.ProviderDate));
        Assert.All(result.Lists!, dated =>
        {
            var list = ShareholderList.From(dated.Rows);
            Assert.Equal(12, list.Holdings.Count);
            Assert.Equal(0, list.DroppedRows);
            Assert.InRange(list.TotalPercent, 40m, 60m);
        });
        Assert.EndsWith("/Shareholder/46348559193224090/20261128", handler.Urls.Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DatedLists_TheNewestListComesAlone_AndBeforeTheFirstListTheAnswerIsEmpty()
    {
        var source = (IShareholderDatedListSource)Client(new ScriptedHandler(
            Ok(Fixture("foolad-dated-20261205.json")), Ok(Fixture("foolad-dated-20070315.json"))));

        var newest = await source.GetDatedListsAsync(Foolad, new DateOnly(2026, 12, 5), default);
        var before = await source.GetDatedListsAsync(Foolad, new DateOnly(2007, 3, 15), default);

        Assert.Equal(new DateOnly(2026, 12, 5), Assert.Single(newest.Lists!).ProviderDate);
        Assert.Null(before.Error);
        Assert.Empty(before.Lists!);
    }

    [Fact]
    public async Task DatedLists_ARefusalIsAFailureOfThatRead()
    {
        var handler = new ScriptedHandler(Status(HttpStatusCode.Forbidden));
        var result = await ((IShareholderDatedListSource)Client(handler)).GetDatedListsAsync(Foolad, new DateOnly(2026, 11, 28), default);

        Assert.Null(result.Lists);
        Assert.Contains("403", result.Error);
        Assert.Single(handler.Urls);
    }

    [Fact]
    public void Shepna_TheLatestListIsTheNewestDatedList()
    {
        // Recorded 2026-12-03: the lists of 20261202 and 20261205 differ, and the latest list equals the 20261205 one.
        var latest = Names(Fixture("shepna-last.json"), "shareHolder", null);
        Assert.Equal(Names(Fixture("shepna-dated-20261202.json"), "shareShareholder", 20261205), latest);
        Assert.NotEqual(Names(Fixture("shepna-dated-20261202.json"), "shareShareholder", 20261202), latest);
    }

    [Fact]
    public async Task ServerErrors_AreRetried_ThenTheAnswerIsUsed()
    {
        var handler = new ScriptedHandler(Status(HttpStatusCode.InternalServerError), Status(HttpStatusCode.TooManyRequests),
            Ok(Fixture("foolad-last.json")));
        var result = await Client(handler).GetLatestAsync(Foolad, default);
        Assert.Null(result.Error);
        Assert.Equal(3, handler.Urls.Count);
    }

    [Fact]
    public async Task ARefusal_IsNotRetried()
    {
        var handler = new ScriptedHandler(Status(HttpStatusCode.Forbidden), Ok(Fixture("foolad-last.json")));
        var result = await Client(handler).GetLatestAsync(Foolad, default);
        Assert.Equal("status 403", result.Error);
        Assert.Single(handler.Urls);
    }

    [Theory]
    [InlineData("<html>blocked</html>", "malformed JSON")]
    [InlineData("{\"other\":[]}", "no «shareHolder» list")]
    [InlineData("[]", "no «shareHolder» list")]
    public async Task AnUnexpectedAnswer_IsAFailure_NotRetried(string body, string expected)
    {
        var handler = new ScriptedHandler(Ok(body), Ok(Fixture("foolad-last.json")));
        var result = await Client(handler).GetLatestAsync(Foolad, default);
        Assert.Contains(expected, result.Error, StringComparison.Ordinal);
        Assert.Single(handler.Urls);
    }

    [Fact]
    public async Task ANullList_IsAnEmptyList()
    {
        var result = await Client(new ScriptedHandler(Ok("{\"shareHolder\":null}"))).GetLatestAsync(Foolad, default);
        Assert.Empty(result.Rows!);
    }

    [Fact]
    public async Task AnOversizedAnswer_IsAFailure()
    {
        var body = "{\"shareHolder\":[" + string.Join(',', Enumerable.Repeat("{\"shareHolderName\":\"x\"}", 2000)) + "]}";
        var result = await Client(new ScriptedHandler(Ok(body)), maxBytes: 16 * 1024).GetLatestAsync(Foolad, default);
        Assert.Contains("larger than 16384 bytes", result.Error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATimeout_IsRetried_ThenReported()
    {
        var handler = new ScriptedHandler(Hang(), Hang());
        var result = await Client(handler, timeoutSeconds: 1, retries: 1).GetLatestAsync(Foolad, default);
        Assert.Equal("no answer within 1 seconds (after 2 attempts)", result.Error);
        Assert.Equal(2, handler.Urls.Count);
    }

    [Fact]
    public void Options_DefaultsAreValid_AndTheOwnersSchedule()
    {
        var options = new TsetmcShareholdersOptions();
        Assert.True(options.HasValidBaseUrl && options.HasValidLimits && options.HasValidSchedule);
        var settings = options.ToSettings();
        Assert.False(settings.Enabled || settings.ScheduleEnabled);
        // Change «partial-publication»: the 9 moments plus the morning re-reads Sunday to Wednesday (Thursday 08:00 is one).
        Assert.Equal(13, settings.Schedule.Slots.Count);
        Assert.Equal(5, settings.Schedule.VerifySlots.Count);
        Assert.Equal(TimeSpan.FromMinutes(60), settings.PublicationSettle);
        Assert.Equal([Foolad, 35425587644337450, 2400322364771558], settings.ProbeInstrumentCodes);
    }

    [Fact]
    public void Options_InvalidValuesAreRefused()
    {
        Assert.False(new TsetmcShareholdersOptions { BaseUrl = "http://cdn.tsetmc.com/api/" }.HasValidBaseUrl);
        Assert.False(new TsetmcShareholdersOptions { BaseUrl = "https://cdn.tsetmc.com/api" }.HasValidBaseUrl);
        Assert.False(new TsetmcShareholdersOptions { DelayBetweenRequestsMilliseconds = 50 }.HasValidLimits);
        Assert.False(new TsetmcShareholdersOptions { MaxRetries = 5 }.HasValidLimits);
        Assert.False(new TsetmcShareholdersOptions { ProbeInstrumentCodes = [0] }.HasValidLimits);
        Assert.False(new TsetmcShareholdersOptions { ScheduleTehran = ["Wednesday 25:00"] }.HasValidSchedule);
        Assert.False(new TsetmcShareholdersOptions { VerifyTehran = ["Sunday 8"] }.HasValidSchedule);
        Assert.False(new TsetmcShareholdersOptions { PublicationSettleMinutes = -1 }.HasValidLimits);
        Assert.False(new TsetmcShareholdersOptions { PublicationSettleMinutes = 241 }.HasValidLimits);
        var custom = new TsetmcShareholdersOptions { ScheduleTehran = ["Monday 19:30"], VerifyTehran = ["Tuesday 07:30"] }.ToSettings();
        Assert.Equal(["Monday 19:30", "Tuesday 07:30"], custom.Schedule.Slots.Select(slot => $"{slot.Day} {slot.Time:HH\\:mm}"));
    }

    [Fact]
    public async Task Worker_SwitchedOff_MakesNoRequest()
    {
        Assert.True(ShareholderAttemptSchedule.TryParse(ShareholderAttemptSchedule.DefaultSlots, out var schedule));
        var services = new ServiceCollection().BuildServiceProvider();
        var worker = new MajorShareholdersSyncWorker(
            services.GetRequiredService<IServiceScopeFactory>(),
            new ShareholderSyncSettings(false, true, schedule, [Foolad], TimeSpan.Zero, 20),
            NullLogger<MajorShareholdersSyncWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await worker.ExecuteTask!;
        await worker.StopAsync(CancellationToken.None);

        Assert.True(worker.ExecuteTask.IsCompletedSuccessfully);   // returned without resolving any service
    }

    private static TsetmcShareholderCdnClient Client(
        ScriptedHandler handler, int timeoutSeconds = 10, int retries = 2, int maxBytes = 1024 * 1024) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://cdn.tsetmc.com/api/") },
            Options.Create(new TsetmcShareholdersOptions
            {
                RequestTimeoutSeconds = timeoutSeconds, MaxRetries = retries, RetryDelayMilliseconds = 0, MaxResponseBytes = maxBytes
            }),
            TimeProvider.System);

    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Feature181", name), Encoding.UTF8);

    private static string[] Names(string json, string property, int? dEven)
    {
        using var document = System.Text.Json.JsonDocument.Parse(json);
        return document.RootElement.GetProperty(property).EnumerateArray()
            .Where(row => dEven is null || row.GetProperty("dEven").GetInt32() == dEven)
            .Select(row => $"{row.GetProperty("shareHolderName").GetString()}|{row.GetProperty("numberOfShares").GetDecimal()}")
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    private static Func<CancellationToken, Task<HttpResponseMessage>> Ok(string body) =>
        _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

    private static Func<CancellationToken, Task<HttpResponseMessage>> Status(HttpStatusCode status) =>
        _ => Task.FromResult(new HttpResponseMessage(status));

    private static Func<CancellationToken, Task<HttpResponseMessage>> Hang() =>
        async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

    private sealed class ScriptedHandler(params Func<CancellationToken, Task<HttpResponseMessage>>[] answers) : HttpMessageHandler
    {
        private int _next;
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.ToString());
            return answers[Math.Min(_next++, answers.Length - 1)](cancellationToken);
        }
    }
}
