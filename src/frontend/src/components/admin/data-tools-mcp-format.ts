import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type { OpsTone } from "./data-ops-labels";

// Feature 204: labels and error text of «ابزارهای داده (MCP)».

export const MCP_PROFILE_LABELS: Record<string, string> = {
  "noavaran-demo": "دموی نوآوران امین",
  "internal-test": "آزمایش داخلی",
};

export const MCP_STATUS_LABELS: Record<string, { label: string; tone: OpsTone }> = {
  active: { label: "فعال", tone: "success" },
  expired: { label: "منقضی", tone: "warning" },
  revoked: { label: "باطل‌شده", tone: "danger" },
};

export const MCP_OUTCOME_LABELS: Record<string, { label: string; tone: OpsTone }> = {
  ok: { label: "موفق", tone: "success" },
  error: { label: "خطای ورودی", tone: "warning" },
  timeout: { label: "پایان مهلت", tone: "danger" },
  throttled: { label: "سقف روزانه", tone: "warning" },
  failed: { label: "خطای داخلی", tone: "danger" },
};

export const MCP_TOOLS = [
  "screen_market",
  "get_daily_bars",
  "get_market_day",
  "search_symbols",
  "describe_filter_language",
];

/** The API's 400 body is `{ error }`; other failures carry a problem document. */
export function describeMcpError(error: unknown): string {
  if (error instanceof FinancialCopilotApiError) {
    const detail = error.extensions.error;
    if (typeof detail === "string" && detail) return detail;
    if (error.status === 403) return "دسترسی مدیریت داده لازم است.";
    if (error.status === 404) return "این کلاینت پیدا نشد.";
  }
  return "درخواست انجام نشد؛ دوباره تلاش کنید.";
}
