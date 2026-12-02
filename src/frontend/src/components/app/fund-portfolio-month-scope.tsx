import { useServerFn } from "@tanstack/react-start";
import { useCallback, type ReactNode } from "react";
import {
  FundPortfolioMonthLoaderContext,
  type FundPortfolioMonthLoader,
} from "@/components/app/fund-portfolio-month-context";
import { loadFundPortfolioMonth } from "@/lib/chat.functions";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";

/**
 * Feature 179: gives the fund cards of one conversation their free month switch. The API decides whether the fund card
 * is on; while that is unknown or off, the cards get no loader and their chips are labels only.
 */
export function FundPortfolioMonthScopeProvider({ children }: { children: ReactNode }) {
  const { fundPortfolio } = useChatCapabilityAvailability();
  const load = useServerFn(loadFundPortfolioMonth);
  const loader = useCallback<FundPortfolioMonthLoader>(
    (fundId, periodEnd) => load({ data: { fundId, periodEnd } }),
    [load],
  );
  return (
    <FundPortfolioMonthLoaderContext.Provider value={fundPortfolio ? loader : null}>
      {children}
    </FundPortfolioMonthLoaderContext.Provider>
  );
}
