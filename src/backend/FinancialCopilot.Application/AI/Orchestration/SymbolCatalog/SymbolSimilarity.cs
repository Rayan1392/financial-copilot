namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Similarity of a typed word to a symbol: Damerau-Levenshtein (an adjacent transposition is one edit) where a
/// substitution between confusable Persian letters costs half an edit. The confusable table is the one owner of
/// "which letters are easily mistyped for each other".
/// </summary>
public static class SymbolSimilarity
{
    private const double ConfusableSubstitutionCost = 0.5;

    // Letters with the same body and different dots.
    private static readonly string[] SameShapeGroups =
    [
        "بپتثنی", "جچحخ", "دذ", "رزژ", "سش", "صض", "طظ", "عغ", "فق", "کگ", "اآ"
    ];

    // Neighbouring keys on the three letter rows of the standard Persian keyboard. The position of «پ» differs
    // between layouts, so it is left out.
    private static readonly string[] KeyboardRows =
    [
        "ضصثقفغعهخحجچ", "شسیبلاتنمکگ", "ظطزرذد"
    ];

    private static readonly HashSet<(char, char)> ConfusablePairs = BuildConfusablePairs();

    public static bool AreConfusable(char left, char right) =>
        left != right && ConfusablePairs.Contains((left, right));

    /// <summary>1 for equal strings, falling towards 0 as weighted edits grow relative to the longer string.</summary>
    public static decimal Score(string left, string right)
    {
        if (left.Length == 0 || right.Length == 0) return 0m;
        if (left.Equals(right, StringComparison.OrdinalIgnoreCase)) return 1m;
        var distance = Distance(left, right, weighted: true);
        return Math.Max(0m, 1m - (decimal)distance / Math.Max(left.Length, right.Length));
    }

    /// <summary>Plain edit count: every insertion, deletion, substitution and adjacent transposition is one edit.</summary>
    public static int EditDistance(string left, string right) => (int)Distance(left, right, weighted: false);

    /// <summary>
    /// True when the two strings have the same length and differ by exactly one substitution between confusable
    /// letters or by one swap of two neighbouring letters.
    /// </summary>
    public static bool IsSingleConfusableEdit(string typed, string symbol)
    {
        if (typed.Length != symbol.Length) return false;
        var first = -1;
        var second = -1;
        for (var index = 0; index < typed.Length; index++)
        {
            if (typed[index] == symbol[index]) continue;
            if (first < 0) first = index;
            else if (second < 0) second = index;
            else return false;
        }

        if (first < 0) return false;
        if (second < 0) return AreConfusable(typed[first], symbol[first]);
        return second == first + 1 && typed[first] == symbol[second] && typed[second] == symbol[first];
    }

    private static double Distance(string left, string right, bool weighted)
    {
        var distance = new double[left.Length + 1, right.Length + 1];
        for (var i = 0; i <= left.Length; i++) distance[i, 0] = i;
        for (var j = 0; j <= right.Length; j++) distance[0, j] = j;
        for (var i = 1; i <= left.Length; i++)
        for (var j = 1; j <= right.Length; j++)
        {
            var substitution = left[i - 1] == right[j - 1]
                ? 0
                : weighted && AreConfusable(left[i - 1], right[j - 1]) ? ConfusableSubstitutionCost : 1;
            var best = Math.Min(
                Math.Min(distance[i - 1, j] + 1, distance[i, j - 1] + 1),
                distance[i - 1, j - 1] + substitution);
            if (i > 1 && j > 1 && left[i - 1] == right[j - 2] && left[i - 2] == right[j - 1])
                best = Math.Min(best, distance[i - 2, j - 2] + 1);
            distance[i, j] = best;
        }

        return distance[left.Length, right.Length];
    }

    private static HashSet<(char, char)> BuildConfusablePairs()
    {
        var pairs = new HashSet<(char, char)>();
        foreach (var group in SameShapeGroups)
        foreach (var left in group)
        foreach (var right in group)
            if (left != right) pairs.Add((left, right));
        foreach (var row in KeyboardRows)
            for (var index = 0; index + 1 < row.Length; index++)
            {
                pairs.Add((row[index], row[index + 1]));
                pairs.Add((row[index + 1], row[index]));
            }

        return pairs;
    }
}
