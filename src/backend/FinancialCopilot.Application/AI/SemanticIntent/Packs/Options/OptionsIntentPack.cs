using FinancialCopilot.Application.AI.SemanticIntent;

namespace FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

/// <summary>
/// Feature 196: the options domain pack, the only pack of this feature (owner item 9). It plugs the options detector,
/// schema, rules, plan builder, frame and fallback into the domain-free Semantic Intent Layer.
/// </summary>
public sealed class OptionsIntentPack : IIntentDomainPack
{
    public const string PackCode = "options";

    public string Code => PackCode;

    public IReadOnlyList<IntentTypeSpec> IntentTypes => OptionIntentParameters.Types;

    public IReadOnlyList<IntentParameterSpec> Parameters => OptionIntentParameters.All;

    public string PromptGuide => OptionIntentParameters.PromptGuide;

    public IntentDetection Detect(IntentTurnContext turn) => OptionDomainDetector.Detect(turn);

    public IntentEnvelope ExtractDeterministic(string text, IntentTurnContext turn) => OptionDeterministicExtractor.Extract(text, turn);

    public IntentPackReading Validate(IntentEnvelope envelope, IntentTurnContext turn, IList<IntentDroppedField> dropped) =>
        OptionsReadingRules.Read(envelope, turn, dropped);

    public IntentPlan BuildPlan(IntentPackReading reading, IntentTurnContext turn, int executionLimit) =>
        reading is OptionsReading options
            ? OptionPlanBuilder.Build(options, turn, executionLimit, [])
            : throw new ArgumentException("The options pack plans only its own reading.", nameof(reading));
}
