import { fillWording } from "@/lib/chat/option-analytics";
import {
  formatOptionCount,
  formatOptionDate,
  formatOptionMoney,
  formatOptionPercent,
} from "@/lib/chat/option-comparison";
import { toPersianNumerals } from "@/lib/format/persian";
import type { OptionHedgeInsight } from "@/lib/chat/option-hedge-insight";

/*
 * Feature 188 part B: the protective put hedge answer (the server's OptionHedgeAnalysis, payload version 1 inside
 * OptionAnalytics version 7). The server owns every figure and status; this module names and formats them and is the
 * single owner of the card's Persian wording. Labels name the objective; «بهترین», «مناسب», «پیشنهاد» and «فرصت» are
 * never used (OQ-410), and «کمترین» describes only an `optimal` result (B.4.7). Money is rial on the wire and shown in
 * toman, with rial for the inputs the user gave.
 */

export type OptionHedgeStatus = "optimal" | "within_gap" | "undetermined" | "infeasible";
export type OptionHedgeOutcomeKind = "loss" | "break_even" | "gain";
export type OptionHedgeBaseline = "current" | "entry";

export interface OptionHedgeHoldingView {
  shares: number;
  amountRial?: number | null;
  reading: "shares" | "market_value" | "acquisition_cost" | string;
  entryPriceRial?: number | null;
  budgetRial?: number | null;
  maxLossPercent?: number | null;
  maxLossAmountRial?: number | null;
  maxLossBaseline?: OptionHedgeBaseline | string | null;
}

export interface OptionHedgeOutcomeView {
  baseline: OptionHedgeBaseline | string;
  /** Signed: > 0 loss, 0 break-even, < 0 gain. */
  maxNetLossRial: number;
  outcome: OptionHedgeOutcomeKind | string;
  amountRial: number;
  /** Fraction of the baseline value. */
  percentOfBaseline: number;
}

export interface OptionHedgeLegView {
  contractSymbol: string;
  level: number;
  strikeRial: number;
  contracts: number;
  priceRial: number;
  contractSize: number;
}

export interface OptionHedgeExecutionView {
  bookFillability: string;
  positionLimit: string;
  settlementConditions: string[];
}

export interface OptionHedgeScenarioNode {
  move: number;
  dayOffset: number;
  hedgedProfitLossRial: number;
  unhedgedProfitLossRial: number;
  isModelValue: boolean;
}

export interface OptionHedgeResultView {
  status: OptionHedgeStatus | string;
  gapRial?: number | null;
  gapKind?: "cost" | "protection" | string | null;
  legs: OptionHedgeLegView[];
  coveredShares: number;
  coverage: number;
  requiredBudgetRial: number;
  outcomes: OptionHedgeOutcomeView[];
  execution?: OptionHedgeExecutionView | null;
  minimumLossRial?: number | null;
  minimumLossUpperRial?: number | null;
  scenario?: OptionHedgeScenarioNode[] | null;
}

export interface OptionHedgeZeroLossView {
  baseline: OptionHedgeBaseline | string;
  result: OptionHedgeResultView;
}

export interface OptionHedgeFrontierPoint {
  samplePercent: number;
  isMaximumProtectionSample: boolean;
  certifiedParetoOptimal: boolean;
  costGapRial?: number | null;
  lossGapRial?: number | null;
  result: OptionHedgeResultView;
}

export interface OptionHedgeExpiryView {
  expiry: string;
  daysToExpiry: number;
  evaluated: number;
  executable: number;
  isOpen: boolean;
  maximumProtection: OptionHedgeResultView;
  zeroLoss: OptionHedgeZeroLossView[];
  sampledFrontier: OptionHedgeFrontierPoint[];
  undeterminedSamples: number;
  budgetResult?: OptionHedgeResultView | null;
  lossLimitResult?: OptionHedgeResultView | null;
}

export interface OptionHedgeContractRow {
  contractSymbol: string;
  expiry: string;
  strikeRial: number;
  contractSize: number;
  openInterest: number;
  status: "executable" | "stale_book" | "no_ask" | "implausible_ask" | "halted" | string;
  bestAskRial?: number | null;
  askDepth: number;
  bestBidRial?: number | null;
  relativeSpread?: number | null;
  effectiveSalePriceRial?: number | null;
  lastPriceRial?: number | null;
  impliedVolatility?: number | null;
  impliedToHistorical90?: number | null;
}

export interface OptionHedgeAnalysis {
  version: number;
  underlyingSymbol: string;
  underlyingClass: string;
  underlyingPrice: number;
  tradingDate: string;
  underlyingObservedAt: string;
  orderBookIsCurrent: boolean;
  orderBookObservedAt?: string | null;
  holding: OptionHedgeHoldingView;
  unhedged: OptionHedgeOutcomeView[];
  emptiness:
    | "none"
    | "no_put"
    | "no_current_book"
    | "holding_below_one_contract"
    | "no_put_lowers_loss"
    | string;
  expiries: OptionHedgeExpiryView[];
  openExpiry?: string | null;
  contracts: OptionHedgeContractRow[];
  positionLimit: string;
  notes: string[];
  /** Version 2 (change «investor-centric-hedge-answer»): the investor's answer; absent in version-1 messages. */
  insight?: OptionHedgeInsight | null;
}

export const OPTION_HEDGE = {
  title: "پوشش ریسک {0} سهم {1} با اختیار فروش",
  holdingShares: "داشته: {0} سهم",
  holdingMarketValue: "داشته: {0} به ارزش روز، یعنی {1} سهم",
  holdingAcquisitionCost: "داشته: {0} به بهای خرید، یعنی {1} سهم",
  sharePrice: "قیمت سهم: {0}",
  entryPrice: "قیمت خرید: {0}",
  bookTime: "دفتر سفارش: {0}",
  bookNotCurrent: "دفتر سفارش جلسهٔ جاری در دست نیست؛ هیچ قراردادی قابل خرید شمرده نشده است.",
  unhedged: "بدون پوشش، اگر قیمت سهم در سررسید به صفر برسد",
  qualifier: "همهٔ ارقام برای روز سررسید است، به شرط درخواست اعمال و تسویهٔ موفق.",
  expiriesTitle: "خلاصهٔ هر سررسید",
  expiriesNote: "به ترتیب تاریخ؛ سررسیدها با هم مقایسه نمی‌شوند.",
  expiryLine: "سررسید {0} ({1} روز)",
  executable: "{0} از {1} اختیار فروش قابل خرید",
  openExpiryTitle: "جزئیات سررسید {0}",
  openExpiryNote: "نزدیک‌ترین سررسید با دست‌کم ۱۴ روز مانده.",
  maximumProtection: "بیشترین حفاظت",
  zeroLoss: "زیان صفر با کمترین هزینه",
  frontierTitle: "مرز کارای نمونه‌برداری‌شده (Sampled Pareto Frontier)",
  frontierLegend: "دایرهٔ پر: بهینهٔ پارتو (اثبات‌شده)؛ دایرهٔ توخالی: تقریبی.",
  frontierAxes: "افقی: هزینهٔ لازم؛ عمودی: بیشترین زیان نسبت به قیمت امروز.",
  chartTitle: "هزینهٔ بیمه در مقابل حداکثر زیان سرمایه",
  chartAxisX: "هزینهٔ خرید اختیار فروش با کارمزد (تومان)",
  chartAxisY: "حداکثر زیان در سررسید (٪ ارزش امروز)",
  chartLegendSolid: "نقطهٔ پر: محاسبهٔ قطعی",
  chartLegendHollow: "نقطهٔ توخالی: تقریبی",
  chartLegendDashed: "خط‌چین فقط ترتیب نقاط را نشان می‌دهد؛ بین نقاط ترکیبی محاسبه نشده است.",
  chartUnhedged: "بدون پوشش",
  chartUnhedgedMarker: "بدون پوشش: زیان تا {0}، هزینه ۰",
  chartCost: "هزینهٔ بیمه",
  chartMaxLoss: "حداکثر زیان",
  chartMaxLossEntry: "حداکثر زیان نسبت به قیمت خرید",
  chartMaxGain: "کمترین سود",
  chartMinimumNetValue: "حداقل ارزش خالص سرمایه در سررسید",
  chartCoverage: "درصد پوشش",
  chartSelectHint: "برای دیدن ترکیب قراردادها روی یک نقطه بزنید.",
  chartSelected: "ترکیب این نقطه",
  chartPointCertified: "محاسبهٔ قطعی",
  chartQuickSelect: "نقطه‌های شاخص",
  chartPointsAria: "{0} نقطه؛ برای دیدن جزئیات هر نقطه Enter بزنید.",
  technicalDetails: "جزئیات فنی",
  technicalSampling:
    "نقطه‌ها نمونه‌های مرز کارای پارتو (Sampled Pareto Frontier) هستند: برای هر ۱٪ ارزش امروز، کم‌هزینه‌ترین ترکیبی که زیان را تا آن حد نگه دارد.",
  technicalCounts: "{0} نقطهٔ قطعی و {1} نقطهٔ تقریبی رسم شده است.",
  budgetResult: "با بودجهٔ {0}",
  lossLimitResult: "با حد زیان داده‌شده",
  baselineCurrent: "نسبت به قیمت امروز",
  baselineEntry: "نسبت به قیمت خرید",
  minimumLoss: "کمترین زیان ممکن {0}",
  minimumProfit: "کمترین سود {0}",
  noLoss: "بدون زیان",
  lossWithinGap: "زیان {0} با این ترکیب؛ کمترین زیان ممکن تا {1} کمتر است",
  profitWithinGap: "سود {0} با این ترکیب؛ ممکن است تا {1} بیشتر شود",
  zeroLossOptimal: "زیان صفر با کمترین هزینهٔ {0}",
  zeroLossWithinGap: "زیان صفر با هزینهٔ {0} ممکن است؛ کمترین هزینه ممکن است تا {1} کمتر باشد",
  zeroLossInfeasible: "زیان صفر در این سررسید ممکن نیست؛ کمترین زیان ممکن {0}",
  zeroLossInfeasibleRange: "زیان صفر ممکن نیست؛ کمترین زیان ممکن بین {0} و {1}",
  zeroLossNotDetermined: "امکان زیان صفر در زمان محاسبه تعیین نشد",
  notDetermined: "تعیین نشد",
  worstLoss: "بیشترین زیان {0}",
  worstProfit: "کمترین سود {0}",
  cost: "هزینهٔ لازم {0}",
  coverage: "پوشش {0} سهم ({1})",
  marginalCost: "هزینه برای هر ۱٪ زیان کمتر: {0}",
  certified: "بهینهٔ پارتو (اثبات‌شده)",
  approximate: "تقریبی: هزینه تا {0} و زیان تا {1} قابل بهبود",
  sampleLoss: "زیان تا {0}٪ ارزش امروز",
  sampleZeroLoss: "زیان صفر",
  undeterminedSamples: "{0} نمونه در زمان محاسبه تعیین نشد.",
  budgetTooSmall: "این بودجه برای خرید یک قرارداد کافی نیست.",
  lossLimitNotAchievable: "این حد زیان در این سررسید با اختیار فروش‌های قابل خرید ممکن نیست.",
  noHedgeInExpiry: "در این سررسید پوششی که زیان را کم کند نیست",
  leg: "{0} قرارداد {1}، اعمال {2}، فروشنده {3}",
  legLevel: "سطح {0} دفتر",
  scenarioTitle: "سناریوی این ترکیب",
  scenarioHedged: "با پوشش",
  scenarioUnhedged: "بدون پوشش",
  scenarioToday: "امروز",
  scenarioDays: "{0} روز بعد",
  scenarioExpiry: "سررسید",
  scenarioModel: "ارزش پیش از سررسید با مدل بلک–شولز و نوسان تاریخی ۹۰ روزه است.",
  showScenario: "سناریو",
  hideScenario: "بستن سناریو",
  contractsTitle: "اختیار فروش‌های ارزیابی‌شده",
  contractsCounts: "{0} قرارداد، {1} قابل خرید",
  showMore: "نمایش بیشتر",
  fillability:
    "تعداد هر قرارداد از سفارش‌های فروش دفتر جاری پر می‌شود و تا لحظهٔ خرید ممکن است تغییر کند.",
} as const;

export const OPTION_HEDGE_COLUMNS = {
  contract: "قرارداد",
  expiry: "سررسید",
  strike: "قیمت اعمال",
  size: "اندازه",
  status: "وضعیت",
  ask: "سرخط فروش",
  depth: "عمق فروش",
  effective: "کف خالص",
  openInterest: "موقعیت باز",
  iv: "نوسان ضمنی",
  ivHv: "ضمنی به تاریخی ۹۰",
} as const;

/*
 * Change «hedge-cost-and-wording» D4 (OQ-542): «قابل خرید» means tradable, a current book and a plausible ask; it does
 * not mean the whole hedge can be bought from that contract, so the row also says how many contracts are on offer.
 */
export const OPTION_HEDGE_ROW_STATUS: Record<string, string> = {
  executable: "قابل خرید",
  stale_book: "دفتر قدیمی",
  no_ask: "بدون سفارش فروش",
  implausible_ask: "قیمت عرضهٔ غیرعادی",
  halted: "متوقف",
};

export const OPTION_HEDGE_STATUS: Record<string, string> = {
  optimal: "بهینه",
  within_gap: "در محدودهٔ خطای اعلام‌شده",
  undetermined: "تعیین نشد",
  infeasible: "ممکن نیست",
};

export const OPTION_HEDGE_EMPTINESS: Record<string, string> = {
  no_put: "برای این نماد اختیار فروش قابل معامله‌ای نیست.",
  no_current_book:
    "اختیار فروش هست، ولی دفتر سفارش هیچ‌کدام به‌روز نیست؛ جدول قراردادها فقط برای آگاهی است.",
  holding_below_one_contract: "داشتهٔ شما از یک قرارداد کمتر است؛ پوشش بدون پوشش اضافه ممکن نیست.",
  no_put_lowers_loss:
    "قیمت عرضهٔ همهٔ اختیار فروش‌ها از قیمت اعمال پس از کارمزد بیشتر است؛ خرید هیچ‌کدام کف زیان را پایین نمی‌آورد.",
  only_implausible_asks:
    "اختیار فروش‌های این نماد الان عرضهٔ قابل استفاده ندارند: تنها عرضه‌ها قیمتی بالاتر از قیمت اعمال دارند («قیمت عرضهٔ غیرعادی») و در محاسبه نیامدند. وقتی عرضهٔ معقولی ثبت شود، پاسخ تغییر می‌کند.",
};

export const OPTION_HEDGE_NOTES: Record<string, string> = {
  at_expiry_only: OPTION_HEDGE.qualifier,
  before_expiry_loss_can_be_larger: "پیش از سررسید، ارزش موقعیت ممکن است زیان بیشتری نشان دهد.",
  share_sale_fees_not_included:
    "کارمزد اعمال و مالیات فروش در اعمال حساب شده‌اند؛ کارمزد فروش سهم در بازار حساب نشده است.",
  calculation_not_advice: "این محاسبه است، نه توصیه به خرید یا فروش.",
  position_limit_not_checked: "سقف موقعیت باز هر قرارداد و موقعیت‌های فعلی شما بررسی نشده است.",
  existing_positions_not_considered:
    "تعداد هر قرارداد در سقف موقعیت تنظیم‌شده است؛ موقعیت‌های فعلی شما در نظر نیست.",
  entry_price_can_be_added: "با گفتن قیمت خرید، نتیجه نسبت به آن هم نشان داده می‌شود.",
};

/** Contract rows shown before «نمایش بیشتر» (B.7). */
export const OPTION_HEDGE_VISIBLE_CONTRACTS = 30;

/** Frontier points listed under the chart (B.7: up to six). */
export const OPTION_HEDGE_FRONTIER_POINTS = 6;

/** Toman, whole, from rial. */
export function formatToman(rial: number | null | undefined): string {
  if (rial === null || rial === undefined || !Number.isFinite(rial)) return "—";
  return `${formatOptionMoney(Math.round(rial / 10))} تومان`;
}

export function formatRial(rial: number | null | undefined): string {
  return `${formatOptionMoney(rial)} ریال`;
}

/** An input restated in toman and rial (B.1). */
export function formatBoth(rial: number): string {
  return `${formatToman(rial)} (${formatRial(rial)})`;
}

export function baselineText(baseline: string): string {
  return baseline === "entry" ? OPTION_HEDGE.baselineEntry : OPTION_HEDGE.baselineCurrent;
}

export function hedgeTitle(data: OptionHedgeAnalysis): string {
  return fillWording(
    OPTION_HEDGE.title,
    formatOptionCount(data.holding.shares),
    data.underlyingSymbol,
  );
}

export function hedgeHoldingText(data: OptionHedgeAnalysis): string {
  const shares = formatOptionCount(data.holding.shares);
  const amount = data.holding.amountRial;
  if (data.holding.reading === "market_value" && amount != null)
    return fillWording(OPTION_HEDGE.holdingMarketValue, formatBoth(amount), shares);
  if (data.holding.reading === "acquisition_cost" && amount != null)
    return fillWording(OPTION_HEDGE.holdingAcquisitionCost, formatBoth(amount), shares);
  return fillWording(OPTION_HEDGE.holdingShares, shares);
}

function current(result: OptionHedgeResultView): OptionHedgeOutcomeView | undefined {
  return result.outcomes.find((outcome) => outcome.baseline === "current") ?? result.outcomes[0];
}

/** «بیشترین زیان X (۱۲٪)» / «بدون زیان» / «کمترین سود X» (B.3). */
export function outcomeText(outcome: OptionHedgeOutcomeView): string {
  if (outcome.outcome === "loss")
    return `${fillWording(OPTION_HEDGE.worstLoss, formatToman(outcome.amountRial))} (${formatOptionPercent(outcome.percentOfBaseline)})`;
  if (outcome.outcome === "gain")
    return fillWording(OPTION_HEDGE.worstProfit, formatToman(outcome.amountRial));
  return OPTION_HEDGE.noLoss;
}

/** The maximum-protection (or budget) statement, by status and the sign on today's price (B.4.7). */
export function maximumStatement(result: OptionHedgeResultView): string {
  if (result.status === "undetermined") return OPTION_HEDGE.notDetermined;
  if (result.legs.length === 0) return OPTION_HEDGE.noHedgeInExpiry;
  const today = current(result);
  if (!today) return OPTION_HEDGE.notDetermined;
  if (result.status === "optimal") {
    if (today.outcome === "loss")
      return fillWording(OPTION_HEDGE.minimumLoss, formatToman(today.amountRial));
    if (today.outcome === "gain")
      return fillWording(OPTION_HEDGE.minimumProfit, formatToman(today.amountRial));
    return OPTION_HEDGE.noLoss;
  }
  return fillWording(
    today.outcome === "gain" ? OPTION_HEDGE.profitWithinGap : OPTION_HEDGE.lossWithinGap,
    formatToman(today.amountRial),
    formatToman(result.gapRial ?? 0),
  );
}

/** The zero-loss statement by status (B.4.7). */
export function zeroLossStatement(result: OptionHedgeResultView): string {
  if (result.status === "optimal" && result.legs.length > 0)
    return fillWording(OPTION_HEDGE.zeroLossOptimal, formatToman(result.requiredBudgetRial));
  if (result.status === "within_gap")
    return fillWording(
      OPTION_HEDGE.zeroLossWithinGap,
      formatToman(result.requiredBudgetRial),
      formatToman(result.gapRial ?? 0),
    );
  if (
    result.status === "infeasible" &&
    result.minimumLossRial != null &&
    result.minimumLossUpperRial != null
  )
    return fillWording(
      OPTION_HEDGE.zeroLossInfeasibleRange,
      formatToman(Math.max(result.minimumLossRial, 0)),
      formatToman(Math.max(result.minimumLossUpperRial, 0)),
    );
  if (result.status === "infeasible" && result.minimumLossRial != null)
    return fillWording(
      OPTION_HEDGE.zeroLossInfeasible,
      formatToman(Math.max(result.minimumLossRial, 0)),
    );
  if (result.status === "optimal") return OPTION_HEDGE.noLoss;
  return OPTION_HEDGE.zeroLossNotDetermined;
}

export function legText(leg: OptionHedgeLegView): string {
  const text = fillWording(
    OPTION_HEDGE.leg,
    formatOptionCount(leg.contracts),
    leg.contractSymbol,
    formatRial(leg.strikeRial),
    formatRial(leg.priceRial),
  );
  return leg.level > 1
    ? `${text}، ${fillWording(OPTION_HEDGE.legLevel, toPersianNumerals(String(leg.level)))}`
    : text;
}

export function coverageText(result: OptionHedgeResultView): string {
  return fillWording(
    OPTION_HEDGE.coverage,
    formatOptionCount(result.coveredShares),
    formatOptionPercent(result.coverage),
  );
}

export function costText(result: OptionHedgeResultView): string {
  return fillWording(OPTION_HEDGE.cost, formatToman(result.requiredBudgetRial));
}

export function expiryTitle(expiry: OptionHedgeExpiryView): string {
  return fillWording(
    OPTION_HEDGE.expiryLine,
    formatOptionDate(expiry.expiry),
    formatOptionCount(expiry.daysToExpiry),
  );
}

export function frontierSampleLabel(point: OptionHedgeFrontierPoint): string {
  if (point.isMaximumProtectionSample) return OPTION_HEDGE.maximumProtection;
  if (point.samplePercent === 0) return OPTION_HEDGE.sampleZeroLoss;
  return fillWording(OPTION_HEDGE.sampleLoss, toPersianNumerals(String(point.samplePercent)));
}

export function frontierCertificationText(point: OptionHedgeFrontierPoint): string {
  return point.certifiedParetoOptimal
    ? OPTION_HEDGE.certified
    : fillWording(
        OPTION_HEDGE.approximate,
        formatToman(point.costGapRial ?? 0),
        formatToman(point.lossGapRial ?? 0),
      );
}

/**
 * The frontier points listed with the chart (B.7): zero loss, the loss samples 5/10/20/30% and maximum protection,
 * as far as they exist, in loss order; at most six.
 */
export function listedFrontierPoints(expiry: OptionHedgeExpiryView): OptionHedgeFrontierPoint[] {
  const wanted = new Set([0, 5, 10, 20, 30]);
  return expiry.sampledFrontier
    .filter((point) => point.isMaximumProtectionSample || wanted.has(point.samplePercent))
    .slice(0, OPTION_HEDGE_FRONTIER_POINTS);
}

/** Cost per 1% of today's value of loss removed, from the next point with more loss; null for the first. */
export function marginalCostPerPercent(
  points: OptionHedgeFrontierPoint[],
  index: number,
): number | null {
  const point = points[index];
  const next = points[index + 1];
  if (!point || !next) return null;
  const here = current(point.result);
  const there = current(next.result);
  if (!here || !there) return null;
  const removed = (there.percentOfBaseline - here.percentOfBaseline) * 100;
  if (removed <= 0) return null;
  return (point.result.requiredBudgetRial - next.result.requiredBudgetRial) / removed;
}

export function statusText(status: string): string {
  return OPTION_HEDGE_STATUS[status] ?? status;
}

export function scenarioColumn(dayOffset: number, days: number): string {
  if (dayOffset === 0) return OPTION_HEDGE.scenarioToday;
  if (dayOffset >= days) return OPTION_HEDGE.scenarioExpiry;
  return fillWording(OPTION_HEDGE.scenarioDays, toPersianNumerals(String(dayOffset)));
}

/** Every Persian string of this module, for the neutral-wording test. */
export const OPTION_HEDGE_ALL_TEXT: readonly string[] = [
  ...Object.values(OPTION_HEDGE),
  ...Object.values(OPTION_HEDGE_COLUMNS),
  ...Object.values(OPTION_HEDGE_ROW_STATUS),
  ...Object.values(OPTION_HEDGE_STATUS),
  ...Object.values(OPTION_HEDGE_EMPTINESS),
  ...Object.values(OPTION_HEDGE_NOTES),
];

/** D4 (OQ-542): the row status, with the contracts on offer for a buyable row: «قابل خرید (۱ قرارداد)». */
export function hedgeRowStatusText(
  row: Pick<OptionHedgeContractRow, "status" | "askDepth">,
): string {
  const label = OPTION_HEDGE_ROW_STATUS[row.status] ?? row.status;
  if (row.status !== "executable") return label;
  const count = toPersianNumerals(row.askDepth.toLocaleString("en-US")).replace(/,/g, "٬");
  return `${label} (${count} قرارداد)`;
}
