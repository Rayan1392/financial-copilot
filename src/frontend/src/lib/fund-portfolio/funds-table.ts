import type { FundAdminSummary } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  isActiveRun,
  type CodalFetchItem,
  type CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import { compareFundsBySymbol } from "./fund-label";

// Change 179 «funds-table-redesign» — search, sort and paging of the «صندوق‌ها» table, and what a Codal run means for
// each fund row. Pure functions; the component only renders them.

export const PAGE_SIZES = [10, 25, 50] as const;
export type PageSize = (typeof PAGE_SIZES)[number];

export type SortKey = "symbol" | "name" | "months" | "lastMonth" | "unresolved";
export type Sort = { key: SortKey; direction: "asc" | "desc" };
export const DEFAULT_SORT: Sort = { key: "symbol", direction: "asc" };

/** Arabic forms of «ی» and «ک», zero-width non-joiners and case do not matter in a search. */
export function normalizeSearch(text: string): string {
  return text
    .replace(/[يى]/g, "ی")
    .replace(/ك/g, "ک")
    .replace(/[‌‏‎]/g, "")
    .replace(/\s+/g, " ")
    .trim()
    .toLowerCase();
}

export function fundName(item: FundAdminSummary): string {
  return item.fund.officialName ?? item.fund.nameInReports;
}

export function filterFunds(funds: FundAdminSummary[], query: string): FundAdminSummary[] {
  const needle = normalizeSearch(query);
  if (!needle) return funds;
  return funds.filter((item) =>
    [
      item.fund.symbol,
      item.fund.officialName,
      item.fund.nameInReports,
      item.fund.codalSymbol,
      ...item.fund.aliases,
    ]
      .filter((value): value is string => !!value)
      .some((value) => normalizeSearch(value).includes(needle)),
  );
}

const collator = new Intl.Collator("fa");

function compare(a: FundAdminSummary, b: FundAdminSummary, key: SortKey): number {
  switch (key) {
    case "symbol":
      // Change unlisted-funds: funds without a symbol after the others, by name.
      return compareFundsBySymbol(a.fund, b.fund);
    case "name":
      return collator.compare(fundName(a), fundName(b));
    case "months":
      return a.monthsOnFile - b.monthsOnFile;
    case "lastMonth":
      return (a.lastPeriodEnd ?? "").localeCompare(b.lastPeriodEnd ?? "");
    case "unresolved":
      return a.unresolvedLinesInLastReport - b.unresolvedLinesInLastReport;
  }
}

/** Sorted copy; ties keep the symbol order so a page never reshuffles between reloads. */
export function sortFunds(funds: FundAdminSummary[], sort: Sort): FundAdminSummary[] {
  const sign = sort.direction === "asc" ? 1 : -1;
  return [...funds].sort(
    (a, b) =>
      sign * compare(a, b, sort.key) ||
      compare(a, b, "symbol") ||
      a.fund.fundId.localeCompare(b.fund.fundId),
  );
}

export function nextSort(current: Sort, key: SortKey): Sort {
  if (current.key !== key)
    return { key, direction: key === "symbol" || key === "name" ? "asc" : "desc" };
  return { key, direction: current.direction === "asc" ? "desc" : "asc" };
}

export function pageCount(total: number, size: number): number {
  return Math.max(1, Math.ceil(total / size));
}

/** Page numbers to show (1-based), with null for a gap: 1 … 4 5 6 … 12. */
export function pageNumbers(current: number, count: number): (number | null)[] {
  if (count <= 7) return Array.from({ length: count }, (_, index) => index + 1);
  const pages = new Set([1, count, current - 1, current, current + 1]);
  if (current <= 3) [2, 3, 4].forEach((page) => pages.add(page));
  if (current >= count - 2) [count - 3, count - 2, count - 1].forEach((page) => pages.add(page));
  const sorted = [...pages].filter((page) => page >= 1 && page <= count).sort((a, b) => a - b);
  const result: (number | null)[] = [];
  sorted.forEach((page, index) => {
    if (index > 0 && page - sorted[index - 1] > 1) result.push(null);
    result.push(page);
  });
  return result;
}

// ---- A Codal run seen from the funds table ----

export type FundCodalState =
  | { kind: "current"; periodEndJalali: string | null }
  | { kind: "done"; item: CodalFetchItem; months: number }
  | { kind: "nothingNew" }
  | { kind: "queued" }
  | { kind: "notReached" }
  | { kind: "noCodalSymbol" }
  | { kind: "outOfScope" };

export const isStored = (item: CodalFetchItem) =>
  item.outcome === "Imported" || item.outcome === "Replaced";

/**
 * Change «codal-fetch-skip-stored»: a run over all funds walks Codal's portfolio list (newest first) instead of one symbol
 * after another, so it has no symbol count. Older runs (and one-fund runs) count symbols.
 */
export const isListRun = (run: CodalFetchRunView["run"]) =>
  !run.fundId && (run.symbolsTotal ?? 0) === 0;

/**
 * The state of each fund in the run. The server walks the distinct Codal symbols of the funds in scope in ordinal order
 * (`StringComparer.Ordinal`, the same as JavaScript's `<` on strings), so a fund whose symbol's position is below
 * `symbolsDone` has been read.
 */
export function codalStates(
  view: CodalFetchRunView,
  funds: FundAdminSummary[],
  codalSymbols: ReadonlyMap<string, string | null>,
): Map<string, FundCodalState> {
  const { run, items } = view;
  const active = isActiveRun(run);
  const symbolOf = (fundId: string) => codalSymbols.get(fundId)?.trim() || null;
  const inScope = funds.filter((item) => !run.fundId || item.fund.fundId === run.fundId);
  const order = [
    ...new Set(inScope.map((item) => symbolOf(item.fund.fundId)).filter((s): s is string => !!s)),
  ].sort((a, b) => (a < b ? -1 : a > b ? 1 : 0));
  // BUG-104: a partial success also reached every symbol.
  const done =
    run.status === "Succeeded" || run.status === "PartialSuccess"
      ? order.length
      : (run.symbolsDone ?? 0);
  const current = active ? (run.currentCodalSymbol?.trim() ?? null) : null;
  const listRun = isListRun(run);
  const finished = run.status === "Succeeded" || run.status === "PartialSuccess";

  const byFund = new Map<string, CodalFetchItem[]>();
  for (const item of items) {
    if (!item.fundId) continue;
    byFund.set(item.fundId, [...(byFund.get(item.fundId) ?? []), item]);
  }

  const states = new Map<string, FundCodalState>();
  for (const item of funds) {
    const id = item.fund.fundId;
    const symbol = symbolOf(id);
    const rows = byFund.get(id) ?? [];
    let state: FundCodalState;
    if (run.fundId && run.fundId !== id) state = { kind: "outOfScope" };
    else if (symbol && current === symbol)
      state = { kind: "current", periodEndJalali: run.currentPeriodEndJalali ?? null };
    else if (rows.length > 0)
      state = {
        kind: "done",
        item: latest(rows),
        months: new Set(rows.map((row) => row.periodEndJalali)).size,
      };
    else if (!symbol) state = { kind: "noCodalSymbol" };
    else if (listRun)
      // The list holds only what Codal published in the window: a fund it never named had nothing new.
      state = finished
        ? { kind: "nothingNew" }
        : active
          ? { kind: "queued" }
          : { kind: "notReached" };
    else if (order.indexOf(symbol) < done) state = { kind: "nothingNew" };
    else state = active ? { kind: "queued" } : { kind: "notReached" };
    states.set(id, state);
  }
  return states;
}

/** The newest month's row; a stored report wins over another outcome of the same month. */
function latest(rows: CodalFetchItem[]): CodalFetchItem {
  return [...rows].sort(
    (a, b) =>
      b.periodEndJalali.localeCompare(a.periodEndJalali) ||
      Number(isStored(b)) - Number(isStored(a)) ||
      b.createdAtUtc.localeCompare(a.createdAtUtc),
  )[0];
}

/** Funds being read now (several when the symbol is an umbrella fund's). */
export function currentFunds(
  states: Map<string, FundCodalState>,
  funds: FundAdminSummary[],
): FundAdminSummary[] {
  return funds.filter((item) => states.get(item.fund.fundId)?.kind === "current");
}
