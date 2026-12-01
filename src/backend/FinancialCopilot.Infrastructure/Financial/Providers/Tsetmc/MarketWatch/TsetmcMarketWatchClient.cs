using System.Globalization;
using System.Text;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Providers.Tsetmc.MarketWatch;

/// <summary>
/// Feature 177: the three calls of the public TSETMC market watch. Each returns the answer's text; the parser
/// decides whether it can be trusted. A call that fails throws <see cref="MarketWatchCallException"/>.
/// </summary>
public interface ITsetmcMarketWatchClient
{
    /// <summary>MarketWatchInit: every instrument and every order-book level.</summary>
    Task<string> GetFullAsync(CancellationToken cancellationToken);

    /// <summary>MarketWatchPlus: what changed since the cursor (already rounded by the caller).</summary>
    Task<string> GetChangesAsync(int h, long r, CancellationToken cancellationToken);

    /// <summary>MarketWatchPlus for one instrument; its answer carries the trading date.</summary>
    Task<string> GetInstrumentAsync(long insCode, CancellationToken cancellationToken);
}

/// <summary>A market watch call that did not produce an answer: timeout, transport, status or size.</summary>
public sealed class MarketWatchCallException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// No retry here: the next poll is the retry. Every call has its own time limit and a size limit, because the
/// endpoint is public and its answer is not under contract.
/// </summary>
public sealed class TsetmcMarketWatchClient(HttpClient httpClient, IOptions<TsetmcMarketWatchOptions> options)
    : ITsetmcMarketWatchClient
{
    private readonly TsetmcMarketWatchOptions _options = options.Value;

    public Task<string> GetFullAsync(CancellationToken cancellationToken) =>
        GetAsync("MarketWatchInit.aspx?h=0&r=0", _options.FullReadTimeoutSeconds, cancellationToken);

    public Task<string> GetChangesAsync(int h, long r, CancellationToken cancellationToken) =>
        GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"MarketWatchPlus.aspx?h={h}&r={r}"),
            _options.DeltaReadTimeoutSeconds, cancellationToken);

    public Task<string> GetInstrumentAsync(long insCode, CancellationToken cancellationToken) =>
        GetAsync(
            string.Create(CultureInfo.InvariantCulture, $"MarketWatchPlus.aspx?i={insCode}"),
            _options.DeltaReadTimeoutSeconds, cancellationToken);

    private async Task<string> GetAsync(string relativeUrl, int timeoutSeconds, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try
        {
            using var response = await httpClient.GetAsync(relativeUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
                throw new MarketWatchCallException($"status {(int)response.StatusCode}");

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > _options.MaxResponseBytes)
                    throw new MarketWatchCallException($"answer larger than {_options.MaxResponseBytes} bytes");
                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MarketWatchCallException($"no answer within {timeoutSeconds} seconds");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            throw new MarketWatchCallException(exception.GetType().Name + ": " + exception.Message, exception);
        }
    }
}
