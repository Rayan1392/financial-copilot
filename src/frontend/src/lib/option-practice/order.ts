import { buyCost } from "./cost";

// Feature 174: what the page checks before it sends an order. The API checks the same and has the last word.

/** The most contracts one order may carry. */
export const MAX_CONTRACTS = 1_000;

/**
 * The refusal code of an order as written, or null when it may be sent. A sale may offer at most what can be sold now;
 * the codes are those the API answers with.
 */
export function orderRefusal(
  action: "buy" | "sell",
  contracts: number | null,
  price: number | null,
  sellable = 0,
): string | null {
  const most = action === "buy" ? MAX_CONTRACTS : sellable;
  if (contracts === null || contracts < 1 || contracts > most)
    return action === "buy" ? "quantity_out_of_range" : "not_sellable";
  if (price === null || price < 1) return "price_out_of_range";
  return null;
}

/** The most contracts the free balance pays for at this price, fee included (Change 174 broker-style-terminal, D2). */
export function affordableContracts(
  freeCash: number,
  price: number,
  contractSize: number,
  feeRate: number,
) {
  if (price < 1 || contractSize < 1 || freeCash <= 0) return 0;
  let contracts = Math.min(
    MAX_CONTRACTS,
    Math.floor(freeCash / (price * contractSize * (1 + feeRate))),
  );
  // The fee is rounded up, so the estimate may be one off either way.
  while (contracts > 0 && buyCost(contracts, price, contractSize, feeRate) > freeCash)
    contracts -= 1;
  while (
    contracts < MAX_CONTRACTS &&
    buyCost(contracts + 1, price, contractSize, feeRate) <= freeCash
  )
    contracts += 1;
  return contracts;
}

/** A share of a whole number of contracts, rounded down but at least one while there is any. */
export const shareOf = (total: number, percent: number) =>
  total <= 0 ? 0 : Math.max(1, Math.floor((total * percent) / 100));

/** A ticket as written so far; it outlives a refresh of the chain and, with a reason, the ticket's closing (requirement 18). */
export interface TicketDraft {
  symbol: string;
  action: "buy" | "sell";
  quantity: string;
  limit: string;
  reason: string;
}

/** A new ticket: one contract to buy, or everything that can be sold; a price of the book as the limit. */
export const newDraft = (
  symbol: string,
  action: "buy" | "sell",
  sellable: number,
  limit?: number,
): TicketDraft => ({
  symbol,
  action,
  quantity: String(action === "buy" ? 1 : sellable),
  limit: limit === undefined ? "" : String(limit),
  reason: "",
});
