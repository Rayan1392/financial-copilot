import { describe, expect, it } from "vitest";
import { safeInternalPath } from "@/lib/safe-redirect";
import {
  isOptionsGuideAnchor,
  OPTIONS_GUIDE_ANCHORS,
  OPTIONS_GUIDE_CARD_ANCHOR,
  optionsGuideHref,
  optionsGuideReturnPath,
  parseOptionsGuideSearch,
} from "./navigation";

describe("options guide navigation", () => {
  // Pinned: cards, Telegram lines (the backend's OptionGuideLine pins the same list) and bookmarks link to these ids.
  it("keeps the section anchors and their order", () => {
    expect(OPTIONS_GUIDE_ANCHORS).toEqual([
      "what-is-an-option",
      "call-and-put",
      "contract-terms",
      "exercise-and-settlement",
      "moneyness",
      "intrinsic-and-time-value",
      "break-even-and-payoff",
      "fees-and-open-interest",
      "order-book",
      "buying-through-options",
      "covered-call",
      "protective-put",
      "leverage",
      "contract-selection",
      "historical-volatility",
      "implied-volatility",
      "black-scholes",
      "greeks",
      "scenarios",
      "volatility-structure",
      "screening",
      "contract-adjustments",
      "writer-risks",
    ]);
  });

  it("maps every option card to its section", () => {
    expect(OPTIONS_GUIDE_CARD_ANCHOR).toEqual({
      comparison: "buying-through-options",
      contractAnalysis: "black-scholes",
      volatility: "implied-volatility",
      scenario: "scenarios",
      screen: "screening",
      hedge: "protective-put",
      selection: "contract-selection",
    });
  });

  it("accepts only known anchors", () => {
    expect(isOptionsGuideAnchor("greeks")).toBe(true);
    expect(isOptionsGuideAnchor("glossary")).toBe(true);
    expect(isOptionsGuideAnchor("faq")).toBe(true);
    expect(isOptionsGuideAnchor("Greeks")).toBe(false);
    expect(isOptionsGuideAnchor("javascript:alert(1)")).toBe(false);
    expect(isOptionsGuideAnchor(undefined)).toBe(false);
  });

  it("validates the workspace parameter", () => {
    expect(parseOptionsGuideSearch({ source: "mobile" })).toEqual({ source: "mobile" });
    expect(parseOptionsGuideSearch({ source: "desktop" })).toEqual({ source: "desktop" });
    expect(parseOptionsGuideSearch({ source: "https://other.invalid/" })).toEqual({
      source: undefined,
    });
    expect(parseOptionsGuideSearch({ source: ["mobile"] })).toEqual({ source: undefined });
  });

  it("builds internal addresses that survive sign-in", () => {
    const href = optionsGuideHref("mobile", "greeks");
    expect(href).toBe("/options-guide?source=mobile#greeks");
    expect(safeInternalPath(href)).toBe(href);
    expect(optionsGuideHref("desktop")).toBe("/options-guide?source=desktop");
  });

  it("returns to the workspace when there is no earlier page", () => {
    expect(optionsGuideReturnPath("mobile")).toBe("/m");
    expect(optionsGuideReturnPath("desktop")).toBe("/chat");
    expect(optionsGuideReturnPath(undefined)).toBe("/chat");
  });
});
