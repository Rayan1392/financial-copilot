import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { OptionHedgeCard } from "../option-hedge-card";
import {
  OPTION_HEDGE_ROW_STATUS,
  hedgeRowStatusText,
  type OptionHedgeAnalysis,
} from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT_ALL_TEXT,
  fairLineText,
  type OptionHedgePlanView,
} from "@/lib/chat/option-hedge-insight";
import { HEDGE_GUIDE_PARTS } from "@/lib/hedge-guide/content";
import effectiveEntry from "./fixtures/option-hedge-v2-effective-entry.json";

// Change «hedge-cost-and-wording»: protection verdict + cost line (D1), fair price (D2), locked price (D3), wording (D4).
// The fixture is a saved answer from before the change; each test adds the new fields to its shown plan.

const saved = effectiveEntry as unknown as OptionHedgeAnalysis;

function withMainPlan(patch: Partial<OptionHedgePlanView>, verdict?: string): OptionHedgeAnalysis {
  const data = structuredClone(saved);
  const insight = data.insight!;
  const shown = insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry)!;
  shown.mainPlan = { ...shown.mainPlan!, ...patch, ...(verdict ? { verdict } : {}) };
  if (verdict) shown.verdict = verdict;
  return data;
}

describe("hedge answer: protection apart from cost", () => {
  it("names the protection verdict and a high cost on separate lines, with the fair price", () => {
    render(
      <OptionHedgeCard
        data={withMainPlan({
          costLevel: "high",
          annualCostRatio: 0.7,
          fairPremiumRatio: 1.03,
          historicalVolatility: 0.6,
        })}
      />,
    );

    const verdict = screen.getByTestId("hedge-verdict");
    expect(verdict.textContent).toContain("قدرت پوشش: مؤثر، تا سررسید");
    const cost = screen.getByTestId("hedge-cost-level");
    expect(cost.dataset.costLevel).toBe("high");
    expect(cost.textContent).toContain("هزینهٔ پوشش: بالا (معادل سالانه ۷۰٪، آستانه ۳۰٪).");
    expect(screen.getByTestId("hedge-fair-price").textContent).toBe(
      "قیمت این اختیارها نزدیک ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.",
    );
  });

  it("keeps a saved answer's combined verdict and shows no cost line", () => {
    render(<OptionHedgeCard data={saved} />);

    expect(screen.getByTestId("hedge-verdict").textContent).toContain("پوشش مؤثر هست، تا سررسید");
    expect(screen.queryByTestId("hedge-cost-level")).toBeNull();
    expect(screen.queryByTestId("hedge-fair-price")).toBeNull();
  });

  it("says the price is locked instead of the breakeven drop when the exercise floor reaches today's price", () => {
    render(
      <OptionHedgeCard
        data={withMainPlan({
          costLevel: "high",
          priceLocked: true,
          upsideBreakevenRial: 10_600,
          upsideBreakevenRise: 0.06,
        })}
      />,
    );

    const locked = screen.getByTestId("hedge-price-locked").textContent ?? "";
    expect(locked).toContain("کف این ترکیب نزدیک یا بالای قیمت امروز است");
    expect(locked).toContain("+۶٪");
    expect(locked).toContain("عملاً قیمت را تا");
    expect(screen.queryByTestId("hedge-breakeven")).toBeNull();
  });

  it("states the breakeven drop as a smaller loss, and the upward breakeven apart, for an unlocked hedge", () => {
    render(
      <OptionHedgeCard
        data={withMainPlan({
          costLevel: "reasonable",
          priceLocked: false,
          upsideBreakevenRial: 10_547,
          upsideBreakevenRise: 0.0547,
        })}
      />,
    );

    expect(screen.getByTestId("hedge-breakeven").textContent).toContain(
      "زیان شما با پوشش کمتر از حالت بدون پوشش است.",
    );
    expect(screen.getByTestId("hedge-upside-breakeven").textContent).toContain("+۵٫۵٪");
  });

  it("reads the fair price as above or below beyond five percent", () => {
    const plan = { fairPremiumRatio: 1.25, historicalVolatility: 0.6 } as OptionHedgePlanView;
    expect(fairLineText(plan)).toBe(
      "قیمت این اختیارها حدود ۲۵٪ بالاتر از ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.",
    );
    expect(fairLineText({ ...plan, fairPremiumRatio: 0.8 })).toBe(
      "قیمت این اختیارها حدود ۲۰٪ پایین‌تر از ارزش نظری با نوسان ۹۰روزهٔ ۶۰٪ است.",
    );
    expect(fairLineText({ ...plan, fairPremiumRatio: null })).toBeNull();
  });

  it("labels a buyable row with the contracts on offer", () => {
    expect(hedgeRowStatusText({ status: "executable", askDepth: 1 })).toBe("قابل خرید (۱ قرارداد)");
    expect(hedgeRowStatusText({ status: "executable", askDepth: 1234 })).toBe(
      "قابل خرید (۱٬۲۳۴ قرارداد)",
    );
    expect(hedgeRowStatusText({ status: "no_ask", askDepth: 0 })).toBe(
      OPTION_HEDGE_ROW_STATUS.no_ask,
    );
  });

  it("never says the hedge «سود می‌دهد», an annual cost without «معادل», or «قابل اجرا»", () => {
    const texts = [
      ...HEDGE_INSIGHT_ALL_TEXT,
      ...Object.values(OPTION_HEDGE_ROW_STATUS),
      ...HEDGE_GUIDE_PARTS.map((part) => part.label + " " + part.text),
    ];
    for (const text of texts) {
      expect(text).not.toContain("سود می‌دهد");
      expect(text).not.toContain("قابل اجرا");
      expect(text.replace(/معادل سالانه/g, "")).not.toMatch(/هزینهٔ سالانه/);
    }
  });
});
