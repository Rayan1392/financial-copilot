using System.Text;

namespace FinancialCopilot.Application.FinancialData.ProductionSales;

/// <summary>
/// A measurement unit as the provider writes it. Spellings of one unit share a <see cref="Key"/>; units are never
/// converted (تن and کیلوگرم, عدد and هزار عدد stay different).
/// </summary>
public sealed record ProductionSalesUnit(string Key, string Label)
{
    private const int MaximumLabelLength = 40;

    private static readonly Dictionary<string, string> Spellings = new(StringComparer.Ordinal)
    {
        ["کیلو"] = "کیلوگرم",
        ["kg"] = "کیلوگرم",
        ["کیلوگرم"] = "کیلوگرم",
        ["رأس"] = "راس",
        ["مترمربع"] = "متر مربع",
        ["مترمکعب"] = "متر مکعب"
    };

    private static readonly string[] MonetaryTerms = ["ریال", "تومان", "دلار", "یورو"];

    /// <summary>Null when the row has no unit.</summary>
    public static ProductionSalesUnit? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var label = Clean(text);
        var key = Compact(label);
        if (key.Length == 0) return null;
        return Spellings.TryGetValue(key, out var canonical)
            ? new ProductionSalesUnit(Compact(canonical), canonical)
            : new ProductionSalesUnit(key, label.Length > MaximumLabelLength ? label[..MaximumLabelLength] : label);
    }

    /// <summary>An amount of money or a placeholder is not a quantity unit.</summary>
    public bool IsSelectable =>
        Key.Any(char.IsLetter) &&
        Key is not ("سایر" or "مریال" or "null") &&
        !MonetaryTerms.Any(term => Key.Contains(term, StringComparison.Ordinal));

    private static string Compact(string text) => text.Replace(" ", string.Empty, StringComparison.Ordinal);

    private static string Clean(string text)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var character in text.Normalize(NormalizationForm.FormC))
        {
            if (character is 'ـ' or '‎' or '‏' or '﻿') continue;
            if (char.IsWhiteSpace(character) || character is '‌' or '‍')
            {
                space = builder.Length > 0;
                continue;
            }

            if (space) builder.Append(' ');
            space = false;
            builder.Append(character switch { 'ي' or 'ى' => 'ی', 'ك' => 'ک', _ => char.ToLowerInvariant(character) });
        }

        return builder.ToString();
    }
}
