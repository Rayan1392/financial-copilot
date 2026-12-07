using FinancialCopilot.Application.FinancialData.Options.Analytics;

namespace FinancialCopilot.Application.AI.Orchestration;

/// <summary>
/// Feature 173: the last line of every option text answer, pointing to the public options guide
/// (<c>/options-guide</c>). The address comes from <c>OptionAnswers:GuideUrl</c>; when it is empty no line is added,
/// so the text is unchanged. The section anchors are pinned with the frontend's card links
/// (<c>src/frontend/src/lib/options-guide/navigation.ts</c>); a test on each side holds the same list.
/// </summary>
public static class OptionGuideLine
{
    public const string Label = "راهنما و آموزش اختیار معامله";

    /// <summary>Section of the option comparison answer (Feature 168): buying the share through a call.</summary>
    public const string ComparisonAnchor = "buying-through-options";

    /// <summary>Section of the contract analysis answer (Feature 170): theoretical value and Greeks.</summary>
    public const string ContractAnalysisAnchor = "black-scholes";

    /// <summary>Section of the underlying volatility answer (Feature 170, IV history of Feature 172).</summary>
    public const string VolatilityAnchor = "implied-volatility";

    /// <summary>Section of the scenario answer (Feature 171).</summary>
    public const string ScenarioAnchor = "scenarios";

    /// <summary>Section of the screen answer (Feature 172).</summary>
    public const string ScreenAnchor = "screening";

    /// <summary>Section of the hedge answer (Feature 188 part B): protecting a holding with puts.</summary>
    public const string HedgeAnchor = "protective-put";

    /// <summary>Every anchor a card or text links to, in a fixed order.</summary>
    public static IReadOnlyList<string> Anchors { get; } =
        [ComparisonAnchor, ContractAnalysisAnchor, VolatilityAnchor, ScenarioAnchor, ScreenAnchor, HedgeAnchor];

    public static string AnchorFor(OptionAnalyticsKind kind) => kind switch
    {
        OptionAnalyticsKind.ContractAnalysis => ContractAnalysisAnchor,
        OptionAnalyticsKind.Volatility => VolatilityAnchor,
        OptionAnalyticsKind.Scenario => ScenarioAnchor,
        OptionAnalyticsKind.Screen => ScreenAnchor,
        // Feature 188 part A: which symbols have options is introduced in the comparison section.
        OptionAnalyticsKind.Underlyings => ComparisonAnchor,
        OptionAnalyticsKind.Hedge => HedgeAnchor,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No guide section for this option analytics kind.")
    };

    /// <summary>«راهنما و آموزش اختیار معامله: https://…/options-guide#greeks», or null without an address.</summary>
    public static string? Line(string? guideUrl, string? anchor = null)
    {
        if (string.IsNullOrWhiteSpace(guideUrl))
            return null;
        var address = anchor is null ? guideUrl.Trim() : $"{guideUrl.Trim()}#{anchor}";
        return $"{Label}: {address}";
    }

    /// <summary>The text followed by a blank line and the guide line; the text itself when no address is set.</summary>
    public static string Append(string text, string? guideUrl, string? anchor = null) =>
        Line(guideUrl, anchor) is { } line ? $"{text.TrimEnd()}\n\n{line}" : text;
}
