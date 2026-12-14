extern alias McpServer;

using System.Text.Json;
using FinancialCopilot.Application.DataTools;
using McpHostOptions = McpServer::FinancialCopilot.McpServer.McpHostOptions;
using PersianLettersStringConverter = McpServer::FinancialCopilot.McpServer.PersianLettersStringConverter;
using SapioMcpHost = McpServer::SapioMcpHost;
using ToolCallGuard = McpServer::FinancialCopilot.McpServer.ToolCallGuard;

namespace FinancialCopilot.IntegrationTests;

/// <summary>Feature 204 phase-2 fixes on the MCP host: per-tool time limits and Persian letters in every answer.</summary>
public sealed class DataTools204McpHostRulesTests
{
    [Fact]
    public void CodalTools_GetTheirOwnTimeLimit()
    {
        var options = new McpHostOptions();
        Assert.Equal(options.ScreenTimeoutSeconds, ToolCallGuard.TimeoutSeconds(DataToolCatalog.ScreenMarket, options));
        Assert.Equal(options.ToolTimeoutSeconds, ToolCallGuard.TimeoutSeconds(DataToolCatalog.GetDailyBars, options));
        Assert.All(DataToolCatalog.Phase2Codal, tool =>
            Assert.Equal(options.CodalTimeoutSeconds, ToolCallGuard.TimeoutSeconds(tool.Name, options)));
        Assert.True(options.CodalTimeoutSeconds > options.ToolTimeoutSeconds);
    }

    [Fact]
    public void Answers_LeaveWithPersianYehAndKeheh()
    {
        var serializer = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new PersianLettersStringConverter() } };
        var json = JsonSerializer.Serialize(new { symbol = "عيار", name = "صندوق سرمايه كالايي", missing = (string?)null }, serializer);
        var back = JsonDocument.Parse(json).RootElement;
        Assert.Equal("عیار", back.GetProperty("symbol").GetString());
        Assert.Equal("صندوق سرمایه کالایی", back.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, back.GetProperty("missing").ValueKind);
    }

    [Fact]
    public void Answers_CarryPersianLettersUnescaped()
    {
        var json = JsonSerializer.Serialize(
            new { name = "فولاد مبارکه اصفهان", note = "a < b & c" }, SapioMcpHost.CreateToolSerializer());
        Assert.Contains("فولاد مبارکه اصفهان", json);
        Assert.DoesNotContain("\\u06", json);
        Assert.DoesNotContain("<", json);
        Assert.Equal("a < b & c", JsonDocument.Parse(json).RootElement.GetProperty("note").GetString());
    }
}
