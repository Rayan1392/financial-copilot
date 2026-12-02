import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { OptionComparisonCard } from "../option-comparison-card";
import { calls, stale, wide } from "./option-comparison-fixture";
import "../../../styles.css";

// Feature 168 browser fixture: ?fixture=calls|v1|wide|stale&theme=dark|light[&density=compact]. The data is in
// `option-comparison-fixture.ts`.
const params = new URLSearchParams(window.location.search);
const data =
  { calls, stale, wide, v1: { ...calls, version: 1 } }[params.get("fixture") ?? "calls"] ?? calls;
document.documentElement.classList.toggle("light", params.get("theme") === "light");

createRoot(document.getElementById("root")!).render(
  // The room of the chat's answer column: 56rem with its padding and the assistant's mark beside the card.
  <main className="mx-auto min-h-screen max-w-4xl bg-background p-3 md:p-8 md:ps-[4.75rem]">
    <AnswerDensityContext.Provider
      value={params.get("density") === "compact" ? "compact" : "default"}
    >
      <OptionComparisonCard data={data} />
    </AnswerDensityContext.Provider>
  </main>,
);
