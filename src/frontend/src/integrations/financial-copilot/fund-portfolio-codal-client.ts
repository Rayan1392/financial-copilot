import { financialCopilotApi } from "./api-client";

// Change 179 «codal-fetch» — «دریافت از کدال»: the server fetches the funds' monthly portfolio workbooks from Codal.

export type CodalFetchRunStatus =
  | "Queued"
  | "Running"
  | "Succeeded"
  /** BUG-104: reached the end, but some symbols, letters or files failed; the next run retries them. */
  | "PartialSuccess"
  | "Failed"
  | "Abandoned";

export type CodalFetchOutcome =
  | "Imported"
  | "Replaced"
  | "AlreadyImported"
  | "MonthExists"
  | "FundNotDetected"
  | "FundNotRegistered"
  | "ImportRefused"
  | "DownloadFailed"
  /** BUG-104: the letter search of one Codal symbol failed (no letter, no month). */
  | "LettersUnavailable"
  /** BUG-104: the attachments page of one letter failed (no attachment). */
  | "AttachmentsUnavailable"
  /** Change «codal-fetch-skip-stored»: the letter's fund and period were already stored; nothing was asked from Codal. */
  | "AlreadyStored";

export type CodalFetchRun = {
  id: string;
  status: CodalFetchRunStatus;
  requestedBy: string;
  fundId: string | null;
  monthsBack: number;
  createdAtUtc: string;
  startedAtUtc: string | null;
  finishedAtUtc: string | null;
  failureMessage: string | null;
  lettersSeen: number;
  attachmentsSeen: number;
  /** Change «funds-table-redesign»: the Codal symbol and month being read now (null when the run is not reading one). */
  currentCodalSymbol?: string | null;
  currentPeriodEndJalali?: string | null;
  /** How many Codal symbols the run covers and how many are done. */
  symbolsTotal?: number;
  symbolsDone?: number;
  /** Change «codal-fetch-skip-stored»: pages of Codal's portfolio list read (runs over all funds). */
  pagesRead?: number;
};

export type CodalFetchItem = {
  id: string;
  tracingNo: number;
  attachmentId: string;
  codalSymbol: string;
  attachmentDescription: string;
  periodEndJalali: string;
  isCorrection: boolean;
  fundId: string | null;
  fundSymbol: string | null;
  outcome: CodalFetchOutcome;
  message: string | null;
  reportId: string | null;
  revision: number | null;
  unresolvedCount: number | null;
  letterUrl: string | null;
  createdAtUtc: string;
};

export type CodalFetchRunView = { run: CodalFetchRun; items: CodalFetchItem[] };

export type CodalFund = {
  fundId: string;
  symbol: string | null;
  codalSymbol: string | null;
  effectiveCodalSymbol: string | null;
};

/** Change «codal-fetch-schedule»: the automatic daily run (Jalali days, Tehran hour). */
export type CodalSchedule = {
  enabled: boolean;
  firstDay: number;
  lastDay: number;
  hourTehran: number;
};

/** The requester recorded on automatic runs. */
export const SCHEDULE_REQUESTER = "schedule";

const json = (method: string, body: unknown): RequestInit => ({
  method,
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify(body),
});

const base = "/api/v1/admin/fund-portfolio-codal";

export const fundPortfolioCodalApi = {
  start: (body: { fundId: string | null; monthsBack: number }) =>
    financialCopilotApi<CodalFetchRun>(`${base}/runs`, json("POST", body)),
  /** The latest run with its rows; null when no run was ever made (204). */
  latest: () => financialCopilotApi<CodalFetchRunView | null>(`${base}/runs/latest`),
  run: (runId: string) =>
    financialCopilotApi<CodalFetchRunView>(`${base}/runs/${encodeURIComponent(runId)}`),
  funds: () => financialCopilotApi<CodalFund[]>(`${base}/funds`),
  schedule: () => financialCopilotApi<CodalSchedule>(`${base}/schedule`),
  setCodalSymbol: (fundId: string, codalSymbol: string | null) =>
    financialCopilotApi<void>(
      `${base}/funds/${encodeURIComponent(fundId)}/codal-symbol`,
      json("PUT", { codalSymbol }),
    ),
};

export const isActiveRun = (run: CodalFetchRun | null | undefined) =>
  run?.status === "Queued" || run?.status === "Running";
