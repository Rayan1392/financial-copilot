import { createContext } from "react";
import type { FundPortfolioMonthResult } from "@/lib/chat/fund-portfolio";

/*
 * Feature 179: how a fund card loads another month, given to it from outside. The card never imports a server function
 * (lesson of change 168): the message list supplies the call (`FundPortfolioMonthScopeProvider`). Without it, as in
 * read-only views and in tests of a card alone, the month chips only name the months on file.
 */
export type FundPortfolioMonthLoader = (
  fundId: string,
  periodEnd: string,
) => Promise<FundPortfolioMonthResult>;

/** Null while the fund card is off, unknown, or the conversation is not the viewer's own. */
export const FundPortfolioMonthLoaderContext = createContext<FundPortfolioMonthLoader | null>(null);
