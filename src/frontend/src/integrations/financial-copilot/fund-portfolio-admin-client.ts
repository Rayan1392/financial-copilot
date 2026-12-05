import { financialCopilotApi } from "./api-client";

// Feature 179 — manual import of monthly fund portfolio disclosures (admin, DataAdmin policy).

export type FundIdentity = {
  fundId: string;
  nameInReports: string;
  officialName: string | null;
  symbol: string | null;
  tradingInstrumentId: string | null;
  aliases: string[];
  /** Change unlisted-funds: the Codal symbol (an unlisted fund's only symbol). */
  codalSymbol?: string | null;
  /** Change unlisted-funds: the fund has no exchange symbol. */
  isUnlisted?: boolean;
};

export type StoredFundReportRef = {
  reportId: string;
  fundId: string;
  periodEndDate: string;
  periodEndJalali: string | null;
  revision: number;
  isActive: boolean;
  fileSha256: string;
};

export type FundImportCheck = {
  code: string;
  status: "ok" | "warning" | "info" | "error";
  message: string;
  count: number | null;
};

export type FundDisclosureIssue = {
  severity: "Info" | "Warning" | "Error" | "Blocking";
  code: string;
  message: string;
  sheetName: string | null;
  address: string | null;
  rawValue: string | null;
};

export type FundHoldingChangeKind =
  | "NewEntry"
  | "FullExit"
  | "Increase"
  | "Decrease"
  | "Unchanged"
  | "NotHeld";

export type FundSecurityKind =
  | "OrdinaryEquity"
  | "PreemptiveRight"
  | "InvestmentFundUnit"
  | "Unresolved"
  | "Option"
  | "FixedIncomeSecurity"
  | "CommodityCertificate";

export type FundImportUnresolvedLine = {
  rawName: string;
  normalizedName: string;
  kind: FundSecurityKind;
  change: FundHoldingChangeKind;
  endingWeight: number | null;
  endingValue: number | null;
  /** BUG-095: a commodity line («شمش طلا») is offered with «نماد بورسی ندارد» chosen. */
  noListedSymbolByDefault?: boolean;
};

export type FundImportFundContext = {
  fundId: string | null;
  existingMonth: StoredFundReportRef | null;
  previousMonthOnFile: boolean;
  checks: FundImportPreview["checks"];
  issues: FundImportPreview["issues"];
};

export type FundImportPreview = {
  previewId: string;
  expiresAtUtc: string;
  originalFileName: string;
  sizeBytes: number;
  fileSha256: string;
  fundNameInReport: string | null;
  periodEndJalali: string | null;
  periodEndDate: string | null;
  totalAssets: number | null;
  totalAssetsSource: "FormulaDenominator" | "ValueOverWeight" | null;
  proposedFund: FundIdentity | null;
  alreadyImported: StoredFundReportRef | null;
  existingMonth: StoredFundReportRef | null;
  previousMonthOnFile: boolean;
  /** Change fund-selection-by-symbol: funds whose report name equals this one, when there are several (no proposal then). */
  fundCandidates?: FundIdentity[] | null;
  /** Change unlisted-funds (OQ-372): the report name without «صندوق سرمایه‌گذاری مشترک», offered as a chat name. */
  suggestedShortName?: string | null;
  sections: {
    equityRows: number;
    heldAtMonthEnd: number;
    shares: number;
    rights: number;
    options: number;
    commodityCertificates: number;
    fundUnits: number;
    fixedIncome: number;
    deposits: number;
  };
  changes: {
    newEntries: number;
    fullExits: number;
    increases: number;
    decreases: number;
    unchanged: number;
  };
  checks: FundImportCheck[];
  issues: FundDisclosureIssue[];
  unresolved: FundImportUnresolvedLine[];
  sheets: string[];
  canConfirm: boolean;
};

export type FundImportMappingChoice = {
  rawName: string;
  tradingInstrumentId: string | null;
  linkedName: string | null;
  /** BUG-095: «نماد بورسی ندارد». */
  noListedSymbol?: boolean;
};

export type FundImportConfirmBody = {
  fundId: string | null;
  newFund: { tradingInstrumentId: string; officialName: string | null; aliases: string[] } | null;
  /** Change unlisted-funds: «این صندوق نماد بورسی ندارد». */
  unlistedFund?: {
    fundName: string | null;
    codalSymbol: string | null;
    officialName: string | null;
    aliases: string[];
  } | null;
  mappings: FundImportMappingChoice[];
  replaceExisting: boolean;
};

/** Change unlisted-funds: one fund the cleanup moves (dry run) or moved (apply). */
export type UnlistedFundCleanupItem = {
  fundId: string;
  fundName: string;
  currentSymbol: string;
  codalSymbolBefore: string | null;
  codalSymbolAfter: string;
  aliasAdded: string | null;
  catalogHasFundUnit: boolean;
};

export type UnlistedFundCleanupReport = {
  applied: boolean;
  changed: number;
  items: UnlistedFundCleanupItem[];
};

export type FundImportConfirmResult = {
  outcome: "Imported" | "AlreadyImported" | "Replaced" | null;
  reportId: string | null;
  fundId: string | null;
  revision: number | null;
  lineCount: number;
  unresolvedCount: number;
  message: string | null;
};

export type FundAdminSummary = {
  fund: FundIdentity;
  monthsOnFile: number;
  lastPeriodEnd: string | null;
  lastPeriodEndJalali: string | null;
  unresolvedLinesInLastReport: number;
};

export type FundAdminReport = {
  reportId: string;
  periodEndDate: string;
  periodEndJalali: string | null;
  revision: number;
  isActive: boolean;
  originalFileName: string;
  importedByActorId: string | null;
  importedAtUtc: string;
  lineCount: number;
  issueCount: number;
  unresolvedCount: number;
  /** BUG-110: the items do not add up to the workbook's totals. */
  isIncomplete?: boolean;
};

export type FundAdminDetail = { summary: FundAdminSummary; reports: FundAdminReport[] };

export type FundInstrumentRef = {
  tradingInstrumentId: string;
  symbol: string;
  name: string;
  isin: string;
};

export type FundInstrumentSearchKind = "fund" | "security";

/** Change portfolio-accuracy: one derived field the reprocess changes on a stored line. */
export type FundReprocessChange = {
  reportId: string;
  fundName: string;
  month: string | null;
  sheet: string;
  row: number;
  name: string;
  field: string;
  before: string | null;
  after: string | null;
};

export type FundReprocessReviewItem = {
  reportId: string;
  fundName: string;
  month: string | null;
  sheet: string | null;
  row: number | null;
  name: string;
  reason: string;
};

export type FundReprocessResult = {
  mode: "dry-run" | "apply";
  reports: number;
  reportsChanged: number;
  rowsChanged: number;
  changes: FundReprocessChange[];
  needsReview: FundReprocessReviewItem[];
};

/** BUG-110: one report «بازخوانی کامل» rebuilds (or would, in a dry run). Values are rial. */
export type FundRebuildItem = {
  reportId: string;
  fundName: string;
  month: string | null;
  linesBefore: number;
  linesAfter: number;
  valueBefore: number;
  valueAfter: number;
  depositsBefore: number;
  depositsAfter: number;
  sheetsAdded: string[];
  newIssueCodes: string[];
  newReportId: string | null;
};

export type FundRebuildResult = {
  mode: "dry-run" | "apply";
  reports: number;
  reportsChanged: number;
  items: FundRebuildItem[];
  needsReview: FundReprocessReviewItem[];
};

const json = (method: string, body: unknown): RequestInit => ({
  method,
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify(body),
});

/** Change unresolved-backfill: one stored name the backfill matched (or would match, in a dry run). */
export interface FundBackfillMatched {
  name: string;
  rule: string;
  symbol: string;
  tradingInstrumentId: string;
  lines: number;
  snapshotRows: number;
}

/** A stored name left to the admin, with why and the candidate symbols. */
export interface FundBackfillReview {
  name: string;
  reason: string;
  candidates: string[];
  lines: number;
  /** One line per candidate: «symbol · name · ISIN». */
  candidateDetails?: string[] | null;
  /** The catalog rows behind the candidates; the admin may pick one. */
  candidateInstruments?: FundInstrumentRef[] | null;
}

/** Change manual-choices: one admin choice for a stored name — a symbol, or «نماد بورسی ندارد». */
export interface FundSymbolChoice {
  name: string;
  tradingInstrumentId: string | null;
  noListedSymbol: boolean;
}

export interface FundSymbolChoicesResult {
  applied: FundBackfillMatched[];
  noListedSymbol: string[];
  rejected: { name: string; reason: string }[];
  busy: boolean;
  message?: string | null;
}

export interface FundSymbolBackfillReport {
  applied: boolean;
  ranAtUtc: string;
  ruleCounts: Record<string, number>;
  skippedNoListedSymbol: number;
  statusFixedRows: number;
  matched: FundBackfillMatched[];
  needsReview: FundBackfillReview[];
  /** Names the admin unticked and the run left out. */
  excluded?: string[] | null;
}

export const fundPortfolioAdminApi = {
  /** Change unresolved-backfill: a dry run (apply false) or the real run; 409 BACKFILL_RUNNING while another apply runs. */
  symbolBackfill: (apply: boolean, excludedNames: string[] = []) =>
    financialCopilotApi<FundSymbolBackfillReport>(
      "/api/v1/admin/fund-portfolio-imports/symbol-backfill",
      json("POST", { apply, excludedNames }),
    ),
  /** Change manual-choices: at most 1,000 choices; 409 BACKFILL_RUNNING while an apply runs. */
  symbolChoices: (choices: FundSymbolChoice[]) =>
    financialCopilotApi<FundSymbolChoicesResult>(
      "/api/v1/admin/fund-portfolio-imports/symbol-backfill/choices",
      json("POST", { choices }),
    ),
  preview: (file: File) => {
    const form = new FormData();
    form.append("file", file);
    return financialCopilotApi<FundImportPreview>("/api/v1/admin/fund-portfolio-imports/preview", {
      method: "POST",
      body: form,
    });
  },
  /** Change fund-selection-by-symbol: same-month report and previous-month checks for the chosen fund (null: new fund). */
  fundContext: (previewId: string, fundId: string | null) =>
    financialCopilotApi<FundImportFundContext>(
      `/api/v1/admin/fund-portfolio-imports/${encodeURIComponent(previewId)}/fund-context${
        fundId ? `?fundId=${encodeURIComponent(fundId)}` : ""
      }`,
    ),
  confirm: (previewId: string, body: FundImportConfirmBody) =>
    financialCopilotApi<FundImportConfirmResult>(
      `/api/v1/admin/fund-portfolio-imports/${encodeURIComponent(previewId)}/confirm`,
      json("POST", body),
    ),
  /** Change unlisted-funds: Codal symbols kept as a fund's symbol by older Codal runs (dry-run unless apply is true). */
  unlistedFundCleanup: (apply: boolean) =>
    financialCopilotApi<UnlistedFundCleanupReport>(
      "/api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup",
      json("POST", { apply }),
    ),
  /** Change portfolio-accuracy: re-derives stored reports (dry-run unless apply is true). */
  reprocess: (apply: boolean) =>
    financialCopilotApi<FundReprocessResult>(
      "/api/v1/admin/fund-portfolio-imports/reprocess",
      json("POST", { apply }),
    ),
  /** BUG-110: «بازخوانی کامل» of stored reports (dry-run unless apply is true). */
  rebuild: (apply: boolean) =>
    financialCopilotApi<FundRebuildResult>(
      "/api/v1/admin/fund-portfolio-imports/rebuild",
      json("POST", { apply }),
    ),
  funds: () => financialCopilotApi<FundAdminSummary[]>("/api/v1/admin/funds"),
  fund: (fundId: string) =>
    financialCopilotApi<FundAdminDetail>(`/api/v1/admin/funds/${encodeURIComponent(fundId)}`),
  updateFund: (
    fundId: string,
    body: { tradingInstrumentId: string | null; officialName: string | null; aliases: string[] },
  ) =>
    financialCopilotApi<FundIdentity>(
      `/api/v1/admin/funds/${encodeURIComponent(fundId)}`,
      json("PUT", body),
    ),
  /** Change delete-report: deletes one stored report and every row of it (204). */
  deleteReport: (fundId: string, reportId: string) =>
    financialCopilotApi<void>(
      `/api/v1/admin/funds/${encodeURIComponent(fundId)}/reports/${encodeURIComponent(reportId)}`,
      { method: "DELETE" },
    ),
  searchInstruments: (query: string, kind: FundInstrumentSearchKind, limit = 10) =>
    financialCopilotApi<FundInstrumentRef[]>(
      `/api/v1/admin/fund-portfolio-instruments?query=${encodeURIComponent(query)}&kind=${kind}&limit=${limit}`,
    ),
};
