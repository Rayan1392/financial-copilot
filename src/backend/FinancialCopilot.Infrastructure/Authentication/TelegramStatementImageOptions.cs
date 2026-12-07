namespace FinancialCopilot.Infrastructure.Authentication;

/// <summary>Feature 191: where the web statement picture bundle lives and how large pictures are delivered.</summary>
public sealed class TelegramStatementImageOptions
{
    public const string SectionName = "TelegramStatementImages";

    /// <summary>
    /// Folder with `statement-images.js` and `dastkhat-main.woff2` (built by `npm run build:telegram-image`);
    /// a relative path is under the application folder.
    /// </summary>
    public string BundleDirectory { get; set; } = "telegram-images";

    /// <summary>
    /// A picture too large for a Telegram photo goes out as a PNG file. Needs the gateway version that sends
    /// `document` media with sendDocument; while off, such a picture is not sent and the text fallback is used.
    /// </summary>
    public bool DocumentDeliveryEnabled { get; set; }

    /// <summary>The quarterly chart switch the web reads (`QuarterlyFinancialTable:ShowChart`); banks always show it.</summary>
    public bool QuarterlyShowChart { get; set; } = true;
}
