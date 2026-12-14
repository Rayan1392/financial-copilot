// Change 174 broker-style-terminal: the frontend's one copy of the session hours of `PracticeCalendar`, which takes the
// close from `TehranMarketHours` (src/backend/FinancialCopilot.Domain/Financial/MarketCalendar/TehranMarketHours.cs).
// Feature 207: the close is 12:30 until 1405/10/07 and 13:00 from Tuesday 1405/10/08 (2026-12-29). Holidays are not
// known here; a refresh on a holiday only reads the same data again.

/** Session days: Saturday to Wednesday. */
const CLOSED_DAYS = new Set(["Thu", "Fri"]);
/** `PracticeCalendar.SessionOpen`, 09:00 Tehran, in minutes of the day. */
export const SESSION_OPEN_MINUTE = 9 * 60;
/** First Tehran day of the 13:00 close (`TehranMarketHours.ExtendedFrom`). */
export const EXTENDED_FROM = "2026-12-29";
/** The last books of a session are stored a few minutes after its close (requirement 12: close + 5 minutes). */
export const LATE_BOOK_MINUTES = 5;
/** How often the chain and an open ticket read the market again (requirement 12). */
export const MARKET_REFRESH_MS = 60_000;

const TEHRAN = new Intl.DateTimeFormat("en-US", {
  timeZone: "Asia/Tehran",
  weekday: "short",
  hour: "2-digit",
  minute: "2-digit",
  hourCycle: "h23",
});
const TEHRAN_DATE = new Intl.DateTimeFormat("en-CA", {
  timeZone: "Asia/Tehran",
  year: "numeric",
  month: "2-digit",
  day: "2-digit",
});

/** `PracticeCalendar.SessionCloseOn`: the close of the Tehran day of `now`, in minutes of the day. */
export function sessionCloseMinute(now: Date) {
  return TEHRAN_DATE.format(now) >= EXTENDED_FROM ? 13 * 60 : 12 * 60 + 30;
}

/** True from the session's open to a few minutes after its close, Saturday to Wednesday, Tehran time. */
export function isMarketRefreshTime(now: Date) {
  const parts = Object.fromEntries(
    TEHRAN.formatToParts(now).map((part) => [part.type, part.value]),
  );
  if (CLOSED_DAYS.has(parts.weekday)) return false;
  const minute = Number(parts.hour) * 60 + Number(parts.minute);
  return minute >= SESSION_OPEN_MINUTE && minute <= sessionCloseMinute(now) + LATE_BOOK_MINUTES;
}
