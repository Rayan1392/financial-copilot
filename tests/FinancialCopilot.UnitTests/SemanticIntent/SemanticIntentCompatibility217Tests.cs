using System.Security.Cryptography;
using System.Text;
using FinancialCopilot.Application.AI.SemanticIntent;
using FinancialCopilot.Application.AI.SemanticIntent.Packs.Options;

namespace FinancialCopilot.UnitTests.SemanticIntent;

/// <summary>
/// Feature 217 task 2.5: the front door changes nothing Feature 196 sends to the model. The options pack's prompt, schema
/// and user message are pinned by hash, taken on develop before Feature 217; a change here must be deliberate.
/// </summary>
public sealed class SemanticIntentCompatibility217Tests
{
    [Fact]
    public void OptionsPack_PromptSchemaAndUserMessage_AreUnchanged()
    {
        var pack = new OptionsIntentPack();
        Assert.Equal("192d5a83e1d02494f6e70494b5e2831466ba4d99c7407886d51ee5a258ce6992", Hash(IntentSchemaBuilder.SystemPrompt(pack, 8)));
        Assert.Equal("8bdef2cab613b46f60ed5d52dd1ad88402eebea9a930e0863e2c0fc77fe28a6e", Hash(IntentSchemaBuilder.Schema(pack, 8)));
        Assert.Equal("bb1c7901973a3e60b05771f9ec6839b60a885253100ca23cfc050db2342df9ec", Hash(IntentSchemaBuilder.UserMessage("اختیار خرید اهرم ۲۰۰ درصد", new DateOnly(2026, 12, 8), null, [])));
        Assert.Equal("SemanticIntent_options_v" + IntentEnvelope.CurrentSchemaVersion, IntentSchemaBuilder.ContractName(pack));
    }

    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n")))).ToLowerInvariant();
}
