import type { OptionAnalytics } from "@/lib/chat/option-analytics";
import type { OptionComparison } from "@/lib/chat/option-comparison";

/*
 * Change 168 «option-answer-refresh»: an option card can be brought up to date without a charge. The server rebuilds
 * the question from the saved message and answers it from the data stored now; this module owns the wording, the
 * state of one card's refresh and the rules of the gap between two refreshes. Nothing here computes a market figure.
 * No string may contain «بهترین», «مناسب», «پیشنهاد» or «فرصت».
 */

export const OPTION_REFRESH_LABEL = "به‌روزرسانی";
export const OPTION_REFRESH_BUSY = "در حال به‌روزرسانی…";
export const OPTION_REFRESH_FREE_HINT = "به‌روزرسانی اعتباری کم نمی‌کند.";
export const OPTION_REFRESH_DATA_TIME_LABEL = "داده";

/** The client stops waiting for an answer after this long; the figures on screen stay. */
export const OPTION_REFRESH_TIMEOUT_MS = 10_000;

/** What the API can refuse with, plus the two the client adds: no answer in time, or any other failure. */
export type OptionRefreshFailureCode =
  | "no_option_answer"
  | "no_option_contracts"
  | "expiry_not_listed"
  | "no_underlying_price"
  | "switched_off"
  | "not_found"
  | "too_many_requests"
  | "failed";

export type OptionRefreshNotice = "refreshed" | "no_newer_data" | OptionRefreshFailureCode;

const FAILED_TEXT = "به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود.";

/** The one status line of a card after a refresh. «refreshed» is read to screen readers only: the data time shows it. */
export const OPTION_REFRESH_NOTICE_TEXT: Record<OptionRefreshNotice, string> = {
  refreshed: "به‌روز شد.",
  no_newer_data: "دادهٔ تازه‌تری ثبت نشده است.",
  failed: FAILED_TEXT,
  switched_off: FAILED_TEXT,
  not_found: FAILED_TEXT,
  no_option_answer: FAILED_TEXT,
  no_underlying_price: FAILED_TEXT,
  too_many_requests: "کمی بعد دوباره امتحان کنید.",
  expiry_not_listed: "این سررسید دیگر در فهرست نیست.",
  no_option_contracts: "برای این نماد دیگر قرارداد فعالی فهرست نیست.",
};

/** Every user-facing string of the refresh, for the wording check. */
export const OPTION_REFRESH_WORDING: readonly string[] = [
  OPTION_REFRESH_LABEL,
  OPTION_REFRESH_BUSY,
  OPTION_REFRESH_FREE_HINT,
  OPTION_REFRESH_DATA_TIME_LABEL,
  ...Object.values(OPTION_REFRESH_NOTICE_TEXT),
];

/** The option payload of one message; the member that is set is the one the message carries. */
export interface OptionAnswerPayload {
  optionComparison?: OptionComparison | null;
  optionAnalytics?: OptionAnalytics | null;
}

export type OptionAnswerRefreshResult =
  | ({ ok: true } & OptionAnswerPayload)
  | { ok: false; code: OptionRefreshFailureCode };

const API_REFUSALS: readonly OptionRefreshFailureCode[] = [
  "no_option_answer",
  "no_option_contracts",
  "expiry_not_listed",
  "no_underlying_price",
  "switched_off",
];

/** The failure code of an API answer: its status first, then the code the API put in `detail`. */
export function optionRefreshFailureCode(
  status: number,
  detail: unknown,
): OptionRefreshFailureCode {
  if (status === 429) return "too_many_requests";
  if (status === 404) return "not_found";
  if (status === 503) return "switched_off";
  const code = API_REFUSALS.find((item) => item === detail);
  return status === 409 && code ? code : "failed";
}

/** The refresh of one card, kept per message while the page is open. */
export interface OptionAnswerRefreshState {
  /** The last payload the API answered with; null until the first success. */
  fresh: OptionAnswerPayload | null;
  notice: OptionRefreshNotice | null;
  busy: boolean;
  /** When the last answer (success or failure) arrived, in epoch milliseconds. */
  lastAnswerAt: number | null;
}

export const OPTION_REFRESH_IDLE: OptionAnswerRefreshState = {
  fresh: null,
  notice: null,
  busy: false,
  lastAnswerAt: null,
};

/** Milliseconds until the card may be refreshed again; 0 when it may be now. */
export function optionRefreshWaitMs(
  state: OptionAnswerRefreshState,
  gapSeconds: number,
  now: number,
): number {
  if (state.lastAnswerAt === null) return 0;
  return Math.max(0, state.lastAnswerAt + gapSeconds * 1000 - now);
}

/**
 * The state after an answer. A success replaces the payload and says whether the data is newer than what was on
 * screen; every other outcome keeps the payload and names what happened.
 */
export function optionRefreshAfterAnswer<T>(
  state: OptionAnswerRefreshState,
  result: OptionAnswerRefreshResult,
  shown: T,
  pick: (payload: OptionAnswerPayload) => T | null | undefined,
  dataTimeOf: (value: T) => string,
  now: number,
): OptionAnswerRefreshState {
  const settled = { ...state, busy: false, lastAnswerAt: now };
  if (!result.ok) return { ...settled, notice: result.code };
  const fresh = pick(result);
  // An answer of another kind than the card shows cannot be drawn by it.
  if (fresh === null || fresh === undefined) return { ...settled, notice: "failed" };
  return {
    ...settled,
    fresh: { optionComparison: result.optionComparison, optionAnalytics: result.optionAnalytics },
    notice: dataTimeOf(fresh) === dataTimeOf(shown) ? "no_newer_data" : "refreshed",
  };
}
