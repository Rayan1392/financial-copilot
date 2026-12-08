using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;
using FinancialCopilot.Domain.Financial.FundPortfolio;

namespace FinancialCopilot.Application.FinancialData.FundPortfolio.CodalFetch;

/// <summary>
/// BUG-127: the fund units of the market catalog (ISIN «IRT…»), for finding the sub-funds of an umbrella letter.
/// </summary>
public interface ICodalFundUnitCatalog
{
    Task<IReadOnlyList<FundInstrumentRef>> GetFundUnitsAsync(CancellationToken cancellationToken);
}

/// <summary>
/// BUG-127: the texts of a workbook (sheet names, then the text cells of each sheet in order), whatever its format. Empty
/// when the file cannot be read: a file that is not a workbook is refused later by the import itself.
/// </summary>
public interface IFundWorkbookTextReader
{
    IReadOnlyList<string> ReadTexts(byte[] content, int maxTexts);
}

/// <summary>
/// BUG-127: text as the sub-fund rules compare it. <see cref="FundSecurityName.Normalize"/> (ي/ى→ی, ك→ک, ZWNJ→space,
/// direction marks and other format characters dropped, spaces collapsed) plus tatweel: inside a word it is dropped
/// («پتروصـبا»), between words it is a dash («… ـ بنکر»).
/// </summary>
public static partial class CodalSubFundText
{
    public static string Normalize(string? value)
    {
        var text = FundSecurityName.Normalize(value);
        if (text.Length == 0 || !text.Contains('ـ', StringComparison.Ordinal)) return text;
        text = TatweelInWord().Replace(text, string.Empty);
        return FundSecurityName.Normalize(text.Replace('ـ', '-'));
    }

    /// <summary>A symbol compared without spaces («فارما کیان» = «فارماکیان»).</summary>
    public static string Key(string? value) => Normalize(value).Replace(" ", string.Empty, StringComparison.Ordinal);

    /// <summary>The words of a text: runs of letters (digits, punctuation, parentheses, dashes and spaces separate).</summary>
    public static IReadOnlyList<string> Words(string? value)
    {
        var text = Normalize(value);
        var words = new List<string>();
        var current = new StringBuilder();
        foreach (var character in text)
        {
            if (IsLetter(character))
            {
                current.Append(character);
                continue;
            }

            if (current.Length > 0) words.Add(current.ToString());
            current.Clear();
        }

        if (current.Length > 0) words.Add(current.ToString());
        return words;
    }

    public static bool IsLetter(char character) =>
        char.GetUnicodeCategory(character) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
            UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark;

    [GeneratedRegex(@"(?<=\S)ـ+(?=\S)")]
    private static partial Regex TatweelInWord();
}

/// <summary>One symbol a workbook of a letter may belong to.</summary>
public sealed record CodalCandidate(string Symbol)
{
    public string Key { get; } = CodalSubFundText.Key(Symbol);

    /// <summary>The words of the symbol, for whole-word matching («فارما کیان» is two words).</summary>
    public IReadOnlyList<string> Words { get; } = CodalSubFundText.Words(Symbol);
}

/// <summary>
/// BUG-127 (OQ-434): the symbols a workbook of an umbrella letter may belong to: the registered funds published under the
/// letter's Codal symbol (with their aliases), and the catalog fund units of the same umbrella. TSETMC names the units of
/// one umbrella alike, apart from a number («صندوق س. بخشي گستره فيروزه1…4», «صندوق س صنايع انديشه صبا1/2-بخشي»,
/// «صندوق س.كالاي آشنا / آشناي1»): two units belong together when their names have the same <see cref="NameTokens"/>.
/// The umbrella's name is taken from the unit that has the letter's Codal symbol, the units of the registered funds
/// under it, Codal's company name and the Codal symbol itself («کالایی تابان تمدن»). Symbols ending in a digit («رسانا2»)
/// are other unit classes, never candidates.
/// </summary>
public static class CodalUmbrella
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "صندوق", "س", "ص", "سرمایه", "گذار", "سرمایهگذار", "در", "اوراق", "بهادار", "مبتن", "بر", "قابل", "معامله", "واحدها", "واحد"
    };

    /// <summary>
    /// The words of a fund name that tell umbrellas apart: digits and punctuation dropped, the generic fund words
    /// («صندوق», «س.», «سرمایه گذاری», «در اوراق بهادار مبتنی بر», «قابل معامله») left out, and a trailing «ی» dropped
    /// from each word, so «کالای»/«کالایی» and «آشنا»/«آشنای» compare equal.
    /// </summary>
    public static IReadOnlySet<string> NameTokens(string? name)
    {
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (var word in CodalSubFundText.Words(name))
        {
            var stem = word.TrimEnd('ی');
            if (stem.Length == 0 || StopWords.Contains(stem)) continue;
            tokens.Add(stem);
        }

        return tokens;
    }

    public static IReadOnlyList<CodalCandidate> Candidates(
        CodalPortfolioLetter letter,
        IReadOnlyList<CodalFund> funds,
        IReadOnlyList<FundInstrumentRef> fundUnits)
    {
        var letterKey = CodalSubFundText.Key(letter.CodalSymbol);
        var underLetter = funds.Where(fund => CodalSubFundText.Key(fund.EffectiveCodalSymbol) == letterKey).ToArray();
        var symbols = new List<string>();
        foreach (var fund in underLetter)
        {
            if (!string.IsNullOrWhiteSpace(fund.Fund.Symbol)) symbols.Add(fund.Fund.Symbol);
            symbols.AddRange(fund.Fund.Aliases);
        }

        var seedIds = underLetter.Select(fund => fund.Fund.TradingInstrumentId).OfType<Guid>().ToHashSet();
        var seeds = new List<IReadOnlySet<string>> { NameTokens(letter.CodalSymbol), NameTokens(letter.CompanyName) };
        seeds.AddRange(fundUnits.Where(unit => CodalSubFundText.Key(unit.Symbol) == letterKey || seedIds.Contains(unit.TradingInstrumentId))
            .Select(unit => NameTokens(unit.Name)));
        seeds.RemoveAll(seed => seed.Count == 0);
        if (seeds.Count > 0)
        {
            foreach (var unit in fundUnits)
            {
                var symbol = CodalSubFundText.Normalize(unit.Symbol);
                if (symbol.Length == 0 || char.IsDigit(symbol[^1])) continue;
                var tokens = NameTokens(unit.Name);
                if (tokens.Count > 0 && seeds.Any(seed => seed.SetEquals(tokens))) symbols.Add(symbol);
            }
        }

        return symbols.Select(CodalSubFundText.Normalize).Where(symbol => CodalSubFundText.Key(symbol).Length > 0)
            .DistinctBy(CodalSubFundText.Key, StringComparer.Ordinal)
            .Select(symbol => new CodalCandidate(symbol))
            .ToArray();
    }
}

/// <summary>
/// BUG-127: the symbol an attachment description names, in the owner's order: «(نماد X)» / «نماد X» anywhere; the old
/// «(X)» at the very end (BUG-100 shapes); «- X», «– X», «ـ X» at the end; else a candidate written as a whole word
/// (never part of a word: «سیان» is not «لیان», «ثروت» is not «ثروتم»). Two different candidate words give nothing.
/// </summary>
public static partial class CodalDescriptionSymbol
{
    /// <summary>Words a description may end with after a dash that are not a fund («… - اصلاحیه», «… - آبان»).</summary>
    private static readonly HashSet<string> NotASymbol = new(StringComparer.Ordinal)
    {
        "اصلاحیه", "اصلاحی", "ماهانه", "پرتفوی", "پورتفوی", "صندوق", "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند"
    };

    public static string? Find(string? description, IReadOnlyList<CodalCandidate> candidates)
    {
        var text = CodalSubFundText.Normalize(description);
        if (text.Length == 0) return null;

        var afterWord = AfterSymbolWord().Match(text);
        if (afterWord.Success && Fragment(afterWord.Groups["rest"].Value, candidates) is { } named) return named;

        var parentheses = LastParentheses().Match(text);
        if (parentheses.Success)
        {
            var inside = parentheses.Groups["symbol"].Value.Trim();
            if (inside.Length > 0 && !inside.Contains("اصلاحیه", StringComparison.Ordinal) && !inside.Any(char.IsDigit)) return inside;
        }

        var dash = TrailingDash().Match(text);
        if (dash.Success)
        {
            var tail = dash.Groups["symbol"].Value.Trim();
            if (WholeCandidate(tail, candidates) is { } candidate) return candidate;
            var words = CodalSubFundText.Words(tail);
            if (words.Count == 1 && !NotASymbol.Contains(words[0])) return words[0];
        }

        return WholeWord(text, candidates);
    }

    /// <summary>The candidate written as whole words in the text; null when none or several different ones are.</summary>
    public static string? WholeWord(string? text, IReadOnlyList<CodalCandidate> candidates)
    {
        var found = Found(CodalSubFundText.Words(text), candidates);
        return found.Count == 1 ? found[0].Symbol : null;
    }

    /// <summary>The candidates whose words appear, in order and whole, in the words (a shorter one inside a longer match is dropped).</summary>
    public static IReadOnlyList<CodalCandidate> Found(IReadOnlyList<string> words, IReadOnlyList<CodalCandidate> candidates)
    {
        var matches = candidates.Where(candidate => candidate.Words.Count > 0 && Contains(words, candidate.Words)).ToList();
        matches.RemoveAll(shorter => matches.Any(longer => longer.Words.Count > shorter.Words.Count && Contains(longer.Words, shorter.Words)));
        return matches;
    }

    /// <summary>After «نماد»: the candidate it starts with (longest first), else the one or two words written there.</summary>
    private static string? Fragment(string rest, IReadOnlyList<CodalCandidate> candidates)
    {
        var words = CodalSubFundText.Words(rest);
        if (words.Count == 0) return null;
        var prefix = candidates.Where(candidate => candidate.Words.Count > 0 && candidate.Words.Count <= words.Count &&
                                                   candidate.Words.Select((word, index) => word == words[index]).All(same => same))
            .OrderByDescending(candidate => candidate.Words.Count).FirstOrDefault();
        return prefix?.Symbol ?? (words.Count <= 2 ? string.Join(' ', words) : words[0]);
    }

    private static string? WholeCandidate(string tail, IReadOnlyList<CodalCandidate> candidates)
    {
        var key = CodalSubFundText.Key(tail);
        return candidates.FirstOrDefault(candidate => candidate.Key == key)?.Symbol;
    }

    private static bool Contains(IReadOnlyList<string> words, IReadOnlyList<string> part)
    {
        for (var start = 0; start + part.Count <= words.Count; start++)
        {
            var all = true;
            for (var index = 0; index < part.Count && all; index++) all = words[start + index] == part[index];
            if (all) return true;
        }

        return false;
    }

    /// <summary>«نماد» then the symbol, up to «)», a dash, a comma, a digit or «منتهی».</summary>
    [GeneratedRegex(@"نماد\s*[:：]?\s*(?<rest>[^()\-–,،\d]+?)\s*(?:$|[()\-–,،\d]|منتهی)")]
    private static partial Regex AfterSymbolWord();

    [GeneratedRegex(@"\((?<symbol>[^()]{1,40})\)\s*$")]
    private static partial Regex LastParentheses();

    [GeneratedRegex(@"[-–]\s*(?<symbol>[^\d()\-–/]{1,40})$")]
    private static partial Regex TrailingDash();
}

/// <summary>
/// BUG-127: the candidates a workbook writes as «(X)» or «نماد X» (with or without a space, «نمادمسگون») in its sheet
/// names and text cells. Only candidates count: workbooks are full of parentheses («(ریال)», «(سهامی عام)», held shares).
/// </summary>
public static partial class CodalWorkbookSymbols
{
    public static IReadOnlySet<string> Find(IReadOnlyList<string> texts, IReadOnlyList<CodalCandidate> candidates)
    {
        var byKey = candidates.Where(candidate => candidate.Key.Length > 0).ToDictionary(candidate => candidate.Key, candidate => candidate.Symbol, StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        if (byKey.Count == 0) return found;
        foreach (var raw in texts)
        {
            var text = CodalSubFundText.Normalize(raw);
            if (text.Length == 0) continue;
            foreach (Match match in Parenthesized().Matches(text))
            {
                if (byKey.TryGetValue(CodalSubFundText.Key(match.Groups["inside"].Value), out var symbol)) found.Add(symbol);
            }

            foreach (Match match in AfterSymbolWord().Matches(text))
            {
                var rest = CodalSubFundText.Words(match.Groups["rest"].Value);
                // One or two words after «نماد» («نماد فارما کیان»).
                for (var count = Math.Min(2, rest.Count); count >= 1; count--)
                {
                    if (!byKey.TryGetValue(string.Concat(rest.Take(count)), out var symbol)) continue;
                    found.Add(symbol);
                    break;
                }
            }
        }

        return found;
    }

    [GeneratedRegex(@"\((?<inside>[^()]{1,40})\)")]
    private static partial Regex Parenthesized();

    [GeneratedRegex(@"نماد\s*[:：]?\s*(?<rest>[^()\-–,،\d]{1,40})")]
    private static partial Regex AfterSymbolWord();
}

/// <summary>One workbook of a letter, with what its description and (when read) its text name.</summary>
public sealed record CodalWorkbookClue(string AttachmentId, int Position, string? DescriptionSymbol, IReadOnlySet<string>? TextSymbols);

/// <summary>The symbol given to one workbook, or why none was (the exact review message).</summary>
public sealed record CodalWorkbookAssignment(string AttachmentId, string? Symbol, string? ReviewMessage);

/// <summary>
/// BUG-127: one file ↔ one symbol per letter. A description symbol that no other workbook's description also names is
/// taken as it is. The others go by the symbols their text names: a workbook takes the one symbol only it names (among
/// the workbooks still open, without symbols already given or taken by an earlier run of this letter), repeatedly, so
/// A{رزگلد}, B{رزگلد, نقراتی} gives B نقراتی, then A رزگلد. What is left stays for review with a message that says what
/// was found where.
/// </summary>
public static class CodalLetterAssignment
{
    public static IReadOnlyList<CodalWorkbookAssignment> Assign(IReadOnlyList<CodalWorkbookClue> clues, IReadOnlySet<string> takenKeys)
    {
        var given = new Dictionary<string, string>(StringComparer.Ordinal);
        var usedKeys = new HashSet<string>(takenKeys, StringComparer.Ordinal);
        var descriptionCounts = clues.Where(clue => clue.DescriptionSymbol is not null)
            .GroupBy(clue => CodalSubFundText.Key(clue.DescriptionSymbol)).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        foreach (var clue in clues)
        {
            if (clue.DescriptionSymbol is not { } named) continue;
            var key = CodalSubFundText.Key(named);
            if (descriptionCounts[key] != 1 || usedKeys.Contains(key)) continue;
            given[clue.AttachmentId] = named;
            usedKeys.Add(key);
        }

        var open = clues.Where(clue => !given.ContainsKey(clue.AttachmentId)).ToList();
        var progress = true;
        while (progress && open.Count > 0)
        {
            progress = false;
            foreach (var clue in open.ToArray())
            {
                var mine = Remaining(clue, usedKeys);
                var exclusive = mine.Where(symbol => open.Where(other => other != clue)
                    .All(other => !Remaining(other, usedKeys).Contains(symbol))).ToArray();
                if (exclusive.Length != 1) continue;
                given[clue.AttachmentId] = exclusive[0];
                usedKeys.Add(CodalSubFundText.Key(exclusive[0]));
                open.Remove(clue);
                progress = true;
            }
        }

        var message = open.Count == 0 ? null : ReviewMessage(clues, given, open, usedKeys);
        return clues.Select(clue => given.TryGetValue(clue.AttachmentId, out var symbol)
            ? new CodalWorkbookAssignment(clue.AttachmentId, symbol, null)
            : new CodalWorkbookAssignment(clue.AttachmentId, null, message)).ToArray();
    }

    private static HashSet<string> Remaining(CodalWorkbookClue clue, IReadOnlySet<string> usedKeys)
    {
        var symbols = new HashSet<string>(StringComparer.Ordinal);
        if (clue.TextSymbols is not null)
            foreach (var symbol in clue.TextSymbols)
                if (!usedKeys.Contains(CodalSubFundText.Key(symbol))) symbols.Add(symbol);
        return symbols;
    }

    /// <summary>«۳ پیوست؛ نمادهای یافت‌شده: فارما (پیوست ۱)، …؛ نامشخص: پیوست ۳» or «نماد «X» در ۲ پیوست پیدا شد».</summary>
    private static string ReviewMessage(
        IReadOnlyList<CodalWorkbookClue> clues,
        IReadOnlyDictionary<string, string> given,
        IReadOnlyList<CodalWorkbookClue> open,
        IReadOnlySet<string> usedKeys)
    {
        var shared = open.SelectMany(clue => SymbolsOf(clue)).GroupBy(CodalSubFundText.Key)
            .Where(group => open.Count(clue => SymbolsOf(clue).Any(symbol => CodalSubFundText.Key(symbol) == group.Key)) > 1)
            .Select(group => (Symbol: group.First(), Count: open.Count(clue => SymbolsOf(clue).Any(symbol => CodalSubFundText.Key(symbol) == group.Key))))
            .ToArray();
        var found = clues.Where(clue => given.ContainsKey(clue.AttachmentId))
            .Select(clue => $"{given[clue.AttachmentId]} (پیوست {Digits(clue.Position)})").ToArray();
        var parts = new List<string> { $"{Digits(clues.Count)} پیوست" };
        if (found.Length > 0) parts.Add("نمادهای یافت‌شده: " + string.Join("، ", found));
        parts.Add("نامشخص: " + string.Join("، ", open.Select(clue => $"پیوست {Digits(clue.Position)}")));
        foreach (var (symbol, count) in shared)
            parts.Add($"نماد «{symbol}» در {Digits(count)} پیوست پیدا شد");
        return string.Join("؛ ", parts);
    }

    private static IEnumerable<string> SymbolsOf(CodalWorkbookClue clue) =>
        clue.DescriptionSymbol is { } named ? [named, .. clue.TextSymbols ?? new HashSet<string>()] : clue.TextSymbols ?? new HashSet<string>();

    /// <summary>A count written with Persian digits.</summary>
    public static string Digits(int value) =>
        string.Concat(value.ToString(CultureInfo.InvariantCulture).Select(character => (char)('۰' + (character - '0'))));
}
