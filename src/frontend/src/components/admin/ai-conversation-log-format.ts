import type {
  AdminConversationLogStageTiming,
  AdminConversationLogChannel,
  AdminConversationLogStatus,
  AdminConversationLogUser,
} from "@/integrations/financial-copilot/admin-client";
import { formatDisclosureReceiptDate } from "@/lib/format/disclosure";
import { formatNumber } from "@/lib/format/persian";

// Feature 164: labels and formats shared by the conversation-log list and drawer (spec 164, "UI").

export const conversationLogStatusLabels: Record<AdminConversationLogStatus, string> = {
  Answered: "پاسخ داده شد",
  PartialAnswer: "پاسخ ناقص",
  ClarificationNeeded: "نیاز به توضیح",
  DisambiguationNeeded: "نیاز به ابهام‌زدایی",
  NoData: "داده‌ای یافت نشد",
  Unsupported: "پشتیبانی نمی‌شود",
  TemporarilyUnavailable: "موقتاً در دسترس نیست",
  Failed: "ناموفق",
  NoResponse: "بدون پاسخ",
};

export const channelLabels: Record<AdminConversationLogChannel, string> = {
  Web: "وب",
  Telegram: "تلگرام",
};

/** Jalali date and time in Tehran, e.g. «۱۴۰۵/۰۸/۱۰، ۱۴:۰۵». */
export function formatTehranDateTime(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? "—" : formatDisclosureReceiptDate(value);
}

/**
 * The label of an actor without a user account in the tenant: the configured API client, or an unknown ID.
 * Only an explicit `hasUserAccount: true` is a user account, so a response without `actorKind` stays unknown.
 */
export function unresolvedActorLabel(user: AdminConversationLogUser) {
  if (user.actorKind !== "ApiClient") return "شناسهٔ ناشناخته";
  return user.apiClientName ? `کلاینت API: ${user.apiClientName}` : "کلاینت API";
}

/** The first eight characters of an ID, for table cells; the full ID goes in a tooltip or dialog. */
export function shortActorId(id: string) {
  return id.length > 8 ? `${id.slice(0, 8)}…` : id;
}

/** Change «first-answer-speed»: Persian names of the answer stages; an unknown stage keeps its code. */
export const stageLabels: Record<string, string> = {
  total: "کل",
  billing_reserve: "رزرو اعتبار",
  report_discussion: "گزارش فعال",
  gate: "مسیریابی",
  memory: "گفتگو و حافظه",
  execute: "اجرا",
  results: "جمع‌بندی",
  side_effects: "ثبت‌های جانبی",
  persist: "ذخیره",
  valuation_read: "P/E و P/S",
  snapshots_read: "دادهٔ تکنیکال",
  screen_match: "فیلتر تکنیکال",
  names_read: "نام نمادها",
};

/** Milliseconds as seconds, e.g. «۴٫۲ ث»; under one second as milliseconds, e.g. «۳۱۰ م‌ث». */
export function formatDuration(milliseconds: number) {
  return milliseconds >= 1000
    ? `${formatNumber(milliseconds / 1000, { maximumFractionDigits: 1 })} ث`
    : `${formatNumber(milliseconds, { maximumFractionDigits: 0 })} م‌ث`;
}

/** «کل ۴٫۲ ث · مسیریابی ۳۱۰ م‌ث · اجرا ۳٫۶ ث»: the total first, then the stages in the order they ran. */
export function formatStageTimings(timings: AdminConversationLogStageTiming[] | null | undefined) {
  if (!timings?.length) return null;
  const total = timings.filter((timing) => timing.stage === "total");
  const stages = timings.filter((timing) => timing.stage !== "total");
  return [...total, ...stages]
    .map(
      (timing) =>
        `${stageLabels[timing.stage] ?? timing.stage} ${formatDuration(timing.milliseconds)}`,
    )
    .join(" · ");
}
