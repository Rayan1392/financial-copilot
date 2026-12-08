using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.MonthlyActivityAlerts;
using FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;
using FinancialCopilot.Domain.Financial.MonthlyActivityAlerts;
using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// BUG-133: Aban 1405 reports of بپیوند and غالبر were published on Codal on 1405/09/07 but reached us on 1405/09/16
/// and alerted as fresh. Covers the Codal title, the late rule, the letter's catch-up state and one catch-up pass.
/// </summary>
public sealed class Bug133LateMonthlyReportsTests
{
    // 1405/09/07 18:10:58 Tehran = 2026-11-28 14:40:58 UTC (بپیوند Aban report).
    private static readonly DateTimeOffset Published = new(2026, 11, 28, 14, 40, 58, TimeSpan.Zero);
    private static readonly JalaliReportMonth Aban = new(1405, 8);
    private static readonly LateReportThresholds Thresholds = new(24, 7);

    // ── Codal title and time ───────────────────────────────────────────────

    [Theory]
    [InlineData("گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به ۱۴۰۵/۰۸/۳۰", 1405, 8, false)]
    [InlineData("گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به ۱۴۰۵/۰۷/۳۰(اصلاحیه)", 1405, 7, true)]
    [InlineData("گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به ۱۴۰۵/۰۶/۳۱ (اصلاحیه)", 1405, 6, true)]
    [InlineData("گزارش فعالیت ماهانه دوره 1 ماهه منتهی به 1405/08/30", 1405, 8, false)]
    public void Title_IsParsed(string title, int year, int month, bool correction)
    {
        Assert.True(CodalMonthlyActivityTitle.TryParse(title, out var period, out var isCorrection));
        Assert.Equal((year, month, correction), (period.Year, period.Month, isCorrection));
    }

    [Theory]
    [InlineData("صورت وضعیت پورتفوی صندوق سرمایه گذاری دوره ۱ ماهه منتهی به ۱۴۰۵/۰۸/۳۰")]
    [InlineData("گزارش فعالیت ماهانه دوره ۳ ماهه منتهی به ۱۴۰۵/۰۸/۳۰")]
    [InlineData("گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به ۱۴۰۵/۰۸/۳۰ (تجمیعی)")]
    [InlineData("اطلاعات و صورت‌های مالی میاندوره‌ای")]
    [InlineData(null)]
    public void OtherTitles_AreRejected(string? title) =>
        Assert.False(CodalMonthlyActivityTitle.TryParse(title, out _, out _));

    [Fact]
    public void PublishKey_IsTehranTime() =>
        Assert.Equal(Published, CodalMonthlyActivityTitle.TehranToUtc("1405/09/07 18:10:58"));

    // ── Late rule ──────────────────────────────────────────────────────────

    [Fact]
    public void NoLetter_IsNormal() =>
        Assert.Equal(ReportTimeliness.Unknown, LateReportPolicy.Classify(null, Published.AddDays(9), Thresholds));

    [Theory]
    [InlineData(0.5, ReportDeliveryClass.Normal, 0)]
    [InlineData(24, ReportDeliveryClass.Normal, 24)]
    [InlineData(25, ReportDeliveryClass.Late, 25)]
    [InlineData(7 * 24, ReportDeliveryClass.Late, 168)]
    [InlineData(9 * 24, ReportDeliveryClass.Suppressed, 216)]
    public void Delay_DecidesTheDelivery(double hours, ReportDeliveryClass expected, int lateHours)
    {
        var letter = new CodalReportPublication(1646908, Published, false);
        var timeliness = LateReportPolicy.Classify(letter, Published.AddHours(hours), Thresholds);
        Assert.Equal((expected, lateHours), (timeliness.Delivery, timeliness.LateHours!.Value));
    }

    [Fact]
    public void ReceivedBeforePublication_IsNormal()
    {
        var timeliness = LateReportPolicy.Classify(new CodalReportPublication(1, Published, false), Published.AddMinutes(-5), Thresholds);
        Assert.Equal((ReportDeliveryClass.Normal, 0), (timeliness.Delivery, timeliness.LateHours!.Value));
    }

    [Fact]
    public void Thresholds_MustLeaveRoomForLate() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new LateReportThresholds(48, 2));

    // ── Message lines ──────────────────────────────────────────────────────

    [Fact]
    public void FirstMessageFromACorrection_SaysSo_WithoutTheCorrectionLine()
    {
        // غالبر: the original Aban report never reached us; the first one we stored came with the correction.
        var correction = new CodalReportPublication(1651738, new DateTimeOffset(2026, 12, 7, 11, 16, 47, TimeSpan.Zero), true);
        var evaluation = Evaluation(new ReportTimeliness(correction, 0, ReportDeliveryClass.Normal));

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(evaluation, isCorrection: false, maxProducts: 5, null);

        Assert.Contains("این پیام بر پایه‌ی اصلاحیه‌ی گزارش این ماه است.", text);
        Assert.DoesNotContain("اصلاحیه: گزارش این ماه اصلاح شده", text);
        Assert.DoesNotContain("با تأخیر", text);
    }

    [Fact]
    public void LateMessage_GivesTheCodalDate()
    {
        var evaluation = Evaluation(new ReportTimeliness(new CodalReportPublication(1646908, Published, false), 30, ReportDeliveryClass.Late));

        var text = MonthlyActivityAlertMessageComposer.ComposeAlert(evaluation, isCorrection: false, maxProducts: 5, null);

        Assert.Contains("این گزارش ۱۴۰۵/۰۹/۰۷ در کدال منتشر شده و با تأخیر به دست ما رسیده است.", text);
        Assert.DoesNotContain("بر پایه‌ی اصلاحیه", text);
    }

    [Fact]
    public void UnknownTimeliness_KeepsTheMessageAsBefore()
    {
        var before = MonthlyActivityAlertMessageComposer.ComposeAlert(Evaluation(null), isCorrection: false, maxProducts: 5, null);
        Assert.DoesNotContain("با تأخیر", before);
        Assert.DoesNotContain("بر پایه‌ی اصلاحیه", before);
    }

    [Fact]
    public void AlertOptions_ValidateTheLateBounds()
    {
        Assert.True(new MonthlyActivityAlertOptions().IsValid());
        Assert.False(new MonthlyActivityAlertOptions { LateAfterHours = 200, SuppressAfterDays = 7 }.IsValid());
        Assert.False(new MonthlyActivityAlertOptions { LateAfterHours = 0 }.IsValid());
    }

    // ── Letter state ───────────────────────────────────────────────────────

    [Fact]
    public void NewLetter_WaitsForTheGracePeriod()
    {
        var letter = Letter(now: Published.AddMinutes(1));
        Assert.Equal(MonthlyReportPublicationStatus.Pending, letter.Status);
        Assert.Equal(Published.AddMinutes(20), letter.NextAttemptAtUtc);
        Assert.False(letter.IsDue(Published.AddMinutes(19)));
        Assert.True(letter.IsDue(Published.AddMinutes(20)));
    }

    [Fact]
    public void OldLetter_IsDueAtOnce()
    {
        var now = Published.AddDays(9);
        Assert.Equal(now, Letter(now).NextAttemptAtUtc);
    }

    [Fact]
    public void Misses_FollowTheScheduleAndGiveUpAfterTheLimit()
    {
        var now = Published.AddMinutes(20);
        var letter = Letter(now);
        var giveUp = TimeSpan.FromHours(72);
        var delays = new List<TimeSpan>();
        while (letter.IsOpen)
        {
            letter.RecordMiss(now, giveUp, "no data");
            if (letter.NextAttemptAtUtc is { } next)
            {
                delays.Add(next - now);
                now = next;
            }
        }

        Assert.Equal(MonthlyReportPublicationStatus.GaveUp, letter.Status);
        Assert.Equal(
            [TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), TimeSpan.FromHours(8)],
            delays.Take(5));
        Assert.All(delays.Skip(5), delay => Assert.Equal(TimeSpan.FromHours(12), delay));
        Assert.True(now <= Published + giveUp);
        Assert.Equal("no data", letter.LastError);
        Assert.Throws<InvalidOperationException>(() => letter.MarkFetched());
    }

    [Fact]
    public void StoredBeforeAnyFetch_IsStored_AfterAMiss_IsFetched()
    {
        var first = Letter(Published.AddHours(1));
        first.MarkAlreadyStored();
        Assert.Equal(MonthlyReportPublicationStatus.Stored, first.Status);

        var second = Letter(Published.AddHours(1));
        second.RecordMiss(Published.AddHours(1), TimeSpan.FromHours(72), null);
        second.MarkAlreadyStored();
        Assert.Equal(MonthlyReportPublicationStatus.Fetched, second.Status);
        Assert.Null(second.NextAttemptAtUtc);
    }

    // ── One catch-up pass ──────────────────────────────────────────────────

    [Fact]
    public async Task Pass_FetchesTheMissingReport_AndSkipsTheOneTheChannelBrought()
    {
        var now = Published.AddDays(9);
        var harness = new Harness(now);
        harness.Source.Pages.Add([
            Listed(1646908, "بپیوند", "1405/09/07 18:10:58"),
            Listed(1646833, "غالبر", "1405/09/07 17:57:14")
        ]);
        harness.Companies.Eligible["بپیوند"] = "13957";
        harness.Companies.Eligible["غالبر"] = "30";
        harness.Probe.Stored.Add(("30", false));
        harness.Fetcher.OnFetch = (company, _) => harness.Probe.Stored.Add((company, false));

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal((2, 1, 1, 1), (result.LettersAdded, result.AlreadyStored, result.Fetched, result.FetchCalls));
        Assert.Equal(["13957"], harness.Fetcher.Calls.Select(call => call.Company));
        Assert.Equal(MonthlyReportPublicationStatus.Fetched, harness.Letters.Get(1646908).Status);
        Assert.Equal(MonthlyReportPublicationStatus.Stored, harness.Letters.Get(1646833).Status);
        Assert.True(result.ListComplete);
        Assert.Equal(new MonthlyReportCatchUpState("1405/09/07 18:10:58", true), harness.Letters.State);
    }

    [Fact]
    public async Task Pass_ProviderWithoutData_LeavesTheLetterWaiting()
    {
        var now = Published.AddHours(1);
        var harness = new Harness(now);
        harness.Source.Pages.Add([Listed(1646908, "بپیوند", "1405/09/07 18:10:58")]);
        harness.Companies.Eligible["بپیوند"] = "13957";

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal((0, 1, 1), (result.Fetched, result.Waiting, result.OpenLetters));
        var letter = harness.Letters.Get(1646908);
        Assert.Equal(MonthlyReportPublicationStatus.Waiting, letter.Status);
        Assert.Equal(now.AddMinutes(30), letter.NextAttemptAtUtc);
    }

    [Fact]
    public async Task Pass_UnknownOrIneligibleCompanies_AreNeverFetched()
    {
        var harness = new Harness(Published.AddDays(1));
        harness.Source.Pages.Add([
            Listed(1, "نامعلوم", "1405/09/07 18:00:00"),
            Listed(2, "هلد", "1405/09/07 17:00:00")
        ]);
        harness.Companies.NotEligible["هلد"] = "999";

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal((1, 1, 0), (result.Unresolved, result.NotEligible, result.FetchCalls));
        Assert.Equal(MonthlyReportPublicationStatus.Unresolved, harness.Letters.Get(1).Status);
        Assert.Equal(MonthlyReportPublicationStatus.NotEligible, harness.Letters.Get(2).Status);
    }

    [Fact]
    public async Task Pass_RespectsTheFetchBudget_AndOneCallPerCompany()
    {
        var harness = new Harness(Published.AddDays(1), maxFetches: 2);
        harness.Source.Pages.Add([
            Listed(10, "الف", "1405/09/07 18:00:00"),
            Listed(11, "الف", "1405/09/07 17:59:00", correction: true),
            Listed(12, "ب", "1405/09/07 17:58:00"),
            Listed(13, "ج", "1405/09/07 17:57:00")
        ]);
        harness.Companies.Eligible["الف"] = "1";
        harness.Companies.Eligible["ب"] = "2";
        harness.Companies.Eligible["ج"] = "3";

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(2, result.FetchCalls);
        Assert.Equal(2, harness.Fetcher.Calls.Select(call => call.Company).Distinct().Count());
        Assert.Equal(2, harness.Letters.All.Count(letter => letter.Status == MonthlyReportPublicationStatus.Pending));
    }

    [Fact]
    public async Task Pass_StopsAtThePreviousStopPoint_AndAtTheLookback()
    {
        var harness = new Harness(Published.AddDays(1));
        harness.Letters.State = new MonthlyReportCatchUpState("1405/09/07 17:00:00", true);
        harness.Source.Pages.Add([Listed(20, "الف", "1405/09/07 18:00:00"), Listed(21, "ب", "1405/09/07 16:00:00")]);
        harness.Source.Pages.Add([Listed(22, "ج", "1405/09/06 10:00:00")]);
        harness.Companies.Eligible["الف"] = "1";

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(1, harness.Source.PagesRequested);
        Assert.Equal(1, result.LettersAdded);
        Assert.Equal("1405/09/07 18:00:00", harness.Letters.State.LastPublishKey);
    }

    [Fact]
    public async Task Pass_CodalBlock_KeepsTheStopPoint_ButStillChecksDueLetters()
    {
        var now = Published.AddDays(1);
        var harness = new Harness(now);
        harness.Letters.State = new MonthlyReportCatchUpState("1405/09/01 00:00:00", true);
        await harness.Letters.TryAddAsync(MonthlyReportPublication.Discovered(
            30, "الف", "شرکت", "1", Aban, false, Published, Published, TimeSpan.Zero), now, default);
        harness.Probe.Stored.Add(("1", false));
        harness.Source.Failure = new CodalSourceException(CodalSourceFailure.Blocked, "HTTP 403");

        var result = await harness.Runner.RunAsync(default);

        Assert.False(result.ListComplete);
        Assert.Contains("Blocked", result.ListError);
        Assert.Equal("1405/09/01 00:00:00", harness.Letters.State.LastPublishKey);
        Assert.Equal(1, result.AlreadyStored);
    }

    [Fact]
    public async Task FirstPass_UsesTheInitialLookback()
    {
        var harness = new Harness(Published.AddDays(20));
        harness.Source.Pages.Add([Listed(40, "الف", "1405/09/07 18:10:58")]);
        harness.Companies.Eligible["الف"] = "1";

        var result = await harness.Runner.RunAsync(default);

        Assert.Equal(1, result.LettersAdded);
        Assert.True(harness.Letters.State.InitialPassDone);
    }

    [Fact]
    public void CatchUpOptions_DefaultsAreValid()
    {
        Assert.True(new MonthlyReportCatchUpOptions().IsValid());
        Assert.False(new MonthlyReportCatchUpOptions { InitialLookbackDays = 5, LookbackDays = 10 }.IsValid());
        Assert.False(new MonthlyReportCatchUpOptions { MaxFetchesPerPass = 0 }.IsValid());
    }

    // ── Helpers and fakes ──────────────────────────────────────────────────

    private static MonthlyReportPublication Letter(DateTimeOffset now) =>
        MonthlyReportPublication.Discovered(1646908, "بپیوند", "برق و انرژی پیوند گسترپارس", "13957", Aban, false, Published, now,
            TimeSpan.FromMinutes(20));

    private static MonthlyActivityLetter Listed(long tracingNo, string symbol, string publishKey, bool correction = false) =>
        new(tracingNo, symbol, $"شرکت {symbol}", Aban, correction, CodalMonthlyActivityTitle.TehranToUtc(publishKey), publishKey);

    private static StoredMonthlyActivityEvaluation Evaluation(ReportTimeliness? timeliness) => new(
        Guid.NewGuid(), "NoavaranCurrentApi", "13957", "بپیوند", null, new DateOnly(2026, 11, 21), new ReportMonth(1405, 8), "f",
        MonthlyActivityEvaluationOrigin.Live,
        new CompanyMonthMeasure(MonthlyActivityEvaluationStatus.Evaluated, 100m, 30m, 12, 3.36m),
        new MarketMedian(null, MarketMedianSource.None),
        [new MonthlyActivitySignal(MonthlyActivitySignalKind.CompanySalesAmount, MonthlyActivitySignalLevel.Big,
            MonthlyActivitySignalDirection.Rise, null, null, null, 3.36m, null, null)],
        DateTimeOffset.UnixEpoch, timeliness);

    private sealed class Harness
    {
        public Harness(DateTimeOffset now, int maxFetches = 20)
        {
            Runner = new MonthlyReportCatchUpRunner(Source, Letters, Companies, Probe, Fetcher,
                new MonthlyReportCatchUpOptions { Enabled = true, MaxFetchesPerPass = maxFetches }, new FixedTime(now));
        }

        public FakeSource Source { get; } = new();
        public FakeLetters Letters { get; } = new();
        public FakeCompanies Companies { get; } = new();
        public FakeProbe Probe { get; } = new();
        public FakeFetcher Fetcher { get; } = new();
        public MonthlyReportCatchUpRunner Runner { get; }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSource : IMonthlyActivityLetterSource
    {
        public readonly List<IReadOnlyList<MonthlyActivityLetter>> Pages = [];
        public CodalSourceException? Failure;
        public int PagesRequested;

        public Task<MonthlyActivityLetterPage> ListMonthlyActivityLettersAsync(int page, CancellationToken cancellationToken)
        {
            PagesRequested++;
            if (Failure is not null) throw Failure;
            var letters = page <= Pages.Count ? Pages[page - 1] : [];
            return Task.FromResult(new MonthlyActivityLetterPage(letters, Math.Max(1, Pages.Count), 0));
        }
    }

    private sealed class FakeLetters : IMonthlyReportPublicationRepository
    {
        private readonly Dictionary<long, MonthlyReportPublication> _byTracingNo = [];
        public MonthlyReportCatchUpState State = new(null, false);
        public IEnumerable<MonthlyReportPublication> All => _byTracingNo.Values;
        public MonthlyReportPublication Get(long tracingNo) => _byTracingNo[tracingNo];

        public Task<MonthlyReportCatchUpState> GetStateAsync(CancellationToken cancellationToken) => Task.FromResult(State);

        public Task SaveStateAsync(MonthlyReportCatchUpState state, DateTimeOffset passAtUtc, CancellationToken cancellationToken)
        {
            State = state;
            return Task.CompletedTask;
        }

        public Task<IReadOnlySet<long>> GetKnownAsync(IReadOnlyCollection<long> tracingNos, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<long>>(tracingNos.Where(_byTracingNo.ContainsKey).ToHashSet());

        public Task<bool> TryAddAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
            Task.FromResult(_byTracingNo.TryAdd(letter.TracingNo, letter));

        public Task<IReadOnlyList<MonthlyReportPublication>> GetDueAsync(DateTimeOffset nowUtc, int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MonthlyReportPublication>>(
                _byTracingNo.Values.Where(letter => letter.IsDue(nowUtc)).OrderBy(letter => letter.PublishedAtUtc).Take(take).ToArray());

        public Task SaveAsync(MonthlyReportPublication letter, DateTimeOffset nowUtc, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<(int Count, DateTimeOffset? OldestPublishedAtUtc)> GetOpenSummaryAsync(CancellationToken cancellationToken)
        {
            var open = _byTracingNo.Values.Where(letter => letter.IsOpen).ToArray();
            return Task.FromResult((open.Length, open.Length == 0 ? (DateTimeOffset?)null : open.Min(letter => letter.PublishedAtUtc)));
        }
    }

    private sealed class FakeCompanies : IMonthlyReportCompanyResolver
    {
        public readonly Dictionary<string, string> Eligible = [];
        public readonly Dictionary<string, string> NotEligible = [];

        public Task<MonthlyReportCompany> ResolveAsync(string symbol, CancellationToken cancellationToken) =>
            Task.FromResult(
                Eligible.TryGetValue(symbol, out var id) ? new MonthlyReportCompany(MonthlyReportCompanyResolution.Eligible, id)
                : NotEligible.TryGetValue(symbol, out var other) ? new MonthlyReportCompany(MonthlyReportCompanyResolution.NotEligible, other)
                : new MonthlyReportCompany(MonthlyReportCompanyResolution.Unresolved, null));
    }

    private sealed class FakeProbe : IStoredMonthlyReportProbe
    {
        public readonly HashSet<(string Company, bool Correction)> Stored = [];

        public Task<bool> HasReportAsync(MonthlyReportPublication letter, CancellationToken cancellationToken) =>
            Task.FromResult(Stored.Contains((letter.ExternalCompanyId!, letter.IsCorrection)));
    }

    private sealed class FakeFetcher : IMonthlyReportFetcher
    {
        public readonly List<(string Company, JalaliReportMonth Period)> Calls = [];
        public Action<string, JalaliReportMonth>? OnFetch;

        public Task<string?> FetchAsync(string externalCompanyId, JalaliReportMonth period, CancellationToken cancellationToken)
        {
            Calls.Add((externalCompanyId, period));
            OnFetch?.Invoke(externalCompanyId, period);
            return Task.FromResult<string?>(null);
        }
    }
}
