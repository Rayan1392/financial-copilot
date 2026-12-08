import { describe, expect, it } from "vitest";
import { HEDGE_FORM } from "@/lib/chat/hedge-form";
import { HEDGE_INSIGHT } from "@/lib/chat/option-hedge-insight";
import {
  HEDGE_GUIDE_ALL_TEXT,
  HEDGE_GUIDE_ANCHORS,
  HEDGE_GUIDE_ASK,
  HEDGE_GUIDE_FAQ,
  HEDGE_GUIDE_PARTS,
  HEDGE_GUIDE_PATH,
  asSeen,
} from "./content";

// Feature 188 change hedge-guide: AC-1 anchors, AC-2 labels from the wording modules and neutral wording.

describe("hedge guide content", () => {
  it("has the four stable anchors in page order and its own path", () => {
    expect(HEDGE_GUIDE_ANCHORS).toEqual(["what", "ask", "answer", "faq"]);
    expect(HEDGE_GUIDE_PATH).toBe("/hedge-guide");
  });

  it("names the answer's parts with the labels the answer shows", () => {
    const labels = HEDGE_GUIDE_PARTS.map((part) => part.label);
    for (const label of [
      HEDGE_INSIGHT.floor,
      HEDGE_INSIGHT.costIfUnchanged,
      HEDGE_INSIGHT.cash,
      HEDGE_INSIGHT.coverage,
      HEDGE_INSIGHT.dropsTitle,
      HEDGE_INSIGHT.payoffTitle,
      HEDGE_INSIGHT.expiriesTitle,
      HEDGE_INSIGHT.optionsTitle,
      HEDGE_INSIGHT.detailsTitle,
      asSeen(HEDGE_INSIGHT.entryTitle),
    ]) {
      expect(labels).toContain(label);
    }
    expect(HEDGE_GUIDE_PARTS.every((part) => part.text.length > 20)).toBe(true);
  });

  it("names the form's fields with the labels the form shows", () => {
    const steps = HEDGE_GUIDE_ASK.formSteps.join(" ");
    for (const label of [
      HEDGE_FORM.symbolLabel,
      HEDGE_FORM.holdingLabel,
      HEDGE_FORM.sharesMode,
      HEDGE_FORM.amountMode,
      HEDGE_FORM.send,
    ]) {
      expect(steps).toContain(`«${label}»`);
    }
  });

  it("shows no raw placeholder and no banned word", () => {
    expect(HEDGE_GUIDE_ALL_TEXT.length).toBeGreaterThan(30);
    for (const text of HEDGE_GUIDE_ALL_TEXT) {
      expect(text).not.toMatch(/\{\d\}/);
      expect(text).not.toMatch(/بهترین|مناسب|پیشنهاد|فرصت|تضمین/);
    }
    expect(HEDGE_GUIDE_FAQ).toHaveLength(5);
  });
});
