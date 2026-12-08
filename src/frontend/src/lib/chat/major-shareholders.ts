import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 182: the major shareholders (1% or more) of one share and what changed. The server computes the list and
 * every change set from the stored TSETMC lists (shares as counts, percents as percent of the company's shares, values
 * in Toman); this module validates the payload and words it. An unknown shape gives null, and the chat then shows the
 * text answer.
 */

export type MajorShareholdersView = "list" | "changes";
export type MajorShareholdersWindow = "latest" | "d7" | "d30" | "d90";
export type MajorShareholdersChangeKind = "entered" | "left" | "increased" | "decreased";

export interface MajorShareholdersDay {
  /** yyyy-MM-dd (Gregorian). */
  date: string;
  /** «1405/09/11». */
  jalali: string;
  /** True: the list follows the trades of this day. False: the day the list was read. */
  afterSession: boolean;
}

export interface MajorShareholdersHolder {
  rank: number;
  key: string;
  name: string;
  shares: number;
  percent: number;
}

/** For a holder that entered or left the list the deltas are null; in a capital change only `percentDelta` is given. */
export interface MajorShareholdersChange {
  key: string;
  name: string;
  kind: MajorShareholdersChangeKind;
  previousShares: number | null;
  currentShares: number | null;
  previousPercent: number | null;
  currentPercent: number | null;
  sharesDelta: number | null;
  percentDelta: number | null;
  valueToman: number | null;
}

export interface MajorShareholdersChangeTotal {
  holders: number;
  shares: number | null;
  valueToman: number | null;
}

export interface MajorShareholdersChangeSet {
  window: MajorShareholdersWindow;
  base: MajorShareholdersDay;
  current: MajorShareholdersDay;
  /** The share has been tracked for less than the period; `base` is its first list. */
  partial: boolean;
  /** The company's share count changed between the lists: changes are in percentage points only. */
  capitalChanged: boolean;
  priceDate: string | null;
  items: MajorShareholdersChange[];
  bought: MajorShareholdersChangeTotal;
  sold: MajorShareholdersChangeTotal;
  entered: number;
  left: number;
}

/**
 * Version 2 (change 181 «latest-session-date», BUG-102): `asOf` is the latest known session, `latest` is the change of
 * that session (empty when it brought none) and `lastChange` names the day the list last changed. Version 1 cards stored
 * before keep their own wording: `asOf` was the day of the last change and `latest` that change.
 */
export interface MajorShareholdersCard {
  schemaVersion: 1 | 2;
  symbol: string;
  companyName: string;
  /** The view the card opens on. */
  view: MajorShareholdersView;
  /** The change set the card opens on. */
  window: MajorShareholdersWindow;
  asOf: MajorShareholdersDay;
  trackedSince: MajorShareholdersDay;
  totals: { holderCount: number; totalPercent: number; othersPercent: number };
  /** Largest first. */
  holders: MajorShareholdersHolder[];
  /** In the order latest, d7, d30, d90; empty while the share has one stored list. */
  changeSets: MajorShareholdersChangeSet[];
  /** Version 2: the day the current list started when the latest session brought no change; else null. */
  lastChange: MajorShareholdersDay | null;
}

export const MAJOR_SHAREHOLDERS_WINDOWS: readonly MajorShareholdersWindow[] = [
  "latest",
  "d7",
  "d30",
  "d90",
];

const VIEWS: ReadonlySet<string> = new Set(["list", "changes"]);
const WINDOWS: ReadonlySet<string> = new Set(MAJOR_SHAREHOLDERS_WINDOWS);
const KINDS: ReadonlySet<string> = new Set(["entered", "left", "increased", "decreased"]);

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || isNumber(value);

const isDay = (value: unknown): value is MajorShareholdersDay =>
  isRecord(value) &&
  typeof value.date === "string" &&
  typeof value.jalali === "string" &&
  typeof value.afterSession === "boolean";

const isHolder = (value: unknown): value is MajorShareholdersHolder =>
  isRecord(value) &&
  isNumber(value.rank) &&
  typeof value.key === "string" &&
  typeof value.name === "string" &&
  isNumber(value.shares) &&
  isNumber(value.percent);

const isChange = (value: unknown): value is MajorShareholdersChange =>
  isRecord(value) &&
  typeof value.key === "string" &&
  typeof value.name === "string" &&
  KINDS.has(String(value.kind)) &&
  isNullableNumber(value.previousShares) &&
  isNullableNumber(value.currentShares) &&
  isNullableNumber(value.previousPercent) &&
  isNullableNumber(value.currentPercent) &&
  isNullableNumber(value.sharesDelta) &&
  isNullableNumber(value.percentDelta) &&
  isNullableNumber(value.valueToman);

const isTotal = (value: unknown): value is MajorShareholdersChangeTotal =>
  isRecord(value) &&
  isNumber(value.holders) &&
  isNullableNumber(value.shares) &&
  isNullableNumber(value.valueToman);

const isChangeSet = (value: unknown): value is MajorShareholdersChangeSet =>
  isRecord(value) &&
  WINDOWS.has(String(value.window)) &&
  isDay(value.base) &&
  isDay(value.current) &&
  typeof value.partial === "boolean" &&
  typeof value.capitalChanged === "boolean" &&
  (value.priceDate === null || typeof value.priceDate === "string") &&
  Array.isArray(value.items) &&
  value.items.every(isChange) &&
  isTotal(value.bought) &&
  isTotal(value.sold) &&
  isNumber(value.entered) &&
  isNumber(value.left);

/** The card of an answer, or null when the payload is absent, of an unknown version, or has no holder. */
export function parseMajorShareholdersCard(value: unknown): MajorShareholdersCard | null {
  if (!isRecord(value) || (value.schemaVersion !== 1 && value.schemaVersion !== 2)) return null;
  const lastChange = value.schemaVersion === 2 ? (value.lastChange ?? null) : null;
  if (lastChange !== null && !isDay(lastChange)) return null;
  const { totals } = value;
  if (
    typeof value.symbol !== "string" ||
    typeof value.companyName !== "string" ||
    !VIEWS.has(String(value.view)) ||
    !WINDOWS.has(String(value.window)) ||
    !isDay(value.asOf) ||
    !isDay(value.trackedSince) ||
    !isRecord(totals) ||
    !isNumber(totals.holderCount) ||
    !isNumber(totals.totalPercent) ||
    !isNumber(totals.othersPercent) ||
    !Array.isArray(value.holders) ||
    value.holders.length === 0 ||
    !value.holders.every(isHolder) ||
    !Array.isArray(value.changeSets) ||
    !value.changeSets.every(isChangeSet)
  )
    return null;
  return { ...(value as unknown as MajorShareholdersCard), lastChange };
}

/** The change set of a window, or the first one the card has when that window is absent. */
export function changeSetOf(
  card: MajorShareholdersCard,
  window: MajorShareholdersWindow,
): MajorShareholdersChangeSet | null {
  return card.changeSets.find((set) => set.window === window) ?? card.changeSets[0] ?? null;
}

// ---- Wording ----

const number = (value: number, maximumFractionDigits: number) =>
  value.toLocaleString("fa-IR", { maximumFractionDigits });

export const persianInteger = (value: number) => number(value, 0);

/** A share count as a figure and its unit: «۱۲٫۵» + «میلیون سهم». The sign is dropped. */
export function shareParts(value: number): { figure: string; unit: string } {
  const size = Math.abs(value);
  if (size >= 1_000_000_000)
    return { figure: number(size / 1_000_000_000, 2), unit: "میلیارد سهم" };
  if (size >= 1_000_000) return { figure: number(size / 1_000_000, 2), unit: "میلیون سهم" };
  return { figure: number(size, 0), unit: "سهم" };
}

export function shareCount(value: number | null | undefined): string {
  if (value == null) return "—";
  const { figure, unit } = shareParts(value);
  return `${figure} ${unit}`;
}

/** The full count for a title attribute: «۱۳٬۷۶۰٬۰۰۰٬۰۰۰ سهم». */
export const fullShareCount = (value: number) => `${number(Math.abs(value), 0)} سهم`;

/** «۱۶٫۷۱٪». */
export function sharePercent(value: number | null | undefined): string {
  return value == null ? "—" : `${number(value, 2)}٪`;
}

/**
 * «۲٫۲۶۱٪ ← ۲٫۲۶۳٪»: a holder's percent before and after. BUG-126 (owner 2026-12-08): when two decimals show the same
 * percent for two different ones, both get three decimals, so a real change never reads «۲٫۲۶٪ ← ۲٫۲۶٪».
 */
export function percentMove(
  previous: number | null | undefined,
  current: number | null | undefined,
): string {
  const round = (value: number) => Math.round(value * 100);
  const digits =
    previous != null &&
    current != null &&
    previous !== current &&
    round(previous) === round(current)
      ? 3
      : 2;
  const show = (value: number | null | undefined) =>
    value == null ? "—" : `${number(value, digits)}٪`;
  return `${show(previous)} ← ${show(current)}`;
}

/** «۰٫۵ واحد درصد», without the sign. */
export const percentagePoints = (value: number | null | undefined) =>
  value == null ? "—" : `${number(Math.abs(value), 2)} واحد درصد`;

/** Toman as «۶٫۲ میلیارد تومان», «۸۵۰ میلیون تومان» or «۱۲٬۰۰۰ تومان». */
export function tomanValue(value: number | null | undefined): string | null {
  if (value == null) return null;
  const size = Math.abs(value);
  if (size >= 1_000_000_000) return `${number(size / 1_000_000_000, 1)} میلیارد تومان`;
  if (size >= 1_000_000) return `${number(size / 1_000_000, 0)} میلیون تومان`;
  return `${number(size, 0)} تومان`;
}

const JALALI_MONTHS = [
  "فروردین",
  "اردیبهشت",
  "خرداد",
  "تیر",
  "مرداد",
  "شهریور",
  "مهر",
  "آبان",
  "آذر",
  "دی",
  "بهمن",
  "اسفند",
];

/** «1405/09/11» → «۱۱ آذر ۱۴۰۵»; another shape is returned in Persian digits. */
export function jalaliDayText(jalali: string): string {
  const [year, month, day] = jalali.split("/").map(Number);
  const name = JALALI_MONTHS[month - 1];
  return name && year > 0 && day > 0
    ? `${toPersianNumerals(day)} ${name} ${toPersianNumerals(year)}`
    : toPersianNumerals(jalali);
}

/** «پس از معاملات ۱۱ آذر ۱۴۰۵» or «دریافت‌شده در ۱۱ آذر ۱۴۰۵». */
export const dayLabel = (day: MajorShareholdersDay) =>
  `${day.afterSession ? "پس از معاملات" : "دریافت‌شده در"} ${jalaliDayText(day.jalali)}`;

/** «بدون تغییر از ۲۵ آبان ۱۴۰۵» when the latest session brought no change (version 2); else null. */
export const unchangedSinceLabel = (card: MajorShareholdersCard) =>
  card.lastChange ? `بدون تغییر از ${jalaliDayText(card.lastChange.jalali)}` : null;

/** Version 1 labels; version 2 names the latest window by the session («آخرین روز»). */
export const WINDOW_LABELS: Record<MajorShareholdersWindow, string> = {
  latest: "آخرین تغییر",
  d7: "۷ روز",
  d30: "۳۰ روز",
  d90: "۹۰ روز",
};

const LATEST_SESSION_LABEL = "آخرین روز";
const LATEST_SESSION_TITLE = "آخرین روز معاملاتی";

/** The chip of a window: «آخرین روز» (version 2) or «آخرین تغییر» (version 1), «۷ روز», … */
export const windowLabel = (card: MajorShareholdersCard, window: MajorShareholdersWindow) =>
  window === "latest" && card.schemaVersion === 2 ? LATEST_SESSION_LABEL : WINDOW_LABELS[window];

/** «آخرین روز معاملاتی» (version 2), «آخرین تغییر» (version 1) or «۳۰ روز اخیر», for titles and pictures. */
export const windowTitle = (card: MajorShareholdersCard, window: MajorShareholdersWindow) =>
  window !== "latest"
    ? `${WINDOW_LABELS[window]} اخیر`
    : card.schemaVersion === 2
      ? LATEST_SESSION_TITLE
      : WINDOW_LABELS.latest;

/** Version 2: the latest session brought no change, so the latest set is empty and names the last change. */
export const isUnchangedLatest = (card: MajorShareholdersCard, set: MajorShareholdersChangeSet) =>
  card.schemaVersion === 2 &&
  set.window === "latest" &&
  set.items.length === 0 &&
  card.lastChange !== null;

/** «در آخرین روز معاملاتی (۱۲ آذر ۱۴۰۵) فهرست تغییری نکرد؛ آخرین تغییر در ۲۵ آبان ۱۴۰۵ بود.» */
export const unchangedLatestSentence = (card: MajorShareholdersCard) =>
  `در ${LATEST_SESSION_TITLE} (${jalaliDayText(card.asOf.jalali)}) فهرست تغییری نکرد؛ آخرین تغییر در ${jalaliDayText(card.lastChange?.jalali ?? card.asOf.jalali)} بود.`;

/** What the newest list is compared with. */
export function baseLine(set: MajorShareholdersChangeSet): string {
  const day = jalaliDayText(set.base.jalali);
  return set.partial
    ? `نسبت به فهرست ${day}، که پایش این نماد از آن شروع شد`
    : `نسبت به فهرست ${day}`;
}

/**
 * BUG-103: the period of the tiles and the row pills, for the «همهٔ سهامداران» view and its picture, where no chip or
 * title names it: «تغییرها در ۳۰ روز اخیر · نسبت به فهرست ۲۵ مهر ۱۴۰۵».
 */
export function periodLine(card: MajorShareholdersCard, set: MajorShareholdersChangeSet): string {
  const period =
    set.window === "latest" && card.schemaVersion === 1
      ? WINDOW_LABELS.latest
      : `تغییرها در ${windowTitle(card, set.window)}`;
  return isUnchangedLatest(card, set) ? period : `${period} · ${baseLine(set)}`;
}

/** A known change of share count is a purchase or a sale; crossing 1% is an entry to or an exit from the list. */
export function changeWord(change: MajorShareholdersChange): string {
  if (change.kind === "entered") return "ورود به فهرست";
  if (change.kind === "left") return "خروج از فهرست";
  // Without a share-count change the set is a capital change: only the percent of ownership is comparable.
  if (change.sharesDelta == null) return change.kind === "increased" ? "افزایش سهم" : "کاهش سهم";
  return change.kind === "increased" ? "خرید" : "فروش";
}

export const isUp = (kind: MajorShareholdersChangeKind) =>
  kind === "increased" || kind === "entered";

/** The number of changes in a set, for the tab and the pictures. */
export const changeCount = (set: MajorShareholdersChangeSet | null) => set?.items.length ?? 0;

export const MAJOR_SHAREHOLDERS_SOURCE_LINE =
  "منبع: TSETMC، فهرست سهامداران بالای ۱٪. تغییر از مقایسهٔ دو فهرست ذخیره‌شده به دست می‌آید.";
export const MAJOR_SHAREHOLDERS_CROSSING_NOTE =
  "«ورود» یعنی سهم سهامدار از ۱٪ بالاتر رفته و «خروج» یعنی به زیر ۱٪ رسیده است؛ شاید همهٔ سهمش را نفروخته باشد.";
export const MAJOR_SHAREHOLDERS_VALUE_NOTE = "ارزش‌ها تقریبی و با قیمت پایانی است.";
export const MAJOR_SHAREHOLDERS_CAPITAL_NOTE =
  "تعداد سهام شرکت در این فاصله تغییر کرده است؛ تغییرها بر پایهٔ درصد مالکیت نشان داده می‌شود.";
export const MAJOR_SHAREHOLDERS_NOT_ADVICE = "توصیهٔ خرید یا فروش نیست";

// ---- Instagram pictures (requirement 19): CSS pixels, drawn at twice that. ----

export type MajorShareholdersPosterFormat = "post" | "story";

/** 4:5 for a post (1080 × 1350) and 9:16 for a story (1080 × 1920). */
export const POSTER_SIZE: Record<MajorShareholdersPosterFormat, { width: number; height: number }> =
  {
    post: { width: 540, height: 675 },
    story: { width: 540, height: 960 },
  };

/** A fixed height holds a fixed number of change rows; the rest is counted in a last line. */
export const POSTER_ROW_LIMIT: Record<MajorShareholdersPosterFormat, number> = {
  post: 6,
  story: 8,
};
