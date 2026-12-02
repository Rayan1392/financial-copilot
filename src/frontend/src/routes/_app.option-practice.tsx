import { createFileRoute } from "@tanstack/react-router";
import { OptionPracticePage } from "@/components/app/option-practice/option-practice-page";

export const Route = createFileRoute("/_app/option-practice")({
  head: () => ({ meta: [{ title: "تمرین اختیار معامله — ساپیو - دستیار هوشمند بازار" }] }),
  // Change 174 broker-style-terminal: the chain needs the width of the market column (OQ-268).
  staticData: { layout: "terminal" },
  component: DesktopOptionPractice,
});

function DesktopOptionPractice() {
  return <OptionPracticePage layout="terminal" />;
}
