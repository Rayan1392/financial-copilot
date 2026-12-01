import { createFileRoute } from "@tanstack/react-router";
import { OptionPracticePage } from "@/components/app/option-practice/option-practice-page";

export const Route = createFileRoute("/_app/option-practice")({
  head: () => ({ meta: [{ title: "تمرین اختیار معامله — ساپیو - دستیار هوشمند بازار" }] }),
  component: OptionPracticePage,
});
