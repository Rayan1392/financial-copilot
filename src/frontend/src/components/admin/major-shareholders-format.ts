import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { faDigits } from "./data-ops-labels";

// Feature 181: text helpers of the major shareholders admin page.

export const SHAREHOLDERS_SWITCH_KEY = "TsetmcShareholders__Enabled";

const persianDays: Record<string, string> = {
  Saturday: "شنبه",
  Sunday: "یکشنبه",
  Monday: "دوشنبه",
  Tuesday: "سه‌شنبه",
  Wednesday: "چهارشنبه",
  Thursday: "پنجشنبه",
  Friday: "جمعه",
};

/** «Saturday 19:00» → «شنبه ۱۹:۰۰». */
export function scheduleSlotLabel(slot: string) {
  const [day, time] = slot.split(" ");
  return `${persianDays[day] ?? day} ${faDigits(time ?? "")}`.trim();
}

/** The backend answers refusals with `{ error }`, which the shared helper does not read; the status says enough. */
export function describeShareholdersError(error: unknown): string {
  if (error instanceof FinancialCopilotApiError) {
    if (error.status === 409)
      return `دریافت سهامداران عمده خاموش است (${SHAREHOLDERS_SWITCH_KEY}) یا اجرای دیگری در حال شروع است.`;
    if (error.status === 404) return "این نماد سهم عادیِ فعال در فهرست نمادها نیست.";
    if (error.status === 503)
      return "TSETMC پاسخ نداد؛ اجرا در فهرست اجراها ثبت شد. چند دقیقه بعد دوباره امتحان کنید.";
    return `${error.message} (HTTP ${error.status})`;
  }
  return error instanceof Error ? error.message : "درخواست ناموفق بود.";
}
