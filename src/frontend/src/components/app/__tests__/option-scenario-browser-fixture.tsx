import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { OptionScenarioCard } from "../option-scenario-card";
import { scenario, scenarioV3 } from "./option-scenario-fixture";
import "../../../styles.css";

// Feature 171 browser fixture: ?fixture=long|covered|noband|v3|v3short|v3noband&theme=dark|light[&density=compact].
// «long» is the unit-test payload (long call, 2 contracts, a requested +12% change and a 20-day column); «covered» is a
// covered call with the user's entry price; «noband» has no stored band, so days-to-reach show their reason. The v3
// fixtures (change scenario-direct-answer-and-feasibility) add the direct answer, reachability, the full-loss threshold
// and the interactive chart: «v3» is the long call, «v3short» a short call, «v3noband» has no band to judge reach by.
const params = new URLSearchParams(window.location.search);
const fixture = params.get("fixture");
document.documentElement.classList.toggle("light", params.get("theme") === "light");

const v3 =
  fixture === "v3"
    ? scenarioV3()
    : fixture === "v3short"
      ? scenarioV3({
          stance: "short",
          position: "short_call",
          entryPriceSource: "bid_fill",
          capital: { basis: "premium_received", amount: 620_000 },
          threshold: {
            price: 10_505,
            move: 0.0505,
            direction: "at_or_below",
            outcome: "premium_kept",
          },
        })
      : fixture === "v3noband"
        ? scenarioV3({
            bandStatus: "unknown",
            bandWidth: null,
            reach: [],
            daysToReach: [],
            daysToReachMissing: "band_unknown",
            flags: ["underlying_status_unknown"],
            // With no band the server counts every cell as reachable.
            nodes: scenarioV3().nodes.map((node) => ({ ...node, feasible: true })),
          })
        : null;

const data =
  v3 ??
  (fixture === "covered"
    ? scenario({
        stance: "covered",
        position: "covered_call",
        shareEntryPrice: 10_000,
        entryPrice: 290,
        entryPriceSource: "user",
        flags: [],
      })
    : fixture === "noband"
      ? scenario({
          daysToReachMissing: "band_unknown",
          bandWidth: null,
          daysToReach: [],
          flags: ["underlying_status_unknown", "wide_spread"],
        })
      : scenario());

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerDensityContext.Provider
      value={params.get("density") === "compact" ? "compact" : "default"}
    >
      <OptionScenarioCard data={data} />
    </AnswerDensityContext.Provider>
  </main>,
);
