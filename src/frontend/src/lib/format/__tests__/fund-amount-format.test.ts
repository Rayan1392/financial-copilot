import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { formatFundAmount, fundWeightText } from "../fund-portfolio";

// Change 179 portfolio-accuracy (BUG-107): the cases the server's FundAmountFormat is tested against too.
const fixture = JSON.parse(
  readFileSync(
    resolve(__dirname, "../../../../../../tests/fixtures/fund-amount-format.json"),
    "utf8",
  ),
) as {
  amounts: { rial: number; value: string; unit: string }[];
  weights: { fraction: number; text: string }[];
};

describe("fund amount wording (shared fixture)", () => {
  it.each(fixture.amounts)("rial $rial → $value $unit", ({ rial, value, unit }) => {
    expect(formatFundAmount(rial)).toEqual({ value, unit });
  });

  it.each(fixture.weights)("weight $fraction → $text", ({ fraction, text }) => {
    expect(fundWeightText(fraction)).toBe(text);
  });

  it("never shows a non-zero amount as zero", () => {
    for (const rial of [1, 9, 10, 9_999, 10_000, 9_999_999, 10_000_000, 1e9, 9_999_999_999])
      expect(formatFundAmount(rial).value).not.toBe("۰");
  });
});
