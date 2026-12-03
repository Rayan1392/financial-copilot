using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Shareholders;
using FinancialCopilot.Domain.Financial.Shareholders;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.Shareholders;

/// <summary>
/// Feature 181: the two shareholder calls of the public TSETMC CDN API.
/// <list type="bullet">
/// <item><c>Shareholder/GetInstrumentShareHolderLast/{insCode}</c> → <c>{"shareHolder":[…]}</c>, the newest list, no date
/// (<c>dEven</c> is 0).</item>
/// <item><c>Shareholder/{insCode}/{yyyyMMdd}</c> → <c>{"shareShareholder":[…]}</c>, the lists of the session on or before the
/// date and of the next session, each with its <c>dEven</c>.</item>
/// </list>
/// Each call has its own time limit and a size limit; a timeout, a 5xx or a 429 is retried with a growing, jittered pause,
/// anything else (403, 404, malformed JSON) is final. <c>shareHolderShareID</c> is a row id, not a holder id, and is not used.
/// </summary>
public sealed class TsetmcShareholderCdnClient(
    HttpClient httpClient,
    IOptions<TsetmcShareholdersOptions> options,
    TimeProvider timeProvider) : IMajorShareholdersSource, IShareholderDatedListSource
{
    private readonly TsetmcShareholdersOptions _options = options.Value;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<ShareholderSourceResult> GetLatestAsync(long instrumentCode, CancellationToken cancellationToken)
    {
        var (text, error) = await GetWithRetriesAsync(
            string.Create(CultureInfo.InvariantCulture, $"Shareholder/GetInstrumentShareHolderLast/{instrumentCode}"),
            cancellationToken);
        if (text is null) return ShareholderSourceResult.Failed(error!);

        var rows = Parse(text, "shareHolder", out var parseError);
        return rows is null
            ? ShareholderSourceResult.Failed(parseError!)
            : ShareholderSourceResult.Ok(rows.Select(row => new ShareholderSourceRow(row.ShareHolderName, row.NumberOfShares, row.PerOfShares)).ToArray());
    }

    public async Task<ShareholderDatesResult> GetListDatesAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
    {
        var answer = await GetDatedListsAsync(instrumentCode, date, cancellationToken);
        return answer.Lists is null
            ? ShareholderDatesResult.Failed(answer.Error!)
            : ShareholderDatesResult.Ok(answer.Lists.Select(list => list.ProviderDate).ToArray());
    }

    /// <summary>Change «history-backfill»: the lists of the dated answer with their own dates, oldest first. Rows without a readable date are left out.</summary>
    public async Task<ShareholderDatedListsResult> GetDatedListsAsync(long instrumentCode, DateOnly date, CancellationToken cancellationToken)
    {
        var (text, error) = await GetWithRetriesAsync(
            string.Create(CultureInfo.InvariantCulture, $"Shareholder/{instrumentCode}/{date:yyyyMMdd}"),
            cancellationToken);
        if (text is null) return ShareholderDatedListsResult.Failed(error!);

        var rows = Parse(text, "shareShareholder", out var parseError);
        if (rows is null) return ShareholderDatedListsResult.Failed(parseError!);
        var lists = rows
            .Select(row => (Row: row, Day: DateOnly.TryParseExact(row.DEven.ToString(CultureInfo.InvariantCulture), "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : (DateOnly?)null))
            .Where(item => item.Day is not null)
            .GroupBy(item => item.Day!.Value)
            .OrderBy(group => group.Key)
            .Select(group => new DatedShareholderRows(
                group.Key,
                group.Select(item => new ShareholderSourceRow(item.Row.ShareHolderName, item.Row.NumberOfShares, item.Row.PerOfShares)).ToArray()))
            .ToArray();
        return ShareholderDatedListsResult.Ok(lists);
    }

    private async Task<(string? Text, string? Error)> GetWithRetriesAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        string? error = null;
        for (var attempt = 0; attempt <= _options.MaxRetries; attempt++)
        {
            if (attempt > 0)
            {
                var pause = TimeSpan.FromMilliseconds(_options.RetryDelayMilliseconds * Math.Pow(2, attempt - 1) +
                                                      Random.Shared.Next(0, Math.Max(1, _options.RetryDelayMilliseconds / 2)));
                await Task.Delay(pause, timeProvider, cancellationToken);
            }

            var (text, failure, retryable) = await GetOnceAsync(relativeUrl, cancellationToken);
            if (text is not null) return (text, null);
            error = attempt > 0 ? $"{failure} (after {attempt + 1} attempts)" : failure;
            if (!retryable) break;
        }

        return (null, error);
    }

    private async Task<(string? Text, string? Error, bool Retryable)> GetOnceAsync(string relativeUrl, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));
        try
        {
            using var response = await httpClient.GetAsync(relativeUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                var status = (int)response.StatusCode;
                return (null, $"status {status}", status >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16384];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > _options.MaxResponseBytes)
                    return (null, $"answer larger than {_options.MaxResponseBytes} bytes", false);
                buffer.Write(chunk, 0, read);
            }

            return (System.Text.Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length), null, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, $"no answer within {_options.RequestTimeoutSeconds} seconds", true);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return (null, exception.GetType().Name + ": " + exception.Message, true);
        }
    }

    private static IReadOnlyList<ShareholderJsonRow>? Parse(string text, string property, out string? error)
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

            return list.ValueKind == JsonValueKind.Null ? [] : list.Deserialize<ShareholderJsonRow[]>(Json) ?? [];
        }
        catch (JsonException exception)
        {
            error = $"malformed JSON: {exception.Message} ({Excerpt(text)})";
            return null;
        }
    }

    private static string Excerpt(string text) => text.Length <= 200 ? text : text[..200] + "…";

    private sealed record ShareholderJsonRow(
        string? ShareHolderName,
        int DEven,
        decimal NumberOfShares,
        decimal PerOfShares);
}
