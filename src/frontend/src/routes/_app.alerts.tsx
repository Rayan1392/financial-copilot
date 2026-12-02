import { createFileRoute } from "@tanstack/react-router";
import { AlertsPageBody } from "@/components/app/alerts-page-body";
import { ALERTS_TITLE } from "@/components/app/monthly-activity-alert-queries";

export const Route = createFileRoute("/_app/alerts")({
  head: () => ({ meta: [{ title: `${ALERTS_TITLE} — ساپیو` }] }),
  component: AlertsPage,
});

function AlertsPage() {
  return (
    <div dir="rtl" className="mx-auto w-full max-w-3xl space-y-4 px-4 py-6 text-right">
      <h1 className="text-xl font-bold">{ALERTS_TITLE}</h1>
      <AlertsPageBody />
    </div>
  );
}
