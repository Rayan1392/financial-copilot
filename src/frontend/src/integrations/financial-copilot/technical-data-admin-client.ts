import { financialCopilotApi } from "./api-client";

// Feature 199 phase 0: «پوشش داده تکنیکال» (api/v1/admin/technical-data). Enum values arrive as their C# names.

export type UniverseClass =
  | "Excluded"
  | "Share"
  | "EquityFund"
  | "CommodityFund"
  | "UnclassifiedFund"
  | "Index";

export type CoverageGroup = {
  universeClass: UniverseClass | string;
  marketCode: string;
  instrumentKind: string;
  isinPrefix: string;
  instruments: number;
  active: number;
  eligible: number;
  atLeast1Year: number;
  atLeast2Years: number;
  atLeast4Years: number;
  atLeast5Years: number;
  bars: number;
  ohlcCompletePercent: number;
  defectPercent: Record<string, number>;
  factPercent: Record<string, number>;
  dailyAllVotes: number;
  dailyGaugeRuleMet: number;
  weeklyAllVotes: number;
  weeklyGaugeRuleMet: number;
  medianDailyVotes: number;
  medianWeeklyVotes: number;
};

export type VoteAvailability = {
  vote: string;
  group: "Oscillator" | "MovingAverage" | string;
  minimumBars: number;
  dailyInstruments: number;
  weeklyInstruments: number;
};

export type InstrumentCoverage = {
  insCode: number;
  symbol: string;
  groupKey: string;
  universeClass: UniverseClass | string;
  isActive: boolean;
  eligible: boolean;
  firstDate: string;
  lastDate: string;
  bars: number;
  years: number;
  missingOhlcBars: number;
  dailyVotes: number;
  weeklyVotes: number;
  dailyGaugeRuleMet: boolean;
  weeklyGaugeRuleMet: boolean;
  dailyMissingVotes: string[];
  weeklyMissingVotes: string[];
};

/** BUG-158 dry run: what the base-price adjustment switch would change, per class and market. */
export type AdjustmentComparisonReport = {
  instruments: number;
  instrumentsChanged: number;
  failed: number;
  groups: {
    universeClass: string;
    marketCode: string;
    instruments: number;
    instrumentsChanged: number;
    derivedBoundaries: number;
    confirmedBoundaries: number;
    publishedBoundaries: number;
    provisionalBoundaries: number;
    /** Base price raised above the previous close (an exchange correction), applied too. */
    raisedBoundaries?: number;
    unsupportedPublished: number;
    bars: number;
    barsWithoutYesterday: number;
  }[];
  largestChanges: {
    insCode: number;
    symbol: string;
    universeClass: string;
    changedBars: number;
    largestChangePercent: number;
    largestChangeDate: string | null;
    baseGapBoundaries: number;
    unsupported: number;
  }[];
};

export type TechnicalCoverageReport = {
  generatedAt: string;
  instrumentsBuilt: number;
  votes: number;
  groups: CoverageGroup[];
  voteAvailability: VoteAvailability[];
  adjustmentEvents: Record<string, number>;
  derivedAdjustments?: AdjustmentComparisonReport | null;
  calendar: {
    weekdaysRead: number;
    tradingDays: number;
    holidays: number;
    firstDay: string | null;
    lastDay: string | null;
    /** Runs of ≥ 5 Saturday–Wednesday holidays (e.g. the war closure), to check against the real calendar. */
    longClosures?: { from: string; to: string; weekdays: number }[];
    /** Saturday–Wednesday dates with no calendar row. */
    missingWeekdays?: number;
  };
  insCodeLinks: Record<string, number>;
  recentBackfillRuns: BackfillRun[];
  instruments: InstrumentCoverage[];
};

export type TechnicalCoverageStatus = {
  running: boolean;
  progress: { instrumentsDone: number; instrumentsTotal: number } | null;
  report: TechnicalCoverageReport | null;
  error: string | null;
};

export type BackfillRun = {
  id: string;
  status: string;
  dryRun: boolean;
  fillMissingOhlc: boolean;
  replaceIndexValues: boolean;
  from: string;
  to: string;
  cursor: string | null;
  requestedBy: string;
  requestedAt: string;
  startedAt: string | null;
  finishedAt: string | null;
  datesProcessed: number;
  tradingDays: number;
  holidays: number;
  failedDates: number;
  tradeRowsInserted: number;
  indexRowsInserted: number;
};

export type InsCodeLinkStatus = "Proposed" | "Confirmed" | "Rejected";

export type InsCodeLink = {
  id: string;
  symbol: string;
  oldInsCode: number;
  oldSource: string;
  oldFirstDay: string;
  oldLastDay: string;
  oldBars: number;
  oldLastClose: number;
  newInsCode: number;
  newSource: string;
  newFirstDay: string;
  newLastDay: string;
  newBars: number;
  newFirstYesterday: number | null;
  newFirstClose: number;
  gapCalendarDays: number;
  baseChangePercent: number | null;
  firstCloseChangePercent: number;
  evidence: "BasePriceMatches" | "PriceWithinJump" | string;
  status: InsCodeLinkStatus | string;
  proposedAt: string;
  lastScannedAt: string;
  stillProposedByLastScan: boolean;
  decidedAt: string | null;
  decidedBy: string | null;
  decisionNote: string | null;
};

export type InsCodeLinkScan = {
  spans: number;
  symbolsWithSeveralCodes: number;
  proposals: number;
  skippedOverlapping: number;
  skippedGapTooLong: number;
  skippedPriceDiscontinuous: number;
  saved: { added: number; refreshed: number; decidedUnchanged: number; noLongerProposed: number };
};

export type UniverseInstrument = {
  insCode: number;
  symbol: string;
  name: string;
  isin: string;
  marketCode: string;
  class: UniverseClass | string;
  exclusion: string;
  fundCategory: string | null;
  isEligible: boolean;
  /** Comma-separated flag names («TooFewTradingDays, NotTradingNow») or «None». */
  ineligibility: string;
  tradedDays: number;
  medianDailyValueRial: number;
  lastTradedDay: string | null;
  /** Longest untraded run in the window when it counts as a halt (left out of the traded-day count), else 0. */
  longestHaltMarketDays?: number;
  requiredTradedDays?: number;
};

export type UniverseClassSummary = {
  class: UniverseClass | string;
  instruments: number;
  active: number;
  eligible: number;
  ineligibility: Record<string, number>;
  medianValuePercentilesRial: Record<string, number>;
};

export type TechnicalUniverseReport = {
  asOf: string;
  settings: {
    windowMarketDays: number;
    minimumTradedDays: number;
    minimumMedianDailyValueRial: number;
    notTradingAfterMarketDays: number;
    haltMarketDays?: number;
    minimumTradedDaysAfterHalt?: number;
  };
  marketDaysInWindow: number;
  windowFirstDay: string | null;
  windowLastDay: string | null;
  catalogueInstruments: number;
  classes: UniverseClassSummary[];
  exclusions: Record<string, number>;
  instruments: UniverseInstrument[];
};

const base = "/api/v1/admin/technical-data";

export function getTechnicalUniverse(): Promise<TechnicalUniverseReport> {
  return financialCopilotApi<TechnicalUniverseReport>(`${base}/universe?includeInstruments=true`);
}

/** Null when no report was built since the API started (404). */
export async function getTechnicalCoverage(
  includeInstruments: boolean,
): Promise<TechnicalCoverageStatus | null> {
  try {
    return await financialCopilotApi<TechnicalCoverageStatus>(
      `${base}/coverage?includeInstruments=${includeInstruments}`,
    );
  } catch (error) {
    if (error && typeof error === "object" && "status" in error && error.status === 404)
      return null;
    throw error;
  }
}

export function startTechnicalCoverage(): Promise<unknown> {
  return financialCopilotApi(`${base}/coverage`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ includeInstruments: true }),
  });
}

export function listBackfillRuns(): Promise<BackfillRun[]> {
  return financialCopilotApi<BackfillRun[]>(`${base}/backfill`);
}

export function listInsCodeLinks(status?: InsCodeLinkStatus): Promise<InsCodeLink[]> {
  return financialCopilotApi<InsCodeLink[]>(
    `${base}/inscode-links${status ? `?status=${status}` : ""}`,
  );
}

export function scanInsCodeLinks(): Promise<InsCodeLinkScan> {
  return financialCopilotApi<InsCodeLinkScan>(`${base}/inscode-links/scan`, { method: "POST" });
}

export function decideInsCodeLink(id: string, confirm: boolean, note?: string): Promise<unknown> {
  return financialCopilotApi(
    `${base}/inscode-links/${encodeURIComponent(id)}/${confirm ? "confirm" : "reject"}`,
    {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ note: note?.trim() || null }),
    },
  );
}

export type BandSample = {
  date: string;
  insCode: number;
  symbol: string;
  refinement: boolean;
  yesterday: number | null;
  upper: number | null;
  lower: number | null;
  upPercent: number | null;
  downPercent: number | null;
  percent: number | null;
  error: string | null;
};

export type BandMarketResult = {
  market: string;
  references: {
    insCode: number;
    symbol: string;
    tradedDays: number;
    firstDay: string;
    lastDay: string;
  }[];
  periods: { from: string; to: string | null; percent: number }[];
  samples: number;
  irregularSamples: number;
  disagreements: number;
  failedCalls: number;
  sampleRows: BandSample[];
};

export type BandSamplingStatus = {
  running: boolean;
  error: string | null;
  report: {
    startedAt: string;
    finishedAt: string | null;
    from: string;
    to: string;
    callsMade: number;
    stoppedAtCallLimit: boolean;
    cancelled: boolean;
    markets: BandMarketResult[];
  } | null;
};

export type AppliedBandPeriod = {
  market: string;
  from: string;
  to: string | null;
  percent: number;
  appliedAt: string;
  appliedBy: string;
  source: string;
};

/** Null when no sampling ran since the API started (404). */
export async function getBandSampling(): Promise<BandSamplingStatus | null> {
  try {
    return await financialCopilotApi<BandSamplingStatus>(`${base}/band-sampling`);
  } catch (error) {
    if (error && typeof error === "object" && "status" in error && error.status === 404)
      return null;
    throw error;
  }
}

/** ETF band groups (owner 2026-12-15): leveraged, equity and commodity funds of the IRT1 and IRT3 markets. */
export const FUND_BAND_GROUPS = [
  "IRT1:LEV",
  "IRT1:EQ",
  "IRT1:COM",
  "IRT3:LEV",
  "IRT3:EQ",
  "IRT3:COM",
] as const;

export function startBandSampling(markets?: readonly string[]): Promise<unknown> {
  return financialCopilotApi(`${base}/band-sampling`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(markets ? { markets } : {}),
  });
}

export function listBandPeriods(): Promise<AppliedBandPeriod[]> {
  return financialCopilotApi<AppliedBandPeriod[]>(`${base}/band-periods`);
}

export function applyBandPeriods(markets?: string[]): Promise<unknown> {
  return financialCopilotApi(`${base}/band-periods/apply`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ markets: markets ?? null }),
  });
}

// Feature 199 phase 1 (C3): technical snapshot runs and one instrument's current snapshots.
export type TechnicalSnapshotRun = {
  id: string;
  asOf: string;
  trigger: string;
  status: string;
  instruments: number;
  written: number;
  unchanged: number;
  noBars: number;
  failed: number;
  signalsWritten: number;
  startedAt: string;
  finishedAt: string | null;
  error: string | null;
  failures: string[];
};

export type TechnicalSnapshotRow = {
  tradingDate: string;
  timeframe: "Daily" | "Weekly";
  basis: string;
  algorithmVersion: string;
  dataVersion: string;
  generation: number;
  summary: number | null;
  summaryLabel: string | null;
  summaryNeedle: boolean;
  oscillatorsPresent: number;
  oscillatorsApplicable: number;
  movingAveragesPresent: number;
  movingAveragesApplicable: number;
  eligible: boolean;
  haltMarketDays: number;
  createdAt: string;
  payload: unknown;
};

export function listSnapshotRuns(): Promise<{ running: boolean; runs: TechnicalSnapshotRun[] }> {
  return financialCopilotApi(`${base}/snapshots/runs`);
}

/** `historyDays` > 0 also builds the daily snapshots of that many earlier trading days (Feature 199 C2 history). */
/** `refresh` re-reads the TSETMC daily trades and rebuilds every analysed symbol's bars before its snapshots. */
export function startSnapshotRun(historyDays = 0, refresh = false): Promise<unknown> {
  const params = new URLSearchParams();
  if (historyDays > 0) params.set("historyDays", String(historyDays));
  if (refresh) params.set("refresh", "true");
  const query = params.size > 0 ? `?${params.toString()}` : "";
  return financialCopilotApi(`${base}/snapshots/run${query}`, { method: "POST" });
}

/** Null when nothing is stored for the instrument (404). */
export async function getInstrumentSnapshots(
  insCode: string,
): Promise<TechnicalSnapshotRow[] | null> {
  try {
    return await financialCopilotApi<TechnicalSnapshotRow[]>(
      `${base}/snapshots/${encodeURIComponent(insCode)}`,
    );
  } catch (error) {
    if (error && typeof error === "object" && "status" in error && error.status === 404)
      return null;
    throw error;
  }
}

export function rebuildInstrumentSnapshots(insCode: string): Promise<unknown> {
  return financialCopilotApi(`${base}/snapshots/${encodeURIComponent(insCode)}/rebuild`, {
    method: "POST",
  });
}
