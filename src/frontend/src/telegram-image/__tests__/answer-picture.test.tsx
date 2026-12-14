import { describe, expect, it } from "vitest";
import categoryListRequest from "./fund-category-list-request.json";
import { answerPictureContent, type AnswerPictureRequest } from "../answer-picture";
import { gaugePictureWidth, type ValuationGaugeCardsResult } from "@/lib/chat/valuation-gauges";
import {
  gaugeResult,
  ratioCard,
  equilibriumCard,
} from "@/components/app/__tests__/valuation-gauge-fixtures";

describe("answer picture for Telegram (Feature 191 change «valuation-gauge-images»)", () => {
  it("draws the gauge cards at the web share width", () => {
    const all = gaugeResult([ratioCard("Pe"), ratioCard("Ps"), equilibriumCard()]);
    const one = gaugeResult([ratioCard("Pe")]);

    expect(answerPictureContent({ kind: "valuationGauges", data: all }).width).toBe(800);
    expect(answerPictureContent({ kind: "valuationGauges", data: one }).width).toBe(480);
    expect(gaugePictureWidth(all)).toBe(800);
    expect(gaugePictureWidth(one)).toBe(480);
  });

  it("rejects an answer without cards", () => {
    const empty = { ...gaugeResult([ratioCard("Pe")]), cards: [] } as ValuationGaugeCardsResult;

    expect(() => answerPictureContent({ kind: "valuationGauges", data: empty })).toThrow(
      expect.objectContaining({ code: "NotRenderable" }),
    );
  });

  it("rejects an unknown kind", () => {
    expect(() =>
      answerPictureContent({ kind: "optionAnalytics" } as unknown as AnswerPictureRequest),
    ).toThrow(expect.objectContaining({ code: "UnknownKind" }));
  });

  it("draws a card from the JSON the API sends, at the card picture width", () => {
    // Written by the C# FundCategories187Tests.SampleCard() through the API's request builder.
    const picture = answerPictureContent(categoryListRequest as AnswerPictureRequest);

    expect(picture.width).toBe(560);
  });

  it.each([
    "fundPortfolio",
    "fundHolders",
    "majorShareholders",
    "shareholderHoldings",
    "greenValueBuyers",
    "greenValuationRanking",
    "fundCategoryList",
    "technicalOverview",
  ])("rejects a %s card the web parser does not accept", (kind) => {
    expect(() =>
      answerPictureContent({ kind, card: { unexpected: true } } as AnswerPictureRequest),
    ).toThrow(expect.objectContaining({ code: "NotRenderable" }));
  });

  it("draws the technical overview card at the card picture width (Feature 199 D3)", () => {
    const gauge = {
      value: 0.2,
      label: "Positive",
      showNeedle: true,
      present: 10,
      applicable: 11,
      negative: 2,
      neutral: 3,
      positive: 5,
    };
    const card = {
      symbol: "فولاد",
      name: "فولاد مبارکه اصفهان",
      tradingDate: "2026-12-14",
      timeframes: [
        {
          timeframe: "Daily",
          tradingDate: "2026-12-14",
          summary: gauge,
          oscillators: gauge,
          movingAverages: gauge,
          indicators: [],
        },
      ],
      disclaimer: "توصیه نیست.",
    };

    const picture = answerPictureContent({ kind: "technicalOverview", card });

    expect(picture.width).toBe(560);
  });
});
