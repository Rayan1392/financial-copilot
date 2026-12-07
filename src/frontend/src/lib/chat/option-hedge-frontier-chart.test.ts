import { describe, expect, it } from "vitest";
import type {
  OptionHedgeAnalysis,
  OptionHedgeFrontierPoint,
  OptionHedgeOutcomeView,
} from "@/lib/chat/option-hedge";
import {
  formatPercentTick,
  formatTomanTick,
  frontierChartData,
  linearScale,
  niceTicks,
  pointKey,
} from "@/lib/chat/option-hedge-frontier-chart";

// Feature 188 change «frontier-chart-redesign»: the chart's data comes only from the engine payload.

const outcome = (baseline: string, loss: number, base: number): OptionHedgeOutcomeView => ({
  baseline,
  maxNetLossRial: loss,
  outcome: loss > 0 ? "loss" : loss < 0 ? "gain" : "break_even",
  amountRial: Math.abs(loss),
  percentOfBaseline: loss / base,
});

const point = (
  samplePercent: number,
  cost: number,
  loss: number,
  certified = true,
  extra: Partial<OptionHedgeFrontierPoint> = {},
): OptionHedgeFrontierPoint => ({
  samplePercent,
  isMaximumProtectionSample: false,
  certifiedParetoOptimal: certified,
  costGapRial: null,
  lossGapRial: null,
  result: {
    status: "optimal",
    legs: [],
    coveredShares: 50_000,
    coverage: 0.5,
    requiredBudgetRial: cost,
    outcomes: [outcome("current", loss, 1_000_000_000)],
    execution: {
      bookFillability: "fillable_from_book",
      positionLimit: "not_checked",
      settlementConditions: [],
    },
  },
  ...extra,
});

const analysis = (
  unhedgedLoss = 300_000_000,
): Pick<OptionHedgeAnalysis, "holding" | "underlyingPrice" | "unhedged"> => ({
  holding: { shares: 100_000, reading: "shares" },
  underlyingPrice: 10_000,
  unhedged: [outcome("current", unhedgedLoss, 1_000_000_000)],
});

describe("frontier chart data", () => {
  it("maps cost to toman and loss to percent of today's value, in cost order", () => {
    const data = frontierChartData(analysis(), {
      sampledFrontier: [
        point(10, 40_000_000, 100_000_000),
        point(20, 10_000_000, 200_000_000, false),
        point(0, 90_000_000, -5_000_000, true, { isMaximumProtectionSample: true }),
      ],
    });

    expect(data.points.map((item) => item.key)).toEqual(["p20", "p10", "max"]);
    expect(data.points[1]).toMatchObject({
      costRial: 40_000_000,
      costToman: 4_000_000,
      lossRial: 100_000_000,
      lossPercent: 10,
      minimumNetValueRial: 900_000_000,
      coverage: 0.5,
      certified: true,
    });
    expect(data.points[2].lossPercent).toBeCloseTo(-0.5);
    expect(data.points[2].minimumNetValueRial).toBe(1_005_000_000);
    expect(data.todayValueRial).toBe(1_000_000_000);
    expect(data.certifiedCount).toBe(2);
    expect(data.approximateCount).toBe(1);
  });

  it("starts the cost axis at zero and keeps zero on the loss axis", () => {
    const data = frontierChartData(analysis(), {
      sampledFrontier: [point(10, 40_000_000, 100_000_000), point(20, 10_000_000, 200_000_000)],
    });

    expect(data.xTicks[0]).toBe(0);
    expect(data.xMax).toBeGreaterThanOrEqual(4_000_000);
    expect(data.yMin).toBe(0);
    expect(data.yMax).toBeGreaterThanOrEqual(20);
    const below = frontierChartData(analysis(), {
      sampledFrontier: [point(0, 40_000_000, -30_000_000)],
    });
    expect(below.yMin).toBeLessThan(0);
    expect(below.yTicks).toContain(0);
  });

  it("pins the unhedged loss to the edge only when it is above the scale (OQ-426)", () => {
    const frontier = { sampledFrontier: [point(10, 40_000_000, 100_000_000)] };
    expect(frontierChartData(analysis(300_000_000), frontier)).toMatchObject({
      unhedged: { lossRial: 300_000_000, lossPercent: 30 },
      unhedgedAboveScale: true,
    });
    expect(frontierChartData(analysis(90_000_000), frontier).unhedgedAboveScale).toBe(false);
  });

  it("keeps the entry-price outcome and skips points with no current outcome", () => {
    const withEntry = point(10, 40_000_000, 100_000_000);
    withEntry.result.outcomes.push(outcome("entry", 150_000_000, 900_000_000));
    const noCurrent = point(20, 10_000_000, 1);
    noCurrent.result.outcomes = [];
    const data = frontierChartData(analysis(), { sampledFrontier: [withEntry, noCurrent] });

    expect(data.points).toHaveLength(1);
    expect(data.points[0].entry?.maxNetLossRial).toBe(150_000_000);
  });

  it("names points by sample", () => {
    expect(pointKey(point(5, 1, 1))).toBe("p5");
    expect(pointKey(point(0, 1, 1, true, { isMaximumProtectionSample: true }))).toBe("max");
  });
});

describe("chart scales and ticks", () => {
  it("chooses round ticks covering the range", () => {
    expect(niceTicks(0, 23)).toEqual([0, 10, 20, 30]);
    expect(niceTicks(0, 4_000_000)).toEqual([0, 1_000_000, 2_000_000, 3_000_000, 4_000_000]);
    expect(niceTicks(-3, 12)).toEqual([-5, 0, 5, 10, 15]);
    expect(niceTicks(0, 0)).toEqual([0, 0.25, 0.5, 0.75, 1]);
  });

  it("maps a domain linearly to pixels", () => {
    const scale = linearScale([0, 100], [50, 250]);
    expect(scale(0)).toBe(50);
    expect(scale(50)).toBe(150);
    expect(scale(100)).toBe(250);
  });

  it("formats ticks in Persian digits", () => {
    expect(formatTomanTick(0)).toBe("۰");
    expect(formatTomanTick(500_000)).toBe("۵۰۰ هزار");
    expect(formatTomanTick(1_500_000)).toBe("۱٫۵ میلیون");
    expect(formatTomanTick(2_000_000_000)).toBe("۲ میلیارد");
    expect(formatPercentTick(12.5)).toBe("۱۲٫۵٪");
    expect(formatPercentTick(-5)).toBe("−۵٪");
  });
});
