import { financialCopilotApi } from "./api-client";

// Feature 206: «نگاشت صندوق‌ها» (api/v1/admin/fund-mapping). Enum values arrive as their C# names. A fund's own link is
// changed with fundPortfolioAdminApi.updateFund (PUT api/v1/admin/funds/{id}).

export type FundMappingStatus = "Mapped" | "NameDiffers" | "Unlisted";

export type FundSecuritySource =
  | "Automatic"
  | "Manual"
  | "Backfill"
  | "NoListedSymbol"
  | "Unmapped"
  | "None";

export type FundSecurityDecisionKind = "Instrument" | "Unmapped" | "NoListedSymbol" | "Automatic";

export type FundMappingFundRow = {
  fundId: string;
  nameInReports: string;
  officialName: string | null;
  symbol: string | null;
  codalSymbol: string | null;
  tradingInstrumentId: string | null;
  instrumentName: string | null;
  isin: string | null;
  status: FundMappingStatus | string;
  monthsOnFile: number;
  lastPeriodEndJalali: string | null;
  aliases: string[];
};

export type FundMappingFundsPage = {
  items: FundMappingFundRow[];
  total: number;
  page: number;
  pageSize: number;
  statusCounts: Record<string, number>;
};

export type FundSecurityRow = {
  normalizedName: string;
  rawSample: string;
  tradingInstrumentId: string | null;
  symbol: string | null;
  instrumentName: string | null;
  source: FundSecuritySource | string;
  instrumentCount: number;
  funds: number;
  lines: number;
  latestPeriodEndJalali: string | null;
  version: number;
  inheritedDecision: boolean;
};

export type FundSecuritiesPage = {
  items: FundSecurityRow[];
  total: number;
  page: number;
  pageSize: number;
  /** Per source, plus «Multiple» (names on more than one symbol). */
  sourceCounts: Record<string, number>;
};

export type FundSecurityHolder = {
  fundId: string;
  fundName: string;
  fundSymbol: string | null;
  reportId: string;
  periodEndJalali: string | null;
  reportIsActive: boolean;
  tradingInstrumentId: string | null;
  symbol: string | null;
  lines: number;
};

export type FundSecurityDetail = {
  row: FundSecurityRow;
  decidedBy: string | null;
  decidedAtUtc: string | null;
  holders: FundSecurityHolder[];
  variants: string[];
};

export type FundSecurityPreview = {
  names: string[];
  counts: { lines: number; snapshots: number; reports: number; funds: number };
  groups: {
    fromInstrumentId: string | null;
    fromSymbol: string | null;
    toInstrumentId: string | null;
    toSymbol: string | null;
    lines: number;
  }[];
};

export type FundSecurityDecision = {
  name: string;
  kind: FundSecurityDecisionKind;
  tradingInstrumentId: string | null;
  expectedVersion: number;
};

const base = "/api/v1/admin/fund-mapping";
const json = { "Content-Type": "application/json" };

export function listMappingFunds(filter: {
  status?: FundMappingStatus;
  search?: string;
  page: number;
  pageSize: number;
}): Promise<FundMappingFundsPage> {
  const query = new URLSearchParams({
    page: String(filter.page),
    pageSize: String(filter.pageSize),
  });
  if (filter.status) query.set("status", filter.status);
  if (filter.search?.trim()) query.set("q", filter.search.trim());
  return financialCopilotApi<FundMappingFundsPage>(`${base}/funds?${query}`);
}

export function unlinkFund(fundId: string): Promise<FundMappingFundRow> {
  return financialCopilotApi<FundMappingFundRow>(
    `${base}/funds/${encodeURIComponent(fundId)}/unlink`,
    {
      method: "POST",
    },
  );
}

export function securitiesQuery(filter: {
  source?: FundSecuritySource;
  multiple?: boolean;
  search?: string;
  page: number;
  pageSize: number;
}): string {
  const query = new URLSearchParams({
    page: String(filter.page),
    pageSize: String(filter.pageSize),
  });
  if (filter.source) query.set("source", filter.source);
  if (filter.multiple) query.set("multiple", "true");
  if (filter.search?.trim()) query.set("q", filter.search.trim());
  return query.toString();
}

export function listMappingSecurities(
  filter: Parameters<typeof securitiesQuery>[0],
): Promise<FundSecuritiesPage> {
  return financialCopilotApi<FundSecuritiesPage>(`${base}/securities?${securitiesQuery(filter)}`);
}

export function getMappingSecurity(name: string): Promise<FundSecurityDetail> {
  return financialCopilotApi<FundSecurityDetail>(
    `${base}/securities/detail?name=${encodeURIComponent(name)}`,
  );
}

export function previewSecurityDecision(
  decision: FundSecurityDecision,
): Promise<FundSecurityPreview> {
  return financialCopilotApi<FundSecurityPreview>(`${base}/securities/preview`, {
    method: "POST",
    headers: json,
    body: JSON.stringify(decision),
  });
}

export function applySecurityDecision(
  decision: FundSecurityDecision,
): Promise<FundSecurityPreview> {
  return financialCopilotApi<FundSecurityPreview>(`${base}/securities/decision`, {
    method: "POST",
    headers: json,
    body: JSON.stringify(decision),
  });
}
