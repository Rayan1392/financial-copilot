import type {
  OptionHedgeAnalysis,
  OptionHedgeExpiryView,
  OptionHedgeFrontierPoint,
  OptionHedgeOutcomeView,
} from "@/lib/chat/option-hedge";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 188 change «frontier-chart-redesign»: the chart's data, taken only from the engine's payload. Cost is the
 * point's required budget (premium with the trade fee, B.3); loss is the signed maximum net loss at expiry against
 * today's price, in percent of today's value; the minimum net value at expiry is today's value minus that loss.
 * Nothing here computes a hedge; every figure is the server's.
 */

export interface FrontierChartPoint {
  key: string;
  source: OptionHedgeFrontierPoint;
  /** Required budget, rial. */
  costRial: number;
  /** x: required budget, toman. */
  costToman: number;
  /** Signed maximum net loss against today's price, rial (> 0 loss, < 0 gain). */
  lossRial: number;
  /** y: signed loss, percent of today's value. */
  lossPercent: number;
  /** Against the entry price, when the request had one. */
  entry: OptionHedgeOutcomeView | null;
  /** Today's value minus the signed loss, rial. */
  minimumNetValueRial: number;
  /** Covered shares ÷ holding. */
  coverage: number;
  certified: boolean;
}

export interface FrontierChartUnhedged {
  lossRial: number;
  lossPercent: number;
}

export interface FrontierChartData {
  points: FrontierChartPoint[];
  unhedged: FrontierChartUnhedged | null;
  /** True when the unhedged loss lies above the y-scale and is drawn as a marker on the top edge (OQ-426). */
  unhedgedAboveScale: boolean;
  xTicks: number[];
  yTicks: number[];
  xMax: number;
  yMin: number;
  yMax: number;
  todayValueRial: number;
  certifiedCount: number;
  approximateCount: number;
}

const current = (outcomes: OptionHedgeOutcomeView[]) =>
  outcomes.find((outcome) => outcome.baseline === "current") ?? null;

export function pointKey(point: OptionHedgeFrontierPoint): string {
  return point.isMaximumProtectionSample ? "max" : `p${point.samplePercent}`;
}

/** The chart of one expiry: every drawn point of the server's frontier, in cost order. */
export function frontierChartData(
  analysis: Pick<OptionHedgeAnalysis, "holding" | "underlyingPrice" | "unhedged">,
  expiry: Pick<OptionHedgeExpiryView, "sampledFrontier">,
): FrontierChartData {
  const todayValueRial = analysis.holding.shares * analysis.underlyingPrice;
  const points: FrontierChartPoint[] = [];
  for (const source of expiry.sampledFrontier) {
    const outcome = current(source.result.outcomes);
    if (!outcome) continue;
    points.push({
      key: pointKey(source),
      source,
      costRial: source.result.requiredBudgetRial,
      costToman: source.result.requiredBudgetRial / 10,
      lossRial: outcome.maxNetLossRial,
      lossPercent: outcome.percentOfBaseline * 100,
      entry: source.result.outcomes.find((item) => item.baseline === "entry") ?? null,
      minimumNetValueRial: todayValueRial - outcome.maxNetLossRial,
      coverage: source.result.coverage,
      certified: source.certifiedParetoOptimal,
    });
  }

  points.sort((a, b) => a.costRial - b.costRial || b.lossPercent - a.lossPercent);
  const unhedgedOutcome = current(analysis.unhedged ?? []);
  const unhedged = unhedgedOutcome
    ? {
        lossRial: unhedgedOutcome.maxNetLossRial,
        lossPercent: unhedgedOutcome.percentOfBaseline * 100,
      }
    : null;

  const xTicks = niceTicks(0, Math.max(0, ...points.map((point) => point.costToman)));
  const losses = points.map((point) => point.lossPercent);
  const yTicks = niceTicks(Math.min(0, ...losses), Math.max(0, ...losses));
  const yMax = yTicks[yTicks.length - 1];
  return {
    points,
    unhedged,
    unhedgedAboveScale: unhedged !== null && unhedged.lossPercent > yMax,
    xTicks,
    yTicks,
    xMax: xTicks[xTicks.length - 1],
    yMin: yTicks[0],
    yMax,
    todayValueRial,
    certifiedCount: points.filter((point) => point.certified).length,
    approximateCount: points.filter((point) => !point.certified).length,
  };
}

/** Round ticks (1, 2, 2.5 or 5 × 10^k) covering [min, max]; at least two ticks. */
export function niceTicks(min: number, max: number, count = 5): number[] {
  if (!Number.isFinite(min) || !Number.isFinite(max)) return [0, 1];
  if (max <= min) max = min + (min === 0 ? 1 : Math.abs(min));
  const raw = (max - min) / Math.max(1, count - 1);
  const power = 10 ** Math.floor(Math.log10(raw));
  const step =
    [1, 2, 2.5, 5, 10].map((factor) => factor * power).find((candidate) => candidate >= raw) ?? raw;
  const start = Math.floor(min / step) * step;
  const end = Math.ceil(max / step) * step;
  const ticks: number[] = [];
  for (let value = start; value <= end + step / 2; value += step) {
    ticks.push(Number(value.toPrecision(12)));
  }

  return ticks.length >= 2 ? ticks : [start, start + step];
}

/** Linear map from a domain to a pixel range. */
export function linearScale(domain: [number, number], range: [number, number]) {
  const [d0, d1] = domain;
  const [r0, r1] = range;
  const span = d1 - d0 || 1;
  return (value: number) => r0 + ((value - d0) / span) * (r1 - r0);
}

/** A toman tick: «۰», «۵۰۰ هزار», «۱٫۵ میلیون», «۲ میلیارد». */
export function formatTomanTick(toman: number): string {
  const sign = toman < 0 ? "−" : "";
  const value = Math.abs(toman);
  const units: [number, string][] = [
    [1e9, "میلیارد"],
    [1e6, "میلیون"],
    [1e3, "هزار"],
  ];
  for (const [unit, name] of units) {
    if (value >= unit) return `${sign}${shortNumber(value / unit)} ${name}`;
  }

  return `${sign}${shortNumber(value)}`;
}

/** A percent tick: «۱۲٫۵٪», «−۵٪». */
export function formatPercentTick(percent: number): string {
  const sign = percent < 0 ? "−" : "";
  return `${sign}${shortNumber(Math.abs(percent))}٪`;
}

function shortNumber(value: number): string {
  const text = Number.isInteger(value) ? String(value) : String(Number(value.toFixed(2)));
  return toPersianNumerals(text).replace(".", "٫");
}
