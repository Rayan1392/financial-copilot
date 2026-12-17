import type { OptionUnderlyingsAnalysis } from "@/lib/chat/option-underlyings";
import type { SymbolAnswerScopeResponse } from "@/lib/chat/symbol-answer-scope";
import {
  optionSelectionFailureCode,
  type OptionSelectionAnalysis,
  type OptionSelectionChange,
  type OptionSelectionRecalculateResult,
} from "@/lib/chat/option-selection";
import { createServerFn } from "@tanstack/react-start";
import { z } from "zod";
import {
  FinancialCopilotApiError,
  financialCopilotServerApi,
  requireFinancialCopilotAuth,
} from "@/integrations/financial-copilot/api-client.server";
import { classifyApiFailure, type ChatFailure } from "@/lib/chat/chat-errors";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import type { BalanceSheetReportResult } from "@/components/app/balance-sheet-report/balance-sheet-report-types";
import type { CashFlowReportResult } from "@/components/app/cash-flow-report/cash-flow-report-types";
import type { ValuationGaugeCardsResult } from "@/lib/chat/valuation-gauges";
import type { OptionComparison } from "@/lib/chat/option-comparison";
import type { OptionAnalytics } from "@/lib/chat/option-analytics";
import {
  optionRefreshFailureCode,
  type OptionAnswerPayload,
  type OptionAnswerRefreshResult,
} from "@/lib/chat/option-answer-refresh";
import type { ProductionSalesTrend } from "@/lib/chat/production-sales-trend";
import {
  parseFundPortfolioCard,
  type FundPortfolioCard,
  type FundPortfolioMonthResult,
} from "@/lib/chat/fund-portfolio";
import type { FundHoldersCard } from "@/lib/chat/fund-holders";
import type { MajorShareholdersCard } from "@/lib/chat/major-shareholders";
import type { ShareholderHoldingsCard } from "@/lib/chat/shareholder-holdings";
import type { GreenValueBuyersCard } from "@/lib/chat/green-value-buyers";
import type { FundCategoryListCard } from "@/lib/chat/fund-category-list";
import type { GreenValuationRankingCard } from "@/lib/chat/green-valuation-ranking";
import type { SymbolComparisonCard } from "@/lib/chat/symbol-comparison";
import type { ImeMonthlyPreviewRow, ImeSalesPreviewCard } from "@/lib/chat/ime-sales-preview";
import type { ImeProductPriceCard } from "@/lib/chat/ime-product-price";
import type { TechnicalGauge, TechnicalOverviewCard } from "@/lib/chat/technical-overview";
import type { TechnicalScreenCard } from "@/lib/chat/technical-screen";
import type { TechnicalRadarCard } from "@/lib/chat/technical-radar";
import type { QuestionCatalog } from "@/lib/chat/question-catalog";
import { parseScreenPage, screenPageFailure, type ScreenPage } from "@/lib/chat/screen-paging";
import { parseTechnicalScreenCard } from "@/lib/chat/technical-screen";
import type { ScreenPageResult } from "@/components/app/screen-page-context";

/** Feature 213: what a conversation is about, for its icon in the list. */
export type ConversationKind =
  | "Symbol"
  | "Fund"
  | "Screener"
  | "Statements"
  | "Options"
  | "Market"
  | "Help"
  | "General";

export interface ChatThread {
  id: string;
  title: string;
  created_at: string;
  updated_at: string;
  /** Null for conversations stored before Feature 213 and for new empty ones. */
  kind?: ConversationKind | null;
}

export interface ChatMessage {
  id: string;
  role: "user" | "assistant";
  content: { text: string } | AssistantChatBlock;
  created_at: string;
}

/** Feature 178: the mistyped symbol an answer's company was read from. */
export interface EntityCorrection {
  typed: string;
  symbol: string;
  companyName: string;
}

/** Feature 178 slice 2: the rewritten question an answer was computed for. */
export interface QuestionRewrite {
  original: string;
  rewritten: string;
}

export interface AssistantChatBlock {
  message: string;
  intent: string;
  outcome?: string;
  outcomeReasonCode?: string;
  replyLanguage?: string;
  languageGuardApplied?: boolean;
  entityCorrection?: EntityCorrection | null;
  questionRewrite?: QuestionRewrite | null;
  confidence?: number;
  creditsUsed: number;
  /** Feature 185: the fund fair-use line under a fund answer, when the server sends one. */
  fundFairUseNote?: string;
  suggestedQuestions: string[];
  suggestedActions: SuggestedAction[];
  filters: Array<{ label: string; value: string }>;
  table?: ScannerTable;
  tableMetadataLabel?: string;
  monthlyActivityTrendResult?: MonthlyActivityTrendResult;
  monthlyProductComparisonResult?: MonthlyProductComparisonResult;
  monthlyProductTrendResult?: MonthlyProductTrendResult;
  symbolSnapshotResult?: SymbolSnapshotResult | null;
  /** Feature 159 change «standalone-valuation-gauge-cards»: typed P/E, P/S and equilibrium cards (live and history). */
  valuationGaugeCards?: ValuationGaugeCardsResult | null;
  /** Feature 168: the option comparison of one underlying (live and history). */
  optionComparison?: OptionComparison | null;
  /** Feature 170: one contract's figures or an underlying's volatility (live and history). */
  optionAnalytics?: OptionAnalytics | null;
  /** Change 077: monthly production and sales quantities, validated (live and history). */
  productionSalesTrend?: ProductionSalesTrend | null;
  /** Feature 179: the monthly portfolio card of one fund, validated (live and history). */
  fundPortfolio?: FundPortfolioCard | null;
  /** Feature 180: the funds that hold, entered, left, bought or sold one share, validated (live and history). */
  fundHolders?: FundHoldersCard | null;
  /** Feature 182: the major shareholders card; the text answer stays for Telegram and history. */
  majorShareholders?: MajorShareholdersCard | null;
  /** Change 182 «holder-holdings»: which shares a holder is a major shareholder of. */
  shareholderHoldings?: ShareholderHoldingsCard | null;
  /** Feature 184: funds with a net buy in all-green shares (P/E, P/S, equilibrium price). */
  greenValueBuyers?: GreenValueBuyersCard | null;
  /** Feature 187: the funds of one category («فهرست صندوق‌های درآمد ثابت»). */
  fundCategoryList?: FundCategoryListCard | null;
  /** Feature 190: today's all-green shares in an order («سه سهم سه‌سبز اول»). */
  greenValuationRanking?: GreenValuationRankingCard | null;
  /** Feature 212: two or three symbols side by side; null on an unknown shape. */
  symbolComparison?: SymbolComparisonCard | null;
  /** Feature 205 Slice C: a company's month on the commodity exchange; null on an unknown shape. */
  imeSalesPreview?: ImeSalesPreviewCard | null;
  /** Feature 208 Slice B: a product price trend or product list on the commodity exchange; null on an unknown shape. */
  imeProductPrice?: ImeProductPriceCard | null;
  /** Feature 199 phase 1 D2: the technical overview card of one symbol; null on an unknown shape. */
  technicalOverview?: TechnicalOverviewCard | null;
  /** Feature 199 phase 1 G2: the technical screen list; null on an unknown shape. */
  technicalScreen?: TechnicalScreenCard | null;
  /** Feature 210: how far a filter answer is opened; absent when it shows every row. */
  screenPage?: ScreenPage | null;
  /** Feature 199 phase 1 H: «رادار تکنیکال بازار»; null on an unknown shape. */
  technicalRadar?: TechnicalRadarCard | null;
  /** Feature 205 FR-10: the commodity-exchange row under the monthly sales chart. */
  imeMonthlyPreview?: ImeMonthlyPreviewRow | null;
  disclosureListingResult?: DisclosureListingResult;
  psVisualizationResult?: PsVisualizationResult;
  financialStatementAnalysisResult?: FinancialStatementAnalysisResult;
  financialStatementTableResult?: {
    quarterlyResult?: QuarterlyFinancialReportTableResult;
    balanceSheetReport?: BalanceSheetReportResult | null;
    cashFlowReport?: CashFlowReportResult | null;
  };
  /** Change «sol-deep-analysis-web-search»: the web sources an analysis consulted (also in saved answers). */
  sources?: ExternalSource[];
  /**
   * Change «sol-deep-analysis-web-search»: the backend price list, defaults and 163 offer of a fresh answer. Only the
   * live response carries it; a saved answer has none.
   */
  groundedAnalysis?: GroundedAnalysisHint;
  citations: Array<{
    symbolCode: string;
    metricCode: string;
    observedAt?: string;
    freshnessStatus: string;
  }>;
  orchestration?: {
    mode?: string;
    workflowVersion?: string;
    providerSelection?: string;
    providerFallbackOccurred?: boolean;
    correlationId?: string;
  };
}

export type AnalysisDepth = "simple" | "deep";

/** The analysis choice a client sends. There is deliberately no amount: the backend is the only price source. */
export interface AnalysisOptions {
  depth: AnalysisDepth;
  webSearch: boolean;
  /** The version of the price list the client showed; the backend refuses an old one without charging. */
  pricingVersion?: string;
}

export interface GroundedAnalysisPrice {
  depth: AnalysisDepth;
  webSearch: boolean;
  credits: number;
}

export interface GroundedAnalysisOfferHint {
  offerId: string;
  symbol: string;
  expiresAt: string;
  /** Whether the balance covers the default tier; the confirmation still checks the chosen one. */
  sufficientBalance: boolean;
  confirmActionId: string;
  cancelActionId: string;
}

export interface GroundedAnalysisHint {
  /** The next question about this answer's report may be answered by an analysis at these prices. */
  available: boolean;
  pricingVersion: string;
  prices: GroundedAnalysisPrice[];
  defaultDepth: AnalysisDepth;
  defaultWebSearch: boolean;
  unlimited: boolean;
  offer?: GroundedAnalysisOfferHint | null;
  useReportDefaults?: boolean;
}

export interface ExternalSource {
  id: string;
  title: string;
  url: string;
  publishedAt: string;
}

export interface DisclosureListingResult {
  items: Array<{
    disclosureId: string;
    symbol?: string;
    companyName?: string;
    type: string;
    title: string;
    publishedAt?: string;
    reportingPeriodEnd?: string;
    reportingPeriodType?: string;
    receivedAt: string;
    providerName: string;
    isRevised: boolean;
    isComposing: boolean;
  }>;
  page: number;
  totalPages: number;
  hasPreviousPage: boolean;
  hasNextPage: boolean;
  coverageStatus: string;
  freshnessReasonCode: string;
}

export interface SuggestedAction {
  id: string;
  kind: string;
  label: string;
  message: string;
  capabilityCode: string;
  relevanceReason: string;
  registryVersion: number;
}

export interface CapabilityStarterPrompt {
  capabilityCode: string;
  label: string;
  example: string;
  registryVersion: number;
}

export interface PsVisualizationResult {
  companySymbol: string;
  companyName?: string;
  status: string;
  gaugeRenderabilityStatus: string;
  ttmPs: { value?: number; state: string };
  forwardPs: { value?: number; state: string };
  gaugeClose: { value?: number; state: string };
  gaugeBands: Array<{
    order: number;
    role: string;
    exactPercentage: number;
    displayPercentage: number;
    lowerBoundary: number;
    upperBoundary: number;
    startAngleDegrees: number;
    endAngleDegrees: number;
  }>;
  providerBoundaryStart?: number;
  providerBoundaryEnd?: number;
  gaugeAxisMin?: number;
  gaugeAxisMax?: number;
  needle?: {
    sourceValue: number;
    normalizedPosition: number;
    angleDegrees: number;
    bandOrder: number;
  };
}

export interface MonthlyActivityTrendResult {
  companySymbol: string;
  companyName?: string;
  latestReportYear: number;
  latestReportMonth: number;
  unitLabelFa: string;
  latestMonthlySalesAmount?: number;
  sameMonthPreviousYearSalesAmount?: number;
  average12MonthSalesAmount?: number;
  salesAmountYoYGrowthPercent?: number;
  salesVsAverage12MonthPercent?: number;
  ytdSalesAmount?: number;
  ytdPreviousMonthSalesAmount?: number;
  /** Optional: answers stored before these fields existed do not carry them. */
  previousMonthSalesAmount?: number;
  salesAmountMomGrowthPercent?: number;
  /** Feature 205 FR-10: validated by `parseImeMonthlyPreviewRow`; absent when the month after Codal has no IME sale. */
  imePreview?: ImeMonthlyPreviewRow | null;
  chartPoints: MonthlyActivityTrendChartPoint[];
  insights: MonthlyActivityTrendInsight[];
  missingDataPoints: MonthlyActivityTrendMissingDataPoint[];
  sourceProviderName: string;
  calculatedAtUtc: string;
}

export type SymbolSnapshotSectionStatus =
  | "Available"
  | "NoData"
  | "Unavailable"
  | "UnavailableForProvider";

export interface SymbolSnapshotResult {
  symbol: string;
  companyName: string;
  marketName?: string | null;
  groupName?: string | null;
  introFa: string;
  price: {
    status: SymbolSnapshotSectionStatus;
    noticeFa?: string | null;
    latestPrice?: number | null;
    dailyChangePercent?: number | null;
    tradingDateJalali?: string | null;
    /** Change «market-value»: last price × the main instrument's TSETMC share count, in rials. */
    marketValueRials?: number | null;
  };
  monthlySales: {
    status: SymbolSnapshotSectionStatus;
    noticeFa?: string | null;
    periodLabelFa?: string | null;
    unitLabelFa?: string | null;
    salesAmount?: number | null;
    monthOverMonthPercent?: number | null;
    yearOverYearPercent?: number | null;
  };
  quarterlyReport: {
    status: SymbolSnapshotSectionStatus;
    noticeFa?: string | null;
    periodLabelFa?: string | null;
    isAudited?: boolean | null;
    rows?: Array<{
      labelFa: string;
      unitLabelFa: string;
      value?: number | null;
      yearOverYearPercent?: number | null;
      /** Feature 212: the statement item (143 net profit, 160 EPS); absent on older answers. */
      itemId?: number | null;
    }> | null;
  };
  /** Change «symbol-card-enrich»: the three daily technical gauges; absent on older answers or when unavailable. */
  technical?: {
    status: SymbolSnapshotSectionStatus;
    tradingDateJalali?: string | null;
    summary?: TechnicalGauge | null;
    oscillators?: TechnicalGauge | null;
    movingAverages?: TechnicalGauge | null;
  } | null;
  /**
   * Change «card-v2»: P/E, P/S and the equilibrium range (invariant number strings); absent on older answers or when
   * the valuation gauges are off. A missing part is null and its line is hidden.
   */
  valuation?: SymbolSnapshotValuation | null;
}

export interface SymbolSnapshotRatio {
  current: string;
  distanceToAveragePercent?: string | null;
  position?: string | null;
}

export interface SymbolSnapshotValuation {
  status: SymbolSnapshotSectionStatus;
  pe?: SymbolSnapshotRatio | null;
  ps?: SymbolSnapshotRatio | null;
  equilibrium?: { lower: string; midpoint: string; upper: string; position?: string | null } | null;
}

export interface MonthlyProductComparisonResult {
  state: string;
  companyText: string;
  currentPeriod?: string;
  comparisonPeriod?: string;
  currentTotalSales?: number;
  comparisonTotalSales?: number;
  salesChange?: number;
  salesChangePercent?: number;
  primaryDriver?: string;
  products: Array<{
    title: string;
    unit?: string;
    lifecycle: string;
    currentSales?: number;
    comparisonSales?: number;
    salesChange?: number;
    contributionPercent?: number;
    quantityEffect?: number;
    priceEffect?: number;
    residual?: number;
    driver: string;
    warnings: string[];
  }>;
  warnings: string[];
  evidence: Array<{
    reportId: string;
    rowId: string;
    providerName: string;
    externalReportId: string;
    period: string;
  }>;
  blockingReason?: string;
  clarificationMessage?: string;
}

export interface MonthlyProductTrendResult {
  resultDiscriminator: "monthly_product_trend" | string;
  resultVersion: number;
  resolutionState: "Resolved" | "NotFound" | "Ambiguous" | string;
  companyText: string;
  externalCompanyId?: string;
  companyName?: string;
  companySymbol?: string;
  productKey?: string;
  providerProductCode?: string;
  providerProductId?: number;
  productTitle?: string;
  productUnit?: string;
  points: Array<{
    period: string;
    fiscalLabel: string;
    productKey: string;
    productTitle: string;
    productUnit?: string;
    productionQuantity?: number;
    saleQuantity?: number;
    salesValueMillionRial?: number;
    salesValueBillionToman?: number;
    calculatedSaleRateToman?: number;
    rateStatus: string;
    isGap: boolean;
  }>;
  candidates: Array<{
    displayTitle: string;
    unit?: string;
    productKey: string;
    providerProductCode?: string;
    providerProductId?: number;
  }>;
  evidence: Array<{
    reportId: string;
    rowId: string;
    providerName: string;
    externalReportId: string;
    period: string;
  }>;
  blockingReason?: string;
  message?: string;
}

export interface MonthlyActivityTrendChartPoint {
  fiscalMonthIndex: number;
  fiscalMonthNameFa: string;
  previousFiscalYear?: number;
  previousFiscalYearSalesAmount?: number;
  currentFiscalYear?: number;
  currentFiscalYearSalesAmount?: number;
  average12MonthSalesAmount?: number;
  isCurrentYearReported: boolean;
  isPreviousYearReported: boolean;
}

export interface MonthlyActivityTrendInsight {
  kind: string;
  textFa: string;
}

export interface MonthlyActivityTrendMissingDataPoint {
  year: number;
  month: number;
  reasonFa: string;
}

export interface ScannerTable {
  columns: Array<{
    identifier: string;
    displayName: string;
    columnType?: string;
    metricCode?: string;
  }>;
  rows: Array<{
    symbolCode: string;
    companyName?: string;
    score: number;
    salesGrowthMetadata?: SalesGrowthRowMetadata;
    // Feature 204 phase 4: values behind each market filter expression for this row.
    expressionExplanations?: Array<{
      expression: string;
      asOf: string;
      priceBasis: string;
      values: Record<string, number | null>;
    }>;
    cells: Record<
      string,
      { formattedValue?: string; value?: number; freshnessStatus: string; sourceTimestamp?: string }
    >;
  }>;
  executionFacts: {
    matchingSymbolCount: number;
    totalSymbolsEvaluated: number;
    fromCache: boolean;
    page: number;
    pageSize: number;
    totalPages: number;
    eligibleSymbolCount?: number;
    evaluatedSymbolCount?: number;
    excludedByReason?: Record<string, number>;
  };
  missingDataWarnings: string[];
  salesGrowthMetadata?: SalesGrowthTableMetadata;
}

export interface SalesGrowthRowMetadata {
  currentPeriod: string;
  baselinePeriod?: string;
  baselineWindow: string[];
  unit: string;
  scale: string;
  evidence: Array<{
    externalCompanyId: string;
    periodYear: number;
    periodMonth: number;
    salesAmount?: number;
    sourceName: string;
    evidenceId: string;
    observedAtUtc?: string;
  }>;
  latestObservedAtUtc?: string;
  freshnessSource?: string;
  threshold?: number;
  operator: string;
  origin: string;
  targetPeriodPolicyVersion: string;
  calculationPolicyVersion: string;
  matchReason: string;
}

export interface SalesGrowthTableMetadata {
  targetCommonPeriod: string;
  coverageNumerator: number;
  coverageDenominator: number;
  coveragePercent: number;
  selectionStatus: string;
  targetPeriodPolicyVersion: string;
  calculationPolicyVersion: string;
  mixedPeriods: boolean;
  selectionReason?: string;
}

interface ConversationSummaryResponse {
  conversationId: string;
  title: string;
  startedAt: string;
  updatedAt: string;
  kind?: ConversationKind | null;
}

interface QueryResponse extends AssistantContentResponse {
  conversationId: string;
  messageId: string;
  assistantMessageId: string;
}

interface ConversationMessagesResponse {
  messages: Array<{
    messageId: string;
    role: "User" | "Assistant";
    content: string;
    createdAt: string;
    assistantContent?: AssistantContentResponse;
  }>;
}

export interface AssistantContentResponse {
  intent: string;
  outcome?: string;
  outcomeReasonCode?: string;
  replyLanguage?: string;
  languageGuardApplied?: boolean;
  clarificationRequired: boolean;
  clarificationMessage?: string;
  textAnswer?: string;
  scannerTable?: ScannerTable;
  symbolLookupTable?: ScannerTable;
  monthlyActivityTrendResult?: MonthlyActivityTrendResult;
  monthlyProductComparisonResult?: MonthlyProductComparisonResult;
  monthlyProductTrendResult?: MonthlyProductTrendResult;
  symbolSnapshotResult?: SymbolSnapshotResult | null;
  /** Feature 159 change «standalone-valuation-gauge-cards»: typed P/E, P/S and equilibrium cards (live and history). */
  valuationGaugeCards?: ValuationGaugeCardsResult | null;
  /** Feature 168: the option comparison of one underlying (live and history). */
  optionComparison?: OptionComparison | null;
  /** Feature 170: one contract's figures or an underlying's volatility (live and history). */
  optionAnalytics?: OptionAnalytics | null;
  /** Change 077: parsed by `parseProductionSalesTrend`; an unknown shape shows the text answer. */
  productionSalesTrendResult?: unknown;
  /** Feature 179: parsed by `parseFundPortfolioCard`; an unknown shape shows the text answer. */
  fundPortfolioCard?: unknown;
  /** Feature 180: parsed by `parseFundHoldersCard`; an unknown shape shows the text answer. */
  fundHoldersCard?: unknown;
  /** Feature 182: parsed by `parseMajorShareholdersCard`; an unknown shape shows the text answer. */
  majorShareholdersCard?: unknown;
  /** Change 182 «holder-holdings»: parsed by `parseShareholderHoldingsCard`; an unknown shape shows the text answer. */
  shareholderHoldingsCard?: unknown;
  /** Feature 184: parsed by `parseGreenValueBuyersCard`; an unknown shape shows the text answer. */
  greenValueBuyersCard?: unknown;
  /** Feature 187: parsed by `parseFundCategoryListCard`; an unknown shape shows the text answer. */
  fundCategoryListCard?: unknown;
  /** Feature 190: parsed by `parseGreenValuationRankingCard`; an unknown shape shows the text answer. */
  greenValuationRankingCard?: unknown;
  /** Feature 212: parsed by `parseSymbolComparisonCard`; an unknown shape shows the text answer. */
  symbolComparisonCard?: unknown;
  /** Feature 205 Slice C: parsed by `parseImeSalesPreviewCard`; an unknown shape shows the text answer. */
  imeSalesPreviewCard?: unknown;
  /** Feature 208 Slice B: parsed by `parseImeProductPriceCard`; an unknown shape shows the text answer. */
  imeProductPriceCard?: unknown;
  /** Feature 199 phase 1 D2: parsed by `parseTechnicalOverviewCard`; an unknown shape shows the text answer. */
  technicalOverviewCard?: unknown;
  /** Feature 199 phase 1 G2: parsed by `parseTechnicalScreenCard`; an unknown shape shows the text answer. */
  technicalScreenCard?: unknown;
  /** Feature 199 phase 1 H: parsed by `parseTechnicalRadarCard`. */
  technicalRadarCard?: unknown;
  /** Feature 210: parsed by `parseScreenPage`; present when a filter answer has more rows than it shows. */
  screenPage?: unknown;
  disclosureListingResult?: DisclosureListingResult;
  psVisualizationResult?: PsVisualizationResult;
  financialStatementAnalysisResult?: FinancialStatementAnalysisResult;
  financialStatementTableResult?: {
    quarterlyResult?: QuarterlyFinancialReportTableResult;
    balanceSheetReport?: BalanceSheetReportResult | null;
    cashFlowReport?: CashFlowReportResult | null;
  };
  confidenceScore?: { score: number };
  explainableAnswer?: {
    filterChips: Array<{
      metricDisplayName: string;
      operatorSymbol: string;
      thresholdFormatted: string;
    }>;
    dataCitations: AssistantChatBlock["citations"];
    confidence: { score: number };
    suggestedFollowUpQuestions: string[];
    explanationText?: string;
  };
  usage?: { creditsCharged: number; fundFairUseNote?: string | null };
  aiOrchestrationMode?: string;
  workflowVersion?: string;
  providerSelection?: string;
  providerFallbackOccurred?: boolean;
  workflowCorrelationId?: string;
  suggestedActions?: SuggestedAction[];
  entityCorrection?: EntityCorrection | null;
  questionRewrite?: QuestionRewrite | null;
  groundedAnalysis?: GroundedAnalysisHint | null;
  sources?: ExternalSource[] | null;
}

export interface QuarterlyFinancialReportTableResult {
  templateId: string;
  companySymbol: string;
  companyName?: string;
  status: string;
  periodsNewestFirst: Array<{
    fiscalYear: number;
    quarter: number;
    start: string;
    end: string;
    label: string;
  }>;
  rows: Array<{
    rowId: string;
    order: number;
    labelFa: string;
    sourceItemId?: number | null;
    sourceCatalogTitleFa?: string | null;
    policy: string | number;
    unit: string;
    cells: Record<
      string,
      {
        value: number | null;
        state: string | number;
        reason?: string | null;
        unit: string;
        renderZeroAsDash: boolean;
        sourceReportIds?: string[];
        sourceLineItemIds?: string[];
        normalizationPolicy?: string;
        operandValues?: Array<number | null>;
        comparableEvidence?: {
          standaloneAttributableProfitMillionRials?: number | null;
          shareBasisThousand?: number | null;
          referenceFiscalYear?: number | null;
          referenceQuarter?: number | null;
          referenceExternalReportId?: string | null;
          method?: string | null;
          marketTotalShares?: number | null;
          marketShareCountObservedAt?: string | null;
          registeredCapitalMillionRials?: number | null;
        };
      }
    >;
  }>;
  comparisons: Array<{
    rowId: string;
    targetPeriod: { label: string };
    relativeChangePercent: number | null;
    percentagePointChange: number | null;
    absoluteChange: number | null;
    state: string;
  }>;
  selectedReports?: Array<{ periodEnd: string; periodType?: string | null }>;
  /** Set when EPS is calculated on the market share count; shown with the table. */
  shareBasisNoteFa?: string | null;
}

export interface FinancialStatementAnalysisResult {
  companySymbol: string;
  companyName?: string;
  selectedPeriodMonths: number;
  selectedPeriodType: string;
  jalaliPeriodEnd?: string;
  jalaliFiscalYearEnd?: string;
  selectedVariant: string;
  selectedAuditedStatus?: boolean | null;
  summaryBullets: string[];
  sections: Array<{
    titleFa: string;
    summaryBullets: string[];
    metrics: Array<{
      metricCode: string;
      labelFa: string;
      currentFormattedValue?: string | null;
      previousFormattedValue?: string | null;
      changePercent?: number | null;
      changeDirectionFa?: string | null;
      indicator?: string | null;
      isUnavailable: boolean;
      warning?: string | null;
    }>;
  }>;
  sourceReferences: Array<{
    statementType: string;
    providerName: string;
    periodMonths: number;
    jalaliPeriodEnd?: string | null;
    jalaliAnnouncementDate?: string | null;
    isAudited: boolean;
    isComposing: boolean;
  }>;
  warnings: string[];
}

/**
 * The API accepts 1–100; omitting the limit keeps the API default (20). Greeting-only conversations are left out
 * (Feature 213) except `includeId`, the conversation that is open.
 */
export const listThreadsInput = z
  .object({
    limit: z.number().int().min(1).max(100).optional(),
    includeId: z.string().uuid().optional(),
  })
  .optional();

export const listThreads = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) => listThreadsInput.parse(d))
  .handler(async ({ context, data }) => {
    const search = new URLSearchParams();
    if (data?.limit !== undefined) search.set("limit", String(data.limit));
    if (data?.includeId) search.set("includeId", data.includeId);
    const query = search.size === 0 ? "" : `?${search.toString()}`;
    const rows = await financialCopilotServerApi<ConversationSummaryResponse[]>(
      context,
      `/api/ai/v1/conversations${query}`,
    );
    return rows.map(mapThread);
  });

export const createThread = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    mapThread(
      await financialCopilotServerApi<ConversationSummaryResponse>(
        context,
        "/api/ai/v1/conversations",
        { method: "POST" },
      ),
    ),
  );

export const getThreadMessages = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) => z.object({ threadId: z.string().uuid() }).parse(d))
  .handler(async ({ context, data }) => {
    const result = await financialCopilotServerApi<ConversationMessagesResponse>(
      context,
      `/api/ai/v1/conversations/${data.threadId}/messages`,
    );
    return result.messages.map(mapPersistedMessage);
  });

export const deleteThread = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) => z.object({ threadId: z.string().uuid() }).parse(d))
  .handler(async ({ context, data }) => {
    await financialCopilotServerApi<void>(context, `/api/ai/v1/conversations/${data.threadId}`, {
      method: "DELETE",
    });
    return { ok: true };
  });

const sendChatMessageInput = z.object({
  threadId: z.string().uuid().optional(),
  message: z.string().trim().min(1).max(2000),
  scannerPage: z.number().int().min(1).default(1),
  scannerPageSize: z.number().int().min(1).max(100).default(20),
  disclosurePage: z.number().int().min(1).default(1),
  suggestedActionId: z.string().max(160).optional(),
  idempotencyKey: z.string().uuid().optional(),
  // Feature 210: filter answers come back ten rows at a time; «X نماد بعدی» opens more (openScreenPage).
  screenPaging: z.boolean().default(true),
  // Change «sol-deep-analysis-web-search»: depth and web choice only, never an amount.
  analysisOptions: z
    .object({
      depth: z.enum(["simple", "deep"]),
      webSearch: z.boolean(),
      pricingVersion: z.string().max(128).optional(),
    })
    .strict()
    .optional(),
});

export type ChatSendResult = Awaited<ReturnType<typeof runChatQuery>>;

/**
 * Sends a question and returns a discriminated result instead of throwing (Feature 153 T02). TanStack serializes
 * only an error's message to the browser, so the stable failure code travels in the result instead.
 */
export const sendChatMessage = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) => sendChatMessageInput.parse(d))
  .handler(
    async ({
      context,
      data,
    }): Promise<{ ok: true; result: ChatSendResult } | { ok: false; failure: ChatFailure }> => {
      try {
        return { ok: true, result: await runChatQuery(context, data) };
      } catch (error) {
        if (error instanceof FinancialCopilotApiError) {
          return {
            ok: false,
            failure: {
              code: classifyApiFailure(error.status, error.problemCode, error.message),
              message: error.message,
            },
          };
        }
        // The API could not be reached from the server, so the request's outcome is unknown.
        return {
          ok: false,
          failure: {
            code: "server",
            message: error instanceof Error ? error.message : "Unknown failure.",
          },
        };
      }
    },
  );

async function runChatQuery(
  context: Parameters<typeof financialCopilotServerApi>[0],
  data: z.infer<typeof sendChatMessageInput>,
) {
  const idempotencyKey = data.idempotencyKey ?? crypto.randomUUID();
  const result = await financialCopilotServerApi<QueryResponse>(context, "/api/ai/v1/query", {
    method: "POST",
    body: JSON.stringify({
      conversationId: data.threadId,
      message: data.message,
      scannerPage: data.scannerPage,
      scannerPageSize: data.scannerPageSize,
      disclosurePage: data.disclosurePage,
      suggestedActionId: data.suggestedActionId,
      idempotencyKey,
      analysisOptions: data.analysisOptions,
      screenPaging: data.screenPaging,
    }),
  });
  const createdAt = new Date().toISOString();
  return {
    threadId: result.conversationId,
    userMsg: {
      id: result.messageId,
      role: "user",
      content: { text: data.message },
      created_at: createdAt,
    } satisfies ChatMessage,
    aiMsg: {
      id: result.assistantMessageId,
      role: "assistant",
      content: mapAssistantBlock(result, result.textAnswer ?? ""),
      created_at: createdAt,
    } satisfies ChatMessage,
  };
}

export const getCapabilityStarterPrompts = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<CapabilityStarterPrompt[]>(
      context,
      "/api/ai/v1/capabilities/guidance?language=fa",
    ),
  );

/** Feature 159 change «standalone-valuation-gauge-cards»: which optional chat shortcuts this user may see. */
export interface ChatCapabilityAvailability {
  valuationGaugeCards: boolean;
  /** Feature 168: option comparison answers; absent on an older API. */
  optionComparison?: boolean;
  /** Change «option-starter-card-switch»: the new-chat option card (`.env` key); absent on an older API. */
  optionComparisonStarterCard?: boolean;
  /** Feature 170: option contract analysis and underlying volatility answers; absent on an older API. */
  optionContractAnalysis?: boolean;
  optionVolatility?: boolean;
  /** Feature 171: option scenario (P&L grid) answers; absent on an older API. */
  optionScenario?: boolean;
  /** Feature 172: option screen answers; absent on an older API. */
  optionScreen?: boolean;
  /** Feature 174: the option practice and its entry points; absent on an older API. */
  optionPractice?: boolean;
  /** Change 077: monthly production and sales quantity answers; absent on an older API. */
  productionSalesTrend?: boolean;
  /** Change 168 «option-answer-refresh»: the refresh button of option cards and its gap; absent on an older API. */
  optionAnswerRefresh?: boolean;
  optionAnswerRefreshGapSeconds?: number;
  /** Feature 179: the fund portfolio card and its month switch; absent on an older API. */
  fundPortfolio?: boolean;
  /** Feature 182: major shareholders answers and their symbol shortcut; absent on an older API. */
  majorShareholders?: boolean;
  /** Feature 188 part A: «نمادهای دارای اختیار فروش» in chat; absent on an older API. */
  optionUnderlyings?: boolean;
  /** Feature 188 part B: the protective put hedge in chat and its «پوشش ریسک X» shortcut; absent on an older API. */
  optionHedge?: boolean;
  /** Change «symbol-card-enrich»: «تحلیل تکنیکال X» in the symbol menu; absent on an older API. */
  technicalOverview?: boolean;
}

export const getChatCapabilityAvailability = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<ChatCapabilityAvailability>(
      context,
      "/api/ai/v1/capabilities/availability",
    ),
  );

/** Feature 183: the askable question catalog shown on the new-chat pages. */
export const getQuestionCatalog = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<QuestionCatalog>(context, "/api/ai/v1/questions/catalog"),
  );

/** Feature 168: symbols that have listed options; decides whether a symbol's option shortcut is offered. */
export const getOptionUnderlyings = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<string[]>(context, "/api/v1/market/options/underlyings"),
  );

/** BUG-145: listed funds and shares with an industry comparison; decides which symbol-menu items are offered. */
export const getSymbolAnswerScope = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<SymbolAnswerScopeResponse>(
      context,
      "/api/ai/v1/symbols/answer-scope",
    ),
  );

/**
 * Feature 188 part A: one row per underlying with listed options (call and put counts, expiries, put open interest);
 * decides the «اختیار فروش X» shortcut. An older API answers with the plain symbol list.
 */
export const getOptionUnderlyingsDetail = createServerFn({ method: "GET" })
  .middleware([requireFinancialCopilotAuth])
  .handler(async ({ context }) =>
    financialCopilotServerApi<OptionUnderlyingsAnalysis | string[]>(
      context,
      "/api/v1/market/options/underlyings?detail=true",
    ),
  );

/**
 * Change 168 «option-answer-refresh»: the option payload of one saved answer computed from the data stored now. Not
 * charged and not a turn. A refusal the card can name comes back as a code; anything else is «failed».
 */
interface ScreenPageRowsResponse {
  assistantMessageId: string;
  rankFrom: number;
  screenPage: unknown;
  scannerTable?: ScannerTable;
  technicalScreenCard?: unknown;
}

/**
 * Feature 210: the next ten rows of a filter answer, read from its saved rows and charged two credits. Not a turn. It
 * never rejects: a refusal comes back as a failure code the card can name.
 */
export const openScreenPage = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) =>
    z
      .object({
        threadId: z.string().uuid(),
        messageId: z.string().uuid(),
        idempotencyKey: z.string().uuid(),
      })
      .parse(d),
  )
  .handler(async ({ context, data }): Promise<ScreenPageResult> => {
    try {
      const payload = await financialCopilotServerApi<ScreenPageRowsResponse>(
        context,
        `/api/ai/v1/conversations/${data.threadId}/messages/${data.messageId}/screen-pages`,
        { method: "POST", body: JSON.stringify({ idempotencyKey: data.idempotencyKey }) },
      );
      const screenPage = parseScreenPage(payload.screenPage);
      if (!screenPage) return { ok: false, failure: "failed" };
      return {
        ok: true,
        rankFrom: payload.rankFrom,
        screenPage,
        table: payload.scannerTable,
        technicalScreen: parseTechnicalScreenCard(payload.technicalScreenCard) ?? undefined,
      };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError)
        return { ok: false, failure: screenPageFailure(error.status, error.message) };
      return { ok: false, failure: "failed" };
    }
  });

/** Owner 2026-12-16: the outcome of charging one answer picture before it is made. */
export type AnswerPictureCharge =
  | { ok: true; credits?: number }
  | { ok: false; insufficientCredit: boolean };

/**
 * Owner 2026-12-16: every web answer picture (copy, share, chart download) costs one credit, charged before the picture
 * is made. The same key is charged once per person, so copying and then sharing the same picture costs one credit.
 */
export const chargeAnswerPicture = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) =>
    z
      .object({ pictureKey: z.string().min(1).max(200), messageId: z.string().uuid().optional() })
      .parse(d),
  )
  .handler(async ({ context, data }): Promise<AnswerPictureCharge> => {
    try {
      // Change «card-v2»: with the message id the server prices a comparison card's picture per symbol.
      const charged = await financialCopilotServerApi<{ creditsPerPicture: number; credits?: number }>(
        context,
        "/api/ai/v1/answer-pictures",
        {
          method: "POST",
          body: JSON.stringify({ pictureKey: data.pictureKey, messageId: data.messageId }),
        },
      );
      return { ok: true, credits: charged?.credits };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError)
        return { ok: false, insufficientCredit: error.status === 402 };
      return { ok: false, insufficientCredit: false };
    }
  });

export const refreshOptionAnswer = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) =>
    z.object({ threadId: z.string().uuid(), messageId: z.string().uuid() }).parse(d),
  )
  .handler(async ({ context, data }): Promise<OptionAnswerRefreshResult> => {
    try {
      const payload = await financialCopilotServerApi<OptionAnswerPayload>(
        context,
        `/api/ai/v1/conversations/${data.threadId}/messages/${data.messageId}/option-refresh`,
      );
      return {
        ok: true,
        optionComparison: payload.optionComparison ?? null,
        optionAnalytics: payload.optionAnalytics ?? null,
      };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError)
        return { ok: false, code: optionRefreshFailureCode(error.status, error.problem?.detail) };
      return { ok: false, code: "failed" };
    }
  });

/**
 * Feature 196: the selection card recomputed on its stored snapshot with another allocation or scenario. Not charged
 * and not a turn. It never rejects: a refusal comes back as a code the card can name.
 */
export const recalculateOptionSelection = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) =>
    z
      .object({
        threadId: z.string().uuid(),
        messageId: z.string().uuid(),
        allocationRial: z.number().positive().nullable().optional(),
        scenarioMove: z.number().nullable().optional(),
        scenarioPrice: z.number().positive().nullable().optional(),
      })
      .parse(d),
  )
  .handler(async ({ context, data }): Promise<OptionSelectionRecalculateResult> => {
    try {
      const payload = await financialCopilotServerApi<{
        selection: OptionSelectionAnalysis;
        changes: OptionSelectionChange[] | null;
      }>(
        context,
        `/api/ai/v1/conversations/${data.threadId}/messages/${data.messageId}/option-selection/recalculate`,
        {
          method: "POST",
          body: JSON.stringify({
            allocationRial: data.allocationRial ?? null,
            scenarioMove: data.scenarioMove ?? null,
            scenarioPrice: data.scenarioPrice ?? null,
          }),
        },
      );
      return { ok: true, selection: payload.selection, changes: payload.changes ?? [] };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError)
        return { ok: false, code: optionSelectionFailureCode(error.status) };
      return { ok: false, code: "failed" };
    }
  });

/**
 * Feature 179: another month of a fund card, for the month chips inside the card. Not charged and not a turn. It never
 * rejects: a missing month is «not_found», a switched-off answer «switched_off», anything else «failed».
 */
export const loadFundPortfolioMonth = createServerFn({ method: "POST" })
  .middleware([requireFinancialCopilotAuth])
  .inputValidator((d) =>
    z
      .object({ fundId: z.string().uuid(), periodEnd: z.string().regex(/^\d{4}-\d{2}-\d{2}$/) })
      .parse(d),
  )
  .handler(async ({ context, data }): Promise<FundPortfolioMonthResult> => {
    try {
      const payload = await financialCopilotServerApi<unknown>(
        context,
        `/api/ai/v1/funds/${data.fundId}/portfolio?periodEnd=${data.periodEnd}`,
      );
      const card = parseFundPortfolioCard(payload);
      return card ? { ok: true, card } : { ok: false, code: "failed" };
    } catch (error) {
      if (error instanceof FinancialCopilotApiError)
        return {
          ok: false,
          code:
            error.status === 404 ? "not_found" : error.status === 503 ? "switched_off" : "failed",
        };
      return { ok: false, code: "failed" };
    }
  });

function mapThread(row: ConversationSummaryResponse): ChatThread {
  return {
    id: row.conversationId,
    title: row.title,
    created_at: row.startedAt,
    updated_at: row.updatedAt,
    kind: row.kind ?? null,
  };
}

function mapPersistedMessage(
  message: ConversationMessagesResponse["messages"][number],
): ChatMessage {
  return {
    id: message.messageId,
    role: message.role.toLowerCase() as ChatMessage["role"],
    content:
      message.role === "User"
        ? { text: message.content }
        : mapAssistantBlock(message.assistantContent, message.content),
    created_at: message.createdAt,
  };
}
