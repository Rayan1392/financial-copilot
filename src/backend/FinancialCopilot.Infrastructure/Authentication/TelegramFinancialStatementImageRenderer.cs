using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.FinancialData.Ingestion;
using FinancialCopilot.Application.FinancialData.ValuationGauges;
using FinancialCopilot.Application.Telegram;
using Microsoft.Extensions.Options;

namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>
/// Feature 191: the Telegram picture of a statement answer is the web «دانلود تصویر» picture. The web's own
/// drawing code (bundled by `npm run build:telegram-image`) runs in the API container's headless Chromium on a
/// local page with the typed result as JSON, and writes the PNG as a data URL into the page (read by --dump-dom).
/// Change «valuation-gauge-images»: a gauge answer goes the same way, as the web share picture the React components
/// draw (a second bundle with the app's stylesheet; captured in the page with the web's capture function).
/// </summary>
public sealed class TelegramFinancialStatementImageRenderer(IOptions<TelegramStatementImageOptions> options)
    : ITelegramFinancialStatementImageRenderer, ITelegramAnswerPictureRenderer
{
    internal const string RenderVersion = "statement-image-v1";
    internal const string AnswerPictureRenderVersion = "answer-picture-v1";
    internal const string BundleFileName = "statement-images.js";
    internal const string FontFileName = "dastkhat-main.woff2";
    internal const string AnswerPictureScriptFileName = "answer-pictures.js";
    internal const string AnswerPictureStyleFileName = "answer-pictures.css";
    internal const string FaNumFontFileName = "dastkhat-fanum-variable.woff2";
    private const string Purpose = "Statement image";
    private const string AnswerPicturePurpose = "Answer picture";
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
    private AnswerPictureAssets? answerPictureAssets;

    public TelegramAssistantMediaAttachment Render(FinancialStatementTableResult result, FinancialStatementImageKind kind)
    {
        ArgumentNullException.ThrowIfNull(result);
        var (request, symbol) = BuildRequest(result, kind);
        var bytes = RenderPng(request);
        return ToAttachment(bytes, kind, symbol, settings.DocumentDeliveryEnabled);
    }

    public TelegramAssistantMediaAttachment Render(AnswerPicture picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (picture.Card is ValuationGaugeCardsResult { } gauges && !gauges.HasDisplayableData())
            throw new InvalidOperationException("The gauge answer has no displayable card to draw.");
        var html = BuildAnswerPictureHtml(LoadAnswerPictureAssets(), JsonSerializer.Serialize(BuildAnswerPictureRequest(picture), WebJson));
        var bytes = HeadlessChromiumRunner.WithSlot(AnswerPicturePurpose, directory =>
        {
            var page = Path.Combine(directory.FullName, "answer.html");
            File.WriteAllText(page, html, Encoding.UTF8);
            // Real time over DevTools: the capture is asynchronous, so a virtual-time dump could come too early. No
            // forced device scale: the capture draws at 2x itself, and a forced factor changed text wrapping in the clone.
            var outcome = HeadlessChromiumRunner.Evaluate(directory, AnswerPicturePurpose, new Uri(page),
                ["--window-size=1280,720"], "window.sapioAnswerPictureDone");
            return ReadOutcome(outcome);
        });
        return ToAttachment(bytes, FileKind(picture.Kind), picture.Name, settings.DocumentDeliveryEnabled, AnswerPictureRenderVersion);
    }

    /// <summary>The page's request: the gauges as <c>data</c>, any other card as <c>card</c>, as the API sends it to the web.</summary>
    internal static object BuildAnswerPictureRequest(AnswerPicture picture) => picture.Kind == AnswerPictureKind.ValuationGauges
        ? new { kind = "valuationGauges", data = picture.Card }
        : new { kind = JsonNamingPolicy.CamelCase.ConvertName(picture.Kind.ToString()), card = picture.Card };

    private static string FileKind(AnswerPictureKind kind) => kind switch
    {
        AnswerPictureKind.ValuationGauges => "valuation-gauges",
        AnswerPictureKind.FundPortfolio => "fund-portfolio",
        AnswerPictureKind.FundHolders => "fund-holders",
        AnswerPictureKind.MajorShareholders => "major-shareholders",
        AnswerPictureKind.ShareholderHoldings => "holdings",
        AnswerPictureKind.GreenValueBuyers => "green-buyers",
        AnswerPictureKind.GreenValuationRanking => "green-ranking",
        AnswerPictureKind.TechnicalOverview => "technical-overview",
        AnswerPictureKind.SymbolSnapshot => "symbol-summary",
        AnswerPictureKind.ImeCompanyProducts => "ime-products",
        _ => "fund-category"
    };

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

    private byte[] RenderPng(object request) =>
        RenderPage(Purpose, "statement.html", BuildHtml(LoadAssets(), JsonSerializer.Serialize(request, WebJson)));

    private static byte[] RenderPage(string purpose, string fileName, string html) =>
        HeadlessChromiumRunner.WithSlot(purpose, directory =>
        {
            var page = Path.Combine(directory.FullName, fileName);
            File.WriteAllText(page, html, Encoding.UTF8);
            var run = HeadlessChromiumRunner.Run(directory, purpose, new Uri(page), [
                // The web download draws at 2x; a fixed ratio makes the picture independent of the host.
                "--force-device-scale-factor=2", "--virtual-time-budget=10000", "--dump-dom"]);
            if (run.ExitCode != 0)
                throw new InvalidOperationException($"{purpose} browser failed (exit={run.ExitCode}, stderr={Trim(run.StandardError)}).");
            return ReadResult(run.StandardOutput);
        });

    /// <summary>Reads the PNG the page wrote into <c>#result</c>; the page's own error code otherwise.</summary>
    internal static byte[] ReadResult(string dom)
    {
        const string open = "<pre id=\"result\">";
        var start = dom.IndexOf(open, StringComparison.Ordinal);
        var end = start < 0 ? -1 : dom.IndexOf("</pre>", start, StringComparison.Ordinal);
        if (start < 0 || end < 0)
            throw new InvalidOperationException("Picture page returned no result element.");
        return ReadOutcome(WebUtility.HtmlDecode(dom[(start + open.Length)..end]));
    }

    /// <summary>The page's outcome text: «ok:data:image/png;base64,…» or «error:Code:message».</summary>
    internal static byte[] ReadOutcome(string text)
    {
        if (!text.StartsWith(ResultOk, StringComparison.Ordinal))
            throw new InvalidOperationException(text.Length == 0
                ? "Picture page did not finish drawing."
                : $"Picture page failed: {Trim(text)}");
        byte[] bytes;
        try { bytes = Convert.FromBase64String(text[ResultOk.Length..]); }
        catch (FormatException) { throw new InvalidOperationException("Picture page returned invalid base64."); }
        if (!HeadlessChromiumRunner.IsPng(bytes) || bytes.Length < 24)
            throw new InvalidOperationException("Picture page returned invalid image data.");
        return bytes;
    }

    /// <summary>A photo when Telegram accepts it as one; otherwise a PNG file, or an error when files are off.</summary>
    internal static TelegramAssistantMediaAttachment ToAttachment(
        byte[] bytes, FinancialStatementImageKind kind, string symbol, bool documentDeliveryEnabled) =>
        ToAttachment(bytes, kind switch
        {
            FinancialStatementImageKind.Quarterly => "quarterly",
            FinancialStatementImageKind.BalanceSheet => "balance-sheet",
            _ => "cash-flow"
        }, symbol, documentDeliveryEnabled, RenderVersion);

    private static TelegramAssistantMediaAttachment ToAttachment(
        byte[] bytes, string kindName, string symbol, bool documentDeliveryEnabled, string renderVersion)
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
        return new TelegramAssistantMediaAttachment(
            fitsPhoto ? "photo" : "document",
            "image/png",
            $"{SafeFileName(symbol)}-{kindName}.png",
            Convert.ToBase64String(bytes),
            Convert.ToHexStringLower(SHA256.HashData(bytes)),
            $"{renderVersion}-{kindName}");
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

    /// <summary>
    /// The gauge page: the app's stylesheet with its font addresses replaced by inline data, then the React bundle.
    /// fetch and blob stay local (connect-src data: blob:) because the capture library reads the inline fonts and
    /// pictures through them.
    /// </summary>
    internal static string BuildAnswerPictureHtml(AnswerPictureAssets loaded, string requestJson) =>
        "<!doctype html><html lang=\"fa\" dir=\"rtl\" class=\"light\"><head><meta charset=\"utf-8\">" +
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'; " +
        "style-src 'unsafe-inline'; font-src data:; img-src data: blob:; connect-src data: blob:\">" +
        "<style>" + loaded.Style + "</style></head><body class=\"bg-background\"><pre id=\"result\"></pre>" +
        "<script>window.sapioAnswerPictureRequest=" + requestJson + ";</script>" +
        "<script>" + loaded.Script + "</script></body></html>";

    internal sealed record AnswerPictureAssets(string Script, string Style);

    private AnswerPictureAssets LoadAnswerPictureAssets()
    {
        if (answerPictureAssets is { } cached) return cached;
        var directory = BundleDirectory();
        var scriptPath = Path.Combine(directory, AnswerPictureScriptFileName);
        var stylePath = Path.Combine(directory, AnswerPictureStyleFileName);
        var fonts = new[] { FontFileName, FaNumFontFileName }.Select(name => Path.Combine(directory, name)).ToArray();
        if (!File.Exists(scriptPath) || !File.Exists(stylePath) || fonts.Any(path => !File.Exists(path)))
            throw new FileNotFoundException($"Answer picture bundle is missing in {directory} (run `npm run build:telegram-image`).");
        return answerPictureAssets = new AnswerPictureAssets(
            EscapeScript(File.ReadAllText(scriptPath, Encoding.UTF8)),
            InlineFonts(File.ReadAllText(stylePath, Encoding.UTF8), directory));
    }

    /// <summary>
    /// Replaces the stylesheet's <c>url(/fonts/NAME)</c> addresses of the bundled fonts with data URLs; any other font
    /// address stays and is refused by the page's policy (the browser then uses the next face of the stack).
    /// </summary>
    internal static string InlineFonts(string style, string directory)
    {
        foreach (var name in new[] { FontFileName, FaNumFontFileName })
        {
            var data = "url(data:font/woff2;base64," + Convert.ToBase64String(File.ReadAllBytes(Path.Combine(directory, name))) + ")";
            foreach (var reference in new[] { $"url(/fonts/{name})", $"url(\"/fonts/{name}\")", $"url('/fonts/{name}')" })
                style = style.Replace(reference, data, StringComparison.Ordinal);
        }

        return style.Replace("</style", "<\\/style", StringComparison.OrdinalIgnoreCase);
    }

    private string BundleDirectory() => Path.IsPathRooted(settings.BundleDirectory)
        ? settings.BundleDirectory
        : Path.Combine(AppContext.BaseDirectory, settings.BundleDirectory);

    private static string EscapeScript(string script) =>
        script.Contains("</script", StringComparison.OrdinalIgnoreCase)
            ? script.Replace("</script", "<\\/script", StringComparison.OrdinalIgnoreCase)
            : script;

    private Assets LoadAssets()
    {
        if (assets is { } cached) return cached;
        var directory = BundleDirectory();
        var scriptPath = Path.Combine(directory, BundleFileName);
        var fontPath = Path.Combine(directory, FontFileName);
        if (!File.Exists(scriptPath) || !File.Exists(fontPath))
            throw new FileNotFoundException($"Statement image bundle is missing in {directory} (run `npm run build:telegram-image`).");
        return assets = new Assets(EscapeScript(File.ReadAllText(scriptPath, Encoding.UTF8)), Convert.ToBase64String(File.ReadAllBytes(fontPath)));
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
