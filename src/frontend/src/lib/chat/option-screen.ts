import {
  OPTION_ANALYTICS_MONEYNESS_TEXT,
  OPTION_ANALYTICS_SIDE_TEXT,
  figureValue,
  fillWording,
  type OptionScreenAnalysis,
  type OptionScreenFilterView,
  type OptionScreenRow,
} from "@/lib/chat/option-analytics";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
  formatOptionDistance,
  formatOptionPercent,
} from "@/lib/chat/option-comparison";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 172 option screen: listed contracts the server filtered and ordered from the daily snapshot, with the
 * current book and open interest. The server owns every figure, every filter and the order; this module names and
 * formats them, and reorders only the rows already in the answer with the server's own rule (values first in the
 * chosen direction, missing values last, contract symbol as tie-breaker). It computes no figure. It is the single owner
 * of the screen card's Persian wording, which mirrors the server's OptionAnalyticsWording.Screen* constants. The screen
 * measures and never recommends, so no string here may contain «بهترین», «مناسب», «پیشنهاد» or «فرصت».
 */

// ── Wording (the server's OptionAnalyticsWording.Screen* says the same) ──────────────────────────────────────────

export const OPTION_SCREEN = {
  title: "غربال اختیار معامله",
  wholeMarket: "همهٔ بازار",
  noFilters: "بدون فیلتر",
  note: "این فهرست فقط نتیجهٔ فیلتر و ترتیبی است که خواستید؛ نشانهٔ خرید یا فروش نیست.",
  counts: "{0} قرارداد از {1} قرارداد قابل معامله با فیلترها جور است.",
  snapshotTime: "قیمت، ارزش نظری، نوسان و یونانی‌ها: پایان روز {0} (محاسبه {1})",
  bookTime: "سرخط، اسپرد و عمق: {0}",
  bookNotCurrent: "سرخط، اسپرد و عمق: به‌روز نیست",
  openInterestTime: "موقعیت باز: {0}",
  defaultSort: " (پیش‌فرض)",
} as const;

/** Card-only wording: labels, controls and states the text answer does not need. */
export const OPTION_SCREEN_LABEL = {
  filters: "فیلترها",
  dataTimes: "زمان داده‌ها",
  sortLine: "ترتیب: {0}، {1}",
  sortControl: "ترتیب ردیف‌ها",
  direction: "جهت ترتیب",
  resetSort: "ترتیب پاسخ",
  reorderedOnly:
    "ترتیب تازه فقط {0} ردیفِ همین پاسخ را جابه‌جا می‌کند؛ {1} قرارداد با فیلترها جور بود. برای ترتیب همهٔ آن‌ها، پرسش را با همین ترتیب دوباره بپرسید.",
  shownRows: "{0} ردیف از {1} ردیف این پاسخ",
  showMore: "نمایش {0} ردیف دیگر",
  showFewer: "نمایش ۲۰ ردیف نخست",
  details: "جزئیات",
  hideDetails: "بستن جزئیات",
  detailsOf: "جزئیات {0}",
  bookStale:
    "عمق سفارش به‌روز نیست؛ سرخط، اسپرد و عمق خالی مانده‌اند. ارقام دیگر از محاسبهٔ پایان روز هستند.",
  emptyTitle: "هیچ قراردادی با این فیلترها جور نیست.",
  emptyHint: "فیلترها را بازتر کنید، مثلاً اسپرد یا روز تا سررسید را بیشتر بگیرید.",
  termsHelp: "معنی اصطلاحات",
  help: "توضیح {0}",
  contract: "قرارداد",
  marketPrice: "قیمت بازار",
  theoretical: "ارزش نظری",
  difference: "اختلاف نظری با بازار",
  impliedVolatility: "نوسان ضمنی",
  impliedToHistorical: "ضمنی به تاریخی",
  delta: "دلتا",
  spread: "اسپرد",
  depth: "عمق",
  openInterest: "موقعیت باز",
  daysToExpiry: "روز تا سررسید",
  days: "روز",
  strike: "اعمال",
  above: "بالاتر از بازار",
  below: "پایین‌تر از بازار",
  equal: "برابر بازار",
  bidAsk: "سرخط خرید / فروش",
  bidAskDepth: "حجم سرخط خرید / فروش",
  volume: "حجم معاملات",
  tradeValue: "ارزش معاملات",
  historical90: "نوسان تاریخی ۹۰ روزه",
  effectiveLeverage: "اهرم مؤثر",
  thetaToPrice: "نسبت تتا به قیمت",
  gamma: "گاما",
  theta: "تتا (هر روز)",
  vega: "وگا",
  rho: "رو",
  underlyingPrice: "قیمت سهم پایه",
  contractSize: "اندازهٔ قرارداد",
  moneyness: "وضعیت",
  expiry: "سررسید",
  basis: "مبنای قیمت",
  rial: "ریال",
  bookNotCurrentShort: "به‌روز نیست",
  noBook: "سفارشی نیست",
  oneSided: "فقط یک سمت",
  notRecorded: "ثبت نشده",
  timesRatio: "{0} برابر",
  scope: "دامنه",
} as const;

/** The market price basis in a table cell; the expanded row and the analytics cards use the full text. */
export const OPTION_SCREEN_BASIS_SHORT: Record<string, string> = {
  mid: "میانگین سرخط",
  last_trade: "آخرین معامله",
  close: "قیمت پایانی",
  none: "قیمت ندارد",
};

export const OPTION_SCREEN_FIELDS: Record<string, string> = {
  side: "نوع",
  days_to_expiry: "روز تا سررسید",
  moneyness: "وضعیت",
  delta: "قدر مطلق دلتا",
  open_interest: "موقعیت باز",
  trade_value: "ارزش معاملات (ریال)",
  relative_spread: "اسپرد نسبی",
  depth: "حجم سرخط هر دو سمت",
  implied_volatility: "نوسان ضمنی",
  implied_to_historical: "نسبت نوسان ضمنی به تاریخی ۹۰ روزه",
  difference: "اختلاف ارزش نظری با بازار",
};

export const OPTION_SCREEN_SORT_KEYS: Record<string, string> = {
  open_interest: "موقعیت باز",
  difference: "اختلاف ارزش نظری با بازار",
  implied_to_historical: "نسبت نوسان ضمنی به تاریخی",
  effective_leverage: "اهرم مؤثر",
  theta_to_price: "نسبت تتا به قیمت",
  relative_spread: "اسپرد نسبی",
  days_to_expiry: "روز تا سررسید",
};

export const OPTION_SCREEN_DIRECTIONS: Record<string, string> = {
  descending: "از زیاد به کم",
  ascending: "از کم به زیاد",
};

const FILTER_VALUE_TEXT: Record<string, string> = {
  call: OPTION_ANALYTICS_SIDE_TEXT.Call,
  put: OPTION_ANALYTICS_SIDE_TEXT.Put,
  ...OPTION_ANALYTICS_MONEYNESS_TEXT,
};

const FILTER_WORDS = { between: "تا", atLeast: "دست‌کم", atMost: "حداکثر", or: "یا" } as const;

/** Term help: what each specialised figure measures, in plain words and without any judgement of it. */
export const OPTION_SCREEN_TERMS = {
  theoretical: {
    label: OPTION_SCREEN_LABEL.theoretical,
    help: "قیمتی که مدل بلک\u2060–\u2060شولز با نوسان تاریخی ۹۰ روزه و نرخ بدون ریسک برای قرارداد حساب می‌کند. قیمت هدف نیست.",
  },
  difference: {
    label: OPTION_SCREEN_LABEL.difference,
    help: "فاصلهٔ ارزش نظری از قیمت بازار، به درصدِ قیمت بازار. «بالاتر» یعنی ارزش نظری از قیمت بازار بیشتر است. تفاوت مدل با بازار است، نه نشانهٔ خرید یا فروش.",
  },
  impliedVolatility: {
    label: OPTION_SCREEN_LABEL.impliedVolatility,
    help: "نوسانی که قیمت بازار قرارداد در مدل بلک\u2060–\u2060شولز نشان می‌دهد، سالانه. زیر آن نسبتش به نوسان تاریخی ۹۰ روزهٔ سهم آمده است.",
  },
  delta: {
    label: OPTION_SCREEN_LABEL.delta,
    help: "تغییر تقریبی ارزش هر سهمِ قرارداد به ازای یک ریال تغییر قیمت سهم پایه.",
  },
  spread: {
    label: OPTION_SCREEN_LABEL.spread,
    help: "فاصلهٔ سرخط فروش و خرید به درصدِ میانگین آن دو، از عمق سفارش کنونی. زیر آن حجم سرخط هر دو سمت آمده است.",
  },
  openInterest: {
    label: OPTION_SCREEN_LABEL.openInterest,
    help: "تعداد قراردادهای باز این نماد که هنوز بسته یا اعمال نشده‌اند.",
  },
  effectiveLeverage: {
    label: OPTION_SCREEN_LABEL.effectiveLeverage,
    help: "درصد تغییر تقریبی ارزش قرارداد به ازای یک درصد تغییر قیمت سهم پایه (دلتا × قیمت سهم ÷ قیمت قرارداد).",
  },
  thetaToPrice: {
    label: OPTION_SCREEN_LABEL.thetaToPrice,
    help: "کاهش تقریبی ارزش قرارداد با گذشت یک روز (تتا)، به درصدِ قیمت بازار آن.",
  },
} as const;

export type OptionScreenTerm = keyof typeof OPTION_SCREEN_TERMS;

/** Every user-facing string of the screen card, for the wording check. */
export const OPTION_SCREEN_WORDING: readonly string[] = [
  ...Object.values(OPTION_SCREEN),
  ...Object.values(OPTION_SCREEN_LABEL),
  ...Object.values(OPTION_SCREEN_BASIS_SHORT),
  ...Object.values(OPTION_SCREEN_FIELDS),
  ...Object.values(OPTION_SCREEN_SORT_KEYS),
  ...Object.values(OPTION_SCREEN_DIRECTIONS),
  ...Object.values(FILTER_WORDS),
  ...Object.values(OPTION_SCREEN_TERMS).flatMap((term) => [term.label, term.help]),
];

// ── Sorting (the server's OptionScreen.SortValue and order rule) ──────────────────────────────────────────────────

export type OptionScreenSortKey =
  | "open_interest"
  | "difference"
  | "implied_to_historical"
  | "effective_leverage"
  | "theta_to_price"
  | "relative_spread"
  | "days_to_expiry";

export type OptionScreenSortDirection = "ascending" | "descending";

export const OPTION_SCREEN_SORT_ORDER: readonly OptionScreenSortKey[] = [
  "open_interest",
  "difference",
  "implied_to_historical",
  "effective_leverage",
  "theta_to_price",
  "relative_spread",
  "days_to_expiry",
];

export const isOptionScreenSortKey = (key: string): key is OptionScreenSortKey =>
  (OPTION_SCREEN_SORT_ORDER as readonly string[]).includes(key);

/** Spread and days to expiry read from low to high, the rest from high to low (the server's DefaultDirection). */
export const defaultScreenDirection = (key: OptionScreenSortKey): OptionScreenSortDirection =>
  key === "relative_spread" || key === "days_to_expiry" ? "ascending" : "descending";

const finite = (value: number | null | undefined): number | null =>
  value !== null && value !== undefined && Number.isFinite(value) ? value : null;

/** The value a row is ordered by; null puts it last whatever the direction. */
export function screenSortValue(row: OptionScreenRow, key: OptionScreenSortKey): number | null {
  switch (key) {
    case "open_interest":
      return finite(row.openInterest);
    case "difference":
      return figureValue(row.differenceFromMarket);
    case "implied_to_historical":
      return figureValue(row.impliedToHistorical);
    case "effective_leverage": {
      const leverage = figureValue(row.effectiveLeverage);
      return leverage === null ? null : Math.abs(leverage);
    }
    case "theta_to_price":
      return figureValue(row.thetaToPrice);
    case "relative_spread":
      return figureValue(row.relativeSpread);
    case "days_to_expiry":
      return finite(row.daysToExpiry);
  }
}

/** Ordinal comparison, as the server's StringComparer.Ordinal (UTF-16 code units). */
const ordinal = (a: string, b: string) => (a < b ? -1 : a > b ? 1 : 0);

/** The rows of the answer in another order: values in the direction, then missing values; symbol breaks ties. */
export function sortScreenRows(
  rows: readonly OptionScreenRow[],
  key: OptionScreenSortKey,
  direction: OptionScreenSortDirection,
): OptionScreenRow[] {
  const sign = direction === "ascending" ? 1 : -1;
  return [...rows].sort((a, b) => {
    const left = screenSortValue(a, key);
    const right = screenSortValue(b, key);
    if (left === null && right === null) return ordinal(a.contractSymbol, b.contractSymbol);
    if (left === null) return 1;
    if (right === null) return -1;
    if (left !== right) return (left - right) * sign;
    return ordinal(a.contractSymbol, b.contractSymbol);
  });
}

/** Rows shown before «show more». */
export const OPTION_SCREEN_VISIBLE_ROWS = 20;

// ── Text helpers ──────────────────────────────────────────────────────────────────────────────────────────────────

function filterValueText(field: string, value: number): string {
  if (field === "difference") return formatOptionDistance(value);
  if (field === "relative_spread" || field === "implied_volatility")
    return formatOptionPercent(value);
  if (field === "delta" || field === "implied_to_historical")
    return toPersianNumerals(value.toLocaleString("en-US", { maximumFractionDigits: 2 }));
  return formatOptionCount(value);
}

/** «روز تا سررسید ۱۰ تا ۶۰», «اسپرد نسبی حداکثر ۵٫۰٪», «نوع اختیار خرید»: the server's FilterText in Persian digits. */
export function screenFilterText(filter: OptionScreenFilterView): string {
  const label = OPTION_SCREEN_FIELDS[filter.field] ?? filter.field;
  if (filter.values && filter.values.length > 0)
    return `${label} ${filter.values.map((value) => FILTER_VALUE_TEXT[value] ?? value).join(` ${FILTER_WORDS.or} `)}`;
  const low = finite(filter.minimum);
  const high = finite(filter.maximum);
  if (low !== null && high !== null)
    return `${label} ${filterValueText(filter.field, low)} ${FILTER_WORDS.between} ${filterValueText(filter.field, high)}`;
  if (low !== null) return `${label} ${FILTER_WORDS.atLeast} ${filterValueText(filter.field, low)}`;
  if (high !== null)
    return `${label} ${FILTER_WORDS.atMost} ${filterValueText(filter.field, high)}`;
  return label;
}

export function screenSortText(key: string, direction: string, isDefault: boolean): string {
  return (
    fillWording(
      OPTION_SCREEN_LABEL.sortLine,
      OPTION_SCREEN_SORT_KEYS[key] ?? key,
      OPTION_SCREEN_DIRECTIONS[direction] ?? direction,
    ) + (isDefault ? OPTION_SCREEN.defaultSort : "")
  );
}

export const screenCountsText = (data: OptionScreenAnalysis) =>
  fillWording(
    OPTION_SCREEN.counts,
    formatOptionCount(data.totalMatches),
    formatOptionCount(data.universeSize),
  );

/** The three data times of a screen; the book line says when the book is not current. */
export function screenDataTimes(data: OptionScreenAnalysis): {
  snapshot: string;
  book: string;
  bookIsCurrent: boolean;
  openInterest: string | null;
} {
  const computed = formatOptionDateTime(data.snapshotComputedAt) ?? "—";
  const bookTime = data.orderBookIsCurrent ? formatOptionDateTime(data.orderBookObservedAt) : null;
  const openInterestTime = formatOptionDateTime(data.openInterestObservedAt);
  return {
    snapshot: fillWording(
      OPTION_SCREEN.snapshotTime,
      formatOptionDate(data.snapshotDate),
      computed,
    ),
    book: bookTime ? fillWording(OPTION_SCREEN.bookTime, bookTime) : OPTION_SCREEN.bookNotCurrent,
    bookIsCurrent: Boolean(bookTime),
    openInterest: openInterestTime
      ? fillWording(OPTION_SCREEN.openInterestTime, openInterestTime)
      : null,
  };
}

/** A signed difference as an unsigned amount plus words, so its meaning never depends on a colour or on bidi. */
export function screenDifferenceParts(
  value: number | null,
): { amount: string; words: string } | null {
  if (value === null) return null;
  const amount = formatOptionPercent(Math.abs(value));
  if (value > 0) return { amount, words: OPTION_SCREEN_LABEL.above };
  if (value < 0) return { amount, words: OPTION_SCREEN_LABEL.below };
  return { amount, words: OPTION_SCREEN_LABEL.equal };
}

/** Why the spread is empty, in the book's own words. */
export function screenBookText(book: string): string | null {
  if (book === "not_current") return OPTION_SCREEN_LABEL.bookNotCurrentShort;
  if (book === "empty") return OPTION_SCREEN_LABEL.noBook;
  if (book === "one_sided") return OPTION_SCREEN_LABEL.oneSided;
  return null;
}

/** Ratios such as IV ÷ HV90 and effective leverage, with the server's two decimals. */
export function formatScreenRatio(value: number | null | undefined, decimals = 2): string {
  const shown = finite(value);
  if (shown === null) return "—";
  return toPersianNumerals(
    shown.toLocaleString("en-US", {
      maximumFractionDigits: decimals,
      minimumFractionDigits: decimals,
    }),
  );
}
