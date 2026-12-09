import {
  formatOptionCount,
  formatOptionDate,
  formatOptionDateTime,
  formatOptionPercent,
  formatOptionRatio,
} from "@/lib/chat/option-comparison";
import { formatRial, formatToman } from "@/lib/chat/option-hedge";

/*
 * Feature 196 S2: the contract selection answer (the server's OptionSelectionAnalysis, payload v1 inside option
 * analytics v8). The server owns every figure and the engine's choices; this module names and formats them and is the
 * single owner of the card's Persian wording. Neutral (OQ-193): objectives name what a contract leads on; the only
 * «مناسب‌تر» is the fit line with its criteria (design §8.5); «پیشنهاد» appears only in «فرضی؛ پیشنهاد تخصیص نیست».
 */

export interface OptionSelectionNotRun {
  intent: string;
  reason: string;
  parameters: Record<string, string>;
}

export interface OptionSelectionQuestion {
  goal: "trade_profit" | "acquire_underlying" | string;
  goalStated: boolean;
  capital?: number | null;
  allocation?: number | null;
  maxLoss?: number | null;
  expectedMove?: number | null;
  targetPrice?: number | null;
  appetite?: string | null;
  sharesHeld?: number | null;
  sharesToAcquire?: number | null;
  expiryMonths: number[];
  notRun: OptionSelectionNotRun[];
}

export interface OptionSelectionLeader {
  objective: string;
  symbol: string;
}

export interface OptionSelectionGroup {
  group: "conservative" | "balanced" | "aggressive" | string;
  leaders: OptionSelectionLeader[];
  alternatives: string[];
  contracts: number;
}

export interface OptionSelectionExpiry {
  expiry: string;
  sessions: number;
  timeRisk: string;
  sigmaMove?: number | null;
  groups: OptionSelectionGroup[];
  /** The user's stated move (or target) in σ units to this expiry. */
  statedMoveInSigmas?: number | null;
  /** True when the stated move is beyond the usual range (> 3σ by default): computed, but marked. */
  statedMoveUnusual?: boolean;
  /** «سررسید بعدی»: all expiries are shown; this one (the nearest) is the one asked. */
  asked?: boolean;
}

export interface OptionSelectionFit {
  symbol?: string | null;
  objective?: string | null;
  criteria: string[];
  notShownReason?: string | null;
}

export interface OptionSelectionPoint {
  move: number;
  price: number;
  profitLossPerContract: number;
  returnOnPremium: number;
}

export interface OptionSelectionRisk {
  level: string;
  delta?: string | null;
  breakEven?: string | null;
  time: string;
  liquidity: string;
  capitalAtRisk?: string | null;
}

export interface OptionSelectionSizing {
  contracts: number;
  premiumCost: number;
  averagePrice?: number | null;
  exerciseCash: number;
  remaining?: number | null;
  stop: string;
  optionMaxLoss: number;
}

/** G2: shares held after exercising a call bought to acquire the share; value changes before later selling costs. */
export interface OptionSelectionAfterExercisePoint {
  move: number;
  price: number;
  valueChange: number;
}

export interface OptionSelectionAfterExercise {
  shares: number;
  cashInvested: number;
  effectivePrice: number;
  maximumLoss: number;
  grid: OptionSelectionAfterExercisePoint[];
  userScenario?: OptionSelectionAfterExercisePoint | null;
}

export interface OptionSelectionHypothetical {
  share: number;
  allocation: number;
  contracts: number;
  premiumCost: number;
  stop: string;
}

export interface OptionSelectionRow {
  symbol: string;
  expiry: string;
  strike: number;
  contractSize: number;
  sessions: number;
  group: string;
  shown: boolean;
  executable: boolean;
  issues: string[];
  ask?: number | null;
  referencePrice?: number | null;
  breakEven?: number | null;
  breakEvenDistance?: number | null;
  breakEvenSigma?: number | null;
  intrinsic: number;
  timeValue?: number | null;
  moneyness: string;
  absoluteDelta?: number | null;
  deltaSource?: string | null;
  impliedVolatility?: number | null;
  theoretical?: number | null;
  cheapVsTheoretical?: number | null;
  effectiveCost?: number | null;
  effectiveSharePrice?: number | null;
  simpleLeverage?: number | null;
  effectiveLeverage?: number | null;
  relativeSpread?: number | null;
  askDepth: number;
  openInterest?: number | null;
  tradeValueToday?: number | null;
  costOfOneContract?: number | null;
  farOutOfTheMoney: boolean;
  risk: OptionSelectionRisk;
  grid: OptionSelectionPoint[];
  userScenario?: OptionSelectionPoint | null;
  sizing?: OptionSelectionSizing | null;
  hypothetical: OptionSelectionHypothetical[];
  afterExercise?: OptionSelectionAfterExercise | null;
}

export interface OptionSelectionCount {
  reason: string;
  count: number;
}

export interface OptionSelectionSettlement {
  verified: boolean;
  version?: string | null;
  source?: string | null;
  unverified: string[];
  executable: boolean;
}

export interface OptionSelectionAnalysis {
  version: number;
  underlying: string;
  right: "call" | "put" | string;
  spot: number;
  valuationDate: string;
  asOf: string;
  executable: boolean;
  snapshotId: string;
  snapshotExpiresAt: string;
  question: OptionSelectionQuestion;
  expiries: OptionSelectionExpiry[];
  fit: OptionSelectionFit;
  rows: OptionSelectionRow[];
  gridMoves: number[];
  excluded: OptionSelectionCount[];
  incomplete: OptionSelectionCount[];
  acquisition?: OptionSelectionSettlement | null;
  fees: { tradeRate: number; exerciseRate: number; transferTaxAtExercise: number };
  historicalVolatility?: number | null;
  assumptions: string[];
}

/** A leader or the fit line whose contract changed after a recalculation. */
export interface OptionSelectionChange {
  expiry?: string | null;
  group?: string | null;
  objective: string;
  before?: string | null;
  after?: string | null;
}

/** What the card sends: an allocation (rial) and a scenario as a move (fraction) or a price (rial), never both. */
export interface OptionSelectionRecalculateInput {
  allocationRial?: number | null;
  scenarioMove?: number | null;
  scenarioPrice?: number | null;
}

export type OptionSelectionRecalculateResult =
  | { ok: true; selection: OptionSelectionAnalysis; changes: OptionSelectionChange[] }
  | {
      ok: false;
      code:
        | "not_found"
        | "invalid_input"
        | "snapshot_expired"
        | "no_selection_answer"
        | "switched_off"
        | "rate_limited"
        | "failed";
    };

export function optionSelectionFailureCode(
  status: number,
): Exclude<OptionSelectionRecalculateResult, { ok: true }>["code"] {
  if (status === 404) return "not_found";
  if (status === 400) return "invalid_input";
  if (status === 410) return "snapshot_expired";
  if (status === 409) return "no_selection_answer";
  if (status === 503) return "switched_off";
  if (status === 429) return "rate_limited";
  return "failed";
}

export const OPTION_SELECTION = {
  title: "انتخاب قرارداد",
  call: "اختیار خرید",
  put: "اختیار فروش",
  neutrality:
    "این مقایسه بر اساس معیارهای شماست؛ توصیهٔ قطعی خرید یا فروش نیست و بازدهی تضمین نمی‌شود.",
  simulation:
    "دفتر سفارش این پاسخ به‌روز نیست؛ ارقام شبیه‌سازی بر پایهٔ آخرین داده است و اندازهٔ قابل اجرا ندارد.",
  fit: "مناسب‌تر برای هدف شما",
  criteria: "معیارها",
  hypothetical: "سناریوهای فرضی تخصیص (فرضی؛ پیشنهاد تخصیص نیست)",
  wholeCapital: "کل سرمایه — فقط برای مقایسه",
  allocationField: "بودجهٔ خرید اختیار (تومان)",
  allocationQuestion: "چه مبلغی را برای خرید اختیار در نظر دارید؟",
  scenario: "قیمت پایه در سررسید",
  grid: "سود یا زیان نسبت به پرمیوم در سررسید، با تغییر قیمت پایه",
  historicalReference: "دامنهٔ آماری، نه پیش‌بینی",
  unusualMove: "فراتر از دامنهٔ معمول نوسان",
  askedExpiry: "سررسید بعدی که پرسیدید",
  afterExercise: "پس از اعمال (ریسک سرمایه‌گذاری در سهم، جدا از زیان خود اختیار)",
  farOutOfTheMoney: "بسیار دور از پول — احتمال بی‌ارزش شدن بالا",
  changed: "تغییر کرد",
  allContracts: "همهٔ قراردادها",
  excluded: "قراردادهای کنارگذاشته یا ناقص",
  notRun: "بخش‌های اجرانشدهٔ پرسش",
  exercise:
    "اعمال خودکار نیست: اعمال فقط با درخواست شما در مهلت مشخصات قرارداد انجام می‌شود و پول (اختیار خرید) یا سهم (اختیار فروش) باید همان زمان در حساب باشد.",
  acquisitionUnverified:
    "برآورد خرید سهم از راه اعمال قابل اجرا نیست؛ این شرایط تسویه تأیید نشده است:",
  recalculating: "در حال محاسبهٔ دوباره…",
  noExecutable: "قرارداد قابل اجرایی در این گروه نیست.",
  optionMaxLoss: "حداکثر زیان خود اختیار",
  exerciseCash: "پول لازم برای اعمال",
  remaining: "باقی‌مانده",
  binding: "محدودکننده",
} as const;

export const OPTION_SELECTION_FAILURE: Record<string, string> = {
  not_found: "این پاسخ پیدا نشد.",
  invalid_input: "مبلغ یا سناریو در محدودهٔ مجاز نیست.",
  snapshot_expired: "این پاسخ قدیمی است؛ برای قیمت‌های فعلی دوباره بپرسید.",
  no_selection_answer: "این پیام پاسخ انتخاب قرارداد ندارد.",
  switched_off: "محاسبهٔ دوباره اکنون در دسترس نیست.",
  rate_limited: "تعداد محاسبه‌ها در این دقیقه زیاد شد؛ کمی بعد دوباره امتحان کنید.",
  failed: "محاسبهٔ دوباره انجام نشد.",
};

export const OPTION_SELECTION_GROUPS: Record<string, string> = {
  conservative: "محافظه‌کارانه‌تر",
  balanced: "متعادل",
  aggressive: "تهاجمی",
};

export const OPTION_SELECTION_OBJECTIVES: Record<string, string> = {
  nearest_break_even: "کمترین فاصله تا سربه‌سر",
  lowest_effective_cost: "کمترین هزینهٔ مؤثر",
  best_scenario_return: "بیشترین بازده در سناریوی شما",
  cheapest_vs_theoretical: "ارزان‌تر نسبت به ارزش نظری",
  most_liquid: "نقدشونده‌ترین",
  fit: "مناسب‌تر برای هدف شما",
};

export const OPTION_SELECTION_RISK: Record<string, string> = {
  low: "کم",
  medium: "متوسط",
  high: "زیاد",
  very_high: "بسیار زیاد",
};

export const OPTION_SELECTION_ISSUES: Record<string, string> = {
  stale_book: "دفتر سفارش قدیمی",
  no_ask: "سفارش فروشی در دفتر نیست",
  no_bid: "سفارش خریدی در دفتر نیست",
  implied_volatility_not_converged: "نوسان ضمنی همگرا نشد",
  no_historical_volatility: "نوسان تاریخی ناموجود",
  missing_open_interest: "موقعیت باز ناموجود",
  missing_last_trade: "آخرین معامله ناموجود",
  missing_trade_value: "ارزش معاملات امروز ناموجود",
  below_liquidity_floor: "زیر حد نقدشوندگی",
  expired: "سررسید گذشته",
  not_tradable: "غیرقابل معامله",
};

export const OPTION_SELECTION_STOPS: Record<string, string> = {
  allocation: "بودجهٔ تخصیصی",
  capital: "سرمایه",
  max_loss: "حداکثر زیان",
  book_depth: "عمق فعلی سفارش‌ها",
  position_limit: "سقف موقعیت",
  holding_shares: "سهم در اختیار",
  shares_target: "تعداد سهم خواسته‌شده",
};

export const OPTION_SELECTION_CRITERIA: Record<string, string> = {
  executable: "قابل اجرا با دفتر سفارش فعلی",
  within_money_limits: "در حد بودجه و حداکثر زیان شما",
  risk_within_appetite: "ریسک در حد ریسک‌پذیری شما",
  effective_share_price: "کمترین قیمت مؤثر سهم",
  return_at_your_scenario: "بیشترین بازده در سناریوی شما",
  nearest_break_even: "کمترین فاصله تا سربه‌سر",
};

export const OPTION_SELECTION_SETTLEMENT: Record<string, string> = {
  exercise_fee_rate: "نرخ کارمزد اعمال",
  transfer_tax_rate: "نرخ مالیات نقل‌وانتقال",
  physical_settlement: "امکان تسویهٔ فیزیکی",
};

export const OPTION_SELECTION_NOT_RUN: Record<string, string> = {
  not_supported_yet: "هنوز پشتیبانی نمی‌شود",
  underlying_missing: "نماد پایه گفته نشده است",
  execution_limit: "بیش از سقف اجرا در یک پرسش",
  general_route: "به پاسخ عمومی سپرده شد",
};

/** Why the budget analysis has no row (the server's OptionSelectionTextComposer.NoSizingReason). */
export function noSizingReason(data: OptionSelectionAnalysis): string {
  if (!data.executable) return "در حالت شبیه‌سازی اندازهٔ قابل اجرا محاسبه نمی‌شود.";
  if (
    data.question.goal === "acquire_underlying" &&
    data.acquisition &&
    !data.acquisition.executable
  )
    return "تا تأیید شرایط تسویه، تعداد قرارداد برای خرید سهم از راه اعمال محاسبه نمی‌شود.";
  return "با این بودجه هیچ قرارداد قابل اجرایی خریدنی نیست.";
}

/** The ±% chips of the scenario (fractions of today's price). */
export const OPTION_SELECTION_MOVE_CHIPS = [-0.2, -0.1, 0, 0.1, 0.2, 0.3] as const;

/** Milliseconds the card waits after the last change before it recalculates (design §9.3). */
export const OPTION_SELECTION_DEBOUNCE_MS = 300;

export const label = (labels: Record<string, string>, code: string | null | undefined): string =>
  code ? (labels[code] ?? code) : "—";

export function selectionTitle(data: OptionSelectionAnalysis): string {
  const side = data.right === "put" ? OPTION_SELECTION.put : OPTION_SELECTION.call;
  return `${OPTION_SELECTION.title} ${side} ${data.underlying}`;
}

export function selectionHeadline(data: OptionSelectionAnalysis): string {
  const executable = data.rows.filter((row) => row.executable).length;
  const expiries = data.expiries.map((expiry) => formatOptionDate(expiry.expiry)).join("، ");
  const base = `${formatOptionCount(data.rows.length)} قرارداد در سررسید ${expiries} مقایسه شد`;
  return executable < data.rows.length
    ? `${base}؛ ${formatOptionCount(executable)} قرارداد اکنون قابل اجراست.`
    : `${base}.`;
}

/** What was understood from the question, each part with «(فرض)» when it was not stated. */
export function understoodParts(question: OptionSelectionQuestion): string[] {
  const parts = [
    `هدف: ${question.goal === "acquire_underlying" ? "خرید سهم از راه اعمال" : "سود از خود اختیار"}${question.goalStated ? "" : " (فرض)"}`,
  ];
  if (question.capital != null)
    parts.push(
      `سرمایه: ${formatToman(question.capital)} (به‌عنوان بودجهٔ خرید اختیار به کار نرفت)`,
    );
  if (question.allocation != null)
    parts.push(`بودجهٔ خرید اختیار: ${formatToman(question.allocation)}`);
  if (question.maxLoss != null) parts.push(`حداکثر زیان: ${formatToman(question.maxLoss)}`);
  if (question.expectedMove != null)
    parts.push(`سناریوی شما: ${signedPercent(question.expectedMove)}`);
  if (question.targetPrice != null) parts.push(`قیمت هدف: ${formatRial(question.targetPrice)}`);
  if (question.appetite)
    parts.push(`ریسک‌پذیری: ${label(OPTION_SELECTION_RISK, question.appetite)}`);
  if (question.sharesHeld != null)
    parts.push(`سهم در اختیار: ${formatOptionCount(question.sharesHeld)}`);
  if (question.sharesToAcquire != null)
    parts.push(`سهم برای خرید از راه اعمال: ${formatOptionCount(question.sharesToAcquire)}`);
  return parts;
}

export function signedPercent(fraction: number | null | undefined, digits = 1): string {
  if (fraction === null || fraction === undefined || !Number.isFinite(fraction)) return "—";
  const text = formatOptionPercent(Math.abs(fraction), digits);
  return fraction > 0 ? `+${text}` : fraction < 0 ? `−${text}` : text;
}

/** «۱٫۲σ» for a break-even distance in σ units. */
export function sigmaText(value: number | null | undefined): string {
  return value === null || value === undefined ? "—" : `${formatOptionRatio(value)}σ`;
}

export function profitLossText(point: OptionSelectionPoint | null | undefined): string {
  if (!point) return "—";
  const word = point.profitLossPerContract >= 0 ? "سود" : "زیان";
  return `${word} ${formatToman(Math.abs(point.profitLossPerContract))} (${signedPercent(point.returnOnPremium)})`;
}

/** The leaders of one row, as «کمترین فاصله تا سربه‌سر، نقدشونده‌ترین». */
export function leaderObjectives(group: OptionSelectionGroup, symbol: string): string {
  return group.leaders
    .filter((leader) => leader.symbol === symbol)
    .map((leader) => label(OPTION_SELECTION_OBJECTIVES, leader.objective))
    .join("، ");
}

/** Symbols whose leader or fit line changed, from a recalculation. */
export function changedSymbols(changes: OptionSelectionChange[]): Set<string> {
  return new Set(
    changes.map((change) => change.after).filter((symbol): symbol is string => Boolean(symbol)),
  );
}

/** Toman typed by the user → rial; null for empty or not a positive number. */
export function allocationFromToman(text: string): number | null {
  const ascii = text
    .replace(/[۰-۹]/g, (digit) => String(digit.charCodeAt(0) - 0x06f0))
    .replace(/[٠-٩]/g, (digit) => String(digit.charCodeAt(0) - 0x0660))
    .replace(/[,٬\s]/g, "");
  if (!/^\d+(\.\d+)?$/.test(ascii)) return null;
  const toman = Number(ascii);
  return Number.isFinite(toman) && toman > 0 ? Math.round(toman * 10) : null;
}

/**
 * BUG-140: the time of the data shown. A current order book has its own time; otherwise the figures are the close of
 * the trading day (never the clock time of a later sync, which may carry an old price).
 */
export function selectionDataTime(
  data: Pick<OptionSelectionAnalysis, "executable" | "asOf" | "valuationDate">,
): string {
  if (data.executable) return formatOptionDateTime(data.asOf) ?? "—";
  return `پایان روز ${formatOptionDate(data.valuationDate)}`;
}
