import { createFileRoute } from "@tanstack/react-router";
import { OptionPracticePage } from "@/components/app/option-practice/option-practice-page";
import { MobileScreen } from "@/components/mobile/mobile-screen";
import { PRACTICE_TITLE } from "@/lib/option-practice/wording";

export const Route = createFileRoute("/m/option-practice")({
  head: () => ({ meta: [{ title: `${PRACTICE_TITLE} — ساپیو` }] }),
  component: MobileOptionPractice,
});

function MobileOptionPractice() {
  return (
    <MobileScreen title={PRACTICE_TITLE} backFallback="/m/account" showTabBar={false} hideNewChat>
      <OptionPracticePage showTitle={false} />
    </MobileScreen>
  );
}
