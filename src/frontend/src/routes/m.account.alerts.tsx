import { createFileRoute } from "@tanstack/react-router";
import { AlertsPageBody } from "@/components/app/alerts-page-body";
import { ALERTS_TITLE } from "@/components/app/monthly-activity-alert-queries";
import { MobileScreen } from "@/components/mobile/mobile-screen";

export const Route = createFileRoute("/m/account/alerts")({
  head: () => ({ meta: [{ title: `${ALERTS_TITLE} — ساپیو` }] }),
  component: MobileAlertsPage,
});

function MobileAlertsPage() {
  return (
    <MobileScreen title={ALERTS_TITLE} backFallback="/m/account" showTabBar={false} hideNewChat>
      <div className="px-4 py-5">
        <AlertsPageBody />
      </div>
    </MobileScreen>
  );
}
