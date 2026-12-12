using FinancialCopilot.API.Security;
using FinancialCopilot.Application.DataTools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FinancialCopilot.API.Controllers;

/// <summary>
/// Feature 204: MCP Clients of the private Sapio MCP server and their call audit. The token is returned once, at
/// creation, and is never stored or logged in plain text.
/// </summary>
[ApiController]
[Route("api/v1/admin/data-tools")]
[Authorize(Policy = AuthorizationPolicies.DataAdmin)]
public sealed class AdminDataToolsController(
    McpClientAdministration administration,
    IMcpCallAudit audit,
    ILogger<AdminDataToolsController> logger) : ControllerBase
{
    public sealed record McpClientView(
        Guid Id,
        string Name,
        string Profile,
        string TokenPrefix,
        DateTimeOffset CreatedAt,
        string CreatedBy,
        DateTimeOffset ExpiresAt,
        DateTimeOffset? RevokedAt,
        string? RevokedBy,
        int RequestsPerMinute,
        int CallsPerDay,
        int MaxConcurrent,
        DateTimeOffset? LastUsedAt,
        string Status);

    [HttpGet("mcp-clients")]
    public async Task<ActionResult<IReadOnlyList<McpClientView>>> ListClients(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return Ok((await administration.ListAsync(cancellationToken)).Select(client => View(client, now)).ToList());
    }

    /// <summary>Creates a client; 201 with <c>token</c> (shown once), 400 on invalid input.</summary>
    [HttpPost("mcp-clients")]
    public async Task<ActionResult> CreateClient([FromBody] CreateMcpClientRequest request, CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        var result = await administration.CreateAsync(request, actor, cancellationToken);
        if (result.Client is null)
            return BadRequest(new { error = result.Error });
        logger.LogInformation("Admin {Actor} created MCP client {ClientId} ({Name}, profile {Profile}).",
            actor, result.Client.Id, result.Client.Name, result.Client.Profile);
        return StatusCode(StatusCodes.Status201Created, new { client = View(result.Client, DateTimeOffset.UtcNow), token = result.Token });
    }

    /// <summary>Revokes a client at once; 204, or 404 when unknown.</summary>
    [HttpDelete("mcp-clients/{id:guid}")]
    public async Task<ActionResult> RevokeClient(Guid id, CancellationToken cancellationToken)
    {
        var actor = User.Identity?.Name ?? "unknown";
        if (!await administration.RevokeAsync(id, actor, cancellationToken))
            return NotFound(new { error = "No such MCP client." });
        logger.LogInformation("Admin {Actor} revoked MCP client {ClientId}.", actor, id);
        return NoContent();
    }

    [HttpGet("mcp-calls")]
    public async Task<ActionResult<McpCallPage>> ListCalls(
        [FromQuery] Guid? clientId,
        [FromQuery] string? tool,
        [FromQuery] string? outcome,
        [FromQuery] DateTimeOffset? from,
        [FromQuery] DateTimeOffset? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        Ok(await audit.ListAsync(new McpCallQuery(clientId, tool, outcome, from, to, page, pageSize), cancellationToken));

    private static McpClientView View(McpClient client, DateTimeOffset now) => new(
        client.Id, client.Name, client.Profile, client.TokenPrefix, client.CreatedAt, client.CreatedBy, client.ExpiresAt,
        client.RevokedAt, client.RevokedBy, client.RequestsPerMinute, client.CallsPerDay, client.MaxConcurrent,
        client.LastUsedAt,
        client.RevokedAt is not null ? "revoked" : client.ExpiresAt <= now ? "expired" : "active");
}
