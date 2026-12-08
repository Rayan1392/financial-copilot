import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { AnswerPictureContext } from "../answer-picture";
import { OptionHedgeCard } from "../option-hedge-card";
import type { OptionHedgeAnalysis } from "@/lib/chat/option-hedge";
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
const cases: Record<string, unknown> = { effective, limited, none: notEffective, fund, targets };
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
