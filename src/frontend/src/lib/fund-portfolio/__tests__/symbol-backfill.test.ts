import { describe, expect, it } from "vitest";
import type { FundSymbolBackfillReport } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { backfillCsv, csvField, ruleCountRows } from "../symbol-backfill";

// Change 179 «unresolved-backfill».

const report: FundSymbolBackfillReport = {
  applied: false,
  ranAtUtc: "2026-12-05T08:00:00Z",
  ruleCounts: { "needs-review": 1, "fund-unit": 1, rights: 2 },
  skippedNoListedSymbol: 0,
  statusFixedRows: 0,
  matched: [
    {
      name: "صندوق اهرمی موج-واحدهای عادی",
      rule: "fund-unit",
      symbol: "موج",
      tradingInstrumentId: "x",
      lines: 3,
      snapshotRows: 6,
    },
  ],
  needsReview: [
    {
      name: 'سرمایه گذاری البرز, "الف"',
      reason: "several-candidates",
      candidates: ["والبر", "البرز"],
      lines: 1,
      candidateDetails: [
        "والبر · سرمايه گذاري البرز · IRO1ALBZ0001",
        "البرز · سرمايه گذاري البرز · IRO1ALBR0001",
      ],
    },
  ],
};

describe("backfillCsv", () => {
  it("starts with a BOM and the Persian header, then matched and review rows", () => {
    const lines = backfillCsv(report).split("\r\n");
    expect(lines[0]).toBe("﻿نام,قاعده,نماد,تعداد ردیف,نامزدها,دلیل,جزئیات نامزدها");
    expect(lines[1]).toBe("صندوق اهرمی موج-واحدهای عادی,واحد صندوق,موج,3,,,");
    expect(lines[2]).toBe(
      '"سرمایه گذاری البرز, ""الف""",نیاز به بررسی,,1,والبر، البرز,بیش از یک نامزد,' +
        "والبر · سرمايه گذاري البرز · IRO1ALBZ0001 | البرز · سرمايه گذاري البرز · IRO1ALBR0001",
    );
    expect(lines[3]).toBe("");
  });
});

describe("csvField", () => {
  it("neutralises formulas", () => {
    expect(csvField("=SUM(A1)")).toBe("'=SUM(A1)");
    expect(csvField(12)).toBe("12");
  });
});

describe("ruleCountRows", () => {
  it("orders the rules and puts needs-review last", () => {
    expect(ruleCountRows(report).map((row) => row.rule)).toEqual([
      "fund-unit",
      "rights",
      "needs-review",
    ]);
    expect(ruleCountRows(report)[0].label).toBe("واحد صندوق");
  });
});
