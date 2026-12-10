import { financialCopilotApi } from "./api-client";

/** Feature 194 «دستیار راهنمای ساپیو»: separate from the chat API; free; signed-in users only (status is public). */
export type HelpDisposition = "Answered" | "NotInGuide" | "AskMainChat" | "OffTopic";
export type HelpTurn = { role: "user" | "assistant"; text: string };
export type HelpLink = { label: string; path: string };
/** `starters`: the panel's sample questions, answered by the server with fixed texts (no model call). */
export type HelpStatus = { enabled: boolean; remainingToday: number; starters?: string[] };
export type HelpAnswer = {
  interactionId: string;
  answer: string;
  disposition: HelpDisposition | null;
  links: HelpLink[];
  remainingToday: number;
  limit: "daily" | "global" | null;
};
export type HelpChannel = "web" | "mobile";

const base = "/api/ai/v1/help";

export const helpAssistantApi = {
  status: (signal?: AbortSignal) =>
    financialCopilotApi<HelpStatus>(`${base}/status`, { signal, cache: "no-store" }),
  ask: (question: string, history: HelpTurn[], channel: HelpChannel, signal?: AbortSignal) =>
    financialCopilotApi<HelpAnswer>(`${base}/ask`, {
      method: "POST",
      cache: "no-store",
      signal,
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ question, history, channel }),
    }),
  feedback: (interactionId: string, helpful: boolean) =>
    financialCopilotApi<void>(`${base}/feedback`, {
      method: "POST",
      cache: "no-store",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ interactionId, helpful }),
    }),
};
