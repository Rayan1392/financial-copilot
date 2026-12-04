using FinancialCopilot.Application.FinancialData.FundPortfolio.MonthlyImport;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>BUG-100: a fund close to a mistyped name. <c>Alias</c> is the catalog name the user is offered.</summary>
public sealed record FundNameChoice(Guid FundId, string Alias, string DisplayName, decimal Score);

/// <summary>BUG-100: the fund a mistyped name was corrected to, or the funds offered for it (best first).</summary>
public sealed record FundNameCorrectionResult(FundAliasEntry? Corrected, IReadOnlyList<FundNameChoice> Choices);

/// <summary>
/// BUG-100: a mistyped fund name is read like a mistyped symbol (Feature 178). <see cref="SymbolCorrectionPolicy"/>
/// decides, over the fund aliases, whether one fund is a clear typing slip (corrected, with the notice) or several are
/// close (asked as "did you mean"); the candidates pass the same similarity threshold and count as the symbol
/// candidates. Names are compared without spaces, so «اهرمی کاریزما» and «اهرمیکاریزما» are one name.
/// </summary>
public static class FundNameCorrection
{
    /// <summary>The owner's limit for fund choices (2026-12-04); the Feature 178 setting can only lower it.</summary>
    public const int MaxChoices = 3;

    private const string FundEntityType = "Fund";

    /// <summary>Null when no fund is close enough: the message keeps the route it has without this answer.</summary>
    public static FundNameCorrectionResult? Find(
        string typedName,
        IReadOnlyList<FundAliasEntry> funds,
        CanonicalEntityResolutionOptions options)
    {
        var typed = Compact(typedName);
        // As for symbols (Feature 178 grounding), a word shorter than a correctable one is never a typo candidate.
        if (typed.Length < SymbolCorrectionPolicy.MinimumTypedLength) return null;

        var names = funds
            .SelectMany(fund => fund.Aliases.Select(alias => new CorrectionName<Guid>(fund.FundId, Compact(alias), 0)))
            .Where(name => name.Normalized.Length > 0);
        var decision = SymbolCorrectionPolicy.Decide(typed, names, options.AutoCorrectEnabled);
        switch (decision.Decision)
        {
            case SymbolCorrectionDecision.Accept:
                return new FundNameCorrectionResult(funds.First(fund => fund.FundId == decision.Accepted), []);
            case SymbolCorrectionDecision.Ask:
                var choices = funds
                    .Select(fund => BestAlias(typed, fund))
                    .Where(choice => choice is not null && choice.Score >= options.FuzzyCandidateThreshold)
                    .Select(choice => choice!)
                    .OrderByDescending(choice => choice.Score)
                    .ThenBy(choice => choice.DisplayName, StringComparer.Ordinal)
                    .Take(Math.Clamp(options.MaxTypoCandidates, 1, MaxChoices))
                    .ToArray();
                return choices.Length > 0 ? new FundNameCorrectionResult(null, choices) : null;
            default:
                return null;
        }
    }

    /// <summary>
    /// The frame of a mistyped fund name carries the facts of a mistyped symbol (Feature 178): the corrected name for
    /// the notice, or the typed name with its candidates for the "did you mean" reply and buttons. Each button sends the
    /// user's question with the typed name replaced by the fund's catalog name. Any other frame is returned unchanged.
    /// </summary>
    public static ValidatedQueryFrame ApplyTo(ValidatedQueryFrame frame, FundPortfolioRequest? request)
    {
        if (request?.TypedName is not { } typed || frame.CapabilityCode != FundPortfolioCapability.Code) return frame;
        return request.IsChoice
            ? frame with
            {
                EntityCandidates = request.Choices!.Select(ToCandidate).ToArray(),
                TypedEntityMention = typed,
                EntityCorrection = null
            }
            : frame with { EntityCorrection = new EntityCorrection(typed, request.FundName, request.FundName) };
    }

    /// <summary>The "did you mean" sentence of a mistyped fund name; the funds are the buttons under it.</summary>
    public static string DidYouMean(string typedName, string language) =>
        language == "fa"
            ? $"صندوق «{typedName}» را پیدا نکردم. منظورتان یکی از این صندوق‌هاست؟"
            : $"I could not find the fund \"{typedName}\". Did you mean one of these?";

    /// <summary>A name as the fund rules read it (<see cref="OptionComparisonIntentRules.Tokens"/>), without spaces.</summary>
    public static string Compact(string name) => string.Concat(OptionComparisonIntentRules.Tokens(name));

    private static FundNameChoice? BestAlias(string typed, FundAliasEntry fund)
    {
        FundNameChoice? best = null;
        foreach (var alias in fund.Aliases)
        {
            var score = SymbolSimilarity.Score(typed, Compact(alias));
            if (best is null || score > best.Score)
                best = new FundNameChoice(fund.FundId, string.Join(' ', OptionComparisonIntentRules.Tokens(alias)), fund.DisplayName, score);
        }

        return best;
    }

    private static EntityResolutionCandidate ToCandidate(FundNameChoice choice) =>
        new(new CanonicalQueryEntity(choice.FundId, choice.Alias, choice.DisplayName, FundEntityType, EntityResolutionMatchKinds.FuzzyCandidate),
            choice.Score,
            EntityResolutionMatchKinds.FuzzyCandidate,
            Compact(choice.Alias));
}
