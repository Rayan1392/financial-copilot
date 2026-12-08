import { financialCopilotApi } from "./api-client";

// Feature 181 — TSETMC major shareholders (≥1%) for data admins (DataAdmin policy).
// Backend: src/backend/FinancialCopilot.API/Controllers/AdminShareholdersController.cs.

const ROOT = "/api/v1/admin/tsetmc/shareholders";

/**
 * A TSETMC instrument code. Codes have up to 17 digits, more than a JavaScript number holds exactly, so the API sends
 * them as strings and the page never turns them into numbers.
 */
export type InstrumentCode = string;

export type ShareholderRunStatus =
  | "Queued"
  | "Running"
  | "Completed"
  | "Aborted"
  | "Abandoned"
  | "Failed"
  | "NoNewData"
  | "CheckFailed"
  /** Change «partial-publication»: a newer list seen, published too recently to read. */
  | "Settling";

export type ShareholderRun = {
  id: string;
  /** `Verify`: the morning re-read; `Repair`: an admin's re-read of given sessions (change «partial-publication»). */
  trigger: "Scheduled" | "Manual" | "Verify" | "Repair";
  /** `Backfill`: lists of earlier days (change «history-backfill»), for all symbols or the one in `instrumentCode`. */
  scope: "AllSymbols" | "SingleSymbol" | "Backfill";
  instrumentCode: InstrumentCode | null;
  /** The schedule slot a scheduled run belongs to. */
  slot: string | null;
  requestedBy: string;
  status: ShareholderRunStatus;
  /** Dates are yyyy-MM-dd (Gregorian). */
  publishedFor: string | null;
  afterSession: string | null;
  planned: number;
  processed: number;
  changed: number;
  unchanged: number;
  empty: number;
  refused: number;
  failed: number;
  rowsDropped: number;
  /** Change «dated-daily-read»: shares whose list for the published date was not out yet. */
  waiting?: number;
  requestedAt: string;
  startedAt: string | null;
  completedAt: string | null;
  lastError: string | null;
  /** Change «partial-publication»: set for a `Repair` run. */
  repair?: ShareholderRepair | null;
};

export type ShareholderRepairSessionResult = {
  session: string;
  inserted: number;
  replaced: number;
  removed: number;
  unchanged: number;
  waiting: number;
  empty: number;
  failed: number;
  checks: {
    /** Sent as a JSON number; read it for display only (codes can exceed exact JavaScript numbers). */
    instrumentCode: number;
    symbol: string;
    outcome: string;
    action: string;
    holders: { name: string; shares: number; percent: number }[];
  }[];
};

export type ShareholderRepair = {
  sessions: string[];
  dryRun: boolean;
  results: ShareholderRepairSessionResult[];
};

export type ShareholderStatus = {
  enabled: boolean;
  scheduleEnabled: boolean;
  /** «Saturday 19:00», Tehran time. */
  scheduleTehran: string[];
  nextAttempt: string | null;
  lastPublishedFor: string | null;
  lastAfterSession: string | null;
  activeRun: ShareholderRun | null;
  recentRuns: ShareholderRun[];
  /** The active backfill, else the one asked for last; null when there was none. */
  backfill: ShareholderBackfill | null;
  /** How many shares an all-symbols backfill reads (for the estimate). */
  ordinaryShares: number;
  delayBetweenRequestsMilliseconds: number;
  backfillMaxDays: number;
  /** Change «schedule-retry»: minutes between tries after a moment found nothing new, until 24:00; 0 when off. */
  scheduleRetryMinutes?: number;
};

/** Change «history-backfill»: a read of the lists of earlier days. */
export type ShareholderBackfill = {
  run: ShareholderRun;
  /** The first day asked for, yyyy-MM-dd (Gregorian). */
  from: string;
  /** The cursor: instruments up to this code are done. */
  lastInstrumentCode: InstrumentCode | null;
  /** How often the run was queued again after its worker vanished. */
  attempts: number;
  snapshotsStored: number;
};

export type ShareholderInstrument = {
  instrumentCode: InstrumentCode;
  symbol: string;
  name: string;
  isin: string;
};

export type ShareholderHolder = { name: string; shares: number; percent: number };

export type HolderChangeKind = "Entered" | "Left" | "Increased" | "Decreased" | "Unchanged";

export type ShareholderChange = {
  name: string;
  kind: HolderChangeKind;
  previousShares: number | null;
  currentShares: number | null;
  previousPercent: number | null;
  currentPercent: number | null;
};

export type InstrumentShareholders = {
  instrumentCode: InstrumentCode;
  symbol: string;
  name: string;
  observedOn: string | null;
  fetchedAt: string | null;
  totalPercent: number;
  holders: ShareholderHolder[];
  previousObservedOn: string | null;
  changes: ShareholderChange[];
  snapshotDates: string[];
  /** Change 181 «latest-session-date»: the latest day the newest list is known to hold; null when none is stored. */
  asOf: string | null;
  /** True: `asOf` is a session («پس از معاملات …»); false: the day of a read. */
  asOfAfterSession: boolean;
  /** The day the newest list started. */
  listSince: string | null;
  /** False: a later session read the list unchanged, and `changes` shows no change. */
  changedOnLatestSession: boolean;
};

export type ShareholderReadOutcome = "Changed" | "Unchanged" | "Empty" | "Refused" | "Failed";

export type SingleShareholderSync = {
  outcome: ShareholderReadOutcome;
  error: string | null;
  observedOn: string;
  run: ShareholderRun;
  instrument: InstrumentShareholders;
};

export function getShareholderStatus() {
  return financialCopilotApi<ShareholderStatus>(`${ROOT}/status`);
}

/** Queues a run for all symbols, or returns the run already queued or running. */
export function queueShareholdersForAllSymbols() {
  return financialCopilotApi<ShareholderRun>(`${ROOT}/sync`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({}),
  });
}

/** Reads one symbol from TSETMC now. */
export function syncShareholdersForSymbol(instrumentCode: InstrumentCode) {
  return financialCopilotApi<SingleShareholderSync>(`${ROOT}/sync`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ instrumentCode }),
  });
}

export function searchShareholderInstruments(query: string, limit = 8) {
  const params = new URLSearchParams({ query, limit: String(limit) });
  return financialCopilotApi<ShareholderInstrument[]>(`${ROOT}/instruments?${params}`);
}

export function getInstrumentShareholders(instrumentCode: InstrumentCode) {
  return financialCopilotApi<InstrumentShareholders>(
    `${ROOT}/${encodeURIComponent(instrumentCode)}`,
  );
}

/** Queues a backfill of `days` days for all symbols or one, or returns the backfill already queued or running. */
export function startShareholderBackfill(days: number, instrumentCode?: InstrumentCode) {
  return financialCopilotApi<ShareholderBackfill>(`${ROOT}/backfill`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(instrumentCode ? { days, instrumentCode } : { days }),
  });
}

export function stopShareholderBackfill(runId: string) {
  return financialCopilotApi<ShareholderBackfill>(
    `${ROOT}/backfill/${encodeURIComponent(runId)}/stop`,
    { method: "POST" },
  );
}

/** Continues a stopped or abandoned backfill after its cursor. */
export function resumeShareholderBackfill(runId: string) {
  return financialCopilotApi<ShareholderBackfill>(
    `${ROOT}/backfill/${encodeURIComponent(runId)}/resume`,
    { method: "POST" },
  );
}
