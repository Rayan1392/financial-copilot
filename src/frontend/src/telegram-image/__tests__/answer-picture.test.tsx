import { describe, expect, it } from "vitest";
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
      answerPictureContent({ kind: "fundPortfolio" } as unknown as AnswerPictureRequest),
    ).toThrow(expect.objectContaining({ code: "UnknownKind" }));
  });
});
