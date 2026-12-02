import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { createRoot } from "react-dom/client";
import type { ReactNode } from "react";
import type { OptionAnalytics } from "@/lib/chat/option-analytics";
import type { OptionAnswerRefreshResult } from "@/lib/chat/option-answer-refresh";
import type { OptionComparison } from "@/lib/chat/option-comparison";
import { AnswerDensityContext } from "../answer-density";
import { OptionAnalyticsCard } from "../option-analytics-card";
import {
  OptionAnswerMessageContext,
  OptionAnswerRefreshScopeContext,
} from "../option-answer-refresh-context";
import { OptionComparisonCard } from "../option-comparison-card";
import { contractAnalysis, volatilityAnalysis } from "./option-analytics-fixture";
import { calls, stale, wide } from "./option-comparison-fixture";
import { scenarioV3 } from "./option-scenario-fixture";
import { screenAnalysis } from "./option-screen-fixture";
import "../../../styles.css";

// Change 168 «option-answer-refresh» browser fixture: an option card as the viewer's own conversation shows it, with
// the «به‌روزرسانی» control. ?card=comparison|contract|volatility|screen|scenario (step 2 adds contract, volatility
// and screen; step 3 scenario)
// &fixture=calls|wide|stale (comparison)&theme=dark|light[&density=compact]&answer=newer|same|failed|limited|slow.
// The answer comes from here, not from an API.
const params = new URLSearchParams(window.location.search);
const data = { calls, stale, wide }[params.get("fixture") ?? "calls"] ?? calls;
document.documentElement.classList.toggle("light", params.get("theme") === "light");

/** The same question a minute later: a higher best ask on the first contract and a new price of the share. */
const newer: OptionComparison = {
  ...data,
  version: 3,
  underlyingPrice: data.underlyingPrice + 11,
  underlyingObservedAt: "2026-11-28T08:21:00Z",
  orderBookIsCurrent: true,
  orderBookObservedAt: "2026-11-28T08:21:00Z",
  views: data.views.map((view) => ({
    ...view,
    expiries: view.expiries.map((expiry) => ({
      ...expiry,
      rows: expiry.rows.map((row, index) =>
        index === 0 && row.fillPrice != null ? { ...row, fillPrice: row.fillPrice + 7 } : row,
      ),
    })),
  })),
};

/** Step 2: each analytics card as saved, and the same question asked a quarter of an hour later. */
const LATER = "2026-11-28T06:45:00Z";
const contractSaved = contractAnalysis();
const volatilitySaved = volatilityAnalysis();
const screenSaved = screenAnalysis();
const scenarioSaved = scenarioV3();
const SCENARIO_LATER = "2026-11-29T07:10:00Z";
const analyticsCards: Record<string, { saved: OptionAnalytics; newer: OptionAnalytics }> = {
  contract: {
    saved: { version: 4, kind: "ContractAnalysis", contract: contractSaved },
    newer: {
      version: 4,
      kind: "ContractAnalysis",
      contract: {
        ...contractSaved,
        underlyingPrice: contractSaved.underlyingPrice + 100,
        underlyingObservedAt: LATER,
        inputs: { ...contractSaved.inputs, orderBookObservedAt: LATER },
      },
    },
  },
  volatility: {
    saved: { version: 4, kind: "Volatility", volatility: volatilitySaved },
    newer: {
      version: 4,
      kind: "Volatility",
      volatility: {
        ...volatilitySaved,
        underlyingPrice: volatilitySaved.underlyingPrice + 150,
        underlyingObservedAt: LATER,
      },
    },
  },
  screen: {
    saved: { version: 4, kind: "Screen", screen: screenSaved },
    newer: {
      version: 4,
      kind: "Screen",
      screen: { ...screenSaved, orderBookObservedAt: "2026-11-30T08:55:00Z" },
    },
  },
  // Step 3: the same position and asked change, valued again after the share moved.
  scenario: {
    saved: { version: 5, kind: "Scenario", scenario: scenarioSaved },
    newer: {
      version: 5,
      kind: "Scenario",
      scenario: {
        ...scenarioSaved,
        underlyingPrice: scenarioSaved.underlyingPrice + 400,
        underlyingObservedAt: SCENARIO_LATER,
        inputs: { ...scenarioSaved.inputs, orderBookObservedAt: SCENARIO_LATER },
      },
    },
  },
};
const analyticsCard = analyticsCards[params.get("card") ?? ""];

const fresh = (newerOne: boolean): OptionAnswerRefreshResult =>
  analyticsCard
    ? {
        ok: true,
        optionComparison: null,
        optionAnalytics: newerOne ? analyticsCard.newer : analyticsCard.saved,
      }
    : { ok: true, optionComparison: newerOne ? newer : data, optionAnalytics: null };

const answers: Record<string, () => Promise<OptionAnswerRefreshResult>> = {
  newer: async () => fresh(true),
  same: async () => fresh(false),
  failed: async () => ({ ok: false, code: "failed" }),
  limited: async () => ({ ok: false, code: "too_many_requests" }),
  slow: () => new Promise(() => {}),
};
const answer = answers[params.get("answer") ?? "newer"] ?? answers.newer;

const card: ReactNode = analyticsCard ? (
  <OptionAnalyticsCard data={analyticsCard.saved} />
) : (
  <OptionComparisonCard data={data} />
);

createRoot(document.getElementById("root")!).render(
  // The room of the chat's answer column: 56rem with its padding and the assistant's mark beside the card.
  <main className="mx-auto min-h-screen max-w-4xl bg-background p-3 md:p-8 md:ps-[4.75rem]">
    <QueryClientProvider client={new QueryClient()}>
      <AnswerDensityContext.Provider
        value={params.get("density") === "compact" ? "compact" : "default"}
      >
        <OptionAnswerRefreshScopeContext.Provider
          value={{
            refresh: answer,
            gapSeconds: 15,
            capabilities: {
              optionComparison: true,
              optionContractAnalysis: true,
              optionVolatility: true,
              optionScreen: true,
              optionScenario: true,
            },
          }}
        >
          <OptionAnswerMessageContext.Provider value="7f0e2f7c-0f5b-4a57-8a4b-51c3a3f7c9d2">
            {card}
          </OptionAnswerMessageContext.Provider>
        </OptionAnswerRefreshScopeContext.Provider>
      </AnswerDensityContext.Provider>
    </QueryClientProvider>
  </main>,
);
