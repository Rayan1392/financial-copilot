using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Application.FinancialData.MonthlyReportCatchUp;
using FinancialCopilot.Domain.Financial.FundPortfolio;
using FinancialCopilot.Domain.Financial.MonthlyReportCatchUp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;

/// <summary>
/// Change 179 «codal-fetch»: the Codal adapter (anticorruption layer). Three verified calls: the JSON letter search
/// (<c>search.codal.ir/api/search/v2/q</c>), the attachments page (HTML, <c>Reports/Attachment.aspx</c>) and the
/// download (<c>Reports/DownloadFile.aspx</c>). Every request is paced, has its own timeout and is retried only after a
/// timeout or a 5xx; «IsAttacker», 403 and 429 stop the run (<see cref="CodalSourceFailure.Blocked"/>). BUG-104: when Codal
/// throttles a burst it answers the attachments page (and the download) with HTTP 200 and a «تأیید کاربر» page; the
/// client then cools down and asks again a bounded number of times, and only then reports a block. It never solves the page.
/// </summary>
public sealed class CodalFundDisclosureClient(
    HttpClient http,
    IOptions<CodalFundPortfolioOptions> options,
    TimeProvider clock,
    ILogger<CodalFundDisclosureClient> logger) : ICodalFundDisclosureSource, IMonthlyActivityLetterSource
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static DateTimeOffset _lastRequestAt = DateTimeOffset.MinValue;


    private CodalFundPortfolioOptions Settings => options.Value;

    public async Task<IReadOnlyList<CodalPortfolioLetter>> FindPortfolioLettersAsync(string codalSymbol, int publishedFromJalaliMonth, CancellationToken cancellationToken)
    {
        var letters = new Dictionary<long, CodalPortfolioLetter>();
        for (var page = 1; page <= Settings.MaxSearchPages; page++)
        {
            var url = new Uri(new Uri(Settings.SearchBaseUrl),
                $"api/search/v2/q?Symbol={Uri.EscapeDataString(codalSymbol)}&LetterType=-1&PageNumber={page}");
            var body = await SendAsync(url, "application/json", cancellationToken);
            var result = CodalSearchParser.Parse(Encoding.UTF8.GetString(body));
            var olderThanRange = false;
            foreach (var letter in result.Letters)
            {
                if (!CodalJalali.TryFindDate(letter.PublishDateTime, out var py, out var pm, out _))
                    throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"publish date «{letter.PublishDateTime}» is not a Jalali date");
                if (CodalJalali.MonthKey(py, pm) < publishedFromJalaliMonth) { olderThanRange = true; continue; }
                if (!CodalPortfolioTitle.TryParse(letter.Title, out var periodEnd, out var correction)) continue;
                if (letter.TracingNo <= 0) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "letter without TracingNo");
                letters[letter.TracingNo] = new CodalPortfolioLetter(letter.TracingNo, letter.Symbol?.Trim() ?? codalSymbol, letter.CompanyName?.Trim() ?? string.Empty,
                    letter.Title!.Trim(), periodEnd, correction, letter.PublishDateTime!.Trim(),
                    NullIfBlank(letter.AttachmentUrl), Absolute(letter.Url));
            }

            // Newest first: once a page reaches letters older than the range, later pages are older still.
            if (olderThanRange || page >= result.PageCount || result.Letters.Count == 0) break;
        }

        return letters.Values.OrderBy(letter => letter.TracingNo).ToArray();
    }

    /// <summary>
    /// Change «codal-fetch-skip-stored»: one page of Codal's portfolio-report list («ReportList.aspx?…LetterType=8…», verified
    /// 2026-12-04: only «صورت وضعیت پورتفوی» letters of every fund, 20 a page, newest first, same DTO as the symbol search).
    /// </summary>
    public async Task<CodalLetterPage> ListPortfolioLettersAsync(int page, CancellationToken cancellationToken)
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
        var url = new Uri(new Uri(Settings.SearchBaseUrl),
            $"api/search/v2/q?Audited=true&AuditorRef=-1&Category=-1&Childs=true&CompanyState=-1&CompanyType=-1&Consolidatable=true" +
            $"&IsNotAudited=false&LetterType=8&Mains=true&NotAudited=true&NotConsolidatable=true&PageNumber={page}&Publisher=false&ReportingType=-1");
        var body = await SendAsync(url, "application/json", cancellationToken);
        var result = CodalSearchParser.Parse(Encoding.UTF8.GetString(body));
        var letters = new List<CodalPortfolioLetter>(result.Letters.Count);
        foreach (var letter in result.Letters)
        {
            if (!CodalPortfolioTitle.TryParse(letter.Title, out var periodEnd, out var correction)) continue;
            if (letter.TracingNo <= 0) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "letter without TracingNo");
            if (CodalJalali.PublishKey(letter.PublishDateTime) is null)
                throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"publish date «{letter.PublishDateTime}» is not a Jalali date");
            if (string.IsNullOrWhiteSpace(letter.Symbol)) continue;
            letters.Add(new CodalPortfolioLetter(letter.TracingNo, letter.Symbol.Trim(), letter.CompanyName?.Trim() ?? string.Empty,
                letter.Title!.Trim(), periodEnd, correction, letter.PublishDateTime!.Trim(), NullIfBlank(letter.AttachmentUrl), Absolute(letter.Url)));
        }

        return new CodalLetterPage(letters, result.PageCount);
    }

    /// <summary>
    /// BUG-133: one page of Codal's list of monthly activity letters («LetterType=58», verified 2026-12-08: «گزارش فعالیت
    /// ماهانه دوره ۱ ماهه منتهی به …» of every publisher, 20 a page, newest first, same DTO). Shares this client's pacing,
    /// timeouts and block handling, so the fund fetch and the catch-up never burst Codal together.
    /// </summary>
    public async Task<MonthlyActivityLetterPage> ListMonthlyActivityLettersAsync(int page, CancellationToken cancellationToken)
    {
        if (page < 1) throw new ArgumentOutOfRangeException(nameof(page));
        var url = new Uri(new Uri(Settings.SearchBaseUrl),
            $"api/search/v2/q?Audited=true&AuditorRef=-1&Category=-1&Childs=true&CompanyState=-1&CompanyType=-1&Consolidatable=true" +
            $"&IsNotAudited=false&LetterType=58&Mains=true&NotAudited=true&NotConsolidatable=true&PageNumber={page}&Publisher=false&ReportingType=-1");
        var body = await SendAsync(url, "application/json", cancellationToken);
        var result = CodalSearchParser.Parse(Encoding.UTF8.GetString(body));
        var letters = new List<MonthlyActivityLetter>(result.Letters.Count);
        var skipped = 0;
        foreach (var letter in result.Letters)
        {
            if (!CodalMonthlyActivityTitle.TryParse(letter.Title, out var period, out var correction)
                || string.IsNullOrWhiteSpace(letter.Symbol))
            {
                skipped++;
                continue;
            }

            if (letter.TracingNo <= 0) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "letter without TracingNo");
            var key = CodalJalali.PublishKey(letter.PublishDateTime)
                      ?? throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"publish date «{letter.PublishDateTime}» is not a Jalali date");
            letters.Add(new MonthlyActivityLetter(letter.TracingNo, FundSecurityName.Normalize(letter.Symbol).Trim(),
                letter.CompanyName?.Trim() ?? string.Empty, period, correction, CodalMonthlyActivityTitle.TehranToUtc(key), key));
        }

        return new MonthlyActivityLetterPage(letters, result.PageCount, skipped);
    }

    public async Task<IReadOnlyList<CodalAttachment>> GetAttachmentsAsync(CodalPortfolioLetter letter, CancellationToken cancellationToken)
    {
        if (letter.AttachmentPageUrl is null) return [];
        var page = new Uri(new Uri(Settings.SiteBaseUrl), letter.AttachmentPageUrl.TrimStart('/'));
        if (!IsCodalHost(page)) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"attachment page outside codal.ir: {page.Host}");
        return await WithThrottleCooldownAsync(page, async () =>
            CodalAttachmentPageParser.Parse(Encoding.UTF8.GetString(await SendAsync(page, "text/html", cancellationToken))), cancellationToken);
    }

    public async Task<CodalDownloadedFile> DownloadAsync(CodalAttachment attachment, CancellationToken cancellationToken)
    {
        var url = new Uri(new Uri(Settings.SiteBaseUrl), $"Reports/DownloadFile.aspx?id={attachment.AttachmentId}");
        return await WithThrottleCooldownAsync(url, async () =>
        {
            var (body, contentType, disposition) = await SendWithHeadersAsync(url, "*/*", FundMonthlyDisclosureProfile.MaxFileBytes, cancellationToken);
            // BUG-116: an old .xls is read too; the content decides, not the name Codal gives.
            if (FundWorkbookFormat.Extension(body) is not { } extension)
            {
                if (CodalVerificationPage.IsVerificationPage(body))
                    throw new CodalSourceException(CodalSourceFailure.Throttled, "verification page instead of the file");
                throw new CodalSourceException(CodalSourceFailure.InvalidFile, "فایل پیوست اکسل (‎.xlsx‎ یا ‎.xls‎) نیست.");
            }

            return new CodalDownloadedFile(body, CodalFileName.FromContentDisposition(disposition) ?? $"{attachment.AttachmentId}{extension}", contentType ?? string.Empty);
        }, cancellationToken);
    }

    /// <summary>
    /// BUG-104: Codal's «تأیید کاربر» page clears after a pause. Wait <see cref="CodalFundPortfolioOptions.ThrottleCooldownSeconds"/>
    /// (jittered, doubling) and ask again, at most <see cref="CodalFundPortfolioOptions.MaxThrottleRetries"/> times; then it is a block.
    /// </summary>
    private async Task<T> WithThrottleCooldownAsync<T>(Uri url, Func<Task<T>> request, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await request();
            }
            catch (CodalSourceException exception) when (exception.Failure is CodalSourceFailure.Throttled)
            {
                if (attempt >= Settings.MaxThrottleRetries)
                    throw new CodalSourceException(CodalSourceFailure.Blocked,
                        $"verification page from {url.Host}{url.AbsolutePath} after {attempt} cool-downs", exception);
                var delay = Settings.ThrottleCooldownSeconds * 1000d * Math.Pow(2, attempt);
                delay += Random.Shared.NextDouble() * delay / 4;
                logger.LogWarning("Codal answered {Host}{Path} with its verification page (throttled); cool-down {Attempt} of {Max}, {Delay} ms.",
                    url.Host, url.AbsolutePath, attempt + 1, Settings.MaxThrottleRetries, (int)delay);
                await Task.Delay(TimeSpan.FromMilliseconds(delay), clock, cancellationToken);
            }
        }
    }

    private async Task<byte[]> SendAsync(Uri url, string accept, CancellationToken cancellationToken) =>
        (await SendWithHeadersAsync(url, accept, Settings.MaxResponseBytes, cancellationToken)).Body;

    private async Task<(byte[] Body, string? ContentType, string? Disposition)> SendWithHeadersAsync(Uri url, string accept, long maxBytes, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            await PaceAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(Settings.RequestTimeoutSeconds));
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Accept.ParseAdd(accept);
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
                    throw new CodalSourceException(CodalSourceFailure.Blocked, $"HTTP {(int)response.StatusCode} from {url.Host}");
                if ((int)response.StatusCode >= 500)
                    throw new HttpRequestException($"HTTP {(int)response.StatusCode}", null, response.StatusCode);
                if (!response.IsSuccessStatusCode)
                    throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"HTTP {(int)response.StatusCode} from {url.Host}{url.AbsolutePath}");
                if (response.Content.Headers.ContentLength > maxBytes)
                    throw new CodalSourceException(CodalSourceFailure.InvalidFile, $"پاسخ بزرگ‌تر از {maxBytes / 1024 / 1024} مگابایت است.");

                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
                {
                    if (buffer.Length + read > maxBytes)
                        throw new CodalSourceException(CodalSourceFailure.InvalidFile, $"پاسخ بزرگ‌تر از {maxBytes / 1024 / 1024} مگابایت است.");
                    buffer.Write(chunk, 0, read);
                }

                return (buffer.ToArray(), response.Content.Headers.ContentType?.MediaType,
                    response.Content.Headers.ContentDisposition?.ToString() ??
                    (response.Content.Headers.TryGetValues("Content-Disposition", out var raw) ? string.Join(';', raw) : null));
            }
            catch (Exception exception) when (IsTransient(exception, cancellationToken))
            {
                if (attempt >= Settings.MaxRetries)
                    throw new CodalSourceException(CodalSourceFailure.Unavailable, $"{url.Host}: {exception.GetType().Name} after {attempt + 1} attempts", exception);
                var delay = Settings.RetryDelayMilliseconds * Math.Pow(2, attempt);
                delay += Random.Shared.NextDouble() * delay / 2;
                logger.LogWarning("Codal request to {Host}{Path} failed ({Error}); retry {Attempt} in {Delay} ms.",
                    url.Host, url.AbsolutePath, exception.GetType().Name, attempt + 1, (int)delay);
                await Task.Delay(TimeSpan.FromMilliseconds(delay), clock, cancellationToken);
            }
        }
    }

    private static bool IsTransient(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        CodalSourceException => false,
        HttpRequestException => true,
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        IOException => true,
        _ => false
    };

    /// <summary>One request at a time toward Codal, at least the configured pause apart (process-wide).</summary>
    private async Task PaceAsync(CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var wait = _lastRequestAt + TimeSpan.FromMilliseconds(Settings.DelayBetweenRequestsMilliseconds) - clock.GetUtcNow();
            if (wait > TimeSpan.Zero) await Task.Delay(wait, clock, cancellationToken);
            _lastRequestAt = clock.GetUtcNow();
        }
        finally
        {
            Gate.Release();
        }
    }

    private string? Absolute(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        return Uri.TryCreate(new Uri(Settings.SiteBaseUrl), relative.TrimStart('/'), out var uri) ? uri.ToString() : null;
    }

    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsCodalHost(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && (uri.Host.Equals("codal.ir", StringComparison.OrdinalIgnoreCase) ||
                                             uri.Host.EndsWith(".codal.ir", StringComparison.OrdinalIgnoreCase));
}

/// <summary>The JSON letter search; only the fields this feature reads.</summary>
public static class CodalSearchParser
{
    public sealed record Letter(long TracingNo, string? Symbol, string? CompanyName, string? Title, string? PublishDateTime, string? AttachmentUrl, string? Url);

    public sealed record Result(int Total, int PageCount, IReadOnlyList<Letter> Letters);

    private sealed record Dto(int Total, int Page, List<Letter>? Letters, bool IsAttacker);

    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true, NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static Result Parse(string json)
    {
        Dto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<Dto>(json, Options);
        }
        catch (JsonException exception)
        {
            // Without «Accept: application/json» Codal answers XML; a bot-shield page is HTML.
            throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "search answer is not JSON", exception);
        }

        if (dto is null) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "empty search answer");
        if (dto.IsAttacker) throw new CodalSourceException(CodalSourceFailure.Blocked, "Codal marked the request as an attacker (IsAttacker)");
        if (dto.Total < 0 || dto.Page < 0) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "negative Total or Page");
        return new Result(dto.Total, dto.Page, dto.Letters ?? []);
    }
}

/// <summary>
/// The attachments page: rows of <c>#dgAttachmentList</c> with <c>onclick="window.open('DownloadFile.aspx?id=…')"</c>,
/// an icon (<c>Images/xls.gif</c>) and the description in the second cell. BUG-116: since December 2026 Codal writes the
/// quotes inside <c>onclick</c> as <c>&amp;#39;</c>; both forms are read.
/// </summary>
public static partial class CodalAttachmentPageParser
{
    [GeneratedRegex("""<tr\b[^>]*onclick="window\.open\((?:'|&\#39;)DownloadFile\.aspx\?id=(?<id>[^'"&]+)(?:'|&\#39;)\);?"[^>]*>(?<body>.*?)</tr>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Row();

    [GeneratedRegex("""Images/(?<type>[a-z0-9]+)\.gif""", RegexOptions.IgnoreCase)]
    private static partial Regex Icon();

    [GeneratedRegex("""<td\b[^>]*>(?<cell>.*?)</td>""", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Cell();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();

    [GeneratedRegex("""^[A-Za-z0-9%+/=_\-]{4,200}$""")]
    private static partial Regex SafeId();

    public static IReadOnlyList<CodalAttachment> Parse(string html)
    {
        if (!html.Contains("dgAttachmentList", StringComparison.Ordinal))
        {
            // BUG-104: a throttled request gets HTTP 200 with the «تأیید کاربر» page (seen 2026-12-04), not a new layout.
            if (CodalVerificationPage.IsVerificationPage(html))
                throw new CodalSourceException(CodalSourceFailure.Throttled, "verification page instead of the attachments page");
            throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "attachments page without the attachment list");
        }
        var result = new List<CodalAttachment>();
        foreach (Match row in Row().Matches(html))
        {
            var id = row.Groups["id"].Value;
            if (!SafeId().IsMatch(id)) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, "attachment id has an unexpected shape");
            var cells = Cell().Matches(row.Groups["body"].Value).Select(cell => cell.Groups["cell"].Value).ToArray();
            var description = cells.Length > 1 ? WebUtility.HtmlDecode(Tag().Replace(cells[1], " ")).Trim() : string.Empty;
            description = string.Join(' ', description.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var type = Icon().Match(row.Groups["body"].Value) is { Success: true } icon ? icon.Groups["type"].Value.ToLowerInvariant() : string.Empty;
            result.Add(new CodalAttachment(id, description, type is "xls" or "xlsx" or "excel"));
        }

        return result;
    }
}

/// <summary>
/// BUG-104: Codal's «تأیید کاربر» (user verification) page, served with HTTP 200 when it throttles a burst. Recognized by its
/// title only; its content is never read further or acted on.
/// </summary>
public static partial class CodalVerificationPage
{
    [GeneratedRegex(@"<title>\s*ت[أا]یی?د\s+کاربر\s*</title>", RegexOptions.IgnoreCase)]
    private static partial Regex Title();

    public static bool IsVerificationPage(string html) =>
        Title().IsMatch(html.Replace('ي', 'ی').Replace('ك', 'ک'));

    public static bool IsVerificationPage(byte[] body)
    {
        var head = Encoding.UTF8.GetString(body, 0, Math.Min(body.Length, 16 * 1024));
        return head.Contains("<html", StringComparison.OrdinalIgnoreCase) && IsVerificationPage(head);
    }
}

public static class CodalFileName
{
    /// <summary>
    /// Codal writes the UTF-8 file name into the header as Latin-1 («1405-08 Ù¾Ø±ØªÙÙÛ…»); read it back as UTF-8.
    /// </summary>
    public static string? FromContentDisposition(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        var match = Regex.Match(header, "filename\\*?=(?:UTF-8'')?\"?(?<name>[^\";]+)\"?", RegexOptions.IgnoreCase);
        if (!match.Success) return null;
        var name = match.Groups["name"].Value.Trim();
        if (name.All(ch => ch <= 0xFF) && name.Any(ch => ch >= 0x80))
        {
            try { name = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(name)); }
            catch (ArgumentException) { /* keep as is */ }
        }

        name = Path.GetFileName(name.Replace('\\', '/'));
        return name.Length is 0 or > 200 ? null : name;
    }
}

/// <summary>
/// BUG-133: a monthly activity letter is recognised by its title, «گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به ۱۴۰۵/۰۸/۳۰»,
/// with «(اصلاحیه)» on a correction. The report month is the month of the period end.
/// </summary>
public static class CodalMonthlyActivityTitle
{
    private static readonly System.Globalization.PersianCalendar Jalali = new();
    private static readonly Regex Pattern = new(
        @"^گزارش\s*فعالیت\s*ماهانه\s*دوره\s*1\s*ماهه\s*منتهی\s*به\s*(?<date>1[34]\d\d/\d{1,2}/\d{1,2})\s*(?<rest>.*)$",
        RegexOptions.CultureInvariant);

    public static bool TryParse(string? title, out JalaliReportMonth period, out bool isCorrection)
    {
        period = default;
        isCorrection = false;
        var text = FundSecurityName.Normalize(title).Trim();
        var match = Pattern.Match(text);
        if (!match.Success || !CodalJalali.TryFindDate(match.Groups["date"].Value, out var year, out var month, out _))
            return false;
        var rest = match.Groups["rest"].Value.Trim();
        isCorrection = rest.Contains("اصلاحیه", StringComparison.Ordinal);
        if (rest.Length > 0 && !isCorrection) return false;
        period = new JalaliReportMonth(year, month);
        return true;
    }

    /// <summary>A Codal publish key («1405/09/07 18:10:58», Tehran time, UTC+03:30 without daylight saving) as UTC.</summary>
    public static DateTimeOffset TehranToUtc(string publishKey)
    {
        int Part(int start, int length) => int.Parse(publishKey.AsSpan(start, length), System.Globalization.CultureInfo.InvariantCulture);
        var local = Jalali.ToDateTime(Part(0, 4), Part(5, 2), Part(8, 2), Part(11, 2), Part(14, 2), Part(17, 2), 0);
        return new DateTimeOffset(local, TimeSpan.FromMinutes(210)).ToUniversalTime();
    }
}
