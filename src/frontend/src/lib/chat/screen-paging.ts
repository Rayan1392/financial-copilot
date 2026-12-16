/*
 * Feature 210: filter answers (sales growth, P/E-P/S, expression and technical screens) show ten rows; «X نماد بعدی»
 * opens the next ten from the answer's saved rows for two credits. The server owns the numbers; this module validates
 * them and names the failures the card shows.
 */

export interface ScreenPage {
  rowsShown: number;
  storedRows: number;
  totalMatches: number;
  hasMore: boolean;
  expired: boolean;
  creditsPerPage: number;
  pageSize: number;
}

export type ScreenPageFailure =
  | "insufficient_credit"
  | "expired"
  | "no_more"
  | "conflict"
  | "not_found"
  | "failed";

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isCount = (value: unknown): value is number =>
  typeof value === "number" && Number.isInteger(value) && value >= 0;

export function parseScreenPage(value: unknown): ScreenPage | null {
  if (
    !isRecord(value) ||
    !isCount(value.rowsShown) ||
    !isCount(value.storedRows) ||
    !isCount(value.totalMatches) ||
    typeof value.hasMore !== "boolean"
  ) {
    return null;
  }
  return {
    rowsShown: value.rowsShown,
    storedRows: value.storedRows,
    totalMatches: value.totalMatches,
    hasMore: value.hasMore,
    expired: value.expired === true,
    creditsPerPage: typeof value.creditsPerPage === "number" ? value.creditsPerPage : 2,
    pageSize: isCount(value.pageSize) && value.pageSize > 0 ? value.pageSize : 10,
  };
}

/** The failure a page request's HTTP status means. */
export function screenPageFailure(status: number, message?: string | null): ScreenPageFailure {
  if (status === 402) return "insufficient_credit";
  if (status === 410) return "expired";
  if (status === 404) return "not_found";
  if (status === 409)
    return /no more rows|every saved row/i.test(message ?? "") ? "no_more" : "conflict";
  return "failed";
}

export const SCREEN_PAGE_FAILURE_FA: Record<ScreenPageFailure, string> = {
  insufficient_credit: "اعتبار کافی برای نمادهای بعدی نیست. لطفاً حساب خود را شارژ کنید.",
  expired: "نتیجهٔ ذخیره‌شدهٔ این فیلتر منقضی شده است؛ برای نمادهای بعدی پرسش را دوباره بفرستید.",
  no_more: "همهٔ نمادهای ذخیره‌شدهٔ این فیلتر نشان داده شده‌اند.",
  conflict: "این صفحه در جای دیگری باز شد؛ گفتگو را دوباره باز کنید.",
  not_found: "این پاسخ دیگر در دسترس نیست.",
  failed: "نمادهای بعدی خوانده نشد. دوباره امتحان کنید؛ اعتباری کسر نشده است.",
};

/** How many rows the next page opens: at most one page, never more than are saved. */
export function nextPageRows(page: ScreenPage): number {
  return Math.max(0, Math.min(page.pageSize, page.storedRows - page.rowsShown));
}
