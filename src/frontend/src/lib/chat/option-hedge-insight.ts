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
  /** Change «hedge-profiles-and-explainability» (OQ-619): above it the cost reads «بسیار بالا». */
  veryHighAnnualCost?: number | null;
  /** OQ-618: share of the maximum stress reduction the «متعادل» profile keeps. */
  balancedProtectionShare?: number | null;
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
  /**
   * Change «hedge-cost-and-wording» (absent in older answers): `verdict` judges protection only and `costLevel` the price
   * (G3); the puts' asks ÷ their reference value at the 90-day volatility; the upward breakeven of shares + puts at
   * expiry; and whether the exercise floor locks the price until expiry.
   */
  costLevel?: "reasonable" | "high" | "very_high" | string | null;
  fairPremiumRatio?: number | null;
  historicalVolatility?: number | null;
  upsideBreakevenRial?: number | null;
  upsideBreakevenRise?: number | null;
  priceLocked?: boolean | null;
  /**
   * Change «hedge-profiles-and-explainability» (absent in older answers): the covered-share weighted exercise floor
   * K·(1 − fees) before the premium, the premium above intrinsic value, and the implied volatility of the asks.
   */
  exerciseFloorRial?: number | null;
  timeValueRial?: number | null;
  impliedVolatility?: number | null;
}

/** Change «hedge-profiles-and-explainability» (OQ-618): one distinct plan with every profile it stands for. */
export type OptionHedgeProfileCode = "maximum_protection" | "balanced" | "cost_efficient";

export interface OptionHedgeProfileView {
  profiles: (OptionHedgeProfileCode | string)[];
  plan: OptionHedgePlanView;
}

/** OQ-620: a later expiry with many more days for about the same cost if unchanged; a fact, not a rank. */
export interface OptionHedgeLongerExpiryView {
  expiry: string;
  daysToExpiry: number;
  costIfUnchangedRial: number;
  costIfUnchangedRatio: number;
  cashRial: number;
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
  /** Change «hedge-targets» (BUG-131) D4: the user's budget and loss target at this expiry. */
  target?: OptionHedgeTargetView | null;
  /** Change «hedge-profiles-and-explainability»: the distinct profile plans (absent in older answers). */
  profiles?: OptionHedgeProfileView[] | null;
}

/** Change «hedge-targets»: the budget and maximum-loss target as the engine used them (rial; percent as written). */
export interface OptionHedgeTargetsView {
  budgetRial?: number | null;
  lossPercent?: number | null;
  lossAmountRial?: number | null;
  lossBaseline?: "entry" | "current" | string | null;
  baselinePriceRial?: number | null;
  baselineLossToday?: number | null;
}

export interface OptionHedgeTargetView {
  status?: "met" | "met_above_budget" | "unreachable" | "undetermined" | string | null;
  targetPlan?: OptionHedgePlanView | null;
  budgetPlan?: OptionHedgePlanView | null;
  lowestLossPlan?: OptionHedgePlanView | null;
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
  targets?: OptionHedgeTargetsView | null;
  /** Change «hedge-profiles-and-explainability» (OQ-620). */
  longerExpiry?: OptionHedgeLongerExpiryView | null;
}

export const HEDGE_INSIGHT = {
  today: "قیمت امروز {0} · ارزش {1}",
  holdingMarketValue: "داشته: {0} به ارزش روز",
  holdingAcquisitionCost: "داشته: {0} به بهای خرید",
  entryPrice: "قیمت خرید {0}",
  bookTime: "دفتر سفارش {0}",
  // Change «hedge-cost-and-wording» D1 (OQ-539): the verdict judges protection; the cost has its own line.
  verdictEffective: "قدرت پوشش: مؤثر، تا سررسید {0} ({1} روز)",
  verdictLimited: "قدرت پوشش: محدود، تا سررسید {0} ({1} روز)",
  // Answers saved before the change: one combined verdict.
  verdictEffectiveSaved: "پوشش مؤثر هست، تا سررسید {0} ({1} روز)",
  verdictLimitedSaved: "پوشش محدود است، تا سررسید {0} ({1} روز)",
  costHigh: "هزینهٔ پوشش: بالا (معادل سالانه {0}، آستانه {1}).",
  costReasonable: "هزینهٔ پوشش: معقول (معادل سالانه {0}، آستانه {1}).",
  // Change «hedge-profiles-and-explainability» (OQ-619).
  costVeryHigh: "هزینهٔ پوشش: بسیار بالا (معادل سالانه {0}، بیش از {1}).",
  fairImplied: "نوسان ضمنی قیمت عرضهٔ آن‌ها {0} است.",
  // The exercise floor (before the premium), not the effective floor, and the uncapped upside.
  exerciseFloorLocked:
    "کف اعمال این ترکیب {0} ({1} نسبت به امروز) است: تا {2} نتیجهٔ سهام تحت پوشش در هر قیمتی زیر آن ثابت است و زیان شما از {3} بیشتر نمی‌شود؛ سود از قیمت {4} ({5}) شروع می‌شود و سقفی ندارد.",
  // OQ-618: three objective-labelled plans of this expiry, from the engine's own results.
  profilesTitle: "حالت‌های این سررسید",
  profilesNote:
    "هر حالت یکی از ترکیب‌های همین سررسید است: «حداکثر محافظت» بیشترین کاهش زیان در ریزش {0}، «متعادل» کم‌هزینه‌ترین ترکیبی که دست‌کم {1} آن را نگه می‌دارد، و «کم‌هزینه» کم‌هزینه‌ترین ترکیب مؤثر.",
  profilesSame: "این ترکیب در این سررسید هم‌زمان {0} است.",
  profileCriterion: "معیار",
  profileShown: "(همین پوشش)",
  profileLegs: "ترکیب",
  profileUpside: "سود از قیمت",
  profileProtection: "قدرت پوشش",
  profileCost: "هزینهٔ پوشش",
  profileDrop: "ریزش {0}",
  profileShow: "نمایش",
  costLevelReasonable: "معقول",
  costLevelHigh: "بالا",
  costLevelVeryHigh: "بسیار بالا",
  // OQ-620.
  longerExpiry:
    "سررسید {0} ({1} روز): {2} روز پوشش بیشتر با زیان اگر قیمت ثابت بماند {3} ({4})؛ پول لازم امروز {5}.",
  breakdownTimeValue: "ارزش زمانی اختیارها (بالاتر از ارزش اعمال امروز)",
  // D2 (OQ-540): reference value only, never a price to trade at.
  fairAbove: "قیمت این اختیارها حدود {0} بالاتر از ارزش نظری با نوسان ۹۰روزهٔ {1} است.",
  fairBelow: "قیمت این اختیارها حدود {0} پایین‌تر از ارزش نظری با نوسان ۹۰روزهٔ {1} است.",
  fairNear: "قیمت این اختیارها نزدیک ارزش نظری با نوسان ۹۰روزهٔ {0} است.",
  // D3 (OQ-541): the exercise floor is at or above today's price.
  priceLocked:
    "کف این ترکیب نزدیک یا بالای قیمت امروز است: تا سررسید زیان شما در هیچ ریزشی از {0} بیشتر نمی‌شود و سود فقط بالای قیمت {1} ({2}) شروع می‌شود؛ عملاً قیمت را تا {3} قفل کرده‌اید.",
  upsideBreakeven: "داشته و اختیارها با هم در سررسید از قیمت {0} ({1}) به بعد سود می‌دهند.",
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
  costNote: "{0} ارزش، معادل سالانه {1}",
  annualNote: "معادل سالانه: اگر همین پوشش با همین قیمت تمدید شود.",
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
  // D4: the puts pay back their cost below this drop; the position itself may still be at a loss.
  breakeven:
    "اگر قیمت تا سررسید بیش از {0} پایین بیاید، زیان شما با پوشش کمتر از حالت بدون پوشش است.",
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
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر و هزینه‌اش معقول است.",
  displayReasonLimited:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که پوشش آن مؤثر یا محدود است.",
  displayReasonNearestEffective:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر و هزینه‌اش معقول است.",
  displayReasonNearestLimited:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که پوشش آن مؤثر یا محدود است.",
  displayReasonTarget:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسید با دست‌کم {0} روز مانده است که هدف شما در آن برآورده می‌شود.",
  displayReasonTargetNearest:
    "این سررسید نشان داده شده چون نزدیک‌ترین سررسیدی است که هدف شما در آن برآورده می‌شود.",
  targetTitle: "هدف شما: حداکثر زیان {0} نسبت به {1}",
  targetBudget: " · بودجه {0}",
  budgetTitle: "بودجهٔ شما: {0}",
  baselineEntry: "قیمت خرید {0}",
  baselineCurrent: "قیمت امروز {0}",
  targetMet: "در این سررسید برآورده می‌شود: پول لازم امروز {0} · حداکثر زیان در سررسید {1}.",
  targetMetAboveBudget:
    "با بودجهٔ {0} حداکثر زیان در سررسید {1} می‌شود؛ برای رسیدن به هدف پول لازم امروز {2} است ({3} بیشتر از بودجه).",
  targetUnreachable:
    "در این سررسید با هیچ ترکیبی به هدف نمی‌رسد؛ کمترین زیان ممکن {0} با پول لازم امروز {1}.",
  targetUndetermined: "در زمان محاسبه تعیین نشد که هدف در این سررسید برآورده می‌شود یا نه.",
  targetNoBudgetPlan: "با بودجهٔ {0} هیچ ترکیبی خریدنی نیست.",
  budgetPlanLine: "با بودجهٔ {0}: پول لازم امروز {1} · حداکثر زیان در سررسید {2}.",
  targetNowhere: "در هیچ سررسیدی هدف شما در بودجه برآورده نمی‌شود.",
  alreadyBelowEntry: "قیمت امروز {0} زیر قیمت خرید است؛ این زیان پیش از پوشش وجود دارد.",
  shorterMeetsTarget: " · هدف شما برآورده می‌شود",
  planBudget: "در بودجهٔ شما",
  planTarget: "رسیدن به هدف",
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
  thresholdCost: "هزینهٔ پوشش «معقول»: معادل سالانه حداکثر {0} ارزش (جدا از قدرت پوشش)",
  thresholdStress: "کاهش زیان در ریزش {0} دست‌کم {1} (محدود: دست‌کم {2})",
  thresholdSpread: "هشدار فاصلهٔ خرید و فروش بیش از {0}",
  worstCaseTitle: "بدترین حالت این پوشش (قیمت صفر برای سهام بی‌پوشش)",
  footer: "محاسبه برای روز سررسید و با اعمال موفق است، نه توصیه به خرید یا فروش.",
  loss: "زیان {0}",
  gain: "سود {0}",
  noLoss: "بدون زیان",
} as const;

export const HEDGE_PROFILE: Record<string, string> = {
  maximum_protection: "حداکثر محافظت",
  balanced: "متعادل",
  cost_efficient: "کم‌هزینه",
};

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
  expensive: "هزینهٔ پوشش معادل سالانه {0} ارزش سهم است (آستانه {1})",
  weak_effect: "در ریزش {2} فقط {0} از زیان کم می‌شود (آستانه {1})",
};

export const HEDGE_SHORTFALL_TAG: Record<string, string> = {
  illiquid: "دفتر کم‌عمق",
  far_strike: "اعمال دور",
  expensive: "معادل سالانه {0}",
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
    case "nearest_meeting_target":
      return insight.expiries.some(
        (expiry) => expiry.daysToExpiry >= (insight.minimumDisplayDays ?? 0),
      )
        ? fillWording(HEDGE_INSIGHT.displayReasonTarget, days)
        : HEDGE_INSIGHT.displayReasonTargetNearest;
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
/** Same contracts (the server sends one plan per hedge, but each list carries its own copy). */
function sameHedge(a: OptionHedgePlanView, b: OptionHedgePlanView): boolean {
  return (
    JSON.stringify(a.legs.map((leg) => [leg.contractSymbol, leg.contracts, leg.priceRial])) ===
    JSON.stringify(b.legs.map((leg) => [leg.contractSymbol, leg.contracts, leg.priceRial]))
  );
}

export function switchablePlans(
  expiry: OptionHedgeExpiryInsight,
): { label: string; plan: OptionHedgePlanView }[] {
  const first = expiry.mainPlan ?? expiry.strongest;
  if (!first) return [];
  const target = expiry.target;
  // Change «hedge-targets» D4: the main plan is named by the user's target or budget when it is that plan.
  const firstLabel = !expiry.mainPlan
    ? HEDGE_INSIGHT.strongestTitle
    : target?.status === "met" && target.targetPlan && sameHedge(target.targetPlan, first)
      ? HEDGE_INSIGHT.planTarget
      : target?.budgetPlan && sameHedge(target.budgetPlan, first)
        ? HEDGE_INSIGHT.planBudget
        : HEDGE_INSIGHT.planMain;
  const plans: { label: string; plan: OptionHedgePlanView }[] = [
    { label: firstLabel, plan: first },
  ];
  if (
    expiry.mainPlan &&
    target?.status === "met_above_budget" &&
    target.targetPlan &&
    !sameHedge(target.targetPlan, first)
  ) {
    plans.push({ label: HEDGE_INSIGHT.planTarget, plan: target.targetPlan });
  }
  for (const alternative of expiry.alternatives) {
    if (plans.some((item) => sameHedge(item.plan, alternative))) continue;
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

/** Change «hedge-targets»: the plan's worst loss at expiry against the target's baseline, with its percent. */
export function targetLossText(plan: OptionHedgePlanView, targets: OptionHedgeTargetsView): string {
  const baseline = targets.lossBaseline ?? "current";
  const outcome = plan.worstCase.find((item) => item.baseline === baseline);
  if (!outcome) return "—";
  return outcome.maxNetLossRial > 0
    ? `${formatTomanShort(outcome.maxNetLossRial)} (${formatPercentShort(outcome.percentOfBaseline)})`
    : HEDGE_INSIGHT.noLoss;
}

/** Change «hedge-targets» D4: the lines of the «هدف شما» block for one expiry; empty when no target or budget was given. */
export function targetLines(
  insight: OptionHedgeInsight,
  expiry: OptionHedgeExpiryInsight,
): string[] {
  const targets = insight.targets;
  if (!targets) return [];
  const lines: string[] = [];
  const budget = targets.budgetRial != null ? formatTomanShort(targets.budgetRial) : null;
  const hasLimit = targets.lossPercent != null || targets.lossAmountRial != null;
  if (hasLimit) {
    const limit =
      targets.lossPercent != null
        ? formatPercentShort(targets.lossPercent / 100)
        : formatTomanShort(targets.lossAmountRial);
    const baseline = fillWording(
      targets.lossBaseline === "entry"
        ? HEDGE_INSIGHT.baselineEntry
        : HEDGE_INSIGHT.baselineCurrent,
      formatRialPrice(targets.baselinePriceRial),
    );
    lines.push(
      fillWording(HEDGE_INSIGHT.targetTitle, limit, baseline) +
        (budget ? fillWording(HEDGE_INSIGHT.targetBudget, budget) : ""),
    );
    if (targets.baselineLossToday != null && targets.baselineLossToday > 0) {
      lines.push(
        fillWording(HEDGE_INSIGHT.alreadyBelowEntry, formatPercentShort(targets.baselineLossToday)),
      );
    }
  } else if (budget) {
    lines.push(fillWording(HEDGE_INSIGHT.budgetTitle, budget));
  }

  const target = expiry.target;
  if (target) {
    const status = target.status ?? null;
    if (status === "met" && target.targetPlan) {
      lines.push(
        fillWording(
          HEDGE_INSIGHT.targetMet,
          formatTomanShort(target.targetPlan.cashRial),
          targetLossText(target.targetPlan, targets),
        ),
      );
    } else if (status === "met_above_budget" && target.targetPlan && targets.budgetRial != null) {
      lines.push(
        fillWording(
          HEDGE_INSIGHT.targetMetAboveBudget,
          budget ?? "",
          target.budgetPlan ? targetLossText(target.budgetPlan, targets) : "—",
          formatTomanShort(target.targetPlan.cashRial),
          formatTomanShort(target.targetPlan.cashRial - targets.budgetRial),
        ),
      );
    } else if (status === "unreachable" && target.lowestLossPlan) {
      lines.push(
        fillWording(
          HEDGE_INSIGHT.targetUnreachable,
          targetLossText(target.lowestLossPlan, targets),
          formatTomanShort(target.lowestLossPlan.cashRial),
        ),
      );
    } else if (status === "undetermined") {
      lines.push(HEDGE_INSIGHT.targetUndetermined);
    } else if (status === null && budget) {
      lines.push(
        target.budgetPlan
          ? fillWording(
              HEDGE_INSIGHT.budgetPlanLine,
              budget,
              formatTomanShort(target.budgetPlan.cashRial),
              targetLossText(target.budgetPlan, targets),
            )
          : fillWording(HEDGE_INSIGHT.targetNoBudgetPlan, budget),
      );
    }
  }

  if (
    insight.expiries.some((item) => item.target?.status) &&
    !insight.expiries.some((item) => item.target?.status === "met")
  ) {
    lines.push(HEDGE_INSIGHT.targetNowhere);
  }
  return lines;
}

/** Every Persian string of this module, for the neutral-wording test. */
export const HEDGE_INSIGHT_ALL_TEXT: readonly string[] = [
  ...Object.values(HEDGE_INSIGHT),
  ...Object.values(HEDGE_VERDICT),
  ...Object.values(HEDGE_PROFILE),
  ...Object.values(HEDGE_SHORTFALL),
  ...Object.values(HEDGE_SHORTFALL_TAG),
];

/** Change «hedge-cost-and-wording» D2: within this distance from the reference value the price reads «نزدیک». */
export const HEDGE_FAIR_BAND = 0.05;

/** D1: the cost line of a plan, or null for an answer saved before the change. */
export function costLineText(
  plan: OptionHedgePlanView,
  policy: OptionHedgePolicyView,
): string | null {
  if (!plan.costLevel) return null;
  if (plan.costLevel === "very_high") {
    return fillWording(
      HEDGE_INSIGHT.costVeryHigh,
      formatPercentShort(plan.annualCostRatio),
      formatPercentShort(policy.veryHighAnnualCost ?? policy.maximumAnnualCost),
    );
  }
  return fillWording(
    plan.costLevel === "high" ? HEDGE_INSIGHT.costHigh : HEDGE_INSIGHT.costReasonable,
    formatPercentShort(plan.annualCostRatio),
    formatPercentShort(policy.maximumAnnualCost),
  );
}

/** D2: the fair-price sentence, or null without a ratio (same rule as the server's text answer). */
export function fairLineText(plan: OptionHedgePlanView): string | null {
  const ratio = plan.fairPremiumRatio;
  const volatility = plan.historicalVolatility;
  if (ratio == null || volatility == null) return null;
  const gap = ratio - 1;
  const fair =
    Math.abs(gap) <= HEDGE_FAIR_BAND + 1e-9
      ? fillWording(HEDGE_INSIGHT.fairNear, formatPercentShort(volatility))
      : fillWording(
          gap > 0 ? HEDGE_INSIGHT.fairAbove : HEDGE_INSIGHT.fairBelow,
          formatPercentShort(Math.abs(gap)),
          formatPercentShort(volatility),
        );
  // Change «hedge-profiles-and-explainability» (AC-5): the asks' implied volatility, when solved.
  return plan.impliedVolatility != null
    ? `${fair} ${fillWording(HEDGE_INSIGHT.fairImplied, formatPercentShort(plan.impliedVolatility))}`
    : fair;
}

/** Change «hedge-profiles-and-explainability»: the cost level word of a plan, or null in older answers. */
export function costLevelWord(plan: OptionHedgePlanView): string | null {
  switch (plan.costLevel) {
    case "very_high":
      return HEDGE_INSIGHT.costLevelVeryHigh;
    case "high":
      return HEDGE_INSIGHT.costLevelHigh;
    case "reasonable":
      return HEDGE_INSIGHT.costLevelReasonable;
    default:
      return null;
  }
}

/** The same contracts at the same book levels (as the server's text answer). */
export function samePlan(a: OptionHedgePlanView, b: OptionHedgePlanView): boolean {
  return (
    a.legs.length === b.legs.length &&
    a.legs.every(
      (leg, index) =>
        leg.contractSymbol === b.legs[index].contractSymbol &&
        leg.level === b.legs[index].level &&
        leg.contracts === b.legs[index].contracts,
    )
  );
}

/** The profile names of one column, «حداکثر محافظت، متعادل». */
export function profileNames(profile: OptionHedgeProfileView): string {
  return profile.profiles.map((code) => HEDGE_PROFILE[code] ?? code).join("، ");
}
