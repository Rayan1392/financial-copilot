namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Colloquial words people wrap a request in («… رو میخوام», «میشه … رو بگی»). They are never a company, a
/// product or a mistyped symbol. Compared in normalized form, where a half-space has become a space, so
/// «می‌خوام» arrives as «می» and «خوام».
/// </summary>
public static class PersianRequestWords
{
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "می", "نمی", "میخوام", "خوام", "میخواهم", "خواهم", "میخواستم", "خواستم", "میخوایم", "خوایم",
        "میخواهیم", "خواهیم", "بخوام", "بگو", "بگید", "بگین", "بگی", "بگویید", "میگی", "میشه", "میشود", "میشم", "میشیم", "بشم",
        "میتونی", "تونی", "میتوانی", "توانی", "میتونید", "تونید", "ممکنه", "لازم", "دارم", "داریم", "برام",
        "برایم", "واسم", "واسه", "بهم", "ببینم", "بفرست", "بفرستید", "بیار", "بیارید", "بدید", "بدین",
        "بدهید", "بدی", "نشونم", "نشون", "ممنون", "مرسی", "خواهشا", "الان", "اینو", "اونو", "رو",
        "یه", "که", "آیا", "چطوره", "چطور", "چگونه", "چجوری", "کنی", "کنین", "بکن", "بزن"
    };

    public static IReadOnlyCollection<string> All => Words;

    public static bool Contains(string? token) =>
        !string.IsNullOrWhiteSpace(token) && Words.Contains(SymbolCatalogSnapshot.NormalizeIdentity(token));
}
