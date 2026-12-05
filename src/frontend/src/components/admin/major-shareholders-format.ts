import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type { ShareholderBackfill, ShareholderRun } from "@/integrations/financial-copilot/shareholders-admin-client";
import { faDigits, faNumber } from "./data-ops-labels";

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

/** Change «schedule-retry»: the follow-up rule under the slot list; null when follow-ups are off. */
export function scheduleRetryLabel(minutes: number | null | undefined) {
  if (!minutes || minutes <= 0) return null;
  return `اگر نوبتی دادهٔ تازه پیدا نکند، هر ${faDigits(String(minutes))} دقیقه تا ساعت ۲۴ همان روز دوباره تلاش می‌شود؛ با اولین دریافت موفق تا نوبت بعد متوقف می‌شود.`;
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

// Change «history-backfill»: depth choices and the estimate shown before a backfill starts.

export const BACKFILL_DEPTHS = [45, 90, 180, 365] as const;

/** Queued or running: the page follows its progress and offers no second start. */
export function isBackfillActive(backfill: ShareholderBackfill | null | undefined) {
  return backfill?.run.status === "Queued" || backfill?.run.status === "Running";
}

export function backfillDepthLabel(days: number) {
  return days === 45 ? "۴۵ روز (حدود ۳۰ روز معاملاتی)" : `${faNumber(days)} روز`;
}

/** Time TSETMC took to answer one dated request when the service was probed (2026-12-03), rounded up. */
const ANSWER_MILLISECONDS = 150;

export type BackfillEstimate = {
  minRequests: number;
  maxRequests: number;
  minSeconds: number;
  maxSeconds: number;
};

/**
 * Five sessions a week. One request brings two consecutive sessions at best and one at worst, plus the first request
 * of each share. Shares that already reach back cost nothing, so this is the upper range.
 */
export function backfillEstimate(
  days: number,
  shares: number,
  delayMilliseconds: number,
): BackfillEstimate {
  const sessions = Math.round((days * 5) / 7);
  const secondsPerRequest = (delayMilliseconds + ANSWER_MILLISECONDS) / 1000;
  const minRequests = shares * (Math.ceil(sessions / 2) + 1);
  const maxRequests = shares * (sessions + 1);
  return {
    minRequests,
    maxRequests,
    minSeconds: minRequests * secondsPerRequest,
    maxSeconds: maxRequests * secondsPerRequest,
  };
}

const oneDecimal = (value: number) => value.toLocaleString("fa-IR", { maximumFractionDigits: 1 });

/** «حدود ۱۲ تا ۲۳ هزار درخواست · ۱٫۵ تا ۲٫۹ ساعت». */
export function backfillEstimateText(estimate: BackfillEstimate) {
  const requests =
    estimate.maxRequests >= 10_000
      ? `${faNumber(Math.round(estimate.minRequests / 1000))} تا ${faNumber(Math.round(estimate.maxRequests / 1000))} هزار درخواست`
      : `${faNumber(estimate.minRequests)} تا ${faNumber(estimate.maxRequests)} درخواست`;
  const time =
    estimate.maxSeconds < 90
      ? "کمتر از دو دقیقه"
      : estimate.maxSeconds < 5400
        ? `${faNumber(Math.max(1, Math.round(estimate.minSeconds / 60)))} تا ${faNumber(Math.round(estimate.maxSeconds / 60))} دقیقه`
        : `${oneDecimal(estimate.minSeconds / 3600)} تا ${oneDecimal(estimate.maxSeconds / 3600)} ساعت`;
  return `حدود ${requests} · ${time}`;
}

/** The backfill routes answer refusals with a status; each action has its own reading of 409. */
export function describeBackfillError(error: unknown, action: "start" | "stop" | "resume"): string {
  if (error instanceof FinancialCopilotApiError) {
    if (error.status === 400) return "این عمق دریافت مجاز نیست.";
    if (error.status === 409 && action === "stop") return "این دریافت پیش از این تمام شده است.";
    if (error.status === 409 && action === "resume")
      return "فقط دریافتِ متوقف‌شده یا نیمه‌کاره ادامه پیدا می‌کند، و هم‌زمان فقط یک دریافت فعال است.";
    if (error.status === 404 && action !== "start") return "این دریافت پیدا نشد.";
  }
  return describeShareholdersError(error);
}

/** A run's counts; change «dated-daily-read» adds «منتظر انتشار» when shares are still waiting for their list. */
export function runCounts(run: ShareholderRun) {
  return [
    `برنامه ${faNumber(run.planned)}`,
    `خوانده ${faNumber(run.processed)}`,
    `تغییر ${faNumber(run.changed)}`,
    `بدون تغییر ${faNumber(run.unchanged)}`,
    `خالی ${faNumber(run.empty)}`,
    `نامعتبر ${faNumber(run.refused)}`,
    `خطا ${faNumber(run.failed)}`,
    ...(run.waiting ? [`منتظر انتشار ${faNumber(run.waiting)}`] : []),
  ].join(" · ");
}
