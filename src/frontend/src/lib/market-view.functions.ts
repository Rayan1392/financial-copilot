import { createServerFn } from "@tanstack/react-start";
import { z } from "zod";
import {
  financialCopilotServerApi,
  requireFinancialCopilotAuth,
} from "@/integrations/financial-copilot/api-client.server";

export interface UsageSummary {
  balance: number;
  reservedCredits: number;
  availableSpendingCapacity: number;
  walletUpdatedAt: string;
  planCode?: string | null;
  planName?: string | null;
  planIncludedCredits?: number | null;
  creditQuotaMode?: "Finite" | "Unlimited";
  subscriptionExpiresAtUtc?: string | null;
}

export interface TopUpStatus {
  status: "granted" | "expired-unfulfilled" | "ineligible-unfulfilled" | "ambiguous-unfulfilled";
  invoiceId: string;
  grantId?: string | null;
  creditsGranted: number;
  expiresAtUtc: string | null;
  grantedAtUtc?: string | null;
}

export interface WatchlistQuote {
  symbol: string;
  latestPrice?: number;
  changePercent?: number;
  asOf?: string;
  sourceKind?: string;
  isStale: boolean;
  /** Exchange session (YYYY-MM-DD) of the price; `asOf` is the sync time and can be a later day. */
  tradingDate?: string | null;
}

export interface WatchlistView {
  symbols: WatchlistQuote[];
  asOf?: string;
}

export interface MarketIndexObservation {
  symbol: string;
  name: string;
  value?: number;
  changePercent?: number;
  asOf: string;
  sourceKind: string;
  /** Feature 213: index points since the previous session. */
  changeValue?: number | null;
  /** Feature 213: the last session values, oldest first; absent without stored history. */
  history?: number[] | null;
}

export interface MarketMover {
  symbol: string;
  name: string;
  latestPrice: number;
  changePercent: number;
  asOf: string;
  isStale: boolean;
  /** Exchange session (YYYY-MM-DD) of the price; see WatchlistQuote.tradingDate. */
  tradingDate?: string | null;
  /** Feature 213: value traded in the session, in rials. */
  tradeValue?: number | null;
}

/** Feature 213: where the market is in its day, by the Tehran clock and the quotes of the day. */
export type MarketSessionState = "PreOpen" | "Open" | "AfterClose" | "Closed" | "Holiday";

export interface MarketSummarySession {
  state: MarketSessionState;
  /** When the newest quote was observed. */
  lastDataAtUtc?: string | null;
  /** The newest session any quote belongs to (YYYY-MM-DD). */
  lastTradingDate?: string | null;
  /** Open, but the newest quote is older than the stale threshold. */
  isLagging: boolean;
}

export interface MarketSummaryActivity {
  /** The session the value traded belongs to (YYYY-MM-DD). */
  tradingDate: string;
  /** Rials. */
  tradeValue: number;
  /** Average of up to 20 earlier sessions, in rials. */
  tradeValueAverage?: number | null;
  advancing: number;
  declining: number;
  unchanged: number;
}

export interface MarketSummary {
  indices: MarketIndexObservation[];
  topGainers: MarketMover[];
  topLosers: MarketMover[];
  asOf?: string;
  realMoneyFlow?: number;
  trendingIndustries?: Array<{ name: string; changePercent: number }>;
  insight?: string;
  session?: MarketSummarySession | null;
  activity?: MarketSummaryActivity | null;
  topByValue?: MarketMover[];
  /** Companies sharing the top gain of the session (at the daily limit when it is the limit). */
  gainersAtLimit?: number;
  losersAtLimit?: number;
}

export const getUsage = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<UsageSummary>(context, "/api/v1/usage/me"),
  );

/** One of the signed-in user's own TahlilApp credit purchases (GET /api/v1/billing/top-ups). */
export interface MyTopUpPurchase {
  invoiceId: string;
  creditsPurchased: number;
  status: TopUpStatus["status"] | (string & {});
  paidAtUtc: string;
  grantedAtUtc?: string | null;
  expiresAtUtc?: string | null;
}

export const getMyTopUps = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: { limit: number }) => data)
  .handler(async ({ context, data }) =>
    financialCopilotServerApi<{ items: MyTopUpPurchase[] }>(
      context,
      `/api/v1/billing/top-ups?limit=${encodeURIComponent(String(data.limit))}`,
    ),
  );

export const getTopUpStatus = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data: { invoiceId: string }) => data)
  .handler(async ({ context, data }) =>
    financialCopilotServerApi<TopUpStatus | null>(
      context,
      "/api/v1/billing/top-ups/" + encodeURIComponent(data.invoiceId),
      {},
      true,
    ),
  );

export const getWatchlist = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<WatchlistView>(context, "/api/v1/watchlists/me"),
  );

/** Resolves a ticker to the external company ID that following requires. Unknown symbols return null. */
export const resolveExternalCompanyId = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((data) => z.object({ symbol: z.string().trim().min(1).max(64) }).parse(data))
  .handler(async ({ context, data }) =>
    financialCopilotServerApi<string | null>(
      context,
      `/api/v1/market/external-company-id?${new URLSearchParams({ symbol: data.symbol })}`,
      {},
      true,
    ),
  );

export const getMarketSummary = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<MarketSummary>(context, "/api/v1/market/summary"),
  );
