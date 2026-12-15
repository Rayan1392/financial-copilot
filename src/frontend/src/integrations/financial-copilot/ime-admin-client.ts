import { financialCopilotApi } from "./api-client";

// Feature 205 Slice A: «بورس کالا» admin page (api/v1/admin/ime). Enum values arrive as their C# names.
// Money values are in thousand rial, as the IME source reports them.

export type ImeProducerStatus = "Unmapped" | "Mapped" | "Conflict";

/** Physical floors («آمار معاملات فیزیکی») or the export floor («آمار معاملات صادراتی»). */
export type ImeMarket = "Physical" | "Export";

export type ImeMappedCompany = {
  companyId: string;
  name: string;
  companySymbol: string | null;
  providerName: string;
  externalCompanyId: string;
};

export type ImeProducerListItem = {
  id: string;
  code: string;
  displayName: string;
  status: ImeProducerStatus | string;
  lastSymbol: string | null;
  firstSeenAt: string;
  lastSeenAt: string;
  company: ImeMappedCompany | null;
  soldValueLast90DaysThousandRial: number;
  tradesLast90Days: number;
  suggestionCount: number;
};

export type ImeProducerListPage = {
  total: number;
  page: number;
  pageSize: number;
  items: ImeProducerListItem[];
};

export type ImeCompanyCandidate = ImeMappedCompany & { tseSymbol: string | null };

export type ImeProducerDetail = {
  producer: ImeProducerListItem;
  names: {
    sourceName: string;
    normalizedName: string;
    accepted: boolean;
    firstSeenAt: string;
    lastSeenAt: string;
  }[];
  mappings: {
    id: string;
    company: ImeMappedCompany;
    isActive: boolean;
    source: string;
    mappedBy: string;
    mappedAt: string;
    updatedBy: string | null;
    updatedAt: string | null;
  }[];
  reviews: {
    decision: string;
    actor: string;
    note: string | null;
    at: string;
    acceptedNames: string[];
  }[];
  products: {
    symbol: string;
    goodsName: string | null;
    unit: string | null;
    lastTradeDate: string;
    trades: number;
    soldQuantity: number;
    soldValueThousandRial: number;
  }[];
  suggestions: ImeCompanyCandidate[];
};

export type ImeImportRequest = {
  id: string;
  market?: ImeMarket;
  kind: string;
  from: string;
  to: string;
  status: string;
  requestedBy: string;
  startedAt: string;
  finishedAt: string | null;
  attempts: number;
  httpStatus: number | null;
  durationMs: number;
  rowsReceived: number;
  rowsRejected: number;
  rowsInserted: number;
  rowsExisting: number;
  mappedRows: number;
  unmappedRows: number;
  conflictRows: number;
  mismatchRows: number;
  rawBodyBytes: number | null;
  rawBodyKept: boolean;
  error: string | null;
};

export type ImeBackfillRun = {
  id: string;
  market?: ImeMarket;
  status: "Running" | "CancelRequested" | "Cancelled" | "Completed" | "Failed" | string;
  fromYearMonth: number;
  toYearMonth: number;
  requestedBy: string;
  requestedAt: string;
  finishedAt: string | null;
  monthsDone: number;
  monthsFailed: number;
  monthsRemaining: number;
  rowsInserted: number;
  retryAfter: string | null;
  error: string | null;
};

export type ImeBackfillMonth = {
  market?: ImeMarket;
  yearMonth: number;
  status: "Pending" | "Done" | "Failed" | string;
  attempts: number;
  rowsReceived: number;
  rowsInserted: number;
  finishedAt: string | null;
  error: string | null;
};

export type ImeDayCount = {
  tradeDate: string;
  rows: number;
  soldRows: number;
  soldValueThousandRial: number;
  mappedValueThousandRial: number;
};

export type ImeCoverage = {
  coverage: {
    firstTradeDate: string | null;
    lastTradeDate: string | null;
    lastSuccessfulScheduledDay: string | null;
    totalTrades: number;
    producers: number;
    mappedProducers: number;
    conflictProducers: number;
    lastDays: ImeDayCount[];
    recentRequests: ImeImportRequest[];
    backfillRuns: ImeBackfillRun[];
    backfillMonths: ImeBackfillMonth[];
    topUnmappedProducers: ImeProducerListItem[];
  };
  scheduleEnabled: boolean;
  exportScheduleEnabled?: boolean;
  backfillEnabled: boolean;
  afternoonRead: string;
  morningRead: string;
  rawBodyRetentionDays: number;
};

export type ImeImportResult = {
  requestId: string;
  status: string;
  counts: {
    rowsReceived: number;
    rowsInserted: number;
    rowsExisting: number;
    rowsRejected: number;
  };
  error: string | null;
};

const base = "/api/v1/admin/ime";
const json = { "Content-Type": "application/json" };

export function listImeProducers(filter: {
  status?: ImeProducerStatus;
  search?: string;
  page: number;
  pageSize: number;
}): Promise<ImeProducerListPage> {
  const query = new URLSearchParams({
    page: String(filter.page),
    pageSize: String(filter.pageSize),
  });
  if (filter.status) query.set("status", filter.status);
  if (filter.search?.trim()) query.set("search", filter.search.trim());
  return financialCopilotApi<ImeProducerListPage>(`${base}/producers?${query}`);
}

export function getImeProducer(id: string): Promise<ImeProducerDetail> {
  return financialCopilotApi<ImeProducerDetail>(`${base}/producers/${encodeURIComponent(id)}`);
}

export function searchImeCompanies(q: string): Promise<ImeCompanyCandidate[]> {
  return financialCopilotApi<ImeCompanyCandidate[]>(
    `${base}/company-candidates?q=${encodeURIComponent(q.trim())}`,
  );
}

export function mapImeProducer(id: string, companyId: string): Promise<unknown> {
  return financialCopilotApi(`${base}/producers/${encodeURIComponent(id)}/mapping`, {
    method: "PUT",
    headers: json,
    body: JSON.stringify({ companyId }),
  });
}

export type ImeBulkSuggestion = { producer: ImeProducerListItem; company: ImeCompanyCandidate };

export type ImeBulkMappingResult = {
  done: number;
  failed: number;
  results: {
    producerId: string;
    outcome: string;
    error: string | null;
    reResolvedTrades: number;
  }[];
};

/** The most mappings one bulk request may carry (server limit). */
export const IME_BULK_MAPPING_LIMIT = 100;

export function listImeBulkSuggestions(): Promise<ImeBulkSuggestion[]> {
  return financialCopilotApi<ImeBulkSuggestion[]>(`${base}/bulk-suggestions?limit=500`);
}

export function bulkMapImeProducers(
  items: { producerId: string; companyId: string }[],
): Promise<ImeBulkMappingResult> {
  return financialCopilotApi<ImeBulkMappingResult>(`${base}/bulk-mapping`, {
    method: "POST",
    headers: json,
    body: JSON.stringify({ items }),
  });
}

export function disableImeMapping(id: string): Promise<unknown> {
  return financialCopilotApi(`${base}/producers/${encodeURIComponent(id)}/mapping`, {
    method: "DELETE",
  });
}

export function reviewImeConflict(
  id: string,
  decision: "SameProducer" | "DifferentProducer",
  note?: string,
): Promise<unknown> {
  return financialCopilotApi(`${base}/producers/${encodeURIComponent(id)}/conflict-review`, {
    method: "POST",
    headers: json,
    body: JSON.stringify({ decision, note: note?.trim() || null }),
  });
}

export function getImeCoverage(): Promise<ImeCoverage> {
  return financialCopilotApi<ImeCoverage>(`${base}/coverage`);
}

/** Shamsi dates yyyy/MM/dd; at most 31 days, not after today. */
export function importImeTrades(
  fromShamsi: string,
  toShamsi: string,
  market: ImeMarket = "Physical",
): Promise<ImeImportResult> {
  return financialCopilotApi<ImeImportResult>(`${base}/import`, {
    method: "POST",
    headers: json,
    body: JSON.stringify({ fromShamsi, toShamsi, market }),
  });
}

/** fromYearMonth yyyyMM (Shamsi); default last month. */
export function startImeBackfill(
  fromYearMonth?: number,
  market: ImeMarket = "Physical",
): Promise<unknown> {
  return financialCopilotApi(`${base}/backfill`, {
    method: "POST",
    headers: json,
    body: JSON.stringify({ fromYearMonth: fromYearMonth ?? null, market }),
  });
}

export function cancelImeBackfill(id: string): Promise<unknown> {
  return financialCopilotApi(`${base}/backfill/${encodeURIComponent(id)}`, { method: "DELETE" });
}

// ---- Feature 205 Slice B: monthly sales preview (money in thousand rial) ----

export type ImeEstimateBlock =
  | "None"
  | "NoImeSales"
  | "TooFewElapsedTradingDays"
  | "TooFewCalibrationMonths"
  | "UnstableShare";

export type ImeCalibrationMonth = {
  yearMonth: number;
  imeValue: number;
  codalSales: number;
  share: number;
};

export type ImeSalesPreview = {
  targetYearMonth: number;
  monthValue: number;
  elapsedTradingDays: number;
  projectedValue: number | null;
  calibrationUsed: ImeCalibrationMonth[];
  medianShare: number | null;
  minShare: number | null;
  maxShare: number | null;
  estimate: { low: number; mid: number; high: number } | null;
  block: ImeEstimateBlock;
};

export type ImeSalesPreviewRow = {
  company: ImeMappedCompany;
  spotValue: number;
  exportValue: number;
  forwardValue: number;
  matchingValue: number;
  companyTradingDays: number;
  preview: ImeSalesPreview;
  codalSales: number | null;
  estimateErrorPercent: number | null;
};

export type ImeSalesPreviewPage = {
  yearMonth: number;
  monthClosed: boolean;
  elapsedTradingDays: number;
  previousMonthTradingDays: number;
  rows: ImeSalesPreviewRow[];
};

export type ImePeriodComparison = {
  yearMonth: number;
  tradingDaysCompared: number;
  wholeMonthUsed: boolean;
  value: number;
  quantity: number;
  valueChangePercent: number | null;
};

export type ImeCompanyMonth = {
  companyId: string;
  yearMonth: number;
  group: "Spot" | "Forward" | "Export" | "Other";
  valueThousandRial: number;
  matchingValueThousandRial: number;
  quantity: number;
  unit: string | null;
  averagePriceThousandRial: number | null;
  tradingDays: number;
  trades: number;
  offeredQuantity: number;
};

export type ImeSalesPreviewDetail = {
  month: ImeSalesPreviewPage;
  row: ImeSalesPreviewRow;
  versusPreviousMonth: ImePeriodComparison | null;
  versusSameMonthLastYear: ImePeriodComparison | null;
  history: ImeCompanyMonth[];
  codalHistory: Record<string, number>;
};

/** yearMonth yyyyMM (Shamsi); default this month. */
export function getImeSalesPreview(yearMonth?: number): Promise<ImeSalesPreviewPage> {
  const query = yearMonth ? `?yearMonth=${yearMonth}` : "";
  return financialCopilotApi<ImeSalesPreviewPage>(`${base}/preview${query}`);
}

export function getImeCompanyPreview(
  companyId: string,
  yearMonth: number,
): Promise<ImeSalesPreviewDetail> {
  return financialCopilotApi<ImeSalesPreviewDetail>(
    `${base}/preview/${encodeURIComponent(companyId)}?yearMonth=${yearMonth}`,
  );
}

export function rebuildImeMonthlySales(): Promise<{ months: number }> {
  return financialCopilotApi<{ months: number }>(`${base}/monthly-sales/rebuild`, {
    method: "POST",
  });
}

// Feature 208 Slice A: a company's IME product prices (api/v1/admin/ime/product-prices). Prices arrive in toman per
// ton for rial lines (export lines in their own currency); quantities in tons when the source unit is ton or kg.

export type ImePriceBucket = "Cash" | "Credit" | "Forward" | "Export" | "Other";

export type ImePricePoint = {
  from: string;
  to: string;
  yearMonth: number;
  price: number | null;
  basePrice: number | null;
  minPrice: number | null;
  maxPrice: number | null;
  competitionPercent: number | null;
  demandToSupply: number | null;
  soldQuantity: number;
  offeredQuantity: number;
  valueThousandRial: number;
  trades: number;
};

export type ImePriceSeries = {
  bucket: ImePriceBucket;
  sourceUnit: string | null;
  currency: string | null;
  priceUnit: string;
  quantityUnit: string;
  days: ImePricePoint[];
  months: ImePricePoint[];
};

export type ImeProductGroup = {
  key: string;
  label: string;
  names: string[];
  valueThousandRial: number;
  lastTradeDate: string | null;
};

export type ImeProductPriceResult = {
  status: "Ok" | "CompanyNotFound" | "NoGoods" | "ProductNotFound";
  company: ImeMappedCompany | null;
  from: string;
  to: string;
  products: ImeProductGroup[];
  product: ImeProductGroup | null;
  goodsNames: string[];
  series: ImePriceSeries[];
};

export function getImeProductPrices(query: {
  symbol: string;
  product?: string;
  fromShamsi?: string;
  toShamsi?: string;
}): Promise<ImeProductPriceResult> {
  const params = new URLSearchParams({ symbol: query.symbol });
  if (query.product) params.set("product", query.product);
  if (query.fromShamsi) params.set("fromShamsi", query.fromShamsi);
  if (query.toShamsi) params.set("toShamsi", query.toShamsi);
  return financialCopilotApi<ImeProductPriceResult>(`${base}/product-prices?${params.toString()}`);
}
