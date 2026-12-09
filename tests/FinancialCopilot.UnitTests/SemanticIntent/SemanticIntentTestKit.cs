using System.Text.Json;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>Feature 196 test kit: a scripted extractor (never a real model), a telemetry recorder and JSON builders.</summary>
internal static class SemanticIntentTestKit
{
    public static readonly DateOnly Today = new(2026, 12, 8);

    public static IntentTurnContext Turn(string message, string? active = null, string? frame = null, bool gateMatched = false, bool handover = false) =>
        new(message, "corr-196", Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.NewGuid(), Today, active, frame, gateMatched, handover);

    public static object Field(string name, string status = "stated", string? text = null, string? value = null, string? evidence = null, string? role = null) =>
        new Dictionary<string, object?> { ["name"] = name, ["status"] = status, ["text"] = text, ["value"] = value, ["evidence"] = evidence, ["role"] = role };

    public static object Intent(string type, string role = "primary", object[]? parameters = null, string[]? inherits = null) =>
        new Dictionary<string, object?> { ["type"] = type, ["role"] = role, ["params"] = parameters ?? [], ["inherits_shared"] = inherits ?? [] };

    public static string Envelope(object[] intents, object[]? shared = null, bool moreIntents = false, bool truncated = false,
        bool followUp = false, string[]? changes = null, string[]? unsupported = null, decimal confidence = 0.9m) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["schema_version"] = "1",
            ["intents"] = intents,
            ["shared"] = shared ?? [],
            ["overflow"] = new Dictionary<string, object> { ["more_intents"] = moreIntents, ["truncated_output"] = truncated },
            ["follow_up"] = new Dictionary<string, object> { ["is_follow_up"] = followUp, ["changes"] = changes ?? [] },
            ["unsupported_parts"] = unsupported ?? [],
            ["confidence"] = confidence
        });

    public static SemanticIntentCoordinator Coordinator(
        SemanticIntentOptions options,
        ScriptedExtractor? extractor,
        out RecordingTelemetry telemetry,
        out SemanticIntentShadowQueue queue,
        TimeProvider? time = null)
    {
        telemetry = new RecordingTelemetry();
        queue = new SemanticIntentShadowQueue(options);
        return new SemanticIntentCoordinator(
            options,
            new IntentDomainPackRegistry([new OptionsIntentPack()]),
            new SemanticIntentCircuit(options, time ?? TimeProvider.System),
            queue,
            extractor,
            telemetry);
    }
}

internal sealed class RecordingTelemetry : ISemanticIntentTelemetrySink
{
    public List<SemanticIntentTelemetry> Records { get; } = [];

    public void Record(SemanticIntentTelemetry telemetry)
    {
        lock (Records) Records.Add(telemetry);
    }
}

/// <summary>Returns the scripted responses in order; a response may be a JSON text, an exception or a delay.</summary>
internal sealed class ScriptedExtractor(params object[] script) : IIntentExtractor
{
    private int _next;

    public List<IntentExtractionRequest> Requests { get; } = [];

    public async Task<IntentExtractionResult> ExtractAsync(IntentExtractionRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var step = script.Length == 0 ? null : script[Math.Min(_next++, script.Length - 1)];
        switch (step)
        {
            case TimeSpan delay:
                await Task.Delay(delay, cancellationToken);
                return Result("{}");
            case Exception exception:
                throw exception;
            case string json:
                return Result(json);
            default:
                return Result(null);
        }
    }

    private static IntentExtractionResult Result(string? json) =>
        new(json, new IntentCallUsage("OpenAI", "gpt-6-luna", 1500, 200, 1200, TimeSpan.FromMilliseconds(300)));
}
