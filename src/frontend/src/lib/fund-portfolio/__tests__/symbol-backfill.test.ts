import { describe, expect, it } from "vitest";
import type { FundSymbolBackfillReport } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  CHOICE_REJECTION_LABELS,
  backfillCsv,
  choicesPayload,
  csvField,
  markNoListedSymbol,
  ruleCountRows,
  type ManualChoice,
} from "../symbol-backfill";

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

describe("manual choices", () => {
  const foolad = {
    tradingInstrumentId: "f-1",
    symbol: "فولاد",
    name: "فولاد مبارکه",
    isin: "IRO1FOLD0001",
  };

  it("builds the request: a symbol or «نماد بورسی ندارد», in name order", () => {
    const choices = new Map<string, ManualChoice>([
      ["فولاد مبارکه", { kind: "instrument", instrument: foolad }],
      ["اختیار خ فولاد", { kind: "none" }],
    ]);
    expect(choicesPayload(choices)).toEqual([
      { name: "اختیار خ فولاد", tradingInstrumentId: null, noListedSymbol: true },
      { name: "فولاد مبارکه", tradingInstrumentId: "f-1", noListedSymbol: false },
    ]);
  });

  it("marks the selected names «نماد بورسی ندارد», replacing a picked symbol", () => {
    const choices = new Map<string, ManualChoice>([
      ["الف", { kind: "instrument", instrument: foolad }],
    ]);
    const next = markNoListedSymbol(choices, ["الف", "ب"]);
    expect([...next.entries()]).toEqual([
      ["الف", { kind: "none" }],
      ["ب", { kind: "none" }],
    ]);
    expect(choices.get("الف")?.kind).toBe("instrument");
  });

  it("labels every refusal code", () => {
    for (const code of [
      "invalid-choice",
      "duplicate-name",
      "unknown-instrument",
      "already-mapped",
      "rights-to-share",
    ])
      expect(CHOICE_REJECTION_LABELS[code]).toBeTruthy();
  });
});
