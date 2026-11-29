import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { OptionScenarioCard } from "../option-scenario-card";
import { scenario } from "./option-scenario-fixture";
import "../../../styles.css";

// Feature 171 browser fixture: ?fixture=long|covered|noband&theme=dark|light[&density=compact]. «long» is the unit-test
// payload (long call, 2 contracts, a requested +12% change and a 20-day column); «covered» is a covered call with the
// user's entry price; «noband» has no stored band, so days-to-reach show their reason.
const params = new URLSearchParams(window.location.search);
const fixture = params.get("fixture");
document.documentElement.classList.toggle("light", params.get("theme") === "light");

const data =
  fixture === "covered"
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
      : scenario();

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerDensityContext.Provider
      value={params.get("density") === "compact" ? "compact" : "default"}
    >
      <OptionScenarioCard data={data} />
    </AnswerDensityContext.Provider>
  </main>,
);
