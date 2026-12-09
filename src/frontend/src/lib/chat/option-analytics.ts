import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import type { OptionSelectionAnalysis } from "@/lib/chat/option-selection";
import type { OptionUnderlyingsAnalysis } from "@/lib/chat/option-underlyings";
import {
  formatOptionDate,
  formatOptionDistance,
  formatOptionMoney,
  formatOptionFeePercent,
  formatOptionPercent,
} from "@/lib/chat/option-comparison";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 170 option analytics: one contract's figures and an underlying's volatility. The server owns every figure
 * (price basis, model value, implied volatility, Greeks, break-even, leverages, flags) and rounds it once; this module
 * only names and formats them. It is the single owner of the two cards' Persian wording. The cards measure and never
 * recommend, so no string here may contain «بهترین», «مناسب», «پیشنهاد» or «فرصت».
 */

export type OptionAnalyticsKind =
  | "ContractAnalysis"
  | "Volatility"
  | "Scenario"
  | "Screen"
  | "Underlyings"
  | "Hedge"
  | "Selection";
export type OptionAnalyticsSide = "Call" | "Put";

/** A figure the server may leave out; `missing` / `solverFailure` say why (snake_case codes). */
export interface OptionFigure {
  value?: number | null;
  missing?: string | null;
  solverFailure?: string | null;
}

export interface OptionPriceBasisView {
  kind: "mid" | "last_trade" | "none" | string;
  price?: number | null;
  book: "two_sided" | "one_sided" | "empty" | "not_current" | string;
  bid?: number | null;
  ask?: number | null;
  relativeSpread?: number | null;
  tradedOnTradingDate: boolean;
}

export interface OptionGreeksValues {
  delta: number;
  gamma: number;
  thetaPerDay: number;
  vegaPerPoint: number;
  rhoPerPoint: number;
}

export interface OptionGreeksView {
  perShare: OptionGreeksValues;
  perContract: OptionGreeksValues;
  position: OptionGreeksValues;
  volatility: number;
  volatilitySource: "implied_at_basis" | "historical" | string;
}

export interface OptionHistoricalVolatilityView {
  windowReturns: number;
  volatility?: number | null;
  returnsUsed: number;
  missing?: string | null;
  limitHitShare?: number | null;
  daysWithBand: number;
  limitHitNote: boolean;
  adjustmentDays: number;
  provisionalAdjustment: boolean;
}

export interface OptionAnalyticsInputs {
  riskFreeAnnualRate?: number | null;
  riskFreeEffectiveFrom?: string | null;
  modelVolatilityWindow?: number | null;
  modelVolatility?: number | null;
  model: string;
  modelVersion: number;
  fees: { trade: number; exercise: number; shareTransferTax: number };
  underlyingClass: "Share" | "FundUnit" | "Unknown" | string;
  orderBookObservedAt?: string | null;
}

export interface OptionContractAnalysis {
  contractSymbol: string;
  underlyingSymbol: string;
  side: OptionAnalyticsSide;
  strikePrice: number;
  expiryDate: string;
  daysToExpiry: number;
  contractSize: number;
  underlyingPrice: number;
  underlyingTradingDate: string;
  underlyingObservedAt: string;
  priceBasis: OptionPriceBasisView;
  theoreticalValue: OptionFigure;
  differenceFromMarket: OptionFigure;
  impliedVolatility: OptionFigure;
  impliedVolatilityAtBid: OptionFigure;
  impliedVolatilityAtAsk: OptionFigure;
  greeks?: OptionGreeksView | null;
  greeksMissing?: string | null;
  intrinsicValue: number;
  timeValueAtMarket: OptionFigure;
  timeValueAtTheoretical: OptionFigure;
  priceSource?: "market_basis" | "theoretical" | string | null;
  breakEven: OptionFigure;
  breakEvenDistance: OptionFigure;
  simpleLeverage: OptionFigure;
  effectiveLeverage: OptionFigure;
  moneynessRatio: number;
  moneyness: "in_the_money" | "at_the_money" | "out_of_the_money" | string;
  quantity: number;
  positionValue: OptionFigure;
  historicalVolatility: OptionHistoricalVolatilityView[];
  flags: string[];
  inputs: OptionAnalyticsInputs;
}

export interface OptionAtTheMoneyVolatility {
  expiryDate: string;
  daysToExpiry: number;
  side: OptionAnalyticsSide;
  contractSymbol: string;
  strikePrice: number;
  basisKind: string;
  impliedVolatility: OptionFigure;
  flags: string[];
}

export interface OptionVolatilityAnalysis {
  underlyingSymbol: string;
  underlyingPrice: number;
  underlyingTradingDate: string;
  underlyingObservedAt: string;
  historicalVolatility: OptionHistoricalVolatilityView[];
  atTheMoney: OptionAtTheMoneyVolatility[];
  flags: string[];
  inputs: OptionAnalyticsInputs;
  /* Version 4 (Feature 172): calls first, then puts; absent before version 4 and without a daily snapshot. */
  impliedVolatilityHistory?: OptionImpliedVolatilityHistoryView[] | null;
}

/**
 * Feature 172: an underlying's implied volatility against its own past, for one side. Rank and percentile are fractions
 * (0–1) the server computed; `missing` is `insufficient_history`, `flat_range` or `no_history`.
 */
export interface OptionImpliedVolatilityHistoryView {
  side: OptionAnalyticsSide;
  latest?: number | null;
  latestDate?: string | null;
  latestContractSymbol?: string | null;
  minimum?: number | null;
  maximum?: number | null;
  rank: OptionFigure;
  percentile: OptionFigure;
  observations: number;
  minimumObservations: number;
  windowTradingDays: number;
  windowFrom?: string | null;
  windowTo?: string | null;
  backfilledObservations: number;
  backfilledThrough?: string | null;
}

/**
 * One grid node (Feature 171): change and shift as fraction and points, prices in rial, P&L whole rial rounded down.
 * Version 3 adds `feasible` and `profitLossPercent` (a fraction rounded down to 0.001).
 */
export interface OptionScenarioNodeView {
  move: number;
  dayOffset: number;
  volatilityShift: number;
  underlyingPrice: number;
  optionValue: number;
  profitLoss: number;
  exercised: boolean;
  feasible?: boolean;
  profitLossPercent?: number | null;
}

/** Version 3: fewest trading sessions after today (0 = today); version 2: trading days by the band formula. */
export interface OptionScenarioReachView {
  move: number;
  tradingDays: number;
}

/** Version 3: the prices the daily band lets the share reach by one valuation date. */
export interface OptionScenarioReachRangeView {
  dayOffset: number;
  date: string;
  sessions: number;
  lowest: number;
  highest: number;
}

export interface OptionScenarioExtremesView {
  volatilityShift: number;
  minimum: OptionScenarioNodeView;
  maximum: OptionScenarioNodeView;
}

/** Version 3: the underlying price at expiry beyond which the contract is not exercised. */
export interface OptionScenarioThresholdView {
  price: number;
  move: number;
  direction: "at_or_below" | "at_or_above" | string;
  outcome: "full_loss" | "premium_kept" | "not_exercised" | string;
}

export interface OptionScenarioCapitalView {
  basis: "total_paid" | "net_capital" | "premium_received" | string;
  amount: number;
}

export interface OptionScenarioCurveView {
  dayOffset: number;
  volatilityShift: number;
  profitLoss: number[];
}

export interface OptionScenarioHeadlineEntryView {
  dayOffset: number;
  date: string;
  profitLoss: number;
  profitLossPercent: number;
  feasible: boolean;
}

/** Version 3: one direct-answer line, chosen by the server (design D5). */
export interface OptionScenarioHeadlineView {
  kind: "requested" | "no_change" | string;
  move: number;
  underlyingPrice: number;
  minimumSessions?: number | null;
  entries: OptionScenarioHeadlineEntryView[];
}

/** The P&L grid of one position (Feature 171). */
export interface OptionScenarioAnalysis {
  contractSymbol: string;
  underlyingSymbol: string;
  side: OptionAnalyticsSide;
  strikePrice: number;
  expiryDate: string;
  daysToExpiry: number;
  contractSize: number;
  underlyingPrice: number;
  underlyingTradingDate: string;
  underlyingObservedAt: string;
  stance: "long" | "short" | "covered" | string;
  position: "long_call" | "short_call" | "long_put" | "short_put" | "covered_call" | string;
  quantity: number;
  entryPrice: number;
  entryPriceSource: "user" | "ask_fill" | "bid_fill" | "market_basis" | string;
  marketBasisKind: string;
  marketBasisPrice?: number | null;
  shareEntryPrice?: number | null;
  volatility: number;
  volatilitySource: "implied_at_basis" | "historical" | "not_needed" | string;
  moves: number[];
  dayOffsets: number[];
  valuationDates: string[];
  volatilityShifts: number[];
  requestedMoves: number[];
  requestedDays: number[];
  requestedVolatilityShifts: number[];
  nodes: OptionScenarioNodeView[];
  breakEvens: number[];
  minimum: OptionScenarioNodeView;
  maximum: OptionScenarioNodeView;
  bandWidth?: number | null;
  daysToReachMissing?: string | null;
  daysToReach: OptionScenarioReachView[];
  flags: string[];
  inputs: OptionAnalyticsInputs;
  /* Version 3 (change 171 scenario-direct-answer-and-feasibility); absent in version-2 payloads. */
  bandStatus?: "current" | "earlier_day" | "unknown" | string | null;
  reach?: OptionScenarioReachRangeView[] | null;
  extremes?: OptionScenarioExtremesView[] | null;
  threshold?: OptionScenarioThresholdView | null;
  capital?: OptionScenarioCapitalView | null;
  headline?: OptionScenarioHeadlineView[] | null;
  curveMoves?: number[] | null;
  curves?: OptionScenarioCurveView[] | null;
  /*
   * Version 5 (change 168 «option-answer-refresh»): the underlying prices the question asked for, as asked;
   * `requestedMoves` holds the changes they were turned into. Absent when none was asked and before version 5.
   */
  requestedTargetPrices?: number[] | null;
}

export interface OptionAnalytics {
  version: number;
  kind: OptionAnalyticsKind;
  contract?: OptionContractAnalysis | null;
  volatility?: OptionVolatilityAnalysis | null;
  scenario?: OptionScenarioAnalysis | null;
  /* Version 4 (Feature 172). */
  screen?: OptionScreenAnalysis | null;
  /* Version 6 (Feature 188 part A): the underlyings that have listed options. */
  underlyings?: OptionUnderlyingsAnalysis | null;
  /* Version 7 (Feature 188 part B): the protective put hedge. */
  hedge?: OptionHedgeAnalysis | null;
  /* Version 8 (Feature 196): contract selection, sizing and scenarios. */
  selection?: OptionSelectionAnalysis | null;
}

// ── Screen payload (Feature 172; the server's OptionScreenAnalysis) ───────────────────────────────────────────────

/** One applied filter; fractions (0.05 = 5%). `values` only for `side` (call, put) and `moneyness`. */
export interface OptionScreenFilterView {
  field: string;
  minimum?: number | null;
  maximum?: number | null;
  values?: string[] | null;
}

/**
 * One contract of a screen. Market price, theoretical value, difference, volatilities, Greeks, leverage, volume and
 * trade value come from the daily snapshot; bid, ask, spread, depth and open interest are the current ones.
 */
export interface OptionScreenRow {
  contractSymbol: string;
  underlyingSymbol: string;
  side: OptionAnalyticsSide;
  strikePrice: number;
  expiryDate: string;
  daysToExpiry: number;
  contractSize: number;
  underlyingPrice: number;
  moneyness: "in_the_money" | "at_the_money" | "out_of_the_money" | string;
  basisKind: "mid" | "last_trade" | "close" | "none" | string;
  marketPrice: OptionFigure;
  theoreticalValue: OptionFigure;
  differenceFromMarket: OptionFigure;
  impliedVolatility: OptionFigure;
  historicalVolatility90?: number | null;
  impliedToHistorical: OptionFigure;
  /* Per share, in display units. */
  greeks?: OptionGreeksValues | null;
  greeksMissing?: string | null;
  effectiveLeverage: OptionFigure;
  thetaToPrice: OptionFigure;
  book: "two_sided" | "one_sided" | "empty" | "not_current" | string;
  bid?: number | null;
  ask?: number | null;
  relativeSpread: OptionFigure;
  bidDepth?: number | null;
  askDepth?: number | null;
  openInterest?: number | null;
  volume?: number | null;
  tradeValue?: number | null;
  flags: string[];
}

export interface OptionScreenAnalysis {
  /* Null for the whole market. */
  underlyingSymbol?: string | null;
  filters: OptionScreenFilterView[];
  sortKey: string;
  sortDirection: "ascending" | "descending" | string;
  sortIsDefault: boolean;
  limit: number;
  totalMatches: number;
  universeSize: number;
  rows: OptionScreenRow[];
  snapshotDate: string;
  snapshotComputedAt: string;
  asOfDate: string;
  orderBookIsCurrent: boolean;
  orderBookObservedAt?: string | null;
  openInterestObservedAt?: string | null;
  model: string;
  modelVersion: number;
}

// ── Wording (the server's OptionAnalyticsWording says the same) ───────────────────────────────────────────────────

export const OPTION_ANALYTICS_CONTRACT_TITLE = "تحلیل قرارداد";
export const OPTION_ANALYTICS_VOLATILITY_TITLE = "نوسان";
export const OPTION_ANALYTICS_DISCLAIMER =
  "این ارقام با مدل بلک\u2060–\u2060شولز از دادهٔ بازار محاسبه شده‌اند؛ ارزش نظری قیمت هدف نیست و پیش‌بینی قطعی یا توصیهٔ سرمایه‌گذاری نیست.";
export const OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE =
  "سربه‌سر و اهرم با ارزش نظری حساب شده‌اند، چون قیمت بازار امروز نیست.";
export const OPTION_ANALYTICS_LIMIT_HIT_NOTE =
  "روزها در سقف یا کف دامنه بوده؛ نوسان تاریخی احتمالاً کمتر از واقع است.";
export const OPTION_ANALYTICS_CHART_TITLE = "نوسان تاریخی و ضمنی";
export const OPTION_ANALYTICS_ATM_TITLE = "نوسان ضمنی قراردادِ نزدیک به قیمت سهم در هر سررسید";
export const OPTION_ANALYTICS_HISTORICAL_TITLE = "نوسان تاریخی";
export const OPTION_ANALYTICS_GREEKS_TITLE = "یونانی‌ها";

export const OPTION_ANALYTICS_FLAG_TEXT: Record<string, string> = {
  underlying_halted: "نماد پایه در روز محاسبه متوقف است؛ ارقام بر پایهٔ آخرین قیمت است.",
  underlying_status_unknown: "وضعیت معاملاتی نماد پایه برای این روز ثبت نشده است.",
  contract_halted: "قرارداد در روز محاسبه متوقف است.",
  contract_status_unknown: "وضعیت معاملاتی قرارداد برای این روز ثبت نشده است.",
  underlying_at_upper_limit: "سهم پایه در سقف دامنهٔ نوسان است (احتمال صف خرید).",
  underlying_at_lower_limit: "سهم پایه در کف دامنهٔ نوسان است (احتمال صف فروش).",
  order_book_not_current: "عمق سفارش به‌روز نیست.",
  one_sided_book: "سفارش فقط در یک سمت هست؛ قیمت میانی ساخته نشد.",
  no_orders: "سفارشی در عمق بازار نیست.",
  wide_spread: "فاصلهٔ سرخط خرید و فروش بیش از ۱۰٪ است.",
  not_traded_today: "قرارداد امروز معامله نشده است.",
  historical_window_incomplete: "تاریخچهٔ قیمت برای همهٔ بازه‌های نوسان تاریخی کافی نیست.",
};

export const OPTION_ANALYTICS_MISSING_TEXT: Record<string, string> = {
  no_risk_free_rate: "نرخ بدون ریسک برای این روز ثبت نشده است",
  no_historical_volatility: "نوسان تاریخی کافی نیست",
  no_market_price: "قیمت بازار امروز وجود ندارد",
  at_expiry: "قرارداد امروز سررسید می‌شود",
  no_two_sided_book: "دو سمت سفارش موجود نیست",
  implied_volatility_not_solved: "نوسان ضمنی برای این قیمت یافت نشد",
  no_price: "قیمتی برای محاسبه نیست",
  insufficient_history: "تاریخچه کافی نیست",
  non_positive_close: "قیمت پایانی نامعتبر در تاریخچه",
  invalid_input: "ورودی نامعتبر",
};

export const OPTION_ANALYTICS_SOLVER_TEXT: Record<string, string> = {
  below_intrinsic: "قیمت زیر ارزش ذاتی تنزیل‌شده است",
  above_upper_bound: "قیمت از سقف مدل بالاتر است",
  expiry_too_near: "کمتر از یک روز تا سررسید مانده است",
  below_volatility_range: "نوسان ضمنی کمتر از ۱٪ است",
  above_volatility_range: "نوسان ضمنی بیش از ۵۰۰٪ است",
  no_convergence: "محاسبه به جواب نرسید",
  invalid_input: "ورودی نامعتبر",
};

export const OPTION_ANALYTICS_BASIS_TEXT: Record<string, string> = {
  mid: "میانگین سرخط خرید و فروش",
  last_trade: "آخرین معاملهٔ امروز",
  close: "قیمت پایانی",
  none: "قیمت بازار ندارد",
};

export const OPTION_ANALYTICS_MONEYNESS_TEXT: Record<string, string> = {
  in_the_money: "در سود",
  at_the_money: "در حوالی قیمت اعمال",
  out_of_the_money: "در زیان",
};

export const OPTION_ANALYTICS_SIDE_TEXT: Record<OptionAnalyticsSide, string> = {
  Call: "اختیار خرید",
  Put: "اختیار فروش",
};

export const OPTION_ANALYTICS_SIDE_SHORT: Record<OptionAnalyticsSide, string> = {
  Call: "خرید",
  Put: "فروش",
};

export const OPTION_ANALYTICS_GREEK_LABEL: Record<keyof OptionGreeksValues, string> = {
  delta: "دلتا",
  gamma: "گاما",
  thetaPerDay: "تتا (هر روز)",
  vegaPerPoint: "وگا (هر ۱ واحد نوسان)",
  rhoPerPoint: "رو (هر ۱ واحد نرخ)",
};

export const OPTION_ANALYTICS_LABEL = {
  underlyingPrice: "قیمت سهم پایه",
  strike: "قیمت اعمال",
  expiry: "سررسید",
  marketPrice: "قیمت بازار",
  theoreticalValue: "ارزش نظری",
  difference: "اختلاف با بازار",
  impliedVolatility: "نوسان ضمنی",
  impliedRange: "بازهٔ خرید تا فروش",
  breakEven: "سربه‌سر در سررسید",
  intrinsicValue: "ارزش ذاتی",
  timeValue: "ارزش زمانی",
  simpleLeverage: "اهرم ساده",
  effectiveLeverage: "اهرم مؤثر",
  moneyness: "وضعیت",
  moneynessRatio: "نسبت قیمت به اعمال",
  position: "ارزش موقعیت",
  perShare: "هر سهم",
  perContract: "هر قرارداد",
  wholePosition: "کل موقعیت",
  greeksVolatilityImplied: "با نوسان ضمنی",
  greeksVolatilityHistorical: "با نوسان تاریخی",
  days: "روز",
  basis: "مبنا",
  inputs: "ورودی‌ها",
  riskFreeRate: "نرخ بدون ریسک",
  modelVolatility: "نوسان مدل",
  model: "مدل بلک\u2060–\u2060شولز بدون سود نقدی، نسخهٔ",
  fees: "کارمزدها",
  dataTime: "زمان عمق سفارش",
  historical: "تاریخی",
} as const;

// ── IV history wording (Feature 172; the server's OptionAnalyticsWording.History* says the same) ────────────────────

export const OPTION_IV_HISTORY = {
  title: "نوسان ضمنی در برابر گذشتهٔ خودش",
  latest: "{0}: نوسان ضمنی آخرین روز {1} ({2}، قرارداد {3})",
  latestLabel: "نوسان ضمنی آخرین روز",
  latestOf: "{0}، قرارداد {1}",
  rank: "کمینه و بیشینهٔ بازه {0} تا {1}؛ جایگاه آخرین مقدار میان این دو {2} است (۰٪ یعنی کمینه، ۱۰۰٪ یعنی بیشینه)",
  percentile: "در {0} روزهای بازه نوسان ضمنی کمتر از آخرین مقدار بوده است",
  flatRange: "کمینه و بیشینهٔ بازه برابرند؛ جایگاه در بازه معنا ندارد",
  window: "{0} روز داده از {1} تا {2} (بازهٔ حداکثر {3} روز معاملاتی)",
  insufficient: "تنها {0} روز داده هست؛ برای مقایسه با گذشته دست‌کم {1} روز لازم است",
  none: "هنوز تاریخچه‌ای از نوسان ضمنی ثبت نشده است",
  backfilled: "{0} روز از این داده‌ها تا {1} از قیمت پایانی همان روز بازسازی شده است",
  basis: "مقدار هر روز: نوسان ضمنی قرارداد نزدیک به قیمت سهم در نزدیک‌ترین سررسیدِ دست‌کم ۱۴ روزه.",
  neutral: "بالا یا پایین بودن این دو عدد به‌تنهایی نشانهٔ خرید یا فروش نیست.",
  rankLabel: "جایگاه در بازه",
  percentileLabel: "صدک",
  minimum: "کمینه",
  maximum: "بیشینه",
  helpButton: "توضیح {0}",
  rankHelp:
    "جایگاه آخرین نوسان ضمنی میان کمترین و بیشترین مقدار بازه: ۰٪ یعنی برابر کمینه و ۱۰۰٪ یعنی برابر بیشینه. فقط به همین دو مقدار بستگی دارد.",
  percentileHelp:
    "سهم روزهای بازه که نوسان ضمنی‌شان کمتر از آخرین مقدار بوده است. به همهٔ روزهای بازه بستگی دارد، نه فقط به کمینه و بیشینه.",
} as const;

export const OPTION_IV_HISTORY_SIDE_TEXT: Record<OptionAnalyticsSide, string> = {
  Call: "اختیار خرید",
  Put: "اختیار فروش",
};

// ── Scenario wording (Feature 171; the server's OptionAnalyticsWording says the same) ─────────────────────────────

export const OPTION_SCENARIO_TITLE = "سناریوی سود و زیان";
export const OPTION_SCENARIO_NOTE =
  "این جدول نتیجهٔ حرکت‌های فرضی قیمت، زمان و نوسان است، نه احتمال رخ دادن آن‌ها؛ ارزش پیش از سررسید با مدل حساب شده و در بازار کم‌عمق شاید بستن موقعیت به همین قیمت ممکن نباشد.";
/** Exercise is not automatic: the assumption behind every figure at expiry (OQ-237). */
export const OPTION_SCENARIO_EXERCISE_NOTE =
  "نتیجهٔ سررسید با این فرض حساب شده است: تسویه فیزیکی است و دارنده هر جا که اعمال پس از کارمزد به سود او باشد درخواست اعمال می‌دهد. اعمال خودکار نیست؛ بدون درخواست، قرارداد در سود هم ممکن است بدون اعمال منقضی شود. نتیجهٔ تسویهٔ نقدی می‌تواند فرق کند.";
export const OPTION_SCENARIO_SHARE_LEG_NOTE =
  "سهمِ کاورد کال بدون کارمزد خرید و فروش سهم حساب شده است.";
export const OPTION_SCENARIO_BAND_UNKNOWN =
  "دامنهٔ نوسان سهم پایه ثبت نشده است؛ تعداد روزهای لازم برای هر حرکت محاسبه نشد.";

export const OPTION_SCENARIO_POSITION_TEXT: Record<string, string> = {
  long_call: "خرید اختیار خرید",
  short_call: "فروش اختیار خرید",
  long_put: "خرید اختیار فروش",
  short_put: "فروش اختیار فروش",
  covered_call: "کاورد کال (سهم و فروش اختیار خرید)",
};

export const OPTION_SCENARIO_ENTRY_SOURCE_TEXT: Record<string, string> = {
  user: "قیمتی که نوشتید",
  ask_fill: "سرخط فروش بازار",
  bid_fill: "سرخط خرید بازار",
  market_basis: "قیمت بازار",
};

/** The direct answer (change 171 D5); `{0}`… are filled by {@link fillWording}. */
export const OPTION_SCENARIO_HEADLINE = {
  up: "اگر {0} {1} بالا برود ({2} ریال)",
  down: "اگر {0} {1} پایین بیاید ({2} ریال)",
  noChange: "اگر قیمت {0} تا سررسید تغییر نکند ({1} ریال)",
  atExpiry: "در سررسید",
  today: "اگر امروز برسد",
  byDate: "اگر تا {0} برسد",
  profit: "سود",
  loss: "زیان",
  none: "بدون سود و زیان",
  onPremiumReceived: "نسبت به پریمیوم دریافتی",
  notFeasible: "با دامنهٔ نوسان تا این روز شدنی نیست",
  minimumSessions: "رسیدن به این قیمت دست‌کم {0} جلسهٔ معاملاتی طول می‌کشد، پس امروز شدنی نیست.",
  feasibleToday: "این قیمت امروز در دامنهٔ نوسان است.",
  feasibilityUnknown: "دامنهٔ نوسان سهم پایه ثبت نشده است؛ شدنی بودن هر حرکت معلوم نیست.",
} as const;

/** «۱ قرارداد ضمخا۹۰۲۳ (۱٬۰۰۰ سهم) با ۳۷۶٬۳۷۶ ریال هزینه» per capital basis (OQ-215). */
export const OPTION_SCENARIO_HEADLINE_POSITION: Record<string, string> = {
  total_paid: "{0} قرارداد {1} ({2} سهم) با {3} ریال هزینه",
  net_capital: "{0} قرارداد {1} ({2} سهم) با {3} ریال سرمایهٔ خالص",
  premium_received: "{0} قرارداد {1} ({2} سهم) با {3} ریال پریمیوم دریافتی",
};

/** The full-loss threshold (change 171 D6, OQ-219). */
export const OPTION_SCENARIO_THRESHOLD_LABEL: Record<string, string> = {
  full_loss: "زیان کامل در سررسید",
  premium_kept: "کل پریمیوم می‌ماند",
  not_exercised: "اعمال برای دارنده سودی ندارد",
};

export const OPTION_SCENARIO_THRESHOLD_OUTCOME: Record<string, string> = {
  full_loss: "کل {0} ریال پرداختی از دست می‌رود.",
  premium_kept: "اعمال برای دارنده سودی ندارد؛ اگر اعمال نکند، کل پریمیوم برای شما می‌ماند.",
  not_exercised: "اعمال برای دارنده سودی ندارد؛ اگر اعمال نکند، سهم نزد شما می‌ماند.",
};

export const OPTION_SCENARIO_THRESHOLD_SHORT: Record<string, string> = {
  full_loss: "زیان کامل",
  premium_kept: "اعمال سودی ندارد",
  not_exercised: "اعمال سودی ندارد",
};

export const OPTION_SCENARIO_THRESHOLD_PRICE = {
  at_or_below: "{0} ریال یا کمتر",
  at_or_above: "{0} ریال یا بیشتر",
} as const;

export const OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT: Record<string, string> = {
  implied_at_basis: "نوسان ضمنی قرارداد",
  historical: "نوسان تاریخی سهم پایه",
  not_needed: "لازم نیست (فقط سررسید)",
};

export const OPTION_SCENARIO_LABEL = {
  entryPrice: "قیمت ورود",
  shareEntryPrice: "قیمت سهمِ کاورد کال",
  contracts: "قرارداد",
  breakEven: "سربه‌سر در سررسید",
  minimum: "کمترین نتیجه در جدول",
  maximum: "بیشترین نتیجه در جدول",
  daysToReach: "کمترین روز معاملاتی لازم با دامنهٔ نوسان امروز",
  chartTitle: "سود و زیان بر حسب قیمت سهم پایه",
  chartUnitMillion: "سود و زیان (میلیون ریال)",
  chartUnitRial: "سود و زیان (ریال)",
  todayPrice: "قیمت امروز",
  tableTitle: "سود و زیان (ریال، پس از کارمزد)",
  volatilityTabs: "تغییر نوسان",
  volatilityNow: "نوسان امروز",
  volatility: "نوسان سناریو",
  today: "امروز",
  atExpiry: "در سررسید",
  daysLater: "روز بعد",
  underlyingPrice: "قیمت سهم",
  noChange: "بدون تغییر",
  up: "بالا",
  down: "پایین",
  requested: "درخواستی",
  rial: "ریال",
  expiryUnchanged: "نوسان روی نتیجهٔ سررسید اثری ندارد.",
  minimumFeasible: "کمترین نتیجهٔ شدنی در جدول",
  maximumFeasible: "بیشترین نتیجهٔ شدنی در جدول",
  sessionsToReach: "کمترین جلسهٔ معاملاتی لازم پس از امروز",
  sessions: "جلسه",
  reachableToday: "امروز",
  infeasibleNote:
    "خانه‌های کم‌رنگ با * را دامنهٔ نوسان تا آن روز اجازه نمی‌دهد؛ جلسه‌ها شنبه تا چهارشنبه شمرده شده‌اند، بدون احتساب تعطیلات رسمی.",
  bandEarlierDay: "دامنهٔ نوسان امروز ثبت نشده است؛ دامنهٔ آخرین روز ثبت‌شده به کار رفت.",
  unitToggle: "نمایش جدول",
  unitRial: "ریال",
  unitPercent: "درصد",
  tablePercentTitle: "سود و زیان (درصد، پس از کارمزد)",
  slider: "قیمت سهم پایه روی نمودار",
  readoutTitle: "نتیجه در قیمت انتخاب‌شده",
  readoutHint: "نشانگر را روی نمودار بکشید یا اسلایدر را حرکت دهید.",
  notFeasibleShort: "شدنی نیست",
  breakEvenHere: "سربه‌سر",
} as const;

/** Every user-facing string of the cards, for the wording check. */
export const OPTION_ANALYTICS_WORDING: readonly string[] = [
  OPTION_SCENARIO_TITLE,
  OPTION_SCENARIO_NOTE,
  OPTION_SCENARIO_EXERCISE_NOTE,
  OPTION_SCENARIO_SHARE_LEG_NOTE,
  OPTION_SCENARIO_BAND_UNKNOWN,
  ...Object.values(OPTION_SCENARIO_POSITION_TEXT),
  ...Object.values(OPTION_SCENARIO_ENTRY_SOURCE_TEXT),
  ...Object.values(OPTION_SCENARIO_VOLATILITY_SOURCE_TEXT),
  ...Object.values(OPTION_SCENARIO_LABEL),
  ...Object.values(OPTION_SCENARIO_HEADLINE),
  ...Object.values(OPTION_SCENARIO_HEADLINE_POSITION),
  ...Object.values(OPTION_SCENARIO_THRESHOLD_LABEL),
  ...Object.values(OPTION_SCENARIO_THRESHOLD_OUTCOME),
  ...Object.values(OPTION_SCENARIO_THRESHOLD_SHORT),
  ...Object.values(OPTION_SCENARIO_THRESHOLD_PRICE),
  OPTION_ANALYTICS_CONTRACT_TITLE,
  OPTION_ANALYTICS_VOLATILITY_TITLE,
  OPTION_ANALYTICS_DISCLAIMER,
  OPTION_ANALYTICS_THEORETICAL_PRICE_NOTE,
  OPTION_ANALYTICS_LIMIT_HIT_NOTE,
  OPTION_ANALYTICS_CHART_TITLE,
  OPTION_ANALYTICS_ATM_TITLE,
  OPTION_ANALYTICS_HISTORICAL_TITLE,
  OPTION_ANALYTICS_GREEKS_TITLE,
  ...Object.values(OPTION_ANALYTICS_FLAG_TEXT),
  ...Object.values(OPTION_ANALYTICS_MISSING_TEXT),
  ...Object.values(OPTION_ANALYTICS_SOLVER_TEXT),
  ...Object.values(OPTION_ANALYTICS_BASIS_TEXT),
  ...Object.values(OPTION_ANALYTICS_MONEYNESS_TEXT),
  ...Object.values(OPTION_ANALYTICS_SIDE_TEXT),
  ...Object.values(OPTION_ANALYTICS_GREEK_LABEL),
  ...Object.values(OPTION_ANALYTICS_LABEL),
  ...Object.values(OPTION_IV_HISTORY),
  ...Object.values(OPTION_IV_HISTORY_SIDE_TEXT),
];

// ── Helpers ───────────────────────────────────────────────────────────────────────────────────────────────────────

const hasValue = (value: number | null | undefined): value is number =>
  value !== null && value !== undefined && Number.isFinite(value);

/** The payload has something to draw: a contract analysis or a volatility analysis. */
/*
 * Change 168 «option-answer-refresh»: a value per card that changes whenever any of the data the card shows is newer.
 * A refresh that brings the same value back says «دادهٔ تازه‌تری ثبت نشده است.».
 */
export function optionContractAnalysisDataTime(data: OptionContractAnalysis): string {
  return `${data.inputs.orderBookObservedAt ?? ""}|${data.underlyingObservedAt}`;
}

export function optionVolatilityDataTime(data: OptionVolatilityAnalysis): string {
  return `${data.underlyingObservedAt}|${data.inputs.orderBookObservedAt ?? ""}`;
}

export function optionScreenDataTime(data: OptionScreenAnalysis): string {
  return `${data.snapshotComputedAt}|${data.orderBookObservedAt ?? ""}|${data.openInterestObservedAt ?? ""}`;
}

export function optionScenarioDataTime(data: OptionScenarioAnalysis): string {
  return `${data.inputs.orderBookObservedAt ?? ""}|${data.underlyingObservedAt}`;
}

export function hasOptionAnalyticsCard(
  data: OptionAnalytics | null | undefined,
): data is OptionAnalytics {
  if (!data) return false;
  if (data.kind === "ContractAnalysis") return Boolean(data.contract);
  if (data.kind === "Volatility") return Boolean(data.volatility);
  if (data.kind === "Scenario") return Boolean(data.scenario && data.scenario.nodes.length > 0);
  if (data.kind === "Screen") return Boolean(data.screen && data.screen.rows.length > 0);
  if (data.kind === "Underlyings")
    return Boolean(data.underlyings && data.underlyings.rows.length > 0);
  // Feature 188 part B: an empty case still draws its card (the reason and the contract table).
  if (data.kind === "Hedge") return Boolean(data.hedge);
  // Feature 196: shown only when contracts were compared; otherwise the text answer says why.
  if (data.kind === "Selection") return Boolean(data.selection && data.selection.rows.length > 0);
  return false;
}

export function optionFlagText(code: string): string {
  return OPTION_ANALYTICS_FLAG_TEXT[code] ?? code;
}

/** Why a figure is left out: the solver's reason first, then the missing input; empty when there is a value. */
export function optionFigureReason(figure: OptionFigure | null | undefined): string {
  if (!figure || hasValue(figure.value)) return "";
  if (figure.solverFailure && OPTION_ANALYTICS_SOLVER_TEXT[figure.solverFailure])
    return OPTION_ANALYTICS_SOLVER_TEXT[figure.solverFailure];
  if (figure.missing) return OPTION_ANALYTICS_MISSING_TEXT[figure.missing] ?? figure.missing;
  return "";
}

export function optionMissingText(code: string | null | undefined): string {
  if (!code) return "";
  return OPTION_ANALYTICS_MISSING_TEXT[code] ?? code;
}

export const figureValue = (figure: OptionFigure | null | undefined): number | null =>
  figure && hasValue(figure.value) ? figure.value : null;

/** A volatility or rate fraction as «۴۰٫۰٪»; «—» when absent. */
export const formatAnalyticsPercent = (value: number | null | undefined, decimals = 1) =>
  formatOptionPercent(value, decimals);

export const formatAnalyticsMoney = formatOptionMoney;
export const formatAnalyticsDistance = formatOptionDistance;
export const formatAnalyticsDate = formatOptionDate;

/** A plain number with the given decimals (Greeks, leverage, ratios); «—» when absent. */
export function formatAnalyticsNumber(
  value: number | null | undefined,
  maximumFractionDigits: number,
  minimumFractionDigits = 0,
): string {
  if (!hasValue(value)) return "—";
  return toPersianNumerals(
    value.toLocaleString("en-US", { maximumFractionDigits, minimumFractionDigits }),
  );
}

/** Per-share and per-contract Greeks use different precision; the server already rounded them. */
export function formatGreek(
  key: keyof OptionGreeksValues,
  value: number,
  scale: "share" | "contract",
): string {
  if (scale === "share") return formatAnalyticsNumber(value, key === "gamma" ? 8 : 4);
  if (key === "delta") return formatAnalyticsNumber(value, 2);
  if (key === "gamma") return formatAnalyticsNumber(value, 6);
  return formatAnalyticsNumber(value, 0);
}

/** «معامله ۰٫۱۰٪، اعمال ۰٫۰۵٪» plus the transfer tax at exercise of a share put. */
export function optionAnalyticsFeesText(
  inputs: OptionAnalyticsInputs,
  side?: OptionAnalyticsSide,
): string {
  const parts = [
    `معامله ${formatOptionFeePercent(inputs.fees.trade)}`,
    `اعمال ${formatOptionFeePercent(inputs.fees.exercise)}`,
  ];
  if (side === "Put") {
    const tax = inputs.underlyingClass === "FundUnit" ? 0 : inputs.fees.shareTransferTax;
    parts.push(`مالیات نقل‌وانتقال ${formatOptionFeePercent(tax)}`);
  }
  return `${OPTION_ANALYTICS_LABEL.fees}: ${parts.join("، ")}`;
}

/** «نرخ بدون ریسک ۴۱٫۵٪ (از ۱۴۰۵/۰۸/۱۰)، نوسان مدل: تاریخی ۹۰ روز ۴۰٫۰٪، مدل بلک–شولز …» */
export function optionAnalyticsInputsText(inputs: OptionAnalyticsInputs): string {
  let text = `${OPTION_ANALYTICS_LABEL.inputs}: ${OPTION_ANALYTICS_LABEL.riskFreeRate} ${formatOptionPercent(inputs.riskFreeAnnualRate)}`;
  if (inputs.riskFreeEffectiveFrom)
    text += ` (از ${formatOptionDate(inputs.riskFreeEffectiveFrom)})`;
  if (hasValue(inputs.modelVolatilityWindow) && hasValue(inputs.modelVolatility))
    text += `، ${OPTION_ANALYTICS_LABEL.modelVolatility}: ${OPTION_ANALYTICS_LABEL.historical} ${toPersianNumerals(String(inputs.modelVolatilityWindow))} ${OPTION_ANALYTICS_LABEL.days} ${formatOptionPercent(inputs.modelVolatility)}`;
  text += `، ${OPTION_ANALYTICS_LABEL.model} ${toPersianNumerals(String(inputs.modelVersion))}`;
  return text;
}

export interface VolatilityBar {
  key: string;
  label: string;
  value: number;
  kind: "historical" | "implied";
}

/**
 * The bars of the volatility chart: HV 30/60/90 and the ATM implied volatility of each expiry and side, only the ones
 * with a value. The same numbers are shown as text next to the chart.
 */
export function volatilityBars(data: OptionVolatilityAnalysis): VolatilityBar[] {
  const historical = data.historicalVolatility
    .filter((window) => hasValue(window.volatility))
    .map((window) => ({
      key: `hv-${window.windowReturns}`,
      label: `${OPTION_ANALYTICS_LABEL.historical} ${toPersianNumerals(String(window.windowReturns))} ${OPTION_ANALYTICS_LABEL.days}`,
      value: window.volatility as number,
      kind: "historical" as const,
    }));
  const implied = data.atTheMoney
    .filter((row) => hasValue(row.impliedVolatility.value))
    .map((row) => ({
      key: `iv-${row.contractSymbol}`,
      label: `ضمنی ${OPTION_ANALYTICS_SIDE_SHORT[row.side]} ${toPersianNumerals(String(row.daysToExpiry))} ${OPTION_ANALYTICS_LABEL.days}`,
      value: row.impliedVolatility.value as number,
      kind: "implied" as const,
    }));
  return [...historical, ...implied];
}

/** The chart's text alternative: every bar as «label: value». */
export function volatilityChartSummary(bars: VolatilityBar[]): string {
  return bars.map((bar) => `${bar.label}: ${formatOptionPercent(bar.value)}`).join("؛ ");
}

// ── Scenario helpers (Feature 171) ────────────────────────────────────────────────────────────────────────────────

/** The changes whose days-to-reach the answer shows when the question asked for none (the server's text uses the same). */
export const OPTION_SCENARIO_DEFAULT_REACH_MOVES: readonly number[] = [0.1, -0.1, 0.3, -0.3];

export type ProfitLossTone = "gain" | "loss" | "flat";

export const profitLossTone = (value: number): ProfitLossTone =>
  value > 0 ? "gain" : value < 0 ? "loss" : "flat";

/** «+۱۲٬۳۴۵» / «−۱۲٬۳۴۵» / «۰»: the sign is text, never colour alone, and never depends on text direction. */
export function formatSignedMoney(value: number): string {
  if (value === 0) return formatOptionMoney(0);
  return `${value > 0 ? "+" : "−"}${formatOptionMoney(Math.abs(value))}`;
}

/** «۱۰٪ بالا» / «۲٫۵٪ پایین» / «بدون تغییر». */
export function formatScenarioMove(move: number): string {
  if (move === 0) return OPTION_SCENARIO_LABEL.noChange;
  return `${scenarioMovePercent(move)} ${move > 0 ? OPTION_SCENARIO_LABEL.up : OPTION_SCENARIO_LABEL.down}`;
}

/** «۱۰٪» / «۲٫۵٪»: the size of a change, whole percent when it is one. */
export function scenarioMovePercent(move: number): string {
  const percent = Math.abs(move) * 100;
  const decimals = Math.abs(percent - Math.round(percent)) < 1e-9 ? 0 : 1;
  return formatOptionPercent(Math.abs(move), decimals);
}

/** «+۱۰ واحد» / «−۵ واحد» / «نوسان امروز». */
export function formatScenarioShift(shift: number): string {
  if (shift === 0) return OPTION_SCENARIO_LABEL.volatilityNow;
  const text = toPersianNumerals(
    Math.abs(shift).toLocaleString("en-US", { maximumFractionDigits: 2 }),
  );
  return `${shift > 0 ? "+" : "−"}${text} واحد`;
}

/** «امروز» / «۲۰ روز بعد» / «در سررسید». */
export function scenarioColumnLabel(offset: number, expiryOffset: number): string {
  if (offset === expiryOffset) return OPTION_SCENARIO_LABEL.atExpiry;
  if (offset === 0) return OPTION_SCENARIO_LABEL.today;
  return `${toPersianNumerals(String(offset))} ${OPTION_SCENARIO_LABEL.daysLater}`;
}

const nodeKey = (move: number, offset: number, shift: number) =>
  `${Math.round(move * 10_000)}|${offset}|${Math.round(shift * 100)}`;

/** Looks nodes up by change, day offset and volatility shift (the grid is their full product). */
export function scenarioNodeIndex(
  data: OptionScenarioAnalysis,
): (move: number, offset: number, shift: number) => OptionScenarioNodeView | undefined {
  const index = new Map(
    data.nodes.map((node) => [nodeKey(node.move, node.dayOffset, node.volatilityShift), node]),
  );
  return (move, offset, shift) => index.get(nodeKey(move, offset, shift));
}

export interface ScenarioChartRow {
  move: number;
  price: number;
  [series: string]: number;
}

export const scenarioSeriesKey = (offset: number) => `d${offset}`;

/** One row per change, one value per valuation date, at the given volatility shift (expiry ignores the shift). */
export function scenarioChartRows(data: OptionScenarioAnalysis, shift: number): ScenarioChartRow[] {
  const nodeAt = scenarioNodeIndex(data);
  return data.moves.map((move) => {
    const row: ScenarioChartRow = { move, price: nodeAt(move, 0, 0)?.underlyingPrice ?? 0 };
    for (const offset of data.dayOffsets) {
      const node = nodeAt(move, offset, shift) ?? nodeAt(move, offset, 0);
      if (node) row[scenarioSeriesKey(offset)] = node.profitLoss;
    }
    return row;
  });
}

/** The chart's text alternative: per valuation date, the result at the lowest, current and highest price. */
export function scenarioChartSummary(data: OptionScenarioAnalysis, shift: number): string {
  const rows = scenarioChartRows(data, shift);
  if (rows.length === 0) return "";
  const expiry = data.dayOffsets[data.dayOffsets.length - 1];
  const current = rows.find((row) => row.move === 0) ?? rows[Math.floor(rows.length / 2)];
  const pick = [rows[0], current, rows[rows.length - 1]];
  return data.dayOffsets
    .map((offset) => {
      const key = scenarioSeriesKey(offset);
      const points = pick
        .map((row) => `${formatOptionMoney(row.price)}: ${formatSignedMoney(row[key] ?? 0)}`)
        .join("، ");
      return `${scenarioColumnLabel(offset, expiry)} — ${points}`;
    })
    .join("؛ ");
}

/** The changes whose days-to-reach are shown: the requested ones, else ±10% and ±30%. */
export function scenarioReachRows(data: OptionScenarioAnalysis): OptionScenarioReachView[] {
  const wanted =
    data.requestedMoves.length > 0 ? data.requestedMoves : OPTION_SCENARIO_DEFAULT_REACH_MOVES;
  return data.daysToReach.filter((item) =>
    wanted.some((move) => Math.abs(move - item.move) < 1e-9),
  );
}

/** «کارمزد معامله ۰٫۱۰۰٪، کارمزد اعمال ۰٫۰۵۰٪، مالیات نقل‌وانتقال ۰٫۵۰٪» as the server's text says. */
export function scenarioFeesText(inputs: OptionAnalyticsInputs): string {
  const tax = inputs.underlyingClass === "FundUnit" ? 0 : inputs.fees.shareTransferTax;
  return [
    `کارمزد معامله ${formatOptionPercent(inputs.fees.trade, 3)}`,
    `کارمزد اعمال ${formatOptionPercent(inputs.fees.exercise, 3)}`,
    `مالیات نقل‌وانتقال ${formatOptionPercent(tax, 2)}`,
  ].join("، ");
}

// ── Change 171 scenario-direct-answer-and-feasibility helpers ───────────────────────────────────────────────────

/** Replaces `{0}`, `{1}`… in a wording template. */
export function fillWording(template: string, ...values: string[]): string {
  return template.replace(/\{(\d+)\}/g, (_, index: string) => values[Number(index)] ?? "");
}

/** Absorbs floating-point noise before rounding down, as the server does. */
const FLOOR_TOLERANCE = 1e-6;

/** Whole rial rounded down (towards −∞), OQ-216; the server rounds grid and curve values the same way. */
export const floorWholeRial = (value: number) => Math.floor(value + FLOOR_TOLERANCE);

/** P&L ÷ capital rounded down to 0.001 (one decimal of a percent), OQ-216; same rule as the server's PercentOf. */
export function floorPercent(profitLoss: number, capital: number): number {
  if (!(capital > 0)) return 0;
  return Math.floor((profitLoss / capital) * 1000 + FLOOR_TOLERANCE) / 1000;
}

/** «+۲۹٫۰٪» / «−۱۱٫۷٪» from a fraction the server (or {@link floorPercent}) already rounded down. */
export function formatSignedPercent(fraction: number): string {
  if (fraction === 0) return formatOptionPercent(0, 1);
  return `${fraction > 0 ? "+" : "−"}${formatOptionPercent(Math.abs(fraction), 1)}`;
}

/** «۱۰۹٬۳۲۴ ریال سود (۲۹٫۰٪)» as the server's text says it. */
export function scenarioProfitLossWords(
  profitLoss: number,
  percent: number,
  capitalBasis: string | undefined,
): string {
  if (profitLoss === 0) return OPTION_SCENARIO_HEADLINE.none;
  const suffix =
    capitalBasis === "premium_received" ? ` ${OPTION_SCENARIO_HEADLINE.onPremiumReceived}` : "";
  const word = profitLoss > 0 ? OPTION_SCENARIO_HEADLINE.profit : OPTION_SCENARIO_HEADLINE.loss;
  return `${formatOptionMoney(Math.abs(profitLoss))} ریال ${word} (${formatOptionPercent(Math.abs(percent), 1)}${suffix})`;
}

export interface ScenarioHeadlineEntry {
  key: number;
  when: string;
  profitLoss: number;
  words: string;
  feasible: boolean;
}

export interface ScenarioHeadlineLine {
  key: string;
  condition: string;
  entries: ScenarioHeadlineEntry[];
  sessionsText: string | null;
}

/** The direct-answer lines of a version-3 payload, worded; empty for a version-2 payload. */
export function scenarioHeadline(data: OptionScenarioAnalysis): ScenarioHeadlineLine[] {
  if (!data.headline?.length || !data.capital) return [];
  const capital = data.capital;
  const expiryOffset = data.dayOffsets[data.dayOffsets.length - 1];
  const position = fillWording(
    OPTION_SCENARIO_HEADLINE_POSITION[capital.basis] ??
      OPTION_SCENARIO_HEADLINE_POSITION.total_paid,
    toPersianNumerals(data.quantity.toLocaleString("en-US")),
    toPersianNumerals(data.contractSymbol),
    toPersianNumerals((data.quantity * data.contractSize).toLocaleString("en-US")),
    formatOptionMoney(capital.amount),
  );
  return data.headline.map((line, lineIndex) => {
    const condition =
      line.kind === "no_change"
        ? fillWording(
            OPTION_SCENARIO_HEADLINE.noChange,
            data.underlyingSymbol,
            formatOptionMoney(line.underlyingPrice),
          )
        : fillWording(
            line.move >= 0 ? OPTION_SCENARIO_HEADLINE.up : OPTION_SCENARIO_HEADLINE.down,
            data.underlyingSymbol,
            scenarioMovePercent(line.move),
            formatOptionMoney(line.underlyingPrice),
          );
    const entries = [...line.entries]
      .sort((a, b) =>
        a.dayOffset === expiryOffset
          ? -1
          : b.dayOffset === expiryOffset
            ? 1
            : a.dayOffset - b.dayOffset,
      )
      .map((entry) => ({
        key: entry.dayOffset,
        when:
          entry.dayOffset === expiryOffset
            ? OPTION_SCENARIO_HEADLINE.atExpiry
            : entry.dayOffset === 0
              ? OPTION_SCENARIO_HEADLINE.today
              : fillWording(OPTION_SCENARIO_HEADLINE.byDate, formatOptionDate(entry.date)),
        profitLoss: entry.profitLoss,
        words: scenarioProfitLossWords(entry.profitLoss, entry.profitLossPercent, capital.basis),
        feasible: entry.feasible,
      }));
    let sessionsText: string | null = null;
    if (line.kind === "requested") {
      if (line.minimumSessions == null) sessionsText = OPTION_SCENARIO_HEADLINE.feasibilityUnknown;
      else if (line.minimumSessions === 0) sessionsText = OPTION_SCENARIO_HEADLINE.feasibleToday;
      else
        sessionsText = fillWording(
          OPTION_SCENARIO_HEADLINE.minimumSessions,
          toPersianNumerals(String(line.minimumSessions)),
        );
    }
    return {
      key: `${line.kind}-${lineIndex}`,
      condition: `${condition}، ${position}:`,
      entries,
      sessionsText,
    };
  });
}

/** The extremes of the volatility tab on screen; version 2 has only the shift-0 pair (of the whole grid). */
export function scenarioExtremes(
  data: OptionScenarioAnalysis,
  shift: number,
): { minimum: OptionScenarioNodeView; maximum: OptionScenarioNodeView } {
  const ofShift = data.extremes?.find((item) => Math.abs(item.volatilityShift - shift) < 1e-9);
  return ofShift ?? { minimum: data.minimum, maximum: data.maximum };
}

/** Feasibility is known when the payload carries a band (version 3 with `current` or `earlier_day`). */
export const scenarioFeasibilityKnown = (data: OptionScenarioAnalysis) =>
  data.bandStatus === "current" || data.bandStatus === "earlier_day";

/** «۱٬۲۰۰ ریال یا کمتر». */
export function scenarioThresholdPrice(threshold: OptionScenarioThresholdView): string {
  const template =
    threshold.direction === "at_or_above"
      ? OPTION_SCENARIO_THRESHOLD_PRICE.at_or_above
      : OPTION_SCENARIO_THRESHOLD_PRICE.at_or_below;
  return fillWording(template, formatOptionMoney(threshold.price));
}

/** «۲۱٫۷٪ پایین‌تر از امروز». */
export function scenarioThresholdDistance(threshold: OptionScenarioThresholdView): string {
  if (threshold.move === 0) return "همان قیمت امروز";
  return `${formatOptionPercent(Math.abs(threshold.move), 1)} ${threshold.move > 0 ? "بالاتر" : "پایین‌تر"} از امروز`;
}

/** The expiry price is at or beyond the threshold (the contract lapses). */
export function scenarioBeyondThreshold(
  threshold: OptionScenarioThresholdView,
  price: number,
): boolean {
  return threshold.direction === "at_or_above"
    ? price >= threshold.price
    : price <= threshold.price;
}

/** The daily band lets the share reach this price by this date; true when no band is known. */
export function scenarioReachable(
  data: OptionScenarioAnalysis,
  dayOffset: number,
  price: number,
): boolean {
  const range = data.reach?.find((item) => item.dayOffset === dayOffset);
  if (!range) return true;
  return price >= range.lowest - 0.5 && price <= range.highest + 0.5;
}

export interface ScenarioCurveRow {
  move: number;
  price: number;
  [series: string]: number;
}

/** Dense chart rows from the version-3 curves at the given shift (expiry ignores the shift); null for version 2. */
export function scenarioCurveRows(
  data: OptionScenarioAnalysis,
  shift: number,
): ScenarioCurveRow[] | null {
  if (!data.curveMoves?.length || !data.curves?.length) return null;
  const curveOf = (offset: number) =>
    data.curves!.find(
      (curve) => curve.dayOffset === offset && Math.abs(curve.volatilityShift - shift) < 1e-9,
    ) ?? data.curves!.find((curve) => curve.dayOffset === offset && curve.volatilityShift === 0);
  const curves = data.dayOffsets.map((offset) => [offset, curveOf(offset)] as const);
  return data.curveMoves.map((move, index) => {
    const row: ScenarioCurveRow = { move, price: data.underlyingPrice * (1 + move) };
    for (const [offset, curve] of curves)
      if (curve) row[scenarioSeriesKey(offset)] = curve.profitLoss[index];
    return row;
  });
}

/**
 * The P&L at any price between the curve points, by linear interpolation (design D7): exact on the expiry curve, whose
 * kink at the lapse threshold is one of the points; within about a rial per share before expiry. Rounded down.
 */
export function interpolateScenario(
  rows: ScenarioCurveRow[],
  price: number,
  seriesKey: string,
): number | null {
  if (rows.length === 0) return null;
  if (price <= rows[0].price) return rows[0][seriesKey] ?? null;
  const last = rows[rows.length - 1];
  if (price >= last.price) return last[seriesKey] ?? null;
  let upper = rows.findIndex((row) => row.price >= price);
  if (upper <= 0) upper = 1;
  const low = rows[upper - 1];
  const high = rows[upper];
  const a = low[seriesKey];
  const b = high[seriesKey];
  if (a === undefined || b === undefined) return null;
  const ratio = high.price === low.price ? 0 : (price - low.price) / (high.price - low.price);
  return floorWholeRial(a + ratio * (b - a));
}

/** «نرخ بدون ریسک ۴۱٫۵٪ (از ۱۴۰۵/۰۹/۰۷)، مدل …» — the scenario footer has no historical volatility (change 171 D4). */
export function scenarioInputsText(inputs: OptionAnalyticsInputs): string {
  let text = `${OPTION_ANALYTICS_LABEL.inputs}: ${OPTION_ANALYTICS_LABEL.riskFreeRate} ${formatOptionPercent(inputs.riskFreeAnnualRate)}`;
  if (inputs.riskFreeEffectiveFrom)
    text += ` (از ${formatOptionDate(inputs.riskFreeEffectiveFrom)})`;
  text += `، ${OPTION_ANALYTICS_LABEL.model} ${toPersianNumerals(String(inputs.modelVersion))}`;
  return text;
}

/** The questions a user can type; the cards themselves add no entry points. */
export const optionContractAnalysisQuestion = (contract: string) => `تحلیل ${contract.trim()}`;
export const optionVolatilityQuestion = (underlying: string) => `نوسان ${underlying.trim()}`;
