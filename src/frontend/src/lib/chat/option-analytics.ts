import {
  formatOptionDate,
  formatOptionDistance,
  formatOptionMoney,
  formatOptionPercent,
} from "@/lib/chat/option-comparison";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 170 option analytics: one contract's figures and an underlying's volatility. The server owns every figure
 * (price basis, model value, implied volatility, Greeks, break-even, leverages, flags) and rounds it once; this module
 * only names and formats them. It is the single owner of the two cards' Persian wording. The cards measure and never
 * recommend, so no string here may contain «بهترین», «مناسب», «پیشنهاد» or «فرصت».
 */

export type OptionAnalyticsKind = "ContractAnalysis" | "Volatility" | "Scenario" | "Screen";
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
}

export interface OptionAnalytics {
  version: number;
  kind: OptionAnalyticsKind;
  contract?: OptionContractAnalysis | null;
  volatility?: OptionVolatilityAnalysis | null;
}

// ── Wording (the server's OptionAnalyticsWording says the same) ───────────────────────────────────────────────────

export const OPTION_ANALYTICS_CONTRACT_TITLE = "تحلیل قرارداد";
export const OPTION_ANALYTICS_VOLATILITY_TITLE = "نوسان";
export const OPTION_ANALYTICS_DISCLAIMER =
  "این ارقام با مدل بلک–شولز از دادهٔ بازار محاسبه شده‌اند؛ ارزش نظری قیمت هدف نیست و پیش‌بینی قطعی یا توصیهٔ سرمایه‌گذاری نیست.";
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
  model: "مدل بلک–شولز بدون سود نقدی، نسخهٔ",
  fees: "کارمزدها",
  dataTime: "زمان عمق سفارش",
  historical: "تاریخی",
} as const;

/** Every user-facing string of the two cards, for the wording check. */
export const OPTION_ANALYTICS_WORDING: readonly string[] = [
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
];

// ── Helpers ───────────────────────────────────────────────────────────────────────────────────────────────────────

const hasValue = (value: number | null | undefined): value is number =>
  value !== null && value !== undefined && Number.isFinite(value);

/** The payload has something to draw: a contract analysis or a volatility analysis. */
export function hasOptionAnalyticsCard(
  data: OptionAnalytics | null | undefined,
): data is OptionAnalytics {
  if (!data) return false;
  if (data.kind === "ContractAnalysis") return Boolean(data.contract);
  if (data.kind === "Volatility") return Boolean(data.volatility);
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
    `معامله ${formatOptionPercent(inputs.fees.trade, 2)}`,
    `اعمال ${formatOptionPercent(inputs.fees.exercise, 2)}`,
  ];
  if (side === "Put") {
    const tax = inputs.underlyingClass === "FundUnit" ? 0 : inputs.fees.shareTransferTax;
    parts.push(`مالیات نقل‌وانتقال ${formatOptionPercent(tax, 2)}`);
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

/** The questions a user can type; the cards themselves add no entry points. */
export const optionContractAnalysisQuestion = (contract: string) => `تحلیل ${contract.trim()}`;
export const optionVolatilityQuestion = (underlying: string) => `نوسان ${underlying.trim()}`;
