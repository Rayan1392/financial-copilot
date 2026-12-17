import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { AnswerPictureContext } from "../answer-picture";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
import type { OptionHedgePlanView } from "@/lib/chat/option-hedge-insight";
import effective from "./fixtures/option-hedge-v2-effective-entry.json";
import limited from "./fixtures/option-hedge-v2-limited-partial.json";
import notEffective from "./fixtures/option-hedge-v2-not-effective.json";
import fund from "./fixtures/option-hedge-v2-fund-clarity.json";
import targets from "./fixtures/option-hedge-v2-targets-above.json";
import "../../../styles.css";

// Change «investor-centric-hedge-answer» browser fixture: ?case=effective|limited|none|fund|targets&theme=dark|light[&picture=1].
// The payloads are the server's for the backend unit-test chain (see option-hedge-insight.test.tsx).
const params = new URLSearchParams(window.location.search);
document.documentElement.classList.toggle("light", params.get("theme") === "light");
// Change «hedge-profiles-and-explainability»: the effective answer with three profile columns, a very high cost, the
// exercise-floor sentence and a longer expiry (fields the saved fixture predates).
function withProfiles(): OptionHedgeAnalysis {
  const data = structuredClone(effective) as unknown as OptionHedgeAnalysis;
  const insight = data.insight!;
  const shown = insight.expiries.find((expiry) => expiry.expiry === insight.displayExpiry)!;
  const main = shown.mainPlan!;
  Object.assign(main, {
    costLevel: "very_high",
    annualCostRatio: 0.73,
    fairPremiumRatio: 1.73,
    historicalVolatility: 0.4,
    impliedVolatility: 1.05,
    priceLocked: true,
    exerciseFloorRial: data.underlyingPrice * 1.11,
    upsideBreakevenRial: data.underlyingPrice * 1.18,
    upsideBreakevenRise: 0.18,
    timeValueRial: main.costIfUnchangedRial * 0.98,
  });
  insight.policy.veryHighAnnualCost = 0.6;
  insight.policy.balancedProtectionShare = 0.9;
  const scaled = (factor: number, level: string): OptionHedgePlanView => ({
    ...main,
    legs: main.legs.map((leg) => ({
      ...leg,
      contracts: Math.max(1, Math.round(leg.contracts * factor)),
    })),
    cashRial: main.cashRial * factor,
    costIfUnchangedRial: main.costIfUnchangedRial * factor,
    costIfUnchangedRatio: main.costIfUnchangedRatio * factor,
    costLevel: level,
    priceLocked: false,
  });
  shown.profiles = [
    { profiles: ["maximum_protection"], plan: main },
    { profiles: ["balanced"], plan: scaled(0.8, "high") },
    { profiles: ["cost_efficient"], plan: scaled(0.5, "reasonable") },
  ];
  insight.longerExpiry = {
    expiry: shown.expiry,
    daysToExpiry: shown.daysToExpiry + 28,
    costIfUnchangedRial: main.costIfUnchangedRial * 1.04,
    costIfUnchangedRatio: main.costIfUnchangedRatio * 1.04,
    cashRial: main.cashRial * 1.02,
  };
  return data;
}

const cases: Record<string, unknown> = {
  effective,
  limited,
  none: notEffective,
  fund,
  targets,
  profiles: withProfiles(),
};
const data = (cases[params.get("case") ?? "effective"] ?? effective) as OptionHedgeAnalysis;

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerPictureContext.Provider value={params.get("picture") === "1"}>
      <AnswerDensityContext.Provider value="default">
        <OptionHedgeCard data={data} />
      </AnswerDensityContext.Provider>
    </AnswerPictureContext.Provider>
  </main>,
);
