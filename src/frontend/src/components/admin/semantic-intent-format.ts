import type { AdminSemanticIntentDay } from "@/integrations/financial-copilot/admin-client";

// Feature 196 task 10.1: labels and totals of the admin tab «درک پرسش اختیار» (semantic-intent-panel.tsx).

export const SEMANTIC_INTENT_ENTRIES: Record<string, string> = {
  Detector: "تشخیص مستقیم",
  Handover: "تحویل از تفسیر عمومی",
  FollowUp: "پرسش پیگیری",
};

export const SEMANTIC_INTENT_PATHS: Record<string, string> = {
  None: "بدون مدل",
  Llm: "مدل (یک‌جا)",
  LlmChunked: "مدل (چندتکه)",
  Deterministic: "خوانش قطعی",
  Mixed: "ترکیبی",
};

export const SEMANTIC_INTENT_OUTCOMES: Record<string, string> = {
  FastPath: "مسیر سریع",
  ShadowQueued: "سایه",
  ShadowDropped: "سایه (جا نشد)",
  Planned: "برنامه ساخته شد",
};

/** Totals of the summary rows, for the tiles above the table. */
export function semanticIntentTotals(days: AdminSemanticIntentDay[]) {
  return days.reduce(
    (total, row) => ({
      turns: total.turns + row.turns,
      llmCalls: total.llmCalls + row.llmCalls,
      failedCalls: total.failedCalls + row.failedCalls,
      fallbacks: total.fallbacks + row.fallbacks,
      costUsd: total.costUsd + row.costUsd,
      chunkedTurns: total.chunkedTurns + (row.chunked ? row.turns : 0),
    }),
    { turns: 0, llmCalls: 0, failedCalls: 0, fallbacks: 0, costUsd: 0, chunkedTurns: 0 },
  );
}
