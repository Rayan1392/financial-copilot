import { describe, expect, it } from "vitest";
import {
  barGeometry,
  detailText,
  formatQuantity,
  monthDetail,
  pairDetail,
  panelLegend,
  parseProductionSalesTrend,
  productionSalesTiles,
  ratioLine,
  valueScale,
} from "../production-sales-trend";
import { bakablProductionSales as payload } from "./production-sales-trend-fixture";

const data = parseProductionSalesTrend(payload)!;

describe("parseProductionSalesTrend", () => {
  it("accepts the payload the API sends", () => {
    expect(data.companySymbol).toBe("بکابل");
    expect(data.unit).toBe("تن");
    expect(data.months).toHaveLength(19);
    expect(data.pairs).toHaveLength(12);
  });

  it.each([
    ["nothing", undefined],
    ["null", null],
    ["a list", []],
    ["another schema version", { ...payload, schemaVersion: 2 }],
    ["no unit", { ...payload, unit: " " }],
    ["no months", { ...payload, months: [] }],
    ["too many pairs", { ...payload, pairs: [...payload.pairs, payload.pairs[0]] }],
    [
      "a text quantity",
      { ...payload, months: [{ year: 1405, month: 1, production: "12", sales: 1 }] },
    ],
    ["a month 13", { ...payload, months: [{ year: 1405, month: 13, production: 1, sales: 1 }] }],
    ["no totals", { ...payload, cumulative: null }],
  ])("rejects %s, so the text answer is shown", (_name, value) => {
    expect(parseProductionSalesTrend(value)).toBeNull();
  });
});

describe("figures", () => {
  it("shows the four tiles of the owner's example", () => {
    expect(productionSalesTiles(data).map((tile) => [tile.label, tile.value, tile.basis])).toEqual([
      ["تولید مهر ۱۴۰۵", "۱٬۱۰۶", "نسبت به مهر ۱۴۰۴"],
      ["فروش مهر ۱۴۰۵", "۹۳۷", "نسبت به مهر ۱۴۰۴"],
      ["تولید فروردین تا مهر ۱۴۰۵", "۶٬۸۲۷", "نسبت به دورهٔ مشابه سال قبل"],
      ["فروش فروردین تا مهر ۱۴۰۵", "۶٬۷۹۸", "نسبت به دورهٔ مشابه سال قبل"],
    ]);
  });

  it("drops the period tiles that would repeat the latest month", () => {
    const from = { year: 1405, month: 7 };
    const single = { ...data, cumulative: { ...data.cumulative, from, to: from } };
    expect(productionSalesTiles(single).map((tile) => tile.id)).toEqual([
      "latest-production",
      "latest-sales",
    ]);
  });

  it("names the whole previous year and the reported part of this one", () => {
    expect(panelLegend(data, "production")).toEqual([
      { key: "previous", label: "۱۴۰۴ (کل سال)", total: "۱۶٬۰۳۶" },
      { key: "current", label: "۱۴۰۵ تا مهر", total: "۶٬۸۲۷" },
    ]);
    const partial = {
      ...data,
      pairs: data.pairs.map((pair, index) =>
        index ? pair : { ...pair, previous: { ...pair.previous, sales: null } },
      ),
    };
    expect(panelLegend(partial, "sales")[0].label).toBe("۱۴۰۴");
    expect(panelLegend({ ...data, lastMonths: 6 }, "sales").map((entry) => entry.label)).toEqual([
      "ماه‌های مشابه سال قبل",
      "۶ ماه اخیر",
    ]);
  });

  it("states the ratio only when the server could compute it", () => {
    expect(ratioLine(data)).toEqual({
      main: "نسبت فروش به تولید، فروردین تا مهر ۱۴۰۵: ۹۹٫۶٪",
      note: "(دورهٔ مشابه سال قبل: ۸۶٫۲٪)",
    });
    expect(
      ratioLine({
        ...data,
        cumulative: { ...data.cumulative, currentSalesToProductionPercent: null },
      }),
    ).toBeNull();
  });

  it("never reads a missing value as zero", () => {
    expect(formatQuantity(null)).toBe("—");
    expect(formatQuantity(0)).toBe("۰");
    expect(formatQuantity(184_279_315.75)).toBe("۱۸۴٬۲۷۹٬۳۱۶");
    expect(formatQuantity(-12.345)).toBe("\u200E−۱۲٫۳۵");
    expect(barGeometry(null, valueScale([1, null]))).toBeNull();
    const aban = pairDetail(data.pairs[7]);
    expect(aban.rows.map((row) => row.value)).toEqual([
      "گزارش نشده",
      "۱٬۵۶۷",
      "گزارش نشده",
      "۱٬۴۵۷",
    ]);
    expect(
      detailText(monthDetail({ year: 1405, month: 1, production: null, sales: 5 }), "تن"),
    ).toBe("فروردین ۱۴۰۵: تولید بدون مقدار، فروش ۵ (تن)");
  });
});

describe("valueScale", () => {
  it.each([
    [
      [416, 1586],
      [0, 800, 1600],
    ],
    [[0, null], [0]],
    [[0.4], [0, 0.2, 0.4]],
    [
      [-250, 1000],
      [-800, 0, 800, 1600],
    ],
    [[-5], [-5, -2.5, 0]],
  ])("%j", (values, ticks) => {
    expect(valueScale(values).ticks).toEqual(ticks);
  });

  it("puts every bar inside the plot, negative ones below zero", () => {
    const values = [-250, 1000, 3, 0];
    const scale = valueScale(values);
    for (const value of values) {
      const bar = barGeometry(value, scale)!;
      expect(bar.bottom).toBeGreaterThanOrEqual(0);
      expect(bar.bottom + bar.height).toBeLessThanOrEqual(100.0001);
    }
    const zero = barGeometry(0, scale)!;
    expect(barGeometry(-250, scale)!.bottom + barGeometry(-250, scale)!.height).toBeCloseTo(
      zero.bottom,
    );
  });
});
