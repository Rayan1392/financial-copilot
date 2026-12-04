namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// BUG-100: whether the share word of a fixed rule that recognised its question shape («کدام صندوق‌ها شکل دارند؟»,
/// «سهامداران عمده فولد») is a mistyped symbol. Such a match is handed to the dialogue gate, whose entity resolution
/// (Feature 178) corrects one clear slip with the notice or asks "did you mean" with the close symbols. Left to the
/// model, the word ends the turn in the generic unsupported reply.
/// <para>
/// The rule is conservative, like the bare-symbol card's (Feature 178 change «bare-symbol-typo»). The words are one word
/// of at least three letters that is not a request or question word; the catalog does not know it exactly (the
/// resolver gave similarity candidates, not a match); and a candidate is one edit away in one of two ways:
/// </para>
/// <list type="bullet">
/// <item>a slip: one confusable letter or one swap of neighbouring letters («شکل» → «شگل», «فنلی» → «فملی»), the
/// only edit <see cref="SymbolCorrectionPolicy"/> ever accepts, so every correction passes;</item>
/// <item>any other single edit, when exactly one candidate is that close («فولد» → «فولاد»).</item>
/// </list>
/// <para>
/// A word one plain edit from several symbols and a slip of none is more likely an ordinary word: «بانکی» is one edit
/// from «بانکا», «بانکو» and «بانکیا». It keeps its route, which is the model.
/// </para>
/// </summary>
public static class MistypedShareMention
{
    /// <summary>Three letters: a three-letter symbol («شگل») gets similarity candidates only for a confusable letter.</summary>
    public const int MinimumLength = 3;

    /// <param name="shareText">The words the fixed rule read as the share's name.</param>
    /// <param name="resolution">What <see cref="ICanonicalQueryEntityResolver.ResolveMentionAsync"/> returned for them.</param>
    public static bool IsMistypedSymbol(string? shareText, EntityResolutionResult resolution)
    {
        if (string.IsNullOrWhiteSpace(shareText) || shareText.Trim().Contains(' ', StringComparison.Ordinal) ||
            resolution is not EntityResolutionResult.Ambiguous { IsTypoCandidates: true } typo)
            return false;

        var typed = SymbolCatalogSnapshot.NormalizeIdentity(shareText);
        if (typed.Length < MinimumLength || PersianRequestWords.Contains(typed) || DeterministicCapabilityInterpreter.IsNonEntityWord(typed))
            return false;

        var oneEditAway = typo.Candidates
            .Select(candidate => (candidate.Entity.CanonicalId,
                Key: candidate.MatchedKey ?? SymbolCatalogSnapshot.NormalizeIdentity(candidate.Entity.DisplaySymbol)))
            .Where(item => SymbolSimilarity.EditDistance(typed, item.Key) <= 1)
            .ToArray();
        return oneEditAway.Any(item => SymbolSimilarity.IsSingleConfusableEdit(typed, item.Key)) ||
               oneEditAway.Select(item => item.CanonicalId).Distinct().Count() == 1;
    }
}
