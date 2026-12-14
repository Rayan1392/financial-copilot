namespace FinancialCopilot.McpServer;

/// <summary>Settings of the MCP host (section <c>DataTools:Mcp</c>; env <c>DataTools__Mcp__*</c>).</summary>
public sealed class McpHostOptions
{
    public const string SectionName = "DataTools:Mcp";

    /// <summary>Kill switch (design §9): false → <c>/mcp</c> answers 503 and nothing is served.</summary>
    public bool Enabled { get; set; }

    /// <summary>Connection for market reads; a read-only role in production. Empty → the main connection string.</summary>
    public string? ReadConnectionString { get; set; }

    /// <summary>Requests in flight across all clients; above it → 429.</summary>
    public int GlobalMaxConcurrent { get; set; } = 8;

    public int ToolTimeoutSeconds { get; set; } = 5;

    public int ScreenTimeoutSeconds { get; set; } = 8;

    /// <summary>Codal / Noavaran tools (phase 2): their chat use cases read more and are slower on a cold cache.</summary>
    public int CodalTimeoutSeconds { get; set; } = 15;

    public int AuditRetentionDays { get; set; } = 90;

    /// <summary>Largest request body accepted on <c>/mcp</c>.</summary>
    public int MaxRequestBodyBytes { get; set; } = 64 * 1024;
}
