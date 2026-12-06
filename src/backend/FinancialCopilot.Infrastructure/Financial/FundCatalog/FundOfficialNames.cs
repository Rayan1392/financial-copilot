using FinancialCopilot.Domain.Financial.FundCatalog;

namespace FinancialCopilot.Infrastructure.Financial.FundCatalog;

/// <summary>
/// Feature 187: official (Codal) fund names by exchange symbol, from the owner's checked list (Data/fund-official-names.tsv).
/// The exchange name is often short («پرتو»); the official name says the kind («صندوق سرمایه گذاری سهام دینا»). The list is
/// read once; a symbol it does not hold returns null and the classification falls back to the other names.
/// </summary>
public static class FundOfficialNames
{
    private const string ResourceName = "FinancialCopilot.FundCatalog.fund-official-names.tsv";
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Names = new(Load);

    public static int Count => Names.Value.Count;

    public static string? ForSymbol(string? symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol)) return null;
        return Names.Value.TryGetValue(FundNameCategoryRules.Normalize(symbol), out var name) ? name : null;
    }

    private static IReadOnlyDictionary<string, string> Load()
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        using var stream = typeof(FundOfficialNames).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split('\t');
            if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[0]) || string.IsNullOrWhiteSpace(parts[1])) continue;
            names.TryAdd(FundNameCategoryRules.Normalize(parts[0]), parts[1].Trim());
        }

        return names;
    }
}
