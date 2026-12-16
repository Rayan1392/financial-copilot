import { describe, expect, it } from "vitest";
import { symbolAnalysisPrompts, symbolQuestionPrefill } from "@/lib/chat/symbol-prompts";
import { symbolScopeOf } from "@/lib/chat/symbol-answer-scope";

describe("symbol prompts (D-Q1: one shared module)", () => {
  it("builds the four analysis prompts for a symbol", () => {
    expect(symbolAnalysisPrompts(" شپنا ").map((prompt) => prompt.text)).toEqual([
      "روند فروش ماهانه شپنا را نشان بده",
      "گزارش فصلی شپنا",
      "ترازنامه شپنا",
      "شپنا را با صنعت خودش مقایسه کن",
    ]);
  });

  it("adds the valuation-gauge shortcut only when the API makes it available", () => {
    expect(symbolAnalysisPrompts("شاراک").map((prompt) => prompt.id)).not.toContain(
      "valuation-gauges",
    );
    expect(symbolAnalysisPrompts(" شاراک ", { valuationGauges: true }).at(-1)).toEqual({
      id: "valuation-gauges",
      text: "گیج‌های ارزش‌گذاری شاراک",
    });
  });

  it("adds «تحلیل تکنیکال X» after the valuation gauges only when the API offers it", () => {
    expect(symbolAnalysisPrompts("شاراک").map((prompt) => prompt.id)).not.toContain(
      "technical-overview",
    );
    const ids = symbolAnalysisPrompts(" شاراک ", {
      valuationGauges: true,
      technicalOverview: true,
    }).map((prompt) => prompt.id);
    expect(ids.indexOf("technical-overview")).toBe(ids.indexOf("valuation-gauges") + 1);
    expect(
      symbolAnalysisPrompts("شاراک", { technicalOverview: true }).find(
        (prompt) => prompt.id === "technical-overview",
      )?.text,
    ).toBe("تحلیل تکنیکال شاراک");
  });

  it("adds the major shareholders shortcut only when the API makes it available", () => {
    expect(symbolAnalysisPrompts("فولاد").map((prompt) => prompt.id)).not.toContain(
      "major-shareholders",
    );
    expect(symbolAnalysisPrompts(" فولاد ", { majorShareholders: true }).at(-1)).toEqual({
      id: "major-shareholders",
      text: "سهامداران عمده فولاد",
    });
  });

  it("prefills the composer with the symbol and a trailing space", () => {
    expect(symbolQuestionPrefill("شپنا")).toBe("شپنا ");
  });
  // BUG-145 (AC-6, AC-7): the menu fits the symbol.
  const scopeResponse = {
    funds: [
      { symbol: "اطلس", isEtf: true },
      { symbol: "صندوق‌ب", isEtf: false },
    ],
    industryComparable: ["شگل"],
  };

  it("offers a fund only its portfolio, listed option items and shareholders when traded", () => {
    const prompts = symbolAnalysisPrompts("اطلس", {
      scope: symbolScopeOf(scopeResponse, "اطلس"),
      fundPortfolio: true,
      majorShareholders: true,
      valuationGauges: true,
      productionSales: true,
      optionCalls: false,
    });
    expect(prompts.map((prompt) => prompt.text)).toEqual(["پرتفوی اطلس", "سهامداران عمده اطلس"]);
  });

  it("hides shareholders for a fund that is not traded and keeps listed options for a fund", () => {
    const prompts = symbolAnalysisPrompts("صندوق‌ب", {
      scope: symbolScopeOf(scopeResponse, "صندوق‌ب"),
      fundPortfolio: true,
      majorShareholders: true,
      optionCalls: true,
      optionPuts: true,
      optionHedge: true,
    });
    expect(prompts.map((prompt) => prompt.id)).toEqual([
      "fund-portfolio",
      "option-calls",
      "option-puts",
      "option-hedge",
    ]);
  });

  it("offers the industry comparison only to a share with a peer comparison", () => {
    const ids = (symbol: string) =>
      symbolAnalysisPrompts(symbol, { scope: symbolScopeOf(scopeResponse, symbol) }).map(
        (prompt) => prompt.id,
      );
    expect(ids("شگل")).toContain("industry-comparison");
    expect(ids("منجیل")).not.toContain("industry-comparison");
    expect(ids("منجیل")).toEqual(["monthly-sales", "quarterly-report", "balance-sheet"]);
  });

  it("keeps today's items while the scope is loading or failed", () => {
    expect(symbolScopeOf(undefined, "اطلس")).toBeUndefined();
    expect(
      symbolAnalysisPrompts("اطلس", { scope: undefined }).map((prompt) => prompt.id),
    ).toContain("industry-comparison");
  });

  it("matches the symbol across Arabic and Persian yeh and kaf", () => {
    expect(
      symbolScopeOf(
        { funds: [{ symbol: "كاريزما", isEtf: true }], industryComparable: [] },
        "کاریزما",
      ),
    ).toEqual({
      kind: "fund",
      isEtf: true,
    });
  });
});
