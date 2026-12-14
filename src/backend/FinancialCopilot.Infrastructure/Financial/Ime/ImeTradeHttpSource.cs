using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.FinancialData.Ime;
using FinancialCopilot.Domain.Financial.Ime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Financial.Ime;

/// <summary>
/// IME statistics client (Feature 205 FR-1). Physical trades («آمار معاملات فیزیکی»): one POST per range, Shamsi
/// dates in the body, response <c>{"d":"&lt;JSON array as a string&gt;"}</c> parsed in two stages. Export trades
/// («آمار معاملات صادراتی»): one GET per range, Shamsi dates in the query, response <c>{"total":n,"rows":[…]}</c>; a
/// response whose row count differs from <c>total</c> (a paged answer) is refused. Each attempt has its own time limit and a size
/// limit; a timeout, a network error, a 5xx or a 429 is retried with a growing, jittered pause; anything else fails at
/// once. Never throws for provider failures.
/// </summary>
public sealed class ImeTradeHttpSource(HttpClient httpClient, IOptions<ImeTradesOptions> options, ILogger<ImeTradeHttpSource> logger)
    : IImeTradeSource
{
    private static readonly JsonSerializerOptions RowJson = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private readonly ImeTradesOptions _options = options.Value;

    public async Task<ImeFetchResult> FetchAsync(ImeMarket market, ImeDateRange range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(range);
        var stopwatch = Stopwatch.StartNew();
        string? error = null;
        int? status = null;
        var attempts = 0;

        for (var attempt = 1; attempt <= _options.MaxRetries + 1; attempt++)
        {
            attempts = attempt;
            if (attempt > 1)
            {
                var pause = TimeSpan.FromMilliseconds(_options.RetryDelayMilliseconds * Math.Pow(2, attempt - 2) +
                                                      Random.Shared.Next(0, Math.Max(1, _options.RetryDelayMilliseconds / 2)));
                await Task.Delay(pause, cancellationToken);
            }

            var once = await SendOnceAsync(() => BuildRequest(market, range), cancellationToken);
            status = once.Status;
            if (once.Raw is not null)
            {
                var (rows, parseError) = market == ImeMarket.Export ? ParseExport(once.Raw) : Parse(once.Raw);
                stopwatch.Stop();
                return rows is null
                    ? new ImeFetchResult(false, attempts, status, stopwatch.Elapsed, Gzip(once.Raw), null, parseError)
                    : new ImeFetchResult(true, attempts, status, stopwatch.Elapsed, Gzip(once.Raw), rows, null);
            }

            error = once.Error;
            logger.LogWarning("IME {Market} trades {From}..{To} attempt {Attempt} failed: {Error}", market, range.From, range.To, attempt, error);
            if (!once.Retryable) break;
        }

        stopwatch.Stop();
        return new ImeFetchResult(false, attempts, status, stopwatch.Elapsed, null, null, error);
    }

    private HttpRequestMessage BuildRequest(ImeMarket market, ImeDateRange range) => market == ImeMarket.Export
        ? new HttpRequestMessage(HttpMethod.Get, BuildExportPath(_options.ExportPath, range))
        : new HttpRequestMessage(HttpMethod.Post, _options.TradesPath)
        {
            Content = new StringContent(BuildBody(range), Encoding.UTF8, "application/json")
        };

    /// <summary>The query the IME export page itself sends (all groups, all producers, Persian).</summary>
    internal static string BuildExportPath(string exportPath, ImeDateRange range) =>
        $"{exportPath}?f={ImeShamsiDate.Format(range.From)}&t={ImeShamsiDate.Format(range.To)}&m=0&c=0&s=0&p=0&lang=8";

    /// <summary>Parses the export answer <c>{"total":n,"rows":[…]}</c>. Returns the rows, or null with the reason.</summary>
    internal static (IReadOnlyList<ImeTradeObservation>? Rows, string? Error) ParseExport(byte[] raw)
    {
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("rows", out var array) || array.ValueKind != JsonValueKind.Array)
                return (null, "The export response has no 'rows' array.");

            var rows = new List<ImeTradeObservation>(array.GetArrayLength());
            foreach (var element in array.EnumerateArray())
            {
                var row = element.Deserialize<ExportSourceRow>(RowJson);
                if (row is not null) rows.Add(row.ToObservation());
            }

            if (root.TryGetProperty("total", out var total) && total.TryGetInt32(out var count) && count != rows.Count)
                return (null, $"The export response holds {rows.Count} of {count} rows (paged answer).");
            return (rows, null);
        }
        catch (JsonException exception)
        {
            return (null, $"The export response is not valid JSON: {exception.Message}");
        }
    }

    /// <summary>The body the IME page itself sends; dates are Shamsi despite the parameter names.</summary>
    internal static string BuildBody(ImeDateRange range) =>
        $"{{Language:8,fari:false,GregorianFromDate:'{ImeShamsiDate.Format(range.From)}',GregorianToDate:'{ImeShamsiDate.Format(range.To)}',MainCat:0,Cat:0,SubCat:0,Producer:0}}";

    /// <summary>Two-stage parse of the ASMX envelope. Returns the rows, or null with the reason.</summary>
    internal static (IReadOnlyList<ImeTradeObservation>? Rows, string? Error) Parse(byte[] raw)
    {
        try
        {
            using var envelope = JsonDocument.Parse(raw);
            if (envelope.RootElement.ValueKind != JsonValueKind.Object ||
                !envelope.RootElement.TryGetProperty("d", out var d))
                return (null, "The response has no 'd' member.");

            JsonDocument? inner = null;
            try
            {
                var array = d.ValueKind switch
                {
                    JsonValueKind.String => (inner = JsonDocument.Parse(d.GetString() ?? "null")).RootElement,
                    JsonValueKind.Array => d,
                    _ => default
                };
                if (array.ValueKind != JsonValueKind.Array)
                    return (null, $"'d' is {d.ValueKind}, not a JSON array.");

                var rows = new List<ImeTradeObservation>(array.GetArrayLength());
                foreach (var element in array.EnumerateArray())
                {
                    var row = element.Deserialize<SourceRow>(RowJson);
                    if (row is not null) rows.Add(row.ToObservation());
                }

                return (rows, null);
            }
            finally
            {
                inner?.Dispose();
            }
        }
        catch (JsonException exception)
        {
            return (null, $"The response is not valid JSON: {exception.Message}");
        }
    }

    private async Task<(byte[]? Raw, int? Status, string? Error, bool Retryable)> SendOnceAsync(
        Func<HttpRequestMessage> requestFactory, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.RequestTimeoutSeconds));
        try
        {
            using var request = requestFactory();
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                var retryable = status >= 500 || response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.RequestTimeout;
                return (null, status, $"HTTP {status}", retryable);
            }

            if (response.Content.Headers.ContentLength is { } length && length > _options.MaxResponseBytes)
                return (null, status, $"Response of {length} bytes is over the {_options.MaxResponseBytes}-byte limit.", false);

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, timeout.Token)) > 0)
            {
                if (buffer.Length + read > _options.MaxResponseBytes)
                    return (null, status, $"Response is over the {_options.MaxResponseBytes}-byte limit.", false);
                buffer.Write(chunk, 0, read);
            }

            return (buffer.ToArray(), status, null, false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, null, $"No answer within {_options.RequestTimeoutSeconds} s.", true);
        }
        catch (HttpRequestException exception)
        {
            return (null, exception.StatusCode is { } code ? (int)code : null, exception.Message, true);
        }
    }

    private static byte[] Gzip(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            gzip.Write(raw);
        return output.ToArray();
    }

    /// <summary>The source row with its exact field names (camel- and lower-case ones included).</summary>
    private sealed class SourceRow
    {
        public string? GoodsName { get; init; }
        public string? Symbol { get; init; }
        public string? ProducerName { get; init; }
        public string? ContractType { get; init; }
        public decimal? MinPrice { get; init; }
        public decimal? Price { get; init; }
        public decimal? MaxPrice { get; init; }
        [JsonPropertyName("arze")] public decimal? Arze { get; init; }
        public decimal? ArzeBasePrice { get; init; }
        [JsonPropertyName("arzeMinPrice")] public decimal? ArzeMinPrice { get; init; }
        [JsonPropertyName("taghaza")] public decimal? Taghaza { get; init; }
        [JsonPropertyName("taghazavoroudi")] public decimal? TaghazaVoroudi { get; init; }
        [JsonPropertyName("taghazaMaxPrice")] public decimal? TaghazaMaxPrice { get; init; }
        public decimal? Quantity { get; init; }
        public decimal? TotalPrice { get; init; }
        [JsonPropertyName("date")] public string? Date { get; init; }
        public string? DeliveryDate { get; init; }
        public string? Warehouse { get; init; }
        public string? ArzehKonandeh { get; init; }
        public string? SettlementDate { get; init; }
        public string? Category { get; init; }
        [JsonPropertyName("xTalarReportPK")] public long? XTalarReportPk { get; init; }
        [JsonPropertyName("bArzehRadifTarSarresid")] public string? BArzehRadifTarSarresid { get; init; }
        [JsonPropertyName("cBrokerSpcName")] public string? CBrokerSpcName { get; init; }
        public string? ModeDescription { get; init; }
        public string? MethodDescription { get; init; }
        public decimal? MinPrice1 { get; init; }
        public decimal? Price1 { get; init; }
        public string? Currency { get; init; }
        public string? Unit { get; init; }
        [JsonPropertyName("arzehPk")] public string? ArzehPk { get; init; }
        public string? Talar { get; init; }
        public string? PacketName { get; init; }
        public string? Tasvieh { get; init; }

        public ImeTradeObservation ToObservation() => new()
        {
            GoodsName = GoodsName, Symbol = Symbol, ProducerName = ProducerName, ContractType = ContractType, MinPrice = MinPrice,
            Price = Price, MaxPrice = MaxPrice, Arze = Arze, ArzeBasePrice = ArzeBasePrice, ArzeMinPrice = ArzeMinPrice,
            Taghaza = Taghaza, TaghazaVoroudi = TaghazaVoroudi, TaghazaMaxPrice = TaghazaMaxPrice, Quantity = Quantity,
            TotalPrice = TotalPrice, Date = Date, DeliveryDate = DeliveryDate, Warehouse = Warehouse, ArzehKonandeh = ArzehKonandeh,
            SettlementDate = SettlementDate, Category = Category, XTalarReportPk = XTalarReportPk,
            BArzehRadifTarSarresid = BArzehRadifTarSarresid, CBrokerSpcName = CBrokerSpcName, ModeDescription = ModeDescription,
            MethodDescription = MethodDescription, MinPrice1 = MinPrice1, Price1 = Price1, Currency = Currency, Unit = Unit,
            ArzehPk = ArzehPk, Talar = Talar, PacketName = PacketName, Tasvieh = Tasvieh
        };
    }

    /// <summary>An export statistics row with its exact field names; fields not stored are not read.</summary>
    private sealed class ExportSourceRow
    {
        [JsonPropertyName("ID")] public long? Id { get; init; }
        public string? GoodsName { get; init; }
        public string? Symbol { get; init; }
        public string? ProducerName { get; init; }
        public string? ContractType { get; init; }
        public decimal? MinPrice { get; init; }
        public decimal? Price { get; init; }
        public decimal? MaxPrice { get; init; }
        [JsonPropertyName("arze")] public decimal? Arze { get; init; }
        public decimal? ArzeBasePrice { get; init; }
        [JsonPropertyName("arzeMinPrice")] public decimal? ArzeMinPrice { get; init; }
        [JsonPropertyName("taghaza")] public decimal? Taghaza { get; init; }
        public decimal? TaghazaVoroudi { get; init; }
        [JsonPropertyName("taghazaMaxPrice")] public decimal? TaghazaMaxPrice { get; init; }
        public decimal? Quantity { get; init; }
        public decimal? TotalPrice { get; init; }
        [JsonPropertyName("date")] public string? Date { get; init; }
        public string? DeliveryDate { get; init; }
        public string? Warehouse { get; init; }
        public string? ArzehKonandeh { get; init; }
        [JsonPropertyName("bArzehRadifTarSarresid")] public string? BArzehRadifTarSarresid { get; init; }
        [JsonPropertyName("cBrokerSpcName")] public string? CBrokerSpcName { get; init; }
        public string? ModeDescription { get; init; }
        public string? MethodDescription { get; init; }
        public decimal? NerkhArz { get; init; }
        public string? Currency { get; init; }
        public string? Unit { get; init; }
        [JsonPropertyName("arzehPk")] public string? ArzehPk { get; init; }
        public string? Talar { get; init; }

        public ImeTradeObservation ToObservation() => new()
        {
            GoodsName = GoodsName, Symbol = Symbol, ProducerName = ProducerName, ContractType = ContractType, MinPrice = MinPrice,
            Price = Price, MaxPrice = MaxPrice, Arze = Arze, ArzeBasePrice = ArzeBasePrice, ArzeMinPrice = ArzeMinPrice,
            Taghaza = Taghaza, TaghazaVoroudi = TaghazaVoroudi, TaghazaMaxPrice = TaghazaMaxPrice, Quantity = Quantity,
            TotalPrice = TotalPrice, Date = Date, DeliveryDate = DeliveryDate, Warehouse = Warehouse, ArzehKonandeh = ArzehKonandeh,
            BArzehRadifTarSarresid = BArzehRadifTarSarresid, CBrokerSpcName = CBrokerSpcName, ModeDescription = ModeDescription,
            MethodDescription = MethodDescription, Currency = Currency, Unit = Unit, ArzehPk = ArzehPk, Talar = Talar,
            SourceId = Id, ExchangeRate = NerkhArz
        };
    }
}
