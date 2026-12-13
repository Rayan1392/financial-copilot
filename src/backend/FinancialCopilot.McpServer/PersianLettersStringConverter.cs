using System.Text.Json;
using System.Text.Json.Serialization;
using FinancialCopilot.Application.DataTools;

namespace FinancialCopilot.McpServer;

/// <summary>
/// Every string an MCP answer carries leaves with Persian «ی/ک» (stored Codal and TSETMC text often has Arabic «ي/ك»),
/// so a client that quotes a symbol back gets the spelling users type. Reading is unchanged: tools normalize input.
/// </summary>
public sealed class PersianLettersStringConverter : JsonConverter<string>
{
    public override bool HandleNull => false;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(DataToolText.PersianLetters(value));
}
