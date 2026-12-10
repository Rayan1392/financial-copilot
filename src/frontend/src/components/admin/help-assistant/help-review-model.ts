import {
  helpReviewResults,
  type HelpReviewChannel,
  type HelpReviewFeedback,
  type HelpReviewGap,
  type HelpReviewItem,
  type HelpReviewPageSize,
  type HelpReviewQuery,
  type HelpReviewResult,
  type HelpReviewSummary,
  type SupportConversationQuery,
  type SupportResumeOutcome,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { lastTehranDays, tehranDayRangeToUtc } from "@/lib/format/tehran-day-range";

// Feature 194 change admin-review: the review page's non-visual logic (filters → request, chart rows, tab names).

export type QuickFilter = "all" | "down" | "notInGuide" | "failures" | "slow";

export type QuestionFilters = {
  text: string;
  user: string;
  fromDay: string;
  toDay: string;
  result: HelpReviewResult | "";
  feedback: HelpReviewFeedback | "";
  channel: HelpReviewChannel | "";
  quick: QuickFilter;
};

export function defaultQuestionFilters(user = ""): QuestionFilters {
  const { from, to } = lastTehranDays(7);
  return {
    text: "",
    user,
    fromDay: from,
    toDay: to,
    result: "",
    feedback: "",
    channel: "",
    quick: "all",
  };
}

/** Builds the request; a quick chip sets its own condition and wins over the matching select. */
export function toQuestionQuery(
  filters: QuestionFilters,
  page: number,
  pageSize: HelpReviewPageSize,
): HelpReviewQuery {
  const { fromUtc, toUtc } = tehranDayRangeToUtc(filters.fromDay, filters.toDay);
  const query: HelpReviewQuery = {
    fromUtc: fromUtc ?? "",
    toUtc: toUtc ?? "",
    page,
    pageSize,
    q: filters.text.trim() || undefined,
    user: filters.user.trim() || undefined,
    result: filters.result || undefined,
    feedback: filters.feedback || undefined,
    channel: filters.channel || undefined,
  };
  if (filters.quick === "down") query.feedback = "down";
  if (filters.quick === "notInGuide") query.result = "notInGuide";
  if (filters.quick === "failures") query.result = "failure";
  if (filters.quick === "slow") query.slow = true;
  return query;
}

export function userLabel(item: Pick<HelpReviewItem, "user">) {
  const user = item.user;
  if (!user) return "کاربر نامشخص";
  return user.displayName || user.email || user.maskedMobile || `کاربر ${user.userId.slice(0, 6)}…`;
}

/** Every Tehran day of the range, so a day without questions still shows as an empty bar. */
export function dailyRows(summary: HelpReviewSummary, from: string, to: string) {
  const days: string[] = [];
  for (
    let day = new Date(`${from}T00:00:00Z`);
    day <= new Date(`${to}T00:00:00Z`);
    day.setUTCDate(day.getUTCDate() + 1)
  )
    days.push(day.toISOString().slice(0, 10));
  return days.map((day) => {
    const row: Record<string, string | number> = { day };
    for (const result of helpReviewResults) row[result] = 0;
    for (const entry of summary.daily.filter((item) => item.day === day))
      row[entry.result] = entry.count;
    return row;
  });
}

export type ReasonFilter = "all" | "notInGuide" | "disliked";

export function matchesReason(gap: HelpReviewGap, filter: ReasonFilter) {
  if (filter === "all") return true;
  return gap.reason === "both" || gap.reason === filter;
}

export const helpReviewTabs = ["overview", "questions", "gaps", "telegram", "settings"] as const;
export type HelpReviewTab = (typeof helpReviewTabs)[number];

export function toHelpReviewTab(value: string | undefined): HelpReviewTab {
  return helpReviewTabs.includes(value as HelpReviewTab) ? (value as HelpReviewTab) : "overview";
}

export type SupportStateFilter = "all" | "active" | "paused";

/** Feature 197: the Telegram support tab's filters → request. */
export function toSupportConversationQuery(
  state: SupportStateFilter,
  needsHuman: boolean,
  page: number,
  pageSize: 20 | 50,
): SupportConversationQuery {
  return {
    page,
    pageSize,
    state: state === "all" ? undefined : state,
    needsHuman: needsHuman || undefined,
  };
}

/** Change answer-on-resume: one line telling the colleague what resume did with the waiting question. */
export type ResumeOutcomeLine = { text: string; tone: "ok" | "info" | "warn" };

export const resumeOutcomeLines: Record<SupportResumeOutcome, ResumeOutcomeLine> = {
  answered: { text: "پاسخ خودکار ادامه یافت و پاسخ آخرین پیام فرستاده شد.", tone: "ok" },
  nothing_waiting: { text: "پاسخ خودکار ادامه یافت. پیام منتظری نبود.", tone: "info" },
  too_old: {
    text: "پاسخ خودکار ادامه یافت. پیام منتظر قدیمی‌تر از ۶۰ دقیقه است؛ اگر لازم است خودتان پاسخ دهید.",
    tone: "warn",
  },
  limited: {
    text: "پاسخ خودکار ادامه یافت، ولی سقف پاسخ این گفت‌وگو پر است و به پیام منتظر پاسخی نرفت.",
    tone: "warn",
  },
  disabled: { text: "پاسخ خودکار پشتیبانی خاموش است؛ به پیام منتظر پاسخی نرفت.", tone: "warn" },
  superseded: {
    text: "پاسخ خودکار ادامه یافت. مشتری پیام تازه‌ای فرستاد و به همان پاسخ داده می‌شود.",
    tone: "info",
  },
  send_failed: {
    text: "پاسخ خودکار ادامه یافت، ولی فرستادن پاسخ پیام منتظر به تلگرام ناموفق بود.",
    tone: "warn",
  },
};
