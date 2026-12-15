import { formatNumber, toPersianNumerals } from "@/lib/format/persian";
import { fundAmountText, fundWeightText, jalaliMonthLabel } from "@/lib/format/fund-portfolio";

/*
 * Feature 179: the monthly portfolio card of one fund. The server computes every figure from the stored report (amounts
 * in rial, weights as fractions of total assets); this module validates the payload and words it. An unknown shape
 * gives null, and the chat then shows the text answer.
 */

export type FundHoldingChange =
  | "NewEntry"
  | "FullExit"
  | "Increase"
  | "Decrease"
  | "Unchanged"
  | "NotHeld";

export interface FundPortfolioHolding {
  key: string;
  name: string;
  symbol: string | null;
  isResolved: boolean;
  kind: string;
  change: FundHoldingChange;
  beginningQuantity: number;
  endingQuantity: number;
  quantityChangePercent: number | null;
  endingWeight: number | null;
  endingValue: number | null;
  purchaseAmount: number;
  saleAmount: number;
  bonusShares: boolean;
  // Change portfolio-accuracy (BUG-107). Optional: cards stored before it do not have them.
  purchasedQuantity?: number;
  soldQuantity?: number;
  capitalIncreaseQuantity?: number;
  tradeChangePercent?: number | null;
  endState?: FundPositionEndState | "";
  cause?: FundPositionCause | "";
  events?: string[] | null;
  unexplainedQuantity?: number;
  issuerKey?: string | null;
  transfer?: FundPortfolioTransfer | null;
  possibleTransfer?: boolean;
}

export type FundPositionEndState =
  | "NewEntry"
  | "FullExit"
  | "Increase"
  | "Decrease"
  | "Unchanged"
  | "ClosedWithinPeriod"
  | "NotHeld";

export type FundPositionCause =
  | "None"
  | "Trading"
  | "CorporateAction"
  | "Transfer"
  | "Mixed"
  | "Unknown";

export interface FundPortfolioTransfer {
  fromName: string;
  quantity: number;
  purchaseAmount: number;
  saleAmount: number;
  evidence: string;
}

export interface FundPortfolioConcentration {
  count: number;
  topTenWeight: number;
}

export interface FundPortfolioClosedTrades {
  count: number;
  purchases: number;
  sales: number;
  items: FundPortfolioHolding[];
}

export interface FundPortfolioMonth {
  periodEndDate: string;
  periodEndJalali: string | null;
}

export interface FundPortfolioCard {
  fundId: string;
  reportId: string;
  fundName: string;
  symbol: string | null;
  officialName: string | null;
  periodEndDate: string;
  periodEndJalali: string | null;
  periodStartJalali: string | null;
  importedAtUtc: string;
  months: FundPortfolioMonth[];
  totalAssets: number | null;
  mix: {
    equity: number;
    options: number;
    fundUnits: number;
    fixedIncome: number;
    deposits: number;
    other: number;
    equityIncludesRights?: boolean;
    /** BUG-110: «گواهی سپرده کالایی», not part of equity. */
    commodityCertificates?: number;
  };
  holdingsCount: number;
  topTenWeight: number;
  purchases: number;
  sales: number;
  bonusShareLines: number;
  counts: {
    newEntries: number;
    fullExits: number;
    increases: number;
    decreases: number;
    unchanged: number;
    corporateActionOnly?: number;
    closedWithinPeriod?: number;
    transfers?: number;
    unclear?: number;
  };
  newEntries: FundPortfolioHolding[];
  fullExits: FundPortfolioHolding[];
  topPurchases: FundPortfolioHolding[];
  topSales: FundPortfolioHolding[];
  holdings: FundPortfolioHolding[];
  unresolvedCount: number;
  previousMonth: { status: "none" | "ok" | "mismatch"; mismatches: number };
  instrumentConcentration?: FundPortfolioConcentration | null;
  issuerConcentration?: FundPortfolioConcentration | null;
  closedWithinPeriod?: FundPortfolioClosedTrades | null;
  dataQuality?: { name: string; code: string; difference: number }[] | null;
  transferPurchases?: number;
  transferSales?: number;
  /** BUG-110: commodity certificates, listed apart from the equity holdings. */
  commodityCertificates?: FundPortfolioHolding[] | null;
  /** BUG-110: completeness issue codes; non-empty when the report does not add up to the workbook's totals. */
  completenessIssues?: string[] | null;
}

/** The result of loading another month for the chips inside the card. It never rejects. */
export type FundPortfolioMonthResult =
  | { ok: true; card: FundPortfolioCard }
  | { ok: false; code: "not_found" | "switched_off" | "failed" };

const CHANGES: ReadonlySet<string> = new Set([
  "NewEntry",
  "FullExit",
  "Increase",
  "Decrease",
  "Unchanged",
  "NotHeld",
]);

const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null && !Array.isArray(value);
const isNumber = (value: unknown): value is number =>
  typeof value === "number" && Number.isFinite(value);
const isNullableNumber = (value: unknown): value is number | null =>
  value === null || isNumber(value);
const isNullableString = (value: unknown): value is string | null =>
  value === null || typeof value === "string";

function isHolding(value: unknown): value is FundPortfolioHolding {
  return (
    isRecord(value) &&
    typeof value.key === "string" &&
    typeof value.name === "string" &&
    isNullableString(value.symbol) &&
    typeof value.isResolved === "boolean" &&
    typeof value.kind === "string" &&
    typeof value.change === "string" &&
    CHANGES.has(value.change) &&
    isNumber(value.beginningQuantity) &&
    isNumber(value.endingQuantity) &&
    isNullableNumber(value.quantityChangePercent) &&
    isNullableNumber(value.endingWeight) &&
    isNullableNumber(value.endingValue) &&
    isNumber(value.purchaseAmount) &&
    isNumber(value.saleAmount) &&
    typeof value.bonusShares === "boolean"
  );
}

const isHoldingList = (value: unknown): value is FundPortfolioHolding[] =>
  Array.isArray(value) && value.every(isHolding);

/** The validated card, or null for a missing or unknown shape. */
export function parseFundPortfolioCard(value: unknown): FundPortfolioCard | null {
  if (!isRecord(value)) return null;
  // Feature 209: «جمع دارایی صندوق اهرم» is answered by one sentence; the chat shows the text, not the card.
  if (value.totalAssetsOnly === true) return null;
  const { mix, counts, previousMonth, months } = value;
  const valid =
    typeof value.fundId === "string" &&
    typeof value.reportId === "string" &&
    typeof value.fundName === "string" &&
    isNullableString(value.symbol) &&
    isNullableString(value.officialName) &&
    typeof value.periodEndDate === "string" &&
    isNullableString(value.periodEndJalali) &&
    isNullableString(value.periodStartJalali) &&
    typeof value.importedAtUtc === "string" &&
    Array.isArray(months) &&
    months.every(
      (month) =>
        isRecord(month) &&
        typeof month.periodEndDate === "string" &&
        isNullableString(month.periodEndJalali),
    ) &&
    isNullableNumber(value.totalAssets) &&
    isRecord(mix) &&
    ["equity", "options", "fundUnits", "fixedIncome", "deposits", "other"].every((key) =>
      isNumber(mix[key]),
    ) &&
    isNumber(value.holdingsCount) &&
    isNumber(value.topTenWeight) &&
    isNumber(value.purchases) &&
    isNumber(value.sales) &&
    isNumber(value.bonusShareLines) &&
    isRecord(counts) &&
    ["newEntries", "fullExits", "increases", "decreases", "unchanged"].every((key) =>
      isNumber(counts[key]),
    ) &&
    isHoldingList(value.newEntries) &&
    isHoldingList(value.fullExits) &&
    isHoldingList(value.topPurchases) &&
    isHoldingList(value.topSales) &&
    isHoldingList(value.holdings) &&
    (value.closedWithinPeriod === undefined ||
      value.closedWithinPeriod === null ||
      (isRecord(value.closedWithinPeriod) && isHoldingList(value.closedWithinPeriod.items))) &&
    [value.instrumentConcentration, value.issuerConcentration].every(
      (item) =>
        item === undefined ||
        item === null ||
        (isRecord(item) && isNumber(item.count) && isNumber(item.topTenWeight)),
    ) &&
    isNumber(value.unresolvedCount) &&
    isRecord(previousMonth) &&
    (previousMonth.status === "none" ||
      previousMonth.status === "ok" ||
      previousMonth.status === "mismatch") &&
    isNumber(previousMonth.mismatches);
  return valid ? (value as unknown as FundPortfolioCard) : null;
}

/** The name a fund is shown with: its symbol, else its official name, else the report's name. */
export function fundDisplayName(
  card: Pick<FundPortfolioCard, "symbol" | "officialName" | "fundName">,
) {
  return card.symbol || card.officialName || card.fundName;
}

/** A holding's symbol, or its report name while it has none. */
export function holdingName(holding: FundPortfolioHolding): string {
  return holding.symbol || holding.name;
}

/** «۱۴٫۹٪», «کمتر از ۰٫۱٪», or «—». */
export const fundWeight = (fraction: number | null) => fundWeightText(fraction);

/** Rial → «۴۸٬۰۹۹ میلیارد تومان», «۳۴٫۷ میلیون تومان» (the unit follows the size; change portfolio-accuracy). */
export const fundAmount = (rial: number | null) => fundAmountText(rial);

/** The words of what moved a holding, for a chip; null for trading or nothing. */
export const FUND_CAUSE_WORD: Partial<Record<FundPositionCause, string>> = {
  CorporateAction: "افزایش سرمایه",
  Mixed: "معامله و افزایش سرمایه",
  Transfer: "انتقال نماد",
  Unknown: "علت نامشخص",
};

/** Whether a holding's change came from trading (not only a corporate action or an identifier transfer). */
export const isTradedChange = (holding: FundPortfolioHolding) =>
  holding.cause !== "CorporateAction" && holding.cause !== "Transfer";

/** The equity label of the asset mix: «سهام و حق تقدم» when the report has a rights line. */
export const equityLabel = (card: FundPortfolioCard) =>
  card.mix.equityIncludesRights ? "سهام و حق تقدم" : "سهام";

/** «1405/08/30» → «آبان ۱۴۰۵». */
export const fundMonth = (jalali: string | null) => jalaliMonthLabel(jalali);

/** A share count with Persian digits. */
export const fundShares = (count: number) => formatNumber(count, { maximumFractionDigits: 0 });

/** Signed change of the share count: «+۲۰٪», «−۱۲٫۵٪», or null when there is no beginning count. */
export function fundShareChange(percent: number | null): string | null {
  if (percent === null) return null;
  const magnitude = Math.abs(percent);
  const text = toPersianNumerals(
    magnitude >= 100 ? Math.round(magnitude).toString() : magnitude.toFixed(1),
  );
  return percent > 0 ? `+${text}٪` : percent < 0 ? `−${text}٪` : `${text}٪`;
}

/** The word for screen readers that goes with the sign and the colour of a change. */
export const FUND_CHANGE_WORD: Record<FundHoldingChange, string> = {
  NewEntry: "ورود",
  FullExit: "خروج کامل",
  Increase: "افزایش",
  Decrease: "کاهش",
  Unchanged: "بدون تغییر",
  NotHeld: "نگهداری نشده",
};

/** The wording of the source line (requirement «Wording»). */
export function fundSourceLine(card: FundPortfolioCard): string {
  return `گزارش ماهانهٔ صندوق، منتهی به ${toPersianNumerals(card.periodEndJalali ?? card.periodEndDate)}؛ وضعیت لحظه‌ای نیست`;
}
