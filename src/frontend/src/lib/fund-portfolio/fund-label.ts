import type { FundIdentity } from "@/integrations/financial-copilot/fund-portfolio-admin-client";

// Change 179 «unlisted-funds»: one place that names a fund in the admin pages, with or without an exchange symbol.

export const UNLISTED_LABEL = "بدون نماد";

type NamedFund = Pick<FundIdentity, "symbol" | "officialName" | "nameInReports"> & {
  codalSymbol?: string | null;
};

export function isUnlisted(fund: Pick<FundIdentity, "symbol">): boolean {
  return !fund.symbol?.trim();
}

/** The fund's name: official name, else the name in its reports. */
export function fundDisplayName(fund: NamedFund): string {
  return fund.officialName?.trim() || fund.nameInReports;
}

/** «کدال: پیشرو سهام» for an unlisted fund with a Codal symbol, else null. */
export function codalNote(fund: NamedFund): string | null {
  return isUnlisted(fund) && fund.codalSymbol?.trim() ? `کدال: ${fund.codalSymbol.trim()}` : null;
}

/** One line for a select option: «اهرم · صندوق اهرمی» or «پیشرو مفید · بدون نماد · کدال: پیشرو سهام». */
export function fundOptionLabel(fund: NamedFund): string {
  if (!isUnlisted(fund)) return `${fund.symbol} · ${fundDisplayName(fund)}`;
  return [fundDisplayName(fund), UNLISTED_LABEL, codalNote(fund)].filter(Boolean).join(" · ");
}

/** The short name of a fund in lists: its symbol, else its name. */
export function fundShortName(fund: NamedFund): string {
  return isUnlisted(fund) ? fundDisplayName(fund) : fund.symbol!;
}

const collator = new Intl.Collator("fa");

/** Funds with a symbol first (by symbol), then unlisted funds by name. */
export function compareFundsBySymbol(a: NamedFund, b: NamedFund): number {
  const unlisted = Number(isUnlisted(a)) - Number(isUnlisted(b));
  if (unlisted !== 0) return unlisted;
  return isUnlisted(a)
    ? collator.compare(fundDisplayName(a), fundDisplayName(b))
    : collator.compare(a.symbol ?? "", b.symbol ?? "");
}
