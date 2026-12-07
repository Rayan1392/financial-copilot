using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Feature 191: the Telegram picture of a statement answer is the web «دانلود تصویر» picture. The web's own
/// drawing code (bundled by `npm run build:telegram-image`) runs in the API container's headless Chromium on a
/// local page with the typed result as JSON, and writes the PNG as a data URL into the page (read by --dump-dom).
/// </summary>
public sealed class TelegramFinancialStatementImageRenderer(IOptions<TelegramStatementImageOptions> options)
    : ITelegramFinancialStatementImageRenderer
{
    internal const string RenderVersion = "statement-image-v1";
    internal const string BundleFileName = "statement-images.js";
    internal const string FontFileName = "dastkhat-main.woff2";
    private const string Purpose = "Statement image";
    private const string ResultOk = "ok:data:image/png;base64,";

    // Telegram Bot API photo limits: 10 MB, width + height at most 10000, aspect ratio at most 20.
    internal const int MaximumPhotoBytes = 10 * 1024 * 1024;
    internal const int MaximumPhotoDimensionSum = 10000;
    internal const int MaximumPhotoAspectRatio = 20;
    // The gateway's cap for a PNG file (Telegram allows 50 MB for bots).
    internal const int MaximumDocumentBytes = 20 * 1024 * 1024;

    // The API's own response JSON: what the web receives and draws from.
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly TelegramStatementImageOptions settings = options.Value;
    private Assets? assets;

    public TelegramAssistantMediaAttachment Render(FinancialStatementTableResult result, FinancialStatementImageKind kind)
    {
        ArgumentNullException.ThrowIfNull(result);
        var (request, symbol) = BuildRequest(result, kind);
        var bytes = RenderPng(request);
        return ToAttachment(bytes, kind, symbol, settings.DocumentDeliveryEnabled);
    }

    internal (object Request, string Symbol) BuildRequest(FinancialStatementTableResult result, FinancialStatementImageKind kind) =>
        kind switch
        {
            FinancialStatementImageKind.Quarterly when result.QuarterlyResult is { } quarterly =>
                (new { kind = "quarterly", result = quarterly, showChart = settings.QuarterlyShowChart }, quarterly.CompanySymbol),
            FinancialStatementImageKind.BalanceSheet when result.BalanceSheetReport is { } balanceSheet =>
                (new { kind = "balanceSheet", result = balanceSheet }, balanceSheet.Company.Symbol),
            FinancialStatementImageKind.CashFlow when result.CashFlowReport is { } cashFlow =>
                (new { kind = "cashFlow", result = cashFlow }, cashFlow.Company.Symbol ?? "report"),
            _ => throw new InvalidOperationException($"The statement result has no {kind} report to draw.")
        };

    private byte[] RenderPng(object request)
    {
        var loaded = LoadAssets();
        return HeadlessChromiumRunner.WithSlot(Purpose, directory =>
        {
            var page = Path.Combine(directory.FullName, "statement.html");
            File.WriteAllText(page, BuildHtml(loaded, JsonSerializer.Serialize(request, WebJson)), Encoding.UTF8);
            var run = HeadlessChromiumRunner.Run(directory, Purpose, new Uri(page), [
                // The web download draws at 2x; a fixed ratio makes the picture independent of the host.
                "--force-device-scale-factor=2", "--virtual-time-budget=10000", "--dump-dom"]);
            if (run.ExitCode != 0)
                throw new InvalidOperationException($"Statement image browser failed (exit={run.ExitCode}, stderr={Trim(run.StandardError)}).");
            return ReadResult(run.StandardOutput);
        });
    }

    /// <summary>Reads the PNG the page wrote into <c>#result</c>; the page's own error code otherwise.</summary>
    internal static byte[] ReadResult(string dom)
    {
        const string open = "<pre id=\"result\">";
        var start = dom.IndexOf(open, StringComparison.Ordinal);
        var end = start < 0 ? -1 : dom.IndexOf("</pre>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new InvalidOperationException("Statement image page returned no result element.");
        var text = WebUtility.HtmlDecode(dom[(start + open.Length)..end]);
        if (!text.StartsWith(ResultOk, StringComparison.Ordinal))
            throw new InvalidOperationException(text.Length == 0
                ? "Statement image page did not finish drawing."
                : $"Statement image page failed: {Trim(text)}");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(text[ResultOk.Length..]); }
        catch (FormatException) { throw new InvalidOperationException("Statement image page returned invalid base64."); }
        if (!HeadlessChromiumRunner.IsPng(bytes) || bytes.Length < 24)
            throw new InvalidOperationException("Statement image page returned invalid image data.");
        return bytes;
    }

    /// <summary>A photo when Telegram accepts it as one; otherwise a PNG file, or an error when files are off.</summary>
    internal static TelegramAssistantMediaAttachment ToAttachment(
        byte[] bytes, FinancialStatementImageKind kind, string symbol, bool documentDeliveryEnabled)
    {
        var width = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException("Statement image has no size.");
        var fitsPhoto = bytes.Length <= MaximumPhotoBytes &&
                        (long)width + height <= MaximumPhotoDimensionSum &&
                        Math.Max(width, height) <= (long)Math.Min(width, height) * MaximumPhotoAspectRatio;
        if (!fitsPhoto && !documentDeliveryEnabled)
            throw new InvalidOperationException($"Statement image {width}x{height} ({bytes.Length} bytes) is too large for a photo and file delivery is off.");
        if (!fitsPhoto && bytes.Length > MaximumDocumentBytes)
            throw new InvalidOperationException($"Statement image of {bytes.Length} bytes is too large to send.");
        var kindName = kind switch
        {
            FinancialStatementImageKind.Quarterly => "quarterly",
            FinancialStatementImageKind.BalanceSheet => "balance-sheet",
            _ => "cash-flow"
        };
        return new TelegramAssistantMediaAttachment(
            fitsPhoto ? "photo" : "document",
            "image/png",
            $"{SafeFileName(symbol)}-{kindName}.png",
            Convert.ToBase64String(bytes),
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            $"{RenderVersion}-{kindName}");
    }

    internal static string BuildHtml(Assets loaded, string requestJson) =>
        "<!doctype html><html lang=\"fa\" dir=\"rtl\"><head><meta charset=\"utf-8\">" +
        // No network: script, style and font are inline; the result is read from the DOM.
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'; " +
        "style-src 'unsafe-inline'; font-src data:; img-src data: blob:\">" +
        "<style>@font-face{font-family:\"Dastkhat\";src:url(data:font/woff2;base64," + loaded.FontBase64 +
        ") format(\"woff2\");font-weight:100 900;font-style:normal;}</style></head><body><pre id=\"result\"></pre>" +
        // System.Text.Json escapes '<' and '>', so the data cannot close the script element.
        "<script>window.sapioStatementImageRequest=" + requestJson + ";</script>" +
        "<script>" + loaded.Script + "</script></body></html>";

    internal sealed record Assets(string Script, string FontBase64);

    private Assets LoadAssets()
    {
        if (assets is { } cached) return cached;
        var directory = Path.IsPathRooted(settings.BundleDirectory)
            ? settings.BundleDirectory
            : Path.Combine(AppContext.BaseDirectory, settings.BundleDirectory);
        var scriptPath = Path.Combine(directory, BundleFileName);
        var fontPath = Path.Combine(directory, FontFileName);
        if (!File.Exists(scriptPath) || !File.Exists(fontPath))
            throw new FileNotFoundException($"Statement image bundle is missing in {directory} (run `npm run build:telegram-image`).");
        var script = File.ReadAllText(scriptPath, Encoding.UTF8);
        if (script.Contains("</script", StringComparison.OrdinalIgnoreCase))
            script = script.Replace("</script", "<\\/script", StringComparison.OrdinalIgnoreCase);
        return assets = new Assets(script, Convert.ToBase64String(File.ReadAllBytes(fontPath)));
    }

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(value.Where(character => !invalid.Contains(character) && !char.IsWhiteSpace(character)).ToArray());
        return safe.Length == 0 ? "report" : safe;
    }

    private static string Trim(string value)
    {
        value = value.Trim();
        return value.Length <= 300 ? value : value[..300];
    }
}
