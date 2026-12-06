using System.Text;

namespace FinancialCopilot.Domain.Financial.FundCatalog;

/// <summary>What the name rules read from one fund name.</summary>
/// <param name="Category">The category, or <see cref="FundCategory.Unknown"/> when no rule or two disagreeing rules matched.</param>
/// <param name="Suggested">A likely category for the admin when the name is not enough («کالای …» funds are mostly gold).</param>
/// <param name="Evidence">The words that matched, for the admin («اهرمی»; «درآمد ثابت + سهام»).</param>
public sealed record FundNameClassification(FundCategory Category, FundCategory? Suggested, string Evidence)
{
    public bool IsCommodityWithoutMetal => Category == FundCategory.Unknown && Suggested == FundCategory.Gold;
}

/// <summary>
/// Feature 187 requirement 3: a fund's category from the words of its official name. Names on the exchange use Arabic
/// letters and short forms («ص.س.د.ثابت», «درآمد.ث», «صندوق س سهامي كاريزما- اهرمي»), so the name is folded first.
/// Sub-kinds of an equity fund (leveraged, index, sector) win over the plain «سهام» word; any other two kinds in one name
/// leave the fund Unknown for the admin. The rules never guess.
/// </summary>
public static class FundNameCategoryRules
{
    /// <summary>The folded name: Persian letters, no half-spaces or punctuation, single spaces.</summary>
    public static string Normalize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            builder.Append(character switch
            {
                'ي' or 'ى' => 'ی',
                'ك' => 'ک',
                'ة' => 'ه',
                'أ' or 'إ' => 'ا',
                '‌' or '‏' or '‎' or '.' or '-' or '_' or '(' or ')' or '،' or ',' or '/' or ' ' => ' ',
                >= '۰' and <= '۹' => (char)('0' + (character - '۰')),
                _ => character
            });
        }

        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>
    /// The exchange name first; when it names no category, the fund's official (Codal) name, which often says what the
    /// short exchange name leaves out («پرتو» is «صندوق سرمایه گذاری سهام دینا»). Two names never outvote each other:
    /// a category from the exchange name stands.
    /// </summary>
    public static FundNameClassification ClassifyNames(string? name, string? officialName)
    {
        var primary = Classify(name);
        if (primary.Category != FundCategory.Unknown || string.IsNullOrWhiteSpace(officialName) ||
            Normalize(officialName) == Normalize(name))
            return primary;
        var official = Classify(officialName);
        if (official.Category != FundCategory.Unknown)
            return new FundNameClassification(official.Category, null, $"{official.Evidence} (نام رسمی)");
        if (primary.Evidence.Length > 0 || primary.Suggested is not null) return primary;
        return official.Evidence.Length == 0
            ? primary
            : official with { Evidence = $"{official.Evidence} (نام رسمی)" };
    }

    public static FundNameClassification Classify(string? name)
    {
        var text = Normalize(name);
        if (text.Length == 0) return new FundNameClassification(FundCategory.Unknown, null, string.Empty);
        var tokens = text.Split(' ');
        var compact = text.Replace(" ", string.Empty, StringComparison.Ordinal);
        var found = new List<(FundCategory Category, string Word)>();

        void When(bool condition, FundCategory category, string word)
        {
            if (condition && found.All(item => item.Category != category)) found.Add((category, word));
        }

        bool Token(string word) => tokens.Contains(word, StringComparer.Ordinal);
        bool Pair(string first, string second) =>
            tokens.Zip(tokens.Skip(1)).Any(pair => pair.First == first && pair.Second == second);

        When(compact.Contains("تضمیناصلسرمایه", StringComparison.Ordinal) || Token("تضمین"), FundCategory.CapitalProtected, "تضمین اصل سرمایه");
        When(compact.Contains("صندوقدرصندوق", StringComparison.Ordinal) || compact.Contains("فراصندوق", StringComparison.Ordinal),
            FundCategory.FundOfFunds, "صندوق در صندوق");
        When(compact.Contains("اهرمی", StringComparison.Ordinal), FundCategory.Leveraged, "اهرمی");
        When(compact.Contains("شاخص", StringComparison.Ordinal), FundCategory.EquityIndex, "شاخص");
        When(Token("بخشی"), FundCategory.EquitySector, "بخشی");
        // Sector funds since 1402 are named «صندوق سرمایه گذاری صنایع X ۱» without «بخشی» (owner's list, 2026-12-06).
        When(Token("صنایع"), FundCategory.EquitySector, "صنایع");
        When(compact.Contains("جسورانه", StringComparison.Ordinal) || text.StartsWith("ص س ج ", StringComparison.Ordinal),
            FundCategory.VentureCapital, "جسورانه");
        When(Token("خصوصی"), FundCategory.PrivateEquity, "خصوصی");
        When(Token("پروژه"), FundCategory.Project, "پروژه");
        When(Token("املاک") || Token("مسکن") || Token("مستغلات") || compact.Contains("زمینوساختمان", StringComparison.Ordinal),
            FundCategory.RealEstate, "املاک");
        When(Token("نقره"), FundCategory.Silver, "نقره");
        When(Token("طلا") || Token("طلای") || compact.Contains("پشتوانهطلا", StringComparison.Ordinal), FundCategory.Gold, "طلا");
        When(compact.Contains("درآمدثابت", StringComparison.Ordinal) || compact.Contains("درامدثابت", StringComparison.Ordinal) ||
             Pair("د", "ثابت") || Pair("درآمد", "ث") || Token("ثابت") || Pair("اوراق", "دولتی"), FundCategory.FixedIncome, "درآمد ثابت");
        When(Token("مختلط"), FundCategory.Mixed, "مختلط");
        When(Token("سهام") || Token("سهامی") || compact.Contains("درسهام", StringComparison.Ordinal), FundCategory.EquityActive, "سهام");

        // «مبتنی برکالای», «چند کالایی»: the word is sometimes glued to the one before it.
        var commodityWord = Token("کالا") || compact.Contains("کالای", StringComparison.Ordinal);

        // Sub-kinds of an equity fund say more than «سهام»; a leveraged fund that tracks an index is leveraged.
        if (found.Any(item => item.Category is FundCategory.Leveraged or FundCategory.EquityIndex or FundCategory.EquitySector))
            found.RemoveAll(item => item.Category == FundCategory.EquityActive);
        if (found.Any(item => item.Category == FundCategory.Leveraged))
            found.RemoveAll(item => item.Category == FundCategory.EquityIndex);

        var evidence = string.Join(" + ", found.Select(item => item.Word));
        if (found.Count == 1) return new FundNameClassification(found[0].Category, null, evidence);
        if (found.Count > 1) return new FundNameClassification(FundCategory.Unknown, null, evidence);
        return commodityWord
            ? new FundNameClassification(FundCategory.Unknown, FundCategory.Gold, "کالای")
            : new FundNameClassification(FundCategory.Unknown, null, string.Empty);
    }
}
