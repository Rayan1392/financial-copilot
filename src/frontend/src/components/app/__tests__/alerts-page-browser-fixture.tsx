import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { createRoot } from "react-dom/client";
import type { MonthlyActivityAlertSettings as Settings } from "@/integrations/financial-copilot/monthly-activity-alerts";
import { AlertsPageBody } from "../alerts-page-body";
import { ALERTS_TITLE, MONTHLY_ACTIVITY_ALERT_QUERY_KEY } from "../monthly-activity-alert-queries";
import "../../../styles.css";

// BUG-081 browser fixture: ?theme=light|dark&compact=1&telegram=0|1. The page body of `/alerts` (desktop frame) or
// of `/m/account/alerts` (the phone page's padding; MobileScreen itself is not drawn). Figures are illustrative.
const params = new URLSearchParams(window.location.search);
if (params.get("theme") === "light") document.documentElement.classList.add("light");
const compact = params.get("compact") === "1";

const settings: Settings = {
  enabled: true,
  scope: "FollowedSymbols",
  mode: "BigMoves",
  monthlyCreditCap: 30,
  version: 1,
  followedCompanies: 12,
  creditsPerMessage: 2,
  creditsUsedThisMonth: 4,
  telegramLinked: params.get("telegram") === "1",
  inAppDelivery: true,
  estimateMonths: 3,
  estimates: [
    { mode: "BigMoves", messagesPerMonth: 1.3, creditsPerMonth: 2.6 },
    { mode: "AllImportantChanges", messagesPerMonth: 3.7, creditsPerMonth: 7.4 },
  ],
};

const client = new QueryClient({
  defaultOptions: { queries: { staleTime: Infinity, retry: false } },
});
client.setQueryData(MONTHLY_ACTIVITY_ALERT_QUERY_KEY, settings);

const router = createRouter({
  routeTree: createRootRoute({
    component: () =>
      compact ? (
        <main data-testid="page" className="min-h-screen bg-background text-foreground" dir="rtl">
          <h1 className="px-4 pt-4 text-lg font-bold">{ALERTS_TITLE}</h1>
          <div className="px-4 py-5">
            <AlertsPageBody />
          </div>
        </main>
      ) : (
        <main data-testid="page" className="min-h-screen bg-background text-foreground" dir="rtl">
          <div className="mx-auto w-full max-w-3xl space-y-4 px-4 py-6 text-right">
            <h1 className="text-xl font-bold">{ALERTS_TITLE}</h1>
            <AlertsPageBody />
          </div>
        </main>
      ),
  }),
  history: createMemoryHistory({ initialEntries: ["/"] }),
});

createRoot(document.getElementById("root")!).render(
  <QueryClientProvider client={client}>
    <RouterProvider router={router} />
  </QueryClientProvider>,
);
