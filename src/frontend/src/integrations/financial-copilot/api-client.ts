import { apiUrl, getAccessToken } from "./auth";

export class FinancialCopilotApiError extends Error {
  constructor(
    message: string,
    public readonly status: number,
    public readonly type?: string,
    public readonly correlationId?: string,
    /** Stable refusal code of the problem details, when the endpoint sends one (for example `MONTH_EXISTS`). */
    public readonly code?: string,
    /** Every other member of the problem details (for example `existingFundId` of `FUND_EXISTS`). */
    public readonly extensions: Record<string, unknown> = {},
  ) {
    super(message);
  }
}

export async function financialCopilotApi<T>(path: string, init: RequestInit = {}): Promise<T> {
  const token = await getAccessToken();
  const headers = new Headers(init.headers);
  if (token) headers.set("Authorization", `Bearer ${token}`);
  headers.set("X-Correlation-Id", crypto.randomUUID());

  const response = await fetch(apiUrl(path), {
    ...init,
    credentials: "include",
    headers,
  });
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new FinancialCopilotApiError(
      problem?.detail ?? problem?.title ?? "FinancialCopilot API request failed.",
      response.status,
      problem?.type,
      problem?.correlationId,
      typeof problem?.code === "string" ? problem.code : undefined,
      problem && typeof problem === "object" ? (problem as Record<string, unknown>) : {},
    );
  }
  return response.status === 204 ? (undefined as T) : response.json();
}

/** A binary download (for example a CSV export) from the API, with the same auth and error handling. */
export async function financialCopilotBlob(path: string, init: RequestInit = {}): Promise<Blob> {
  const token = await getAccessToken();
  const headers = new Headers(init.headers);
  if (token) headers.set("Authorization", `Bearer ${token}`);
  headers.set("X-Correlation-Id", crypto.randomUUID());
  const response = await fetch(apiUrl(path), { ...init, credentials: "include", headers });
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new FinancialCopilotApiError(
      problem?.detail ?? problem?.title ?? "FinancialCopilot API request failed.",
      response.status,
      problem?.type,
      problem?.correlationId,
    );
  }
  return response.blob();
}
