namespace FinancialCopilot.Application.AI.ProductGuide;

/// <summary>A Sapio subscription plan as TahlilApp sells it, in the words of its Sapio page.</summary>
public sealed record TahlilAppPlan(string Name, string Price, string Credits);

/// <summary>
/// The single owner of where and how Sapio is bought (help assistant change purchase-guidance). Plans are sold on
/// TahlilApp's Sapio page, not inside Sapio; the owner confirmed that page as the purchase destination on 2026-12-14.
/// The plans mirror that page as read on <see cref="PlansCheckedOn"/>; when TahlilApp changes a plan or a price, change
/// it here (the guide, the help assistant and its fixed answer all read it from here).
/// </summary>
public static class TahlilAppPurchase
{
    /// <summary>The plans section of TahlilApp's Sapio page: the one address outside Sapio that the guide may link.</summary>
    public const string PlansUrl = "https://tahlilapp.com/sapio#pricing";

    public const string PlansLabel = "پلن‌ها و خرید اشتراک در تحلیل‌اپ";

    /// <summary>When the plans below were read from the live page.</summary>
    public const string PlansCheckedOn = "2026-12-14";

    public static IReadOnlyList<TahlilAppPlan> Plans { get; } =
    [
        new("رایگان", "۰ تومان", "۲۵ اعتبار، فقط یک بار، برای آشنایی"),
        new("Plus", "۱٬۰۰۰٬۰۰۰ تومان", "۲۶۰ اعتبار برای ۹۰ روز"),
        new("Pro", "۵٬۰۰۰٬۰۰۰ تومان", "۲٬۶۰۰ اعتبار برای ۹۰ روز"),
        new("Max", "۲۵٬۰۰۰٬۰۰۰ تومان", "اعتبار نامحدود برای ۹۰ روز")
    ];

    /// <summary>One line naming every plan, for guide steps and fixed answers.</summary>
    public static string PlansLine { get; } =
        "پلن‌ها: " + string.Join("؛ ", Plans.Select(plan => $"{plan.Name}: {plan.Price}، {plan.Credits}")) +
        ". قیمت و شرایط قطعی همان صفحهٔ تحلیل‌اپ است.";

    /// <summary>How to buy, in order.</summary>
    public static IReadOnlyList<string> PurchaseSteps { get; } =
    [
        "خرید اشتراک و اعتبار در سایت تحلیل‌اپ، در صفحهٔ مخصوص ساپیو (tahlilapp.com/sapio) انجام می‌شود، نه در «پروفایل حساب» ساپیو و نه داخل تلگرام یا بله.",
        "در آن صفحه به بخش «پلن‌ها و قیمت» بروید و پلن مناسب را انتخاب کنید.",
        "پرداخت را در تحلیل‌اپ کامل کنید.",
        "پس از پرداخت، با همان حساب تحلیل‌اپ وارد ساپیو شوید؛ اعتبار پلن به حساب ساپیوی شما اضافه می‌شود."
    ];

    /// <summary>The short sentence for sections (Telegram, Bale) that only need to say where buying happens.</summary>
    public const string NotHere = "خرید اشتراک و اعتبار در صفحهٔ ساپیو در سایت تحلیل‌اپ انجام می‌شود (بخش «اعتبار و اشتراک» همین راهنما).";
}
