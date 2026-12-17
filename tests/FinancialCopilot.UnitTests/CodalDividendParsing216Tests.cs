using FinancialCopilot.Application.FinancialData.Dividends;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Domain.Financial.Dividends;
using FinancialCopilot.Infrastructure.Financial.Codal;
using FinancialCopilot.Infrastructure.Financial.Dividends;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.UnitTests;

/// <summary>
/// Feature 216 phase 1: the shared Codal gateway (priority, one list query), the ن-۵۲ title, Codal's number writing and
/// the decision page. Page fixtures are trimmed copies of real Codal letters of شپدیس read on 2026-12-17.
/// </summary>
public sealed class CodalDividendParsing216Tests
{
    private static string Page(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Codal", "Dividends", name));

    // ---- the decision page ----

    [Fact]
    public void Shpdis1405_ReadsTheOwnersReferenceNumbers_AndPassesTheCapitalCheck()
    {
        var decision = CodalAssemblyDecisionParser.Parse(Page("shpdis-1405-1655587.html"));

        Assert.Equal(CodalAssemblyParseStatus.Parsed, decision.Status);
        Assert.Equal(1_400m, decision.DpsRial);
        Assert.Equal(1_468m, decision.EpsRial);
        Assert.Equal(233_572_772m, decision.CapitalMillionRial);
        Assert.Equal(327_001_881m, decision.TotalDividendMillionRial);
        Assert.Equal(342_926_505m, decision.NetIncomeMillionRial);
        Assert.Equal("1405/06/31", decision.FiscalYearEndJalali);
        Assert.Equal("میلیون ریال", decision.TableUnit);
        Assert.Equal(1_656_658L, decision.NewerTracingNo);
        Assert.Contains("شپديس", decision.CompanyLabel);
        Assert.Equal(CodalAssemblyDecisionParser.GridSignature, decision.FormSignature);
        Assert.Empty(decision.Issues);
        // Par value 1,000 rials: DPS × capital ÷ 1000 ≈ approved total (million rials).
        Assert.True(Math.Abs(decision.DpsRial!.Value * decision.CapitalMillionRial!.Value / 1000m - decision.TotalDividendMillionRial!.Value) < 1m);
    }

    [Fact]
    public void Shpdis1402_IsTheSameForm()
    {
        var decision = CodalAssemblyDecisionParser.Parse(Page("shpdis-1402-1136011.html"));

        Assert.Equal(CodalAssemblyParseStatus.Parsed, decision.Status);
        Assert.Equal(27_500m, decision.DpsRial);
        Assert.Equal(36_630m, decision.EpsRial);
        Assert.Equal(6_000_000m, decision.CapitalMillionRial);
        Assert.Equal(165_000_000m, decision.TotalDividendMillionRial);
        Assert.Equal("1402/06/31", decision.FiscalYearEndJalali);
        Assert.Null(decision.NewerTracingNo);
    }

    [Fact]
    public void Shpdis1398_OlderFormWithoutTable_IsNoStructuredTable_NotZero()
    {
        var decision = CodalAssemblyDecisionParser.Parse(Page("shpdis-1398-707325.html"));

        Assert.Equal(CodalAssemblyParseStatus.NoStructuredTable, decision.Status);
        Assert.Null(decision.DpsRial);
        Assert.Equal("1398/06/31", decision.FiscalYearEndJalali);
        Assert.Equal(CodalAssemblyDecisionParser.EmptySectionSignature, decision.FormSignature);
    }

    [Fact]
    public void AMissingDpsRow_NeedsReview_NotZero()
    {
        var html = RemoveRow(Page("shpdis-1405-1655587.html"), "DividendPerShare");

        var decision = CodalAssemblyDecisionParser.Parse(html);

        Assert.Equal(CodalAssemblyParseStatus.DpsRowMissing, decision.Status);
        Assert.Null(decision.DpsRial);
        Assert.Equal(1_468m, decision.EpsRial);
    }

    [Fact]
    public void AShownValueThatDisagreesWithTheFormValue_IsNotTrusted()
    {
        var html = Page("shpdis-1405-1655587.html").Replace("value=\"1400\"", "value=\"1500\"", StringComparison.Ordinal);

        var decision = CodalAssemblyDecisionParser.Parse(html);

        Assert.Equal(CodalAssemblyParseStatus.ValueUnreadable, decision.Status);
        Assert.Null(decision.DpsRial);
    }

    [Fact]
    public void ATableInRials_IsScaledToMillionRials()
    {
        var html = Page("shpdis-1402-1136011.html")
            .Replace("(میلیون ريال)", "(ريال)", StringComparison.Ordinal)
            .Replace("value=\"6000000\"", "value=\"6000000000000\"", StringComparison.Ordinal)
            .Replace("۶,۰۰۰,۰۰۰<", "۶,۰۰۰,۰۰۰,۰۰۰,۰۰۰<", StringComparison.Ordinal);

        var decision = CodalAssemblyDecisionParser.Parse(html);

        Assert.Equal(6_000_000m, decision.CapitalMillionRial);
        Assert.Equal(27_500m, decision.DpsRial); // per-share rows are in rials whatever the table unit
    }

    [Fact]
    public void AnUnknownPage_IsFormUnrecognized_AndTheVerificationPageIsThrottled()
    {
        var unknown = CodalAssemblyDecisionParser.Parse("<html><head><title>کدال</title></head><body><div>چیز دیگری</div></body></html>");
        Assert.Equal(CodalAssemblyParseStatus.FormUnrecognized, unknown.Status);
        Assert.Equal(CodalAssemblyDecisionParser.UnknownSignature, unknown.FormSignature);

        var throttled = Assert.Throws<CodalSourceException>(() => CodalAssemblyDecisionParser.Parse(
            "<!DOCTYPE html><html><head><title> تأیید کاربر </title></head><body></body></html>"));
        Assert.Equal(CodalSourceFailure.Throttled, throttled.Failure);
    }

    private static string RemoveRow(string html, string key)
    {
        var start = html.IndexOf($"<td class=\"Hidden PropertyName\">{key}</td>", StringComparison.Ordinal);
        start = html.LastIndexOf("<tr", start, StringComparison.Ordinal);
        var end = html.IndexOf("</tr>", start, StringComparison.Ordinal) + "</tr>".Length;
        return html[..start] + html[end..];
    }

    // ---- Codal's number writing ----

    [Theory]
    [InlineData("۱,۴۰۰", 1400)]
    [InlineData("1,400", 1400)]
    [InlineData("٢٧،٥٠٠", 27500)]
    [InlineData("۲۷٬۵۰۰", 27500)]
    [InlineData("(۳۲۷,۰۰۱,۸۸۱)", -327001881)]
    [InlineData("-66000000", -66000000)]
    [InlineData("−12", -12)]
    [InlineData("۱۲٫۵", 12.5)]
    [InlineData("1,234.75", 1234.75)]
    [InlineData(" ‌۰ ", 0)]
    public void DisclosedNumber_ReadsCodalWritings(string text, double expected)
    {
        var number = DisclosedNumber.Parse(text);

        Assert.Equal(DisclosedNumberKind.Value, number.Kind);
        Assert.Equal((decimal)expected, number.Value);
    }

    [Theory]
    [InlineData(null, DisclosedNumberKind.Empty)]
    [InlineData("", DisclosedNumberKind.Empty)]
    [InlineData(" - ", DisclosedNumberKind.Empty)]
    [InlineData("—", DisclosedNumberKind.Empty)]
    [InlineData("12,34", DisclosedNumberKind.Invalid)]
    [InlineData("1,2345", DisclosedNumberKind.Invalid)]
    [InlineData("1.2.3", DisclosedNumberKind.Invalid)]
    [InlineData("(-5)", DisclosedNumberKind.Invalid)]
    [InlineData("12ریال", DisclosedNumberKind.Invalid)]
    [InlineData(",123", DisclosedNumberKind.Invalid)]
    public void DisclosedNumber_EmptyIsNotZero_AndOtherTextIsInvalid(string? text, DisclosedNumberKind expected) =>
        Assert.Equal(expected, DisclosedNumber.Parse(text).Kind);

    // ---- the ن-۵۲ title ----

    [Theory]
    [InlineData("تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به  ۱۴۰۵/۰۶/۳۱(اصلاحیه)", "1405/06/31", 12, true)]
    [InlineData("تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به ۱۴۰۴/۰۶/۳۱", "1404/06/31", 12, false)]
    [InlineData("تصمیمات مجمع عمومی عادی سالیانه دوره ۹ ماهه منتهی به ۱۳۹۳/۰۶/۳۱", "1393/06/31", 9, false)]
    [InlineData("تصميمات مجمع عمومي عادي ساليانه منتهی به 1402/12/29 (اصلاحیه)", "1402/12/29", null, true)]
    public void AssemblyTitle_ReadsFiscalYearEndPeriodAndCorrection(string title, string yearEnd, int? months, bool correction)
    {
        Assert.True(CodalAssemblyTitle.TryParse(title, out var parsedEnd, out var parsedMonths, out var parsedCorrection));
        Assert.Equal(yearEnd, parsedEnd);
        Assert.Equal(months, parsedMonths);
        Assert.Equal(correction, parsedCorrection);
    }

    [Theory]
    [InlineData("تصمیمات مجمع عمومی فوق العاده")]
    [InlineData("آگهی دعوت به مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به ۱۴۰۵/۰۶/۳۱")]
    [InlineData("تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به ۱۴۰۵/۰۶/۳۱ نوبت دوم")]
    [InlineData(null)]
    public void AssemblyTitle_RefusesOtherLetters(string? title) =>
        Assert.False(CodalAssemblyTitle.TryParse(title, out _, out _, out _));

    // ---- one list query for every Codal job ----

    [Fact]
    public void ListQuery_KeepsTheFundAndCatchUpUrlsByteForByte()
    {
        Assert.Equal(
            "api/search/v2/q?Audited=true&AuditorRef=-1&Category=-1&Childs=true&CompanyState=-1&CompanyType=-1&Consolidatable=true" +
            "&IsNotAudited=false&LetterType=8&Mains=true&NotAudited=true&NotConsolidatable=true&PageNumber=3&Publisher=false&ReportingType=-1",
            new CodalListQuery(8, 3).ToRelativeUrl());
        Assert.Equal(
            "api/search/v2/q?Audited=true&AuditorRef=-1&Category=-1&Childs=true&CompanyState=-1&CompanyType=-1&Consolidatable=true" +
            "&IsNotAudited=false&LetterType=58&Mains=true&NotAudited=true&NotConsolidatable=true&PageNumber=1&Publisher=false&ReportingType=-1",
            new CodalListQuery(58, 1).ToRelativeUrl());
    }

    [Fact]
    public void ListQuery_AWindowAddsTheOwnersVerifiedParameters()
    {
        var url = new CodalListQuery(20, 2, "1405/09/01", "1405/09/26").ToRelativeUrl();

        Assert.Contains("LetterType=20", url);
        Assert.Contains("FromDate=1405%2F09%2F01", url);
        Assert.Contains("ToDate=1405%2F09%2F26", url);
        Assert.Contains("&Length=-1", url);
        Assert.Contains("&TracingNo=-1", url);
        Assert.Contains("&search=true", url);
        Assert.Contains("&Childs=true", url);
        Assert.DoesNotContain("LetterCode", url);
    }

    // ---- the dividend client on the shared gateway ----

    private const string ListJson = """
        {"Total":1177,"Page":59,"IsAttacker":false,"Letters":[
         {"TracingNo":1656658,"Symbol":"شپدیس","CompanyName":"پترو شیمی پردیس","Title":"تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به  ۱۴۰۵/۰۶/۳۱(اصلاحیه)","PublishDateTime":"۱۴۰۵/۰۹/۲۴ ۱۸:۳۷:۴۰","Url":"/Reports/Decision.aspx?LetterSerial=Dm3y&rt=0&let=20&ct=0&ft=-1"},
         {"TracingNo":1655587,"Symbol":"شپدیس","CompanyName":"پترو شیمی پردیس","Title":"تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به  ۱۴۰۵/۰۶/۳۱","PublishDateTime":"۱۴۰۵/۰۹/۲۴ ۱۷:۰۳:۴۳","Url":"/Reports/Decision.aspx?LetterSerial=aJnv&rt=0&let=20&ct=0&ft=-1"},
         {"TracingNo":1650001,"Symbol":"","CompanyName":"شرکت ثبت نشده","Title":"تصمیمات مجمع عمومی عادی سالیانه دوره ۱۲ ماهه منتهی به ۱۴۰۵/۰۶/۳۱","PublishDateTime":"۱۴۰۵/۰۹/۲۰ ۱۰:۰۰:۰۰","Url":"/Reports/Decision.aspx?LetterSerial=x"}]}
        """;

    [Fact]
    public async Task DividendClient_ListsLettersOfAWindow_AndReadsALetter()
    {
        var handler = new RecordingHandler(ListJson, Page("shpdis-1405-1655587.html"));
        var client = new CodalDividendLetterClient(Gateway(handler));

        var page = await client.ListAsync(new CodalPublishWindow("1405/09/01", "1405/09/26"), 1, CancellationToken.None);

        Assert.Equal(1177, page.Total);
        Assert.Equal(59, page.PageCount);
        Assert.Equal(1, page.SkippedTitles);
        Assert.Equal([1656658L, 1655587L], page.Letters.Select(letter => letter.TracingNo));
        Assert.True(page.Letters[0].IsCorrection);
        Assert.Equal("1405/06/31", page.Letters[1].FiscalYearEndJalali);
        Assert.Equal("1405/09/24 17:03:43", page.Letters[1].PublishKey);
        Assert.StartsWith("https://www.codal.ir/Reports/Decision.aspx?", page.Letters[1].LetterUrl);
        Assert.Contains("LetterType=20", handler.Requests[0].ToString());
        Assert.Equal("application/json", handler.Accepts[0]);

        var read = await client.ReadAsync(page.Letters[1], CancellationToken.None);

        Assert.Equal(1_400m, read.Decision.DpsRial);
        Assert.Contains("DividendPerShare", read.RawHtml);
    }

    [Fact]
    public async Task DividendClient_RefusesALetterAddressOutsideCodal()
    {
        var client = new CodalDividendLetterClient(Gateway(new RecordingHandler("{}")));
        var letter = new CodalDividendLetter(1, "شپدیس", "x", "t", "1405/06/31", 12, false, "1405/09/24 17:03:43", "https://example.com/x");

        var failure = await Assert.ThrowsAsync<CodalSourceException>(() => client.ReadAsync(letter, CancellationToken.None));
        Assert.Equal(CodalSourceFailure.UnexpectedResponse, failure.Failure);
    }

    // ---- the shared gate ----

    [Fact]
    public async Task Gate_GivesTheNextSlotToAWaitingHighRequest_AndKeepsThePace()
    {
        var gate = new CodalRequestGate(TimeProvider.System);
        var spacing = TimeSpan.FromMilliseconds(300);
        await gate.WaitTurnAsync(CodalRequestPriority.High, spacing, CancellationToken.None);

        var order = new List<string>();
        var stamps = new Dictionary<string, DateTimeOffset>();
        async Task Run(string name, CodalRequestPriority priority)
        {
            await gate.WaitTurnAsync(priority, spacing, CancellationToken.None);
            lock (order)
            {
                order.Add(name);
                stamps[name] = DateTimeOffset.UtcNow;
            }
        }

        var low = Run("low", CodalRequestPriority.Low);   // asks first
        var high = Run("high", CodalRequestPriority.High); // arrives while the low one waits for its pause
        await Task.WhenAll(low, high);

        Assert.Equal(["high", "low"], order);
        Assert.True(stamps["low"] - stamps["high"] >= spacing - TimeSpan.FromMilliseconds(30));
        Assert.Equal(0, gate.HighWaiting);
    }

    [Fact]
    public async Task Gate_ACancelledHighRequest_DoesNotBlockLowRequestsForever()
    {
        var gate = new CodalRequestGate(TimeProvider.System);
        var spacing = TimeSpan.FromMilliseconds(200);
        await gate.WaitTurnAsync(CodalRequestPriority.Low, spacing, CancellationToken.None);

        using var cancel = new CancellationTokenSource();
        var blocker = gate.WaitTurnAsync(CodalRequestPriority.High, TimeSpan.FromSeconds(30), cancel.Token);
        await Task.Delay(50);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => blocker);

        await gate.WaitTurnAsync(CodalRequestPriority.Low, TimeSpan.Zero, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, gate.HighWaiting);
    }

    private static CodalGateway Gateway(HttpMessageHandler handler) =>
        new(new HttpClient(handler), new CodalRequestGate(TimeProvider.System),
            Options.Create(new CodalFundPortfolioOptions { DelayBetweenRequestsMilliseconds = 0, ThrottleCooldownSeconds = 0 }),
            TimeProvider.System, NullLogger<CodalGateway>.Instance);

    private sealed class RecordingHandler(params string[] bodies) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];
        public List<string> Accepts { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            Accepts.Add(request.Headers.Accept.ToString());
            var body = bodies[Math.Min(Requests.Count - 1, bodies.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "text/html")
            });
        }
    }
}
