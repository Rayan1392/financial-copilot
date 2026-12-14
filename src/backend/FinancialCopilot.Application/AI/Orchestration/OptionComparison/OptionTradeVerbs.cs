namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// BUG-151: the verbs a user writes to say what they want to do with an option («میخوام اختیار خرید بگیرم»،
/// «کدام اختیار فروش را بگیرم»، «معامله کنم»). They are intent, never a symbol: the option rules consume them and the
/// options detector reads them as a decision. One owner for every option rule. The tokens are normalized words (the
/// zero-width joiner already removed, so «می‌گیرم» is «میگیرم»; a split «می گیرم» is a pair).
/// </summary>
public static class OptionTradeVerbs
{
    private static readonly HashSet<string> Words = new(StringComparer.Ordinal)
    {
        "بگیرم", "بگیریم", "بگیره", "بگیرد", "بگیرید", "میگیرم", "میگیریم", "میگیره", "گیرم",
        "بخرم", "بخریم", "بخره", "بخرد", "میخرم", "میخریم", "بزنم", "بزنیم"
    };

    private static readonly (string First, string Second)[] Pairs =
    [
        ("می", "گیرم"), ("می", "گیریم"), ("می", "خرم"), ("می", "خریم"),
        ("معامله", "کنم"), ("معامله", "کنیم"), ("داشته", "باشم"), ("داشته", "باشیم"),
        ("وارد", "شم"), ("وارد", "شوم"), ("وارد", "بشم"), ("وارد", "بشوم"), ("وارد", "شویم")
    ];

    /// <summary>The words of a single-word verb (for rules that check one token at a time).</summary>
    public static bool IsWord(string token) => Words.Contains(token);

    /// <summary>The positions of <paramref name="tokens"/> that are a trade verb, two-word verbs included.</summary>
    public static bool[] Mark(IReadOnlyList<string> tokens)
    {
        var marked = new bool[tokens.Count];
        for (var index = 0; index < tokens.Count; index++)
        {
            if (Words.Contains(tokens[index]))
            {
                marked[index] = true;
                continue;
            }

            if (index + 1 < tokens.Count && Pairs.Any(pair => pair.First == tokens[index] && pair.Second == tokens[index + 1]))
                marked[index] = marked[index + 1] = true;
        }

        return marked;
    }

    public static bool Any(IReadOnlyList<string> tokens) => Mark(tokens).Any(marked => marked);
}
