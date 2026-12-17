using System.Net;
using FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;
using FinancialCopilot.Infrastructure.Financial.FundPortfolio.Codal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Codal;

/// <summary>
/// Feature 216: the single HTTP channel to Codal (anticorruption layer, transport part), shared by the fund portfolio
/// fetch, the monthly-report catch-up and the dividend letters. Extracted unchanged from the fund portfolio client:
/// every request waits for its turn at the shared <see cref="CodalRequestGate"/>, has its own timeout and is retried
/// only after a timeout or a 5xx; 403, 429 and «IsAttacker» stop the caller (<see cref="CodalSourceFailure.Blocked"/>).
/// BUG-104: Codal's «تأیید کاربر» page (HTTP 200) is waited out a bounded number of times, then it is a block. It is
/// never solved. URLs and limits come from the existing <c>CodalFundPortfolio</c> section (no configuration change).
/// </summary>
public sealed class CodalGateway(
    HttpClient http,
    CodalRequestGate gate,
    IOptions<CodalFundPortfolioOptions> options,
    TimeProvider clock,
    ILogger<CodalGateway> logger)
{
    private CodalFundPortfolioOptions Settings => options.Value;

    public Uri SearchUrl(string relative) => new(new Uri(Settings.SearchBaseUrl), relative);

    public Uri SiteUrl(string relative)
    {
        var url = new Uri(new Uri(Settings.SiteBaseUrl), relative.TrimStart('/'));
        if (!IsCodalHost(url)) throw new CodalSourceException(CodalSourceFailure.UnexpectedResponse, $"address outside codal.ir: {url.Host}");
        return url;
    }

    /// <summary>An absolute codal.ir address for a relative one from a Codal answer; null when blank or malformed.</summary>
    public string? Absolute(string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null;
        return Uri.TryCreate(new Uri(Settings.SiteBaseUrl), relative.TrimStart('/'), out var uri) ? uri.ToString() : null;
    }

    public async Task<byte[]> GetAsync(Uri url, string accept, CodalRequestPriority priority, CancellationToken cancellationToken) =>
        (await GetWithHeadersAsync(url, accept, Settings.MaxResponseBytes, priority, cancellationToken)).Body;

    /// <summary>
    /// BUG-104: Codal's «تأیید کاربر» page clears after a pause. When <paramref name="request"/> reports
    /// <see cref="CodalSourceFailure.Throttled"/>, wait <see cref="CodalFundPortfolioOptions.ThrottleCooldownSeconds"/>
    /// (jittered, doubling) and ask again, at most <see cref="CodalFundPortfolioOptions.MaxThrottleRetries"/> times; then it is a block.
    /// </summary>
    public async Task<T> WithThrottleCooldownAsync<T>(Uri url, Func<Task<T>> request, CancellationToken cancellationToken)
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

    public async Task<(byte[] Body, string? ContentType, string? Disposition)> GetWithHeadersAsync(
        Uri url, string accept, long maxBytes, CodalRequestPriority priority, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            await gate.WaitTurnAsync(priority, TimeSpan.FromMilliseconds(Settings.DelayBetweenRequestsMilliseconds), cancellationToken);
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

    public static bool IsCodalHost(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps && (uri.Host.Equals("codal.ir", StringComparison.OrdinalIgnoreCase) ||
                                             uri.Host.EndsWith(".codal.ir", StringComparison.OrdinalIgnoreCase));

    private static bool IsTransient(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        CodalSourceException => false,
        HttpRequestException => true,
        OperationCanceledException => !cancellationToken.IsCancellationRequested,
        IOException => true,
        _ => false
    };
}
