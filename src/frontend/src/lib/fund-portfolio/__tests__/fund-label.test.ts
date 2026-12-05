import { describe, expect, it } from "vitest";
import {
  compareFundsBySymbol,
  fundOptionLabel,
  fundShortName,
} from "@/lib/fund-portfolio/fund-label";
import { filterFunds } from "@/lib/fund-portfolio/funds-table";

const listed = { symbol: "اهرم", officialName: "اهرمی کاریزما", nameInReports: "صندوق اهرمی" };
const unlisted = {
  symbol: null,
  officialName: null,
  nameInReports: "پیشرو مفید",
  codalSymbol: "پیشرو سهام",
};

describe("fund-label (change unlisted-funds)", () => {
  it("names an unlisted fund by its name with «بدون نماد» and its Codal symbol", () => {
    expect(fundOptionLabel(listed)).toBe("اهرم · اهرمی کاریزما");
    expect(fundOptionLabel(unlisted)).toBe("پیشرو مفید · بدون نماد · کدال: پیشرو سهام");
    expect(fundOptionLabel({ ...unlisted, codalSymbol: null })).toBe("پیشرو مفید · بدون نماد");
    expect(fundShortName(unlisted)).toBe("پیشرو مفید");
  });

  it("puts unlisted funds after the funds with a symbol", () => {
    const sorted = [unlisted, listed].sort(compareFundsBySymbol);
    expect(sorted[0]).toBe(listed);
  });

  it("finds an unlisted fund by its Codal symbol in the funds table search", () => {
    const item = {
      fund: { ...unlisted, fundId: "f", tradingInstrumentId: null, aliases: [] },
      monthsOnFile: 1,
      lastPeriodEnd: null,
      lastPeriodEndJalali: null,
      unresolvedLinesInLastReport: 0,
    };
    expect(filterFunds([item], "پیشرو سهام")).toHaveLength(1);
  });
});
