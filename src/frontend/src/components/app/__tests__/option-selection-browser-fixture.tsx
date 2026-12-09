import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { OptionAnswerMessageContext } from "../option-answer-refresh-context";
import { OptionSelectionCard } from "../option-selection-card";
import { OptionSelectionRecalculateContext } from "../option-answer-refresh-context";
import type { OptionSelectionAnalysis } from "@/lib/chat/option-selection";
import sized from "./fixtures/option-selection-sized.json";
import capital from "./fixtures/option-selection-capital.json";
import acquire from "./fixtures/option-selection-acquire.json";
import "../../../styles.css";

// Feature 196 S2 browser fixture: ?case=sized|capital|acquire|simulation&theme=dark|light. The payloads are the
// server's (OptionSelection196UseCaseTests.Writes_the_web_card_fixtures_when_asked). The recalculation is a fake that
// answers with the same payload and marks the first leader as changed, so the controls can be exercised.
const params = new URLSearchParams(window.location.search);
document.documentElement.classList.toggle("light", params.get("theme") === "light");
const kind = params.get("case") ?? "sized";
const cases: Record<string, unknown> = {
  sized,
  capital,
  acquire,
  simulation: { ...(sized as object), executable: false },
};
const data = (cases[kind] ?? sized) as OptionSelectionAnalysis;
const first = data.expiries[0]?.groups[0]?.leaders[0];

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
    <AnswerDensityContext.Provider value="default">
      <OptionAnswerMessageContext.Provider value="11111111-1111-4111-8111-111111111111">
        <OptionSelectionRecalculateContext.Provider
          value={async () => ({
            ok: true,
            selection: data,
            changes: first
              ? [{ objective: first.objective, before: "—", after: first.symbol }]
              : [],
          })}
        >
          <OptionSelectionCard data={data} />
        </OptionSelectionRecalculateContext.Provider>
      </OptionAnswerMessageContext.Provider>
    </AnswerDensityContext.Provider>
  </main>,
);
