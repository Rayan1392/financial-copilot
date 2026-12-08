import { describe, expect, it } from "vitest";
import {
  HEDGE_FORM,
  HEDGE_FORM_ALL_TEXT,
  estimateShares,
  formatShareCount,
  hedgeQuestion,
  hedgeUnderlyings,
  matchHedgeUnderlyings,
  parseFormNumber,
  readHolding,
  roundDownSignificant,
} from "@/lib/chat/hedge-form";
import type { OptionUnderlyingsRow } from "@/lib/chat/option-underlyings";

const row = (
  symbol: string,
  activePuts = 3,
  lastPrice: number | null = 2_480,
): OptionUnderlyingsRow => ({
  symbol,
  underlyingClass: "Share",
  activeCalls: 4,
  activePuts,
  nearestExpiry: "2026-12-24",
  farthestExpiry: "2027-03-17",
  putOpenInterest: 100,
  putsWithAsk: 1,
  lastPrice,
  priceDate: lastPrice ? "2026-12-07" : null,
});

// Change 188 hedge-input-form.
describe("the hedge form rules", () => {
  it("reads Persian, Arabic and Latin digits, separators and scale words", () => {
    expect(parseFormNumber("۲۰۰٬۰۰۰")).toBe(200_000);
    expect(parseFormNumber("٢٠٠,٠٠٠")).toBe(200_000);
    expect(parseFormNumber("200 000")).toBe(200_000);
    expect(parseFormNumber("۵۰۰ میلیون")).toBe(500_000_000);
    expect(parseFormNumber("۲٫۵ میلیارد")).toBe(2_500_000_000);
    expect(parseFormNumber("۲۰۰ هزار")).toBe(200_000);
    expect(parseFormNumber("")).toBeNull();
    expect(parseFormNumber("abc")).toBeNull();
    expect(parseFormNumber("-5")).toBeNull();
    expect(parseFormNumber("0")).toBeNull();
  });

  it("rounds down to three significant figures (OQ-435)", () => {
    expect(roundDownSignificant(199_203)).toBe(199_000);
    expect(roundDownSignificant(8_765)).toBe(8_760);
    expect(roundDownSignificant(452)).toBe(452);
    expect(roundDownSignificant(1_259_999)).toBe(1_250_000);
    expect(roundDownSignificant(0.9)).toBe(0);
  });

  it("turns an amount into shares at the last price after a 0.4% buy fee, never buying more than the money allows", () => {
    // 500,000,000 rial / (2,480 × 1.004) = 200,806.4 → 200,000
    expect(estimateShares(500_000_000, "rial", 2_480)).toBe(200_000);
    expect(estimateShares(50_000_000, "toman", 2_480)).toBe(200_000);
    const shares = estimateShares(123_456_789, "rial", 3_170)!;
    expect(shares * 3_170 * 1.004).toBeLessThanOrEqual(123_456_789);
    expect(estimateShares(1_000, "rial", 2_480)).toBe(0);
    expect(estimateShares(1_000, "rial", null)).toBeNull();
    expect(estimateShares(1_000, "rial", 0)).toBeNull();
  });

  it("builds the question the chat reads", () => {
    expect(formatShareCount(199_000)).toBe("۱۹۹٬۰۰۰");
    expect(hedgeQuestion(199_000, " وبملت ")).toBe("پوشش ریسک ۱۹۹٬۰۰۰ سهم وبملت با اختیار فروش");
  });

  it("says why there is no share count to send", () => {
    expect(readHolding("shares", "", "toman", 2_480)).toEqual({ kind: "empty" });
    expect(readHolding("shares", "۲۰۰ هزار", "toman", null)).toEqual({
      kind: "ok",
      shares: 200_000,
      estimated: false,
    });
    expect(readHolding("shares", "x", "toman", 2_480)).toEqual({
      kind: "invalid",
      message: HEDGE_FORM.invalidNumber,
    });
    expect(readHolding("shares", "۰٫۵", "toman", 2_480)).toEqual({
      kind: "invalid",
      message: HEDGE_FORM.invalidNumber,
    });
    expect(readHolding("amount", "۱۰۰", "toman", 2_480)).toEqual({
      kind: "invalid",
      message: HEDGE_FORM.belowOneShare,
    });
    expect(readHolding("amount", "۱۰۰ میلیون", "toman", null)).toEqual({
      kind: "invalid",
      message: HEDGE_FORM.noPrice,
    });
    expect(readHolding("amount", "۵۰ میلیون", "toman", 2_480)).toEqual({
      kind: "ok",
      shares: 200_000,
      estimated: true,
    });
    expect(readHolding("shares", "۲۰۰ میلیارد", "toman", 2_480)).toEqual({
      kind: "invalid",
      message: HEDGE_FORM.tooLarge,
    });
  });

  it("offers only underlyings with puts, symbol matches first, then the symbol search's matches", () => {
    const rows = hedgeUnderlyings({
      side: "Any",
      rows: [row("اخابر"), row("شستا", 0), row("وبملت"), row("خبهمن")],
      totalUnderlyings: 4,
    });
    expect(rows.map((item) => item.symbol)).toEqual(["اخابر", "وبملت", "خبهمن"]);
    expect(hedgeUnderlyings(["اخابر"])).toEqual([]);

    expect(matchHedgeUnderlyings(rows, "خ").map((item) => item.symbol)).toEqual(["خبهمن", "اخابر"]);
    expect(matchHedgeUnderlyings(rows, "ملت").map((item) => item.symbol)).toEqual(["وبملت"]);
    expect(
      matchHedgeUnderlyings(rows, "بانک ملت", ["وبملت", "شستا"]).map((item) => item.symbol),
    ).toEqual(["وبملت"]);
    expect(matchHedgeUnderlyings(rows, "").map((item) => item.symbol)).toEqual([
      "اخابر",
      "وبملت",
      "خبهمن",
    ]);
  });

  it("uses no ranking or advice words (OQ-193)", () => {
    for (const text of HEDGE_FORM_ALL_TEXT)
      for (const word of ["بهترین", "مناسب", "پیشنهاد", "فرصت", "تضمین"])
        expect(text).not.toContain(word);
  });
});
