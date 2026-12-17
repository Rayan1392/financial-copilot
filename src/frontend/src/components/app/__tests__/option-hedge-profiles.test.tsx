import { describe, expect, it } from "vitest";
import { render, screen } from "@testing-library/react";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import {
  HEDGE_INSIGHT_ALL_TEXT,
  fairLineText,
  type OptionHedgePlanView,
} from "@/lib/chat/option-hedge-insight";
import effectiveEntry from "./fixtures/option-hedge-v2-effective-entry.json";

// Change «hedge-profiles-and-explainability»: profiles (OQ-618), «بسیار بالا» (OQ-619), longer expiry (OQ-620), the
// exercise-floor sentence and the implied volatility. The fixture is a saved answer; each test adds the new fields.

const saved = effectiveEntry as unknown as OptionHedgeAnalysis;

function build(
  patch: (main: OptionHedgePlanView, data: OptionHedgeAnalysis) => void,
): OptionHedgeAnalysis {
  const data = structuredClone(saved);
  const insight = data.insight!;
  const shown = insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry)!;
  patch(shown.mainPlan!, data);
  return data;
}

function shownExpiry(data: OptionHedgeAnalysis) {
  const insight = data.insight!;
  return insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry)!;
}

describe("hedge answer: profiles and explainability", () => {
  it("puts distinct profile plans side by side and marks the shown one", () => {
    const data = build((main, all) => {
      const cheaper: OptionHedgePlanView = {
        ...main,
        legs: main.legs.map((leg) => ({ ...leg, contracts: Math.max(1, leg.contracts - 1) })),
        cashRial: main.cashRial / 2,
        costIfUnchangedRial: main.costIfUnchangedRial / 2,
        costLevel: "reasonable",
      };
      shownExpiry(all).profiles = [
        { profiles: ["maximum_protection", "balanced"], plan: { ...main, costLevel: "very_high" } },
        { profiles: ["cost_efficient"], plan: cheaper },
      ];
    });

    render(<OptionHedgeCard data={data} />);

    const table = screen.getByTestId("hedge-profiles");
    const columns = screen.getAllByTestId("hedge-profile-column");
    expect(columns).toHaveLength(2);
    expect(columns[0].textContent).toContain("حداکثر محافظت، متعادل");
    expect(columns[0].textContent).toContain("(همین پوشش)");
    expect(columns[1].textContent).toContain("کم‌هزینه");
    expect(columns[1].textContent).not.toContain("(همین پوشش)");
    expect(table.textContent).toContain("بسیار بالا");
    expect(table.textContent).toContain("معقول");
    expect(table.textContent).toContain("دست‌کم ۹۰٪");
  });

  it("says one sentence when one plan stands for all three profiles", () => {
    const data = build((main, all) => {
      shownExpiry(all).profiles = [
        { profiles: ["maximum_protection", "balanced", "cost_efficient"], plan: main },
      ];
    });

    render(<OptionHedgeCard data={data} />);

    expect(screen.getByTestId("hedge-profiles-same").textContent).toBe(
      "این ترکیب در این سررسید هم‌زمان «حداکثر محافظت»، «متعادل»، «کم‌هزینه» است.",
    );
    expect(screen.queryByTestId("hedge-profiles")).toBeNull();
  });

  it("names the exercise floor and the uncapped upside instead of «قفل»", () => {
    const data = build((main) => {
      Object.assign(main, {
        costLevel: "very_high",
        priceLocked: true,
        upsideBreakevenRial: 10_600,
        upsideBreakevenRise: 0.06,
        exerciseFloorRial: data_today() * 1.04,
      });
    });

    render(<OptionHedgeCard data={data} />);

    const locked = screen.getByTestId("hedge-price-locked").textContent ?? "";
    expect(locked).toContain("کف اعمال این ترکیب");
    expect(locked).toContain("(+۴٪ نسبت به امروز)");
    expect(locked).toContain("سقفی ندارد");
    expect(locked).not.toContain("قفل");
  });

  it("reads a very high cost against its own threshold, and adds the implied volatility", () => {
    const data = build((main, all) => {
      Object.assign(main, {
        costLevel: "very_high",
        annualCostRatio: 0.73,
        fairPremiumRatio: 1.73,
        historicalVolatility: 0.4,
        impliedVolatility: 1.05,
      });
      all.insight!.policy.veryHighAnnualCost = 0.6;
    });

    render(<OptionHedgeCard data={data} />);

    expect(screen.getByTestId("hedge-cost-level").textContent).toContain(
      "هزینهٔ پوشش: بسیار بالا (معادل سالانه ۷۳٪، بیش از ۶۰٪).",
    );
    expect(screen.getByTestId("hedge-fair-price").textContent).toBe(
      "قیمت این اختیارها حدود ۷۳٪ بالاتر از ارزش نظری با نوسان ۹۰روزهٔ ۴۰٪ است. نوسان ضمنی قیمت عرضهٔ آن‌ها ۱۰۵٪ است.",
    );
    expect(
      fairLineText({ fairPremiumRatio: 1.73, historicalVolatility: 0.4 } as OptionHedgePlanView),
    ).not.toContain("نوسان ضمنی");
  });

  it("states a longer expiry with its extra days as a fact", () => {
    const data = build((_main, all) => {
      const shown = shownExpiry(all);
      all.insight!.longerExpiry = {
        expiry: shown.expiry,
        daysToExpiry: shown.daysToExpiry + 28,
        costIfUnchangedRial: 370_000_000,
        costIfUnchangedRatio: 0.074,
        cashRial: 910_000_000,
      };
    });

    render(<OptionHedgeCard data={data} />);

    const line = screen.getByTestId("hedge-longer-expiry").textContent ?? "";
    expect(line).toContain("۲۸ روز پوشش بیشتر");
    expect(line).toContain("(۷٫۴٪)");
  });

  it("keeps the neutral wording in every new text", () => {
    for (const text of HEDGE_INSIGHT_ALL_TEXT) {
      for (const banned of ["بهترین", "مناسب", "پیشنهاد", "فرصت", "تضمین", "توصیه می"]) {
        expect(text).not.toContain(banned);
      }
    }
  });
});

function data_today(): number {
  return saved.underlyingPrice;
}
