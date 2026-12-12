import { financialCopilotApi } from "./api-client";

// Feature 204: MCP Clients of the private Sapio MCP server and their call audit (api/v1/admin/data-tools).

export type McpClientStatus = "active" | "expired" | "revoked";
export type McpProfile = "noavaran-demo" | "internal-test";

export type McpClientView = {
  id: string;
  name: string;
  profile: McpProfile | string;
  tokenPrefix: string;
  createdAt: string;
  createdBy: string;
  expiresAt: string;
  revokedAt: string | null;
  revokedBy: string | null;
  requestsPerMinute: number;
  callsPerDay: number;
  maxConcurrent: number;
  lastUsedAt: string | null;
  status: McpClientStatus | string;
};

export type CreateMcpClientInput = {
  name: string;
  profile: McpProfile;
  expiryDays?: number;
  requestsPerMinute?: number;
  callsPerDay?: number;
  maxConcurrent?: number;
};

/** The token is returned only here, once. */
export type CreatedMcpClient = { client: McpClientView; token: string };

export type McpToolCall = {
  id: number;
  clientId: string;
  clientName: string;
  tool: string;
  argumentSummary: string;
  calledAt: string;
  durationMs: number;
  rows: number | null;
  outcome: "ok" | "error" | "timeout" | "throttled" | "failed" | string;
  errorCode: string | null;
  correlationId: string;
};

export type McpCallPage = { items: McpToolCall[]; total: number; page: number; pageSize: number };

export type McpCallQuery = {
  clientId?: string;
  tool?: string;
  outcome?: string;
  page?: number;
  pageSize?: number;
};

const base = "/api/v1/admin/data-tools";

export function listMcpClients(): Promise<McpClientView[]> {
  return financialCopilotApi<McpClientView[]>(`${base}/mcp-clients`);
}

export function createMcpClient(input: CreateMcpClientInput): Promise<CreatedMcpClient> {
  return financialCopilotApi<CreatedMcpClient>(`${base}/mcp-clients`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(input),
  });
}

export function revokeMcpClient(id: string): Promise<void> {
  return financialCopilotApi<void>(`${base}/mcp-clients/${encodeURIComponent(id)}`, {
    method: "DELETE",
  });
}

export function listMcpCalls(query: McpCallQuery = {}): Promise<McpCallPage> {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== "") params.set(key, String(value));
  }
  return financialCopilotApi<McpCallPage>(`${base}/mcp-calls?${params}`);
}
