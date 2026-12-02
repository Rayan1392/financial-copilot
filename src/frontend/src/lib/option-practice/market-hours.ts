// Change 174 broker-style-terminal: the frontend's one copy of the session hours of `PracticeCalendar`
// (src/backend/FinancialCopilot.Domain/OptionPractice/PracticeCalendar.cs). Holidays are not known here; a refresh on a
// holiday only reads the same data again.

/** Session days: Saturday to Wednesday. */
const CLOSED_DAYS = new Set(["Thu", "Fri"]);
/** `PracticeCalendar.SessionOpen`, 09:00 Tehran, in minutes of the day. */
export const SESSION_OPEN_MINUTE = 9 * 60;
/** `PracticeCalendar.SessionClose`, 12:30 Tehran, in minutes of the day. */
export const SESSION_CLOSE_MINUTE = 12 * 60 + 30;
/** The last books of a session are stored a few minutes after its close (requirement 12: until 12:35). */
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

/** True from the session's open to a few minutes after its close, Saturday to Wednesday, Tehran time. */
export function isMarketRefreshTime(now: Date) {
  const parts = Object.fromEntries(
    TEHRAN.formatToParts(now).map((part) => [part.type, part.value]),
  );
  if (CLOSED_DAYS.has(parts.weekday)) return false;
  const minute = Number(parts.hour) * 60 + Number(parts.minute);
  return minute >= SESSION_OPEN_MINUTE && minute <= SESSION_CLOSE_MINUTE + LATE_BOOK_MINUTES;
}
