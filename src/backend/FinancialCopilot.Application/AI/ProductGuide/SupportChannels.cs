namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>
/// Feature 192: the backend owner of Sapio's official support channels, for the guide text and the Telegram bot.
/// The web twin is <c>src/frontend/src/lib/support/channels.ts</c>; a unit test pins both handles here.
/// </summary>
public static class SupportChannels
{
    public const string Title = "پشتیبانی و ارتباط با ما";
    public const string PagePath = "/support";

    public const string TelegramHandle = "@SapioAI_Support";
    public const string TelegramUrl = "https://t.me/SapioAI_Support";

    public const string InstagramHandle = "@sapioai.ir";
    public const string InstagramDirectUrl = "https://ig.me/m/sapioai.ir";

    /// <summary>The one-line pointer under the Telegram <c>/start</c>, <c>/help</c> and <c>/ask</c> answers.</summary>
    public const string TelegramLine = $"پشتیبانی: {TelegramHandle} · اینستاگرام: {InstagramHandle}";
}
