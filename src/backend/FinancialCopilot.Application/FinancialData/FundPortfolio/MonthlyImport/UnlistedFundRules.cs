using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

/// <summary>
/// Change 179 «unlisted-funds»: a fund with no exchange symbol (an issue/redeem fund such as «مشترک پیشرو مفید») registered
/// by its name. <c>FundName</c> blank: the name in the report. <c>OfficialName</c> blank: the name in the report.
/// </summary>
public sealed record FundImportUnlistedFund(string? FundName, string? CodalSymbol, string? OfficialName, IReadOnlyList<string> Aliases);

/// <summary>
/// Change 179 «unlisted-funds»: the one owner of the rules for a fund without an exchange symbol: its name, its Codal symbol,
/// the duplicate guard shared by the manual upload and the Codal fetch, and the short name offered for chat (OQ-372).
/// Every identity of a fund is compared by <see cref="Key"/>: <see cref="FundSecurityName.Normalize"/> (ي/ك, ZWNJ, digits)
/// without spaces, so «سرمایه‌گذاری», «سرمایه گذاری» and «سرمايه‌گذاري» are one name.
/// </summary>
public static class UnlistedFundRules
{
    public const int MaxNameLength = 512;
    public const int MaxCodalSymbolLength = 40;

    private static readonly string[] LeadingWords = ["صندوق", "سرمایه گذاری", "سرمایه", "گذاری", "مشترک"];

    public static string Key(string? value) => FundSecurityName.Normalize(value).Replace(" ", string.Empty, StringComparison.Ordinal);

    /// <summary>Every identity of a fund: names in reports, official name, symbol, Codal symbol and aliases.</summary>
    public static IEnumerable<string> IdentityKeys(FundIdentity fund) =>
        new[] { fund.NameInReports, fund.OfficialName, fund.Symbol, fund.CodalSymbol }.Concat(fund.Aliases)
            .Select(Key).Where(key => key.Length > 0).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// The registered fund that already carries one of these names (name, Codal symbol or an alias of the new fund), or null.
    /// When several do, the first by name is returned: the admin picks it anyway.
    /// </summary>
    public static FundIdentity? FindExisting(IReadOnlyList<FundIdentity> funds, IEnumerable<string?> names)
    {
        var keys = names.Select(Key).Where(key => key.Length > 0).ToHashSet(StringComparer.Ordinal);
        if (keys.Count == 0) return null;
        return funds.Where(fund => IdentityKeys(fund).Any(keys.Contains))
            .OrderBy(fund => fund.NameInReports, StringComparer.Ordinal).FirstOrDefault();
    }

    public static string ExistsMessage(FundIdentity fund) =>
        $"این صندوق از قبل با نام «{DisplayName(fund)}» ثبت شده؛ آن را انتخاب کنید.";

    /// <summary>The name shown for a fund: its symbol when it has one, else its official name or name in reports.</summary>
    public static string DisplayName(FundIdentity fund) =>
        !string.IsNullOrWhiteSpace(fund.Symbol) ? fund.Symbol!
        : !string.IsNullOrWhiteSpace(fund.OfficialName) ? fund.OfficialName!
        : fund.NameInReports;

    /// <summary>A trimmed Codal symbol (null when blank), or an error when it is too long.</summary>
    public static (string? Value, string? Error) CodalSymbol(string? raw)
    {
        var value = FundSecurityName.Normalize(raw);
        if (value.Length == 0) return (null, null);
        return value.Length > MaxCodalSymbolLength
            ? (null, $"نماد کدال حداکثر {MaxCodalSymbolLength} نویسه است.")
            : (value, null);
    }

    /// <summary>
    /// OQ-372 (a): the name in the report without its leading «صندوق», «سرمایه‌گذاری» and «مشترک» words
    /// («صندوق سرمایه گذاری مشترک پیشرو مفید» → «پیشرو مفید»); null when nothing is left or nothing was removed.
    /// </summary>
    public static string? SuggestShortName(string? nameInReport)
    {
        var name = FundSecurityName.Normalize(nameInReport);
        var rest = name;
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var word in LeadingWords)
            {
                if (rest.StartsWith(word + " ", StringComparison.Ordinal))
                {
                    rest = rest[(word.Length + 1)..];
                    changed = true;
                }
            }
        }

        rest = rest.Trim();
        return rest.Length == 0 || rest == name || LeadingWords.Contains(rest, StringComparer.Ordinal) || !FundAlias.TryCreate(rest, out _) ? null : rest;
    }

    /// <summary>
    /// The new fund for an unlisted-fund request, or the failure. Its exchange symbol and market instrument are null; the
    /// Codal symbol, when given, is where the Codal fetch finds its letters.
    /// </summary>
    public static (FundIdentity? Fund, FundIdentity? Existing, FundImportFailure Failure, string? Message) Register(
        FundImportUnlistedFund request,
        string? nameInReport,
        IReadOnlyList<FundIdentity> funds)
    {
        var name = FundSecurityName.Normalize(string.IsNullOrWhiteSpace(request.FundName) ? nameInReport : request.FundName);
        if (name.Length == 0)
            return (null, null, FundImportFailure.FundRequired, "نام صندوق را وارد کنید.");
        if (name.Length > MaxNameLength)
            return (null, null, FundImportFailure.InvalidAlias, $"نام صندوق حداکثر {MaxNameLength} نویسه است.");

        var (codalSymbol, codalError) = CodalSymbol(request.CodalSymbol);
        if (codalError is not null) return (null, null, FundImportFailure.InvalidAlias, codalError);

        var report = FundSecurityName.Normalize(nameInReport);
        var official = FundSecurityName.Normalize(request.OfficialName);
        var officialName = official.Length > 0 ? official : report.Length > 0 && report != name ? report : null;
        if (officialName is { Length: > MaxNameLength }) officialName = officialName[..MaxNameLength];

        var existing = FindExisting(funds, request.Aliases.Prepend(officialName).Prepend(codalSymbol).Prepend(name));
        if (existing is not null)
            return (null, existing, FundImportFailure.FundExists, ExistsMessage(existing));

        var aliasCheck = FundMatching.ValidateAliases(request.Aliases, funds, exceptFundId: null);
        if (aliasCheck.Failure != FundImportFailure.None) return (null, null, aliasCheck.Failure, aliasCheck.Message);

        return (new FundIdentity(Guid.NewGuid(), name, officialName, null, null, aliasCheck.Aliases, codalSymbol),
            null, FundImportFailure.None, null);
    }
}
