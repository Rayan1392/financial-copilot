using FinancialCopilot.Application.AI.Orchestration;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// Feature 196 design §3.3 (OQ-461): the second entry. A model-visible capability with no executor of its own: when the
/// general interpretation picks it, the dialogue gate hands the original message to the options pack. Registered only
/// while <c>SemanticIntent:Mode</c> is Canary or Primary, so Off and Shadow leave the interpretation prompt unchanged.
/// </summary>
public static class OptionsDomainHandover
{
    public const string Code = "options_domain";

    /// <summary>Feature 196 slice 2's capability (contract selection); reserved here so the detector knows its follow-ups.</summary>
    public const string SelectionCode = OptionAnalyticsCapability.SelectionCode;

    public static bool Registered(SemanticIntentMode mode) => mode is SemanticIntentMode.Canary or SemanticIntentMode.Primary;

    /// <summary>
    /// The catalog plus the handover entry when <paramref name="mode"/> registers it. The entry reuses Feature 168's route
    /// metadata (the gate replaces it before execution) and is never offered in guidance.
    /// </summary>
    public static IReadOnlyCollection<CapabilityDefinition> WithHandover(
        IReadOnlyCollection<CapabilityDefinition> catalog, SemanticIntentMode mode)
    {
        if (!Registered(mode) || catalog.Any(definition => definition.Code == Code))
            return catalog;
        var template = catalog.FirstOrDefault(definition => definition.Code == OptionComparisonCapability.Code);
        if (template is null)
            return catalog;
        var handover = template with
        {
            Code = Code,
            GateRoutedOnly = false,
            RewriteHints = null,
            PrecedenceGroup = "options-domain",
            SuggestionPolicy = new SuggestionPolicy(false),
            RequiredSlots = [],
            OptionalSlots = template.RequiredSlots.Select(slot => slot with { Required = false }).Concat(template.OptionalSlots).ToArray(),
            Aliases =
            [
                new LocalizedAlias("fa", "پرسش دربارهٔ اختیار معامله: زنجیره، انتخاب قرارداد، اندازهٔ موقعیت، سناریو، پوشش ریسک، کاورد کال، اعمال یا فروش"),
                new LocalizedAlias("en", "options question: chain, contract choice, position size, scenario, hedge, covered call, exercise or sell")
            ],
            Examples =
            [
                new LocalizedExample("fa", "با سرمایهٔ یک میلیارد تومان کدام قرارداد اختیار خرید اهرم مناسب است"),
                new LocalizedExample("en", "which call option of a share fits a budget")
            ]
        };
        return [.. catalog, handover];
    }
}
