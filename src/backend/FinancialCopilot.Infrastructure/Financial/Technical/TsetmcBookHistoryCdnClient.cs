using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Technical.BookProbe;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Technical;

/// <summary>Settings of the Feature 199 order-book history probe, section <c>TechnicalBookProbe</c>.</summary>
public sealed class TechnicalBookProbeOptions
{
    public const string SectionName = "TechnicalBookProbe";

    public string BaseUrl { get; init; } = "https://cdn.tsetmc.com/api/";

    /// <summary>A busy share's day is a few MB, so the limit is longer than for small CDN reads.</summary>
    public int RequestTimeoutSeconds { get; init; } = 30;

    public int MaxResponseBytes { get; init; } = 32 * 1024 * 1024;

    /// <summary>Retries after a timeout, a 5xx or a 429; other failures are final.</summary>
    public int MaxRetries { get; init; } = 1;

    public bool IsValid =>
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && BaseUrl.EndsWith('/') &&
        RequestTimeoutSeconds is >= 1 and <= 120 && MaxResponseBytes >= 64 * 1024 && MaxRetries is >= 0 and <= 3;
}

/// <summary>
/// The two public TSETMC CDN calls of the book probe (no credentials):
/// <c>BestLimits/{insCode}/{yyyyMMdd}</c> → <c>{"bestLimitsHistory":[…]}</c> and
/// <c>MarketData/GetStaticThreshold/{insCode}/{yyyyMMdd}</c> → <c>{"staticThreshold":[…]}</c>.
/// Responses are size-limited and validated; rows with missing fields are dropped rather than guessed.
/// </summary>
public sealed class TsetmcBookHistoryCdnClient(
    HttpClient httpClient,
    IOptions<TechnicalBookProbeOptions> options) : IBookHistorySource
{
    private readonly TechnicalBookProbeOptions _options = options.Value;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<BookDayFetch> GetBestLimitsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
    {
        var (text, bytes, elapsed, error) = await GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"BestLimits/{instrumentCode}/{date:yyyyMMdd}"), cancellationToken);
        if (text is null)
            return new BookDayFetch(null, bytes, elapsed, error);
        var rows = Parse<BookJsonRow>(text, "bestLimitsHistory", out var parseError);
        return rows is null
            ? new BookDayFetch(null, bytes, elapsed, parseError)
            : new BookDayFetch(
                rows.Where(row => row.RefId is > 0 && row.HEven is >= 0 && row.Number is >= 1 and <= 5)
                    .Select(row => new BookEventRow(
                        row.RefId!.Value, row.HEven!.Value, row.Number!.Value,
                        row.QTitMeDem ?? 0, row.ZOrdMeDem ?? 0, row.PMeDem ?? 0,
                        row.PMeOf ?? 0, row.ZOrdMeOf ?? 0, row.QTitMeOf ?? 0))
                    .ToArray(),
                bytes, elapsed, null);
    }

    public async Task<ThresholdFetch> GetStaticThresholdAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
    {
        var (text, bytes, elapsed, error) = await GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"MarketData/GetStaticThreshold/{instrumentCode}/{date:yyyyMMdd}"), cancellationToken);
        if (text is null)
            return new ThresholdFetch(null, bytes, elapsed, error);
        var rows = Parse<ThresholdJsonRow>(text, "staticThreshold", out var parseError);
        return rows is null
            ? new ThresholdFetch(null, bytes, elapsed, parseError)
            : new ThresholdFetch(
                rows.Where(row => row.DEven is > 0)
                    .Select(row => new ThresholdRow(row.DEven!.Value, row.HEven ?? 0, row.PsGelStaMax ?? 0, row.PsGelStaMin ?? 0))
                    .ToArray(),
                bytes, elapsed, null);
    }

    private async Task<(string? Text, long Bytes, long ElapsedMs, string? Error)> GetAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        string? error = null;
        long bytes = 0;
        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            if (attempt > 0)
                await Task.Delay(TimeSpan.FromMilliseconds(1000 * attempt + Random.Shared.Next(0, 500)), cancellationToken);
            var (text, read, failure, retryable) = await GetOnceAsync(relativeUrl, cancellationToken);
            bytes = read;
            if (text is not null)
                return (text, bytes, watch.ElapsedMilliseconds, null);
            error = attempt > 0 ? $"{failure} (after {attempt + 1} attempts)" : failure;
            if (!retryable)
                break;
        }

        return (null, bytes, watch.ElapsedMilliseconds, error);
    }

    private async Task<(string? Text, long Bytes, string? Error, bool Retryable)> GetOnceAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));
        try
        {
            using var response = await httpClient.GetAsync(relativeUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                return (null, 0, $"status {status}", status >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[65536];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > _options.MaxResponseBytes)
                    return (null, buffer.Length, $"answer larger than {_options.MaxResponseBytes} bytes", false);
                buffer.Write(chunk, 0, read);
            }

            return (System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length), buffer.Length, null, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, 0, $"no answer within {_options.RequestTimeoutSeconds} seconds", true);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return (null, 0, exception.GetType().Name + ": " + exception.Message, true);
        }
    }

    internal static IReadOnlyList<T>? Parse<T>(string text, string property, out string? error)
    {
        error = null;
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(property, out var list) ||
                list.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null))
            {
                error = $"unexpected answer: no «{property}» list ({Excerpt(text)})";
                return null;
            }

            return list.ValueKind == JsonValueKind.Null ? [] : list.Deserialize<T[]>(Json) ?? [];
        }
        catch (JsonException exception)
        {
            error = $"malformed JSON: {exception.Message} ({Excerpt(text)})";
            return null;
        }
    }

    private static string Excerpt(string text) => text.Length <= 200 ? text : text[..200] + "…";

    internal sealed record BookJsonRow(
        long? RefId, int? HEven, int? Number,
        long? QTitMeDem, int? ZOrdMeDem, decimal? PMeDem,
        decimal? PMeOf, int? ZOrdMeOf, long? QTitMeOf);

    internal sealed record ThresholdJsonRow(int? DEven, int? HEven, decimal? PsGelStaMax, decimal? PsGelStaMin);
}
