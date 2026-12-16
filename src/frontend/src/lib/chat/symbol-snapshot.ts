import type { SymbolSnapshotResult } from "@/lib/chat.functions";

const isObject = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);

const hasStatus = (value: unknown) => isObject(value) && typeof value.status === "string";

/**
 * Change «symbol-card-enrich»: the symbol-only card as the Telegram picture page receives it (the API's JSON). Only the
 * shape the card reads is checked; a card without its three sections is not drawn.
 */
export function parseSymbolSnapshotResult(value: unknown): SymbolSnapshotResult | null {
  if (!isObject(value) || typeof value.symbol !== "string" || value.symbol.trim() === "")
    return null;
  if (
    !hasStatus(value.price) ||
    !hasStatus(value.monthlySales) ||
    !hasStatus(value.quarterlyReport)
  )
    return null;
  const technical = hasStatus(value.technical) ? value.technical : null;
  return {
    ...(value as unknown as SymbolSnapshotResult),
    companyName: typeof value.companyName === "string" ? value.companyName : "",
    introFa: typeof value.introFa === "string" ? value.introFa : "",
    technical: technical as SymbolSnapshotResult["technical"],
  };
}

/**
 * Change «market-value»: the market value in billion toman (rial ÷ 10 ÷ 10⁹, whole billions), or null without a
 * positive value. The same rounding as the backend text.
 */
export function marketValueBillionToman(price: SymbolSnapshotResult["price"]): number | null {
  const rials = price.status === "Available" ? price.marketValueRials : null;
  return typeof rials === "number" && Number.isFinite(rials) && rials > 0 ? Math.round(rials / 1e10) : null;
}
