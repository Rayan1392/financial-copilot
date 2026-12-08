import { fillWording } from "@/lib/chat/option-analytics";
import type { OptionHedgeLegView, OptionHedgeOutcomeView } from "@/lib/chat/option-hedge";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 188 change «investor-centric-hedge-answer»: the version-2 hedge answer (the server's OptionHedgeInsight). The
 * server owns every figure, verdict and reason; this module names and formats them and is the single owner of the
 * answer's Persian wording. Verdicts «مؤثر / محدود / مؤثر نیست» are on stated thresholds (OQ-431); «بهترین»، «مناسب»،
 * «پیشنهاد»، «فرصت» and «تضمین» are never used. Totals are toman with a scale word and three significant digits;
 * per-share prices are rial (D10). Coverage («سهام تحت پوشش») and loss reduction («کاهش زیان در ریزش …») never share a
 * label (AC-3).
 */

export type OptionHedgeVerdict = "effective" | "limited" | "not_effective" | "none";
export type OptionHedgeShortfallCode = "illiquid" | "far_strike" | "expensive" | "weak_effect";

export interface OptionHedgePolicyView {
  minimumCoverage: number;
  minimumFloorRatio: number;
  maximumAnnualCost: number;
  minimumStressReduction: number;
  limitedStressReduction: number;
  stressDrop: number;
  wideSpread: number;
}

export interface OptionHedgeShortfallView {
  code: OptionHedgeShortfallCode | string;
  value: number;
  threshold: number;
}

export interface OptionHedgeDropView {
  drop: number;
  priceRial: number;
  unhedgedProfitLossRial: number;
  hedgedProfitLossRial: number;
  reduction: number;
}

export interface OptionHedgePayoffPoint {
  priceRial: number;
  unhedgedProfitLossRial: number;
  hedgedProfitLossRial: number;
}

export interface OptionHedgePlanView {
  kind: "maximum_protection" | "zero_loss" | "budget" | "loss_limit" | "frontier" | string;
  baseline?: string | null;
  samplePercent?: number | null;
  status: string;
  verdict: OptionHedgeVerdict | string;
  shortfalls: string[];
  legs: OptionHedgeLegView[];
  coveredShares: number;
  coverage: number;
  cashRial: number;
  costIfUnchangedRial: number;
  costIfUnchangedRatio: number;
  annualCostRatio: number;
  floorPerShareRial: number;
  floorRatio: number;
  breakevenDrop?: number | null;
  stressReduction: number;
  worstCase: OptionHedgeOutcomeView[];
  warnings: string[];
  scenarios?: OptionHedgeDropView[] | null;
  payoff?: OptionHedgePayoffPoint[] | null;
  /** Change «hedge-answer-clarity»: this plan's own failed gates with figures (absent in older answers). */
  reasons?: OptionHedgeShortfallView[] | null;
  /** Change «hedge-answer-clarity» D4: cash today against the loss if unchanged (absent in older answers). */
  cashBreakdown?: OptionHedgeCashBreakdownView | null;
}

export interface OptionHedgeCashBreakdownView {
  premiumRial: number;
  tradeFeeRial: number;
  exerciseValueRial: number;
  exerciseCostsRial: number;
}

export interface OptionHedgeCapitalView {
  possible?: boolean | null;
  byMainPlan: boolean;
  plan?: OptionHedgePlanView | null;
  minimumLossRial?: number | null;
}

export interface OptionHedgeProfitView {
  profitRial: number;
  keptByMainPlan?: number | null;
  fullPossible?: boolean | null;
  plan?: OptionHedgePlanView | null;
}

export interface OptionHedgeEntryInsight {
  capital: OptionHedgeCapitalView;
  profit?: OptionHedgeProfitView | null;
}

export interface OptionHedgeExpiryInsight {
  expiry: string;
  daysToExpiry: number;
  verdict: OptionHedgeVerdict | string;
  shortfalls: OptionHedgeShortfallView[];
  mainPlan?: OptionHedgePlanView | null;
  strongest?: OptionHedgePlanView | null;
  alternatives: OptionHedgePlanView[];
  paretoPoints: OptionHedgePlanView[];
  entry?: OptionHedgeEntryInsight | null;
}

export interface OptionHedgeInsight {
  verdict: OptionHedgeVerdict | string;
  displayExpiry?: string | null;
  holdingValueRial: number;
  policy: OptionHedgePolicyView;
  expiries: OptionHedgeExpiryInsight[];
  /** Change «hedge-answer-clarity» D1: why `displayExpiry` is shown first (absent in older answers). */
  displayReason?:
    | "nearest_effective_min_days"
    | "nearest_limited_min_days"
    | "nearest_effective"
    | "nearest_limited"
    | string
    | null;
  minimumDisplayDays?: number | null;
}

export const HEDGE_INSIGHT = {
  today: "قیمت امروز {0} · ارزش {1}",
  holdingMarketValue: "داشته: {0} به ارزش روز",
  holdingAcquisitionCost: "داشته: {0} به بهای خرید",
  entryPrice: "قیمت خرید {0}",
  bookTime: "دفتر سفارش {0}",
  verdictEffective: "پوشش مؤثر هست، تا سررسید {0} ({1} روز)",
  verdictLimited: "پوشش محدود است، تا سررسید {0} ({1} روز)",
  verdictNotEffectiveHere: "پوشش مؤثری تا سررسید {0} ({1} روز) نیست",
  verdictNone: "در شرایط فعلی پوشش مؤثری برای {0} نیست",
  reasons: "دلیل",
  plan: "خرید",
  leg: "{0} قرارداد {1}",
  legDetail: "اعمال {0}، {1}",
  planMain: "این پوشش",
  planCheaper: "ارزان‌تر",
  planStronger: "کاهش زیان بیشتر",
  strongestTitle: "بیشترین کاهش زیان در این سررسید",
  floor: "کف قیمت مؤثر",
  maxLoss: "حداکثر زیان در سررسید",
  maxLossNote: "نسبت به قیمت امروز",
  maxLossPartialNote: "با قیمت صفر برای سهام بی‌پوشش",
  floorNote: "{0} زیر قیمت امروز",
  costIfUnchanged: "زیان اگر قیمت ثابت بماند",
  costNote: "{0} ارزش، سالانه {1}",
  cash: "پول لازم امروز",
  cashNote: "پرداخت امروز با کارمزد",
  coverage: "سهام تحت پوشش",
  coverageNote: "{0} سهم؛ تعداد تحت پوشش، نه حذف زیان",
  wideSpread: "فاصلهٔ قیمت خرید و فروش این قرارداد زیاد است؛ قیمت واقعی خرید ممکن است بیشتر باشد.",
  dropsTitle: "اثر پوشش در ریزش قیمت تا سررسید (تومان)",
  dropColumn: "ریزش",
  priceColumn: "قیمت سهم",
  unhedgedColumn: "بدون پوشش",
  hedgedColumn: "با این پوشش",
  reductionColumn: "کاهش زیان",
  reductionCell: "{0} کاهش",
  increaseCell: "{0} افزایش زیان",
  noChangeCell: "بدون تغییر",
  breakeven: "پوشش از ریزش بیش از {0} به بعد سود می‌دهد.",
  noBreakeven: "در بازهٔ ریزش‌های بالا، پوشش هزینه‌اش را برنمی‌گرداند.",
  payoffTitle: "سود و زیان در سررسید",
  payoffAxisX: "قیمت سهم در سررسید (ریال)",
  payoffAxisY: "سود و زیان (تومان)",
  payoffUnhedged: "بدون پوشش",
  payoffHedged: "با این پوشش",
  payoffToday: "امروز",
  payoffEntry: "خرید",
  payoffFloor: "کف",
  payoffChange: "تغییر قیمت",
  payoffDifference: "اثر پوشش",
  payoffAria: "نمودار سود و زیان در سررسید؛ با کلیدهای چپ و راست بین قیمت‌ها جابه‌جا شوید.",
  entryTitle: "با قیمت خرید {0}",
  capitalTitle: "حفظ اصل سرمایه",
  capitalByMainPlan: "ممکن است، با همین پوشش.",
  capitalByOtherPlan: "ممکن است، با هزینه اگر قیمت ثابت بماند {0}.",
  capitalPossible: "ممکن است.",
  capitalNotPossible: "در این سررسید ممکن نیست؛ کمترین زیان ممکن نسبت به قیمت خرید {0}.",
  capitalNotPossibleNoFigure: "در این سررسید ممکن نیست.",
  capitalNotDetermined: "در زمان محاسبه تعیین نشد.",
  profitTitle: "حفظ سود فعلی ({0})",
  profitKept: "با همین پوشش در بدترین حالت دست‌کم {0} آن می‌ماند.",
  profitPartial:
    "این پوشش همهٔ سهام را نمی‌پوشاند؛ بخش بی‌پوشش سود با قیمت سهم بالا و پایین می‌رود.",
  profitFull: "حفظ کامل آن ممکن است، با هزینه اگر قیمت ثابت بماند {0}.",
  profitFullNoFigure: "حفظ کامل آن ممکن است.",
  profitFullNotPossible: "حفظ کامل آن ممکن نیست.",
  profitFullNotDetermined: "امکان حفظ کامل آن تعیین نشد.",
  noProfit: "قیمت امروز از قیمت خرید بیشتر نیست؛ سودی برای حفظ نیست.",
  expiriesTitle: "سررسیدها",
  displayReasonEffective:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر است.",
  displayReasonLimited:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر یا محدود است.",
  displayReasonNearestEffective:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر است.",
  displayReasonNearestLimited:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر یا محدود است.",
  shorterTitle: "سررسید کوتاه‌تر",
  shorterLine: "{0} ({1} روز، {2}): پول لازم امروز {3} · حداکثر زیان در سررسید {4}",
  shorterShow: "نمایش این سررسید",
  breakdownTitle: "پول لازم امروز و زیان اگر قیمت ثابت بماند",
  breakdownPremium: "قیمت خرید اختیارها",
  breakdownTradeFee: "کارمزد خرید",
  breakdownCash: "پول لازم امروز",
  breakdownExerciseValue: "ارزش اعمال با قیمت امروز (اعمال منهای قیمت)",
  breakdownExerciseCosts: "کارمزد اعمال و مالیات",
  breakdownNet: "دریافتی خالص از اعمال",
  breakdownLoss: "زیان اگر قیمت ثابت بماند",
  breakdownNote:
    "نسبت به قیمت امروز و به شرط اعمال و تسویهٔ موفق در سررسید. پول لازم امروز منهای دریافتی خالص از اعمال، همان زیان اگر قیمت ثابت بماند است.",
  expiryChip: "{0} · {1}",
  optionsTitle: "گزینه‌های این سررسید",
  optionsNote:
    "هر نقطه یک ترکیب قابل خرید است: هزینه اگر قیمت ثابت بماند، در برابر کاهش زیان در ریزش {0}.",
  optionsAxisX: "هزینه اگر قیمت ثابت بماند (تومان)",
  optionsAxisY: "کاهش زیان در ریزش {0}",
  optionsMain: "این پوشش",
  detailsTitle: "جزئیات محاسبه",
  detailsNote:
    "نتایج ریاضی موتور (بیشترین حفاظت، زیان صفر، مرز کارا)، بدترین حالت با قیمت صفر، برآورد پیش از سررسید و جدول قراردادها.",
  thresholdsTitle: "معیارهای اثربخشی",
  thresholdCoverage: "سهام تحت پوشش دست‌کم {0}",
  thresholdFloor: "کف قیمت مؤثر دست‌کم {0} قیمت امروز",
  thresholdCost: "هزینهٔ سالانه حداکثر {0} ارزش",
  thresholdStress: "کاهش زیان در ریزش {0} دست‌کم {1} (محدود: دست‌کم {2})",
  thresholdSpread: "هشدار فاصلهٔ خرید و فروش بیش از {0}",
  worstCaseTitle: "بدترین حالت این پوشش (قیمت صفر برای سهام بی‌پوشش)",
  footer: "محاسبه برای روز سررسید و با اعمال موفق است، نه توصیه به خرید یا فروش.",
  loss: "زیان {0}",
  gain: "سود {0}",
  noLoss: "بدون زیان",
} as const;

export const HEDGE_VERDICT: Record<string, string> = {
  effective: "مؤثر",
  limited: "محدود",
  not_effective: "مؤثر نیست",
  none: "بدون پوشش",
};

/**
 * Change «hedge-answer-clarity» D4: «سهم/سهام» become «واحد صندوق/واحدهای صندوق» for a fund underlying (the server's
 * `underlyingClass`). The input «سهم اهرم» stays accepted; this is output wording only.
 */
export function isFundUnderlying(underlyingClass: string | null | undefined): boolean {
  return (underlyingClass ?? "").toLowerCase() === "fundunit";
}

export function unitText(text: string, underlyingClass: string | null | undefined): string {
  if (!isFundUnderlying(underlyingClass)) return text;
  return text.replace(/سهام/g, "واحدهای صندوق").replace(/سهم/g, "واحد صندوق");
}

/** One reason per failed gate, with its figure and threshold (AC-2). */
export const HEDGE_SHORTFALL: Record<string, string> = {
  illiquid: "با دفتر سفارش فعلی فقط {0} سهام پوشش‌پذیر است (آستانه {1})",
  far_strike: "کف قیمت مؤثر {0} زیر قیمت امروز است (آستانه {1})",
  expensive: "هزینهٔ سالانهٔ پوشش {0} ارزش سهم است (آستانه {1})",
  weak_effect: "در ریزش {2} فقط {0} از زیان کم می‌شود (آستانه {1})",
};

export const HEDGE_SHORTFALL_TAG: Record<string, string> = {
  illiquid: "دفتر کم‌عمق",
  far_strike: "اعمال دور",
  expensive: "هزینهٔ سالانه {0}",
  weak_effect: "اثر کم",
};

function persian(text: string): string {
  return toPersianNumerals(text).replace(/\./g, "٫").replace(/,/g, "٬");
}

function threeDigits(value: number): number {
  if (value >= 100) return Math.round(value);
  if (value >= 10) return Math.round(value * 10) / 10;
  return Math.round(value * 100) / 100;
}

/** D10: «۲٫۴ میلیون تومان», «۱۱۸ میلیون تومان», «۱٫۲۳ میلیارد تومان». */
export function formatTomanShort(rial: number | null | undefined): string {
  if (rial === null || rial === undefined || !Number.isFinite(rial)) return "—";
  const toman = Math.abs(rial) / 10;
  const scales: [number, string][] = [
    [1e12, "هزار میلیارد"],
    [1e9, "میلیارد"],
    [1e6, "میلیون"],
    [1e3, "هزار"],
  ];
  for (let index = 0; index < scales.length; index++) {
    const [size, word] = scales[index];
    if (toman < size) continue;
    const scaled = threeDigits(toman / size);
    if (scaled >= 1000 && index > 0) {
      return `${persian(String(threeDigits(toman / (size * 1000))))} ${scales[index - 1][1]} تومان`;
    }
    return `${persian(String(scaled))} ${word} تومان`;
  }
  return `${persian(String(Math.round(toman)))} تومان`;
}

/** Per-share price in rial with grouping: «۹٬۰۰۱ ریال». */
export function formatRialPrice(rial: number | null | undefined): string {
  if (rial === null || rial === undefined || !Number.isFinite(rial)) return "—";
  return `${persian(Math.round(rial).toLocaleString("en-US"))} ریال`;
}

export function formatCount(value: number): string {
  return persian(Math.round(value).toLocaleString("en-US"));
}

/** D10: one decimal below 10%, none above; never «۰٫۰٪» for a non-zero value. */
export function formatPercentShort(fraction: number | null | undefined): string {
  if (fraction === null || fraction === undefined || !Number.isFinite(fraction)) return "—";
  const percent = Math.abs(fraction) * 100;
  if (percent > 0 && percent < 0.05) return "کمتر از ۰٫۱٪";
  const rounded = percent < 9.95 ? Math.round(percent * 10) / 10 : Math.round(percent);
  return `${persian(String(rounded))}٪`;
}

export function lossOrGainText(profitLossRial: number): string {
  if (profitLossRial < 0) return fillWording(HEDGE_INSIGHT.loss, formatTomanShort(-profitLossRial));
  if (profitLossRial > 0) return fillWording(HEDGE_INSIGHT.gain, formatTomanShort(profitLossRial));
  return HEDGE_INSIGHT.noLoss;
}

/** A loss or gain without the currency word, for table cells under a «(تومان)» heading. */
export function lossOrGainCell(profitLossRial: number): string {
  return lossOrGainText(profitLossRial).replace(/ تومان$/u, "");
}

export function shortfallText(
  shortfall: OptionHedgeShortfallView,
  policy: OptionHedgePolicyView,
): string {
  const template = HEDGE_SHORTFALL[shortfall.code];
  if (!template) return shortfall.code;
  if (shortfall.code === "far_strike")
    return fillWording(
      template,
      formatPercentShort(1 - shortfall.value),
      formatPercentShort(1 - shortfall.threshold),
    );
  return fillWording(
    template,
    formatPercentShort(shortfall.value),
    formatPercentShort(shortfall.threshold),
    formatPercentShort(policy.stressDrop),
  );
}

export function shortfallTag(shortfall: OptionHedgeShortfallView): string {
  const template = HEDGE_SHORTFALL_TAG[shortfall.code] ?? shortfall.code;
  return fillWording(template, formatPercentShort(shortfall.value));
}

/**
 * Change «hedge-answer-clarity» D2: the selected plan's own reasons. Older answers carry only the codes; the figures
 * are the plan's own (coverage, floor, annual cost, stress reduction) against the policy, the same rule as the server.
 */
export function planReasons(
  plan: OptionHedgePlanView,
  policy: OptionHedgePolicyView,
): OptionHedgeShortfallView[] {
  if (plan.reasons) return plan.reasons;
  return plan.shortfalls.map((code) => {
    switch (code) {
      case "illiquid":
        return { code, value: plan.coverage, threshold: policy.minimumCoverage };
      case "far_strike":
        return { code, value: plan.floorRatio, threshold: policy.minimumFloorRatio };
      case "expensive":
        return { code, value: plan.annualCostRatio, threshold: policy.maximumAnnualCost };
      default:
        return { code, value: plan.stressReduction, threshold: policy.minimumStressReduction };
    }
  });
}

/** D3: a drop-table cell; a negative reduction is a loss increase, never an unsigned percent. */
export function reductionCell(reduction: number): string {
  if (reduction > 0) return fillWording(HEDGE_INSIGHT.reductionCell, formatPercentShort(reduction));
  if (reduction < 0) return fillWording(HEDGE_INSIGHT.increaseCell, formatPercentShort(-reduction));
  return HEDGE_INSIGHT.noChangeCell;
}

/** D4: the plan's maximum loss at expiry against today's price (the engine's worst case); null when unknown. */
export function maxLossRial(plan: OptionHedgePlanView): number | null {
  return plan.worstCase.find((outcome) => outcome.baseline === "current")?.maxNetLossRial ?? null;
}

export function maxLossText(plan: OptionHedgePlanView): string {
  const loss = maxLossRial(plan);
  if (loss === null) return "—";
  return loss > 0 ? formatTomanShort(loss) : HEDGE_INSIGHT.noLoss;
}

/** D1: the sentence saying why the shown expiry was chosen; null for older answers or another expiry. */
export function displayReasonText(insight: OptionHedgeInsight, shownExpiry: string): string | null {
  if (shownExpiry !== insight.displayExpiry) return null;
  const days = formatCount(insight.minimumDisplayDays ?? 0);
  switch (insight.displayReason) {
    case "nearest_effective_min_days":
      return fillWording(HEDGE_INSIGHT.displayReasonEffective, days);
    case "nearest_limited_min_days":
      return fillWording(HEDGE_INSIGHT.displayReasonLimited, days);
    case "nearest_effective":
      return HEDGE_INSIGHT.displayReasonNearestEffective;
    case "nearest_limited":
      return HEDGE_INSIGHT.displayReasonNearestLimited;
    default:
      return null;
  }
}

/** D1: nearer expiries with a plan, shown beside the default as facts (never ranked). */
export function shorterExpiries(
  insight: OptionHedgeInsight,
  shownExpiry: string,
): OptionHedgeExpiryInsight[] {
  if (displayReasonText(insight, shownExpiry) === null) return [];
  return insight.expiries.filter((expiry) => expiry.expiry < shownExpiry && expiry.mainPlan);
}

/** The legs of a plan grouped by contract, with the price range over the book levels taken. */
export interface HedgePlanLine {
  contractSymbol: string;
  strikeRial: number;
  contracts: number;
  lowPriceRial: number;
  highPriceRial: number;
}

export function planLines(plan: Pick<OptionHedgePlanView, "legs">): HedgePlanLine[] {
  const lines = new Map<string, HedgePlanLine>();
  for (const leg of plan.legs) {
    const key = `${leg.contractSymbol}|${leg.strikeRial}`;
    const line = lines.get(key);
    if (line) {
      line.contracts += leg.contracts;
      line.lowPriceRial = Math.min(line.lowPriceRial, leg.priceRial);
      line.highPriceRial = Math.max(line.highPriceRial, leg.priceRial);
    } else {
      lines.set(key, {
        contractSymbol: leg.contractSymbol,
        strikeRial: leg.strikeRial,
        contracts: leg.contracts,
        lowPriceRial: leg.priceRial,
        highPriceRial: leg.priceRial,
      });
    }
  }
  return [...lines.values()];
}

export function planLinePrice(line: HedgePlanLine): string {
  return line.lowPriceRial === line.highPriceRial
    ? formatRialPrice(line.lowPriceRial)
    : `${formatCount(line.lowPriceRial)} تا ${formatRialPrice(line.highPriceRial)}`;
}

/** The expiry shown first: the server's display expiry, else the nearest with an engine result. */
export function initialExpiry(insight: OptionHedgeInsight): OptionHedgeExpiryInsight | null {
  return (
    insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry) ??
    insight.expiries.find((expiry) => expiry.daysToExpiry >= 14 && expiry.strongest) ??
    insight.expiries.find((expiry) => expiry.strongest) ??
    null
  );
}

/** The plans the reader can switch between in one expiry: the main plan (or the strongest) and the alternatives. */
export function switchablePlans(
  expiry: OptionHedgeExpiryInsight,
): { label: string; plan: OptionHedgePlanView }[] {
  const first = expiry.mainPlan ?? expiry.strongest;
  if (!first) return [];
  const plans: { label: string; plan: OptionHedgePlanView }[] = [
    { label: expiry.mainPlan ? HEDGE_INSIGHT.planMain : HEDGE_INSIGHT.strongestTitle, plan: first },
  ];
  for (const alternative of expiry.alternatives) {
    plans.push({
      label:
        alternative.costIfUnchangedRial < first.costIfUnchangedRial
          ? HEDGE_INSIGHT.planCheaper
          : HEDGE_INSIGHT.planStronger,
      plan: alternative,
    });
  }
  return plans;
}

/** Every Persian string of this module, for the neutral-wording test. */
export const HEDGE_INSIGHT_ALL_TEXT: readonly string[] = [
  ...Object.values(HEDGE_INSIGHT),
  ...Object.values(HEDGE_VERDICT),
  ...Object.values(HEDGE_SHORTFALL),
  ...Object.values(HEDGE_SHORTFALL_TAG),
];
