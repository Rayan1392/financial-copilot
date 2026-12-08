import type {
  HelpDisposition,
  HelpLink,
  HelpTurn,
} from "@/integrations/financial-copilot/help-assistant";

/** Feature 194: one message of the helper conversation as the panel shows it. */
export type HelpMessage =
  | { id: string; role: "user"; text: string }
  | {
      id: string;
      role: "assistant";
      text: string;
      links: HelpLink[];
      disposition: HelpDisposition | null;
      interactionId: string | null;
      /** The question this answer replied to, for «پرسیدن در چت اصلی». */
      question: string;
      feedback: "up" | "down" | null;
      /** A fixed reply (limit, failure) that is not sent back to the model as history. */
      local?: boolean;
    };

export const HELP_TITLE = "دستیار راهنمای ساپیو";
export const HELP_SUBTITLE = "فقط دربارهٔ طرز استفاده از ساپیو";
export const HELP_MAX_QUESTION = 500;
/** Messages the browser sends back (the server keeps at most six too). */
export const HELP_HISTORY_SENT = 6;
/** Messages the panel keeps for this tab (Gate A D8: sessionStorage only). */
export const HELP_HISTORY_KEPT = 30;
export const HELP_STARTERS = [
  "برای اختیار معامله (آپشن) کدام قسمت ساپیو بروم؟",
  "چطور تلگرام را به حسابم وصل کنم؟",
  "اعتبار چطور کم می‌شود و از کجا اعتبار بخرم؟",
] as const;

const STORAGE_KEY = "sapio.help-assistant.v1";

/** The turns sent with the next question: the newest real exchanges, user first, no local fixed texts. */
export function historyToSend(messages: HelpMessage[]): HelpTurn[] {
  const turns: HelpTurn[] = messages
    .filter((message) => message.role === "user" || !message.local)
    .map((message) => ({ role: message.role, text: message.text }));
  const recent = turns.slice(-HELP_HISTORY_SENT);
  while (recent.length > 0 && recent[0].role !== "user") recent.shift();
  return recent;
}

export function readStoredConversation(scope: string | null): HelpMessage[] {
  if (!scope || typeof window === "undefined") return [];
  try {
    const raw = window.sessionStorage.getItem(STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw) as { scope?: string; messages?: HelpMessage[] };
    return parsed.scope === scope && Array.isArray(parsed.messages) ? parsed.messages : [];
  } catch {
    return [];
  }
}

export function storeConversation(scope: string | null, messages: HelpMessage[]) {
  if (!scope || typeof window === "undefined") return;
  try {
    if (messages.length === 0) window.sessionStorage.removeItem(STORAGE_KEY);
    else
      window.sessionStorage.setItem(
        STORAGE_KEY,
        JSON.stringify({ scope, messages: messages.slice(-HELP_HISTORY_KEPT) }),
      );
  } catch {
    // Private mode or a full store: the conversation simply is not kept.
  }
}

export const HELP_LIMIT_TEXT = {
  rate: "کمی آهسته‌تر؛ چند ثانیه بعد دوباره بپرسید.",
  failed: "پاسخ دریافت نشد. دوباره تلاش کنید یا راهنمای کامل ساپیو را ببینید.",
  off: "دستیار راهنما فعلاً خاموش است. راهنمای کامل ساپیو را ببینید.",
} as const;
