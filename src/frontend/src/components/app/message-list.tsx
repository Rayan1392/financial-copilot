import { useContext, useState } from "react";
import { ChevronRight, ChevronLeft, ShieldCheck } from "lucide-react";
import type {
  AssistantChatBlock,
  ChatMessage,
  DisclosureListingResult,
  GroundedAnalysisHint,
  ScannerTable,
} from "@/lib/chat.functions";
import type { AnalysisChoice } from "@/lib/chat/analysis-choice";
import {
  formatNumber,
  isolateSignedNumbers,
  toPersianDigits,
  toPersianNumerals,
} from "@/lib/format/persian";
import { replaceProviderDisplayNames } from "@/lib/format/provider-display";
import { MarkdownMessage } from "@/components/app/markdown-message";
import {
  QuarterlyFinancialTable,
  isRenderableQuarterlyResult,
  quarterlyFinancialTableModelFromTypedResult,
} from "@/components/app/quarterly-financial-table";
import { BalanceSheetReport } from "@/components/app/balance-sheet-report/balance-sheet-report";
import { isRenderableBalanceSheet } from "@/components/app/balance-sheet-report/balance-sheet-report-model";
import { CashFlowReport } from "@/components/app/cash-flow-report/cash-flow-report";
import { FinancialStatementAnalysisCard } from "@/components/app/financial-statement-analysis";
import { OrchestrationDiagnosticsPanel } from "@/components/app/orchestration-diagnostics-panel";
import { MonthlyActivityTrendChart } from "@/components/app/monthly-activity-trend-chart";
import { MonthlyProductTrendChart } from "@/components/app/monthly-product-trend-chart";
import { MonthlyTrendSummaryCards } from "@/components/app/monthly-trend-summary-cards";
import { AnswerActions } from "@/components/app/answer-actions";
import {
  comparisonImageFileName,
  gaugeImageFileName,
  productMixImageFileName,
  productionSalesImageFileName,
} from "@/lib/chat/answer-image";
import { parseProductRevenueMix } from "@/lib/chat/product-revenue-mix";
import { parseIndustryComparison } from "@/components/app/industry-comparison/industry-comparison-model";
import { AnalysisProgress, AssistantAvatar } from "@/components/app/analysis-progress";
import { PsGauge } from "@/components/app/ps-gauge";
import { ScreenerTable } from "@/components/app/screener-table";
import type { ScreenPage } from "@/lib/chat/screen-paging";
import { buildScreenerTableModel } from "@/lib/chat/screener-table-model";
import { SymbolSnapshotCard } from "@/components/app/symbol-snapshot-card";
import { ValuationGaugeCards } from "@/components/app/valuation-gauge-cards";
import { gaugePictureWidth } from "@/lib/chat/valuation-gauges";
import {
  fundCategoryListPicture,
  fundHoldersPicture,
  fundPortfolioPicture,
  greenValuationRankingPicture,
  imeProductPricePicture,
  imeSalesPreviewPicture,
  symbolComparisonPicture,
  symbolSnapshotPicture,
  technicalOverviewPicture,
  greenValueBuyersPicture,
  shareholderHoldingsPicture,
} from "@/components/app/answer-card-pictures";
import { OptionComparisonCard } from "@/components/app/option-comparison-card";
import { OptionAnswerMessageContext } from "@/components/app/option-answer-refresh-context";
import { OptionAnswerRefreshScopeProvider } from "@/components/app/option-answer-refresh-scope";
import { ScreenPageScopeProvider } from "@/components/app/screen-page-scope";
import { ScreenPager } from "@/components/app/screen-pager";
import { useScreenPaging } from "@/components/app/use-screen-paging";
import { ProductionSalesTrendCard } from "@/components/app/production-sales-trend-card";
import { FundHoldersCard } from "@/components/app/fund-holders-card";
import { MajorShareholdersCard } from "@/components/app/major-shareholders-card";
import { ShareholderHoldingsCard } from "@/components/app/shareholder-holdings-card";
import { GreenValueBuyersCard } from "@/components/app/green-value-buyers-card";
import { GreenValuationRankingCard } from "@/components/app/green-valuation-ranking-card";
import { SymbolActionsMenu } from "@/components/app/symbol-actions-menu";
import { SymbolComparisonCard } from "@/components/app/symbol-comparison-card";
import {
  ImeMonthlyPreviewLine,
  ImeSalesPreviewCard,
} from "@/components/app/ime-sales-preview-card";
import { ImeProductPriceCard } from "@/components/app/ime-product-price-card";
import { withoutImeMonthlyLines } from "@/lib/chat/ime-sales-preview";
import { TechnicalOverviewCard } from "@/components/app/technical-overview-card";
import { ChartLink } from "@/components/chart/chart-link";
import { TechnicalScreenCard } from "@/components/app/technical-screen-card";
import { TechnicalRadarCard } from "@/components/app/technical-radar-card";
import { FundCategoryListCard } from "@/components/app/fund-category-list-card";
import type { GreenValueView } from "@/lib/chat/green-value-buyers";
import { majorShareholdersPictures } from "@/components/app/major-shareholders-pictures";
import type { MajorShareholdersView, MajorShareholdersWindow } from "@/lib/chat/major-shareholders";
import { FundPortfolioCard } from "@/components/app/fund-portfolio-card";
import { FundPortfolioMonthScopeProvider } from "@/components/app/fund-portfolio-month-scope";
import type { FundPortfolioCard as FundPortfolioCardData } from "@/lib/chat/fund-portfolio";
import {
  PRODUCTION_SALES_VIEWS,
  type ProductionSalesView,
} from "@/lib/chat/production-sales-trend";
import { OptionAnalyticsCard } from "@/components/app/option-analytics-card";
import { hasOptionAnalyticsCard } from "@/lib/chat/option-analytics";
import { optionViewsWithRows } from "@/lib/chat/option-comparison";
import { AnswerDensityContext, useAnswerDensity } from "@/components/app/answer-density";
import { AnalysisOfferCard } from "@/components/app/analysis-settings";
import { withInlineSources } from "@/lib/chat/external-sources";
import {
  consolidationLabel,
  disclosureTypeLabels,
  formatDisclosurePublicationDate,
  formatDisclosureReceiptDate,
} from "@/lib/format/disclosure";

interface Props {
  messages: ChatMessage[];
  loading: boolean;
  streaming: boolean;
  onSuggested: (q: string, actionId?: string) => void;
  onPageChange?: (page: number, originalQuery?: string, pageSize?: number) => void;
  onDisclosurePageChange?: (page: number, originalQuery: string) => void;
  showDiagnostics?: boolean;
  followedSymbols?: ReadonlySet<string>;
  /** "compact" is the phone layout (Feature 153): tighter padding and spacing, wider user bubbles. */
  density?: "default" | "compact";
  /** Change «sol-deep-analysis-web-search»: the latest answer's analysis hint and the viewer's choice. */
  analysis?: MessageListAnalysis;
  /**
   * Change 168 «option-answer-refresh»: the conversation the messages belong to. With it an option card can ask the
   * server for its answer with the data stored now; without it the card shows no «به‌روزرسانی».
   */
  threadId?: string;
  /**
   * Change «capability-questions»: opens the askable question catalog. An «همهٔ پرسش‌ها» action shows only when the
   * page gives this.
   */
  onOpenQuestionCatalog?: () => void;
}

/** The suggested action that opens the question catalog instead of sending a message. */
export const OPEN_QUESTION_CATALOG_KIND = "OpenQuestionCatalog";

export interface MessageListAnalysis {
  hint: GroundedAnalysisHint | null;
  /** The answer the hint belongs to; only that answer shows the 163 offer card. */
  messageId: string | null;
  choice: AnalysisChoice;
  onChoiceChange: (choice: AnalysisChoice) => void;
}

const OFFER_CONFIRM_TEXT = "تحلیل کن";
const OFFER_CANCEL_TEXT = "انصراف";

export function MessageList({
  messages,
  loading,
  streaming,
  onSuggested,
  onPageChange,
  onDisclosurePageChange,
  showDiagnostics,
  followedSymbols,
  density = "default",
  analysis,
  threadId,
  onOpenQuestionCatalog,
}: Props) {
  if (loading) return <div className="p-8 text-sm text-muted-foreground">در حال بارگذاری...</div>;
  const compact = density === "compact";
  const list = (
    <AnswerDensityContext.Provider value={density}>
      <div
        data-density={density}
        className={
          compact
            ? "px-4 py-5 space-y-6 max-w-4xl mx-auto w-full min-w-0"
            : "p-6 md:p-8 space-y-10 max-w-4xl mx-auto w-full"
        }
      >
        {messages.map((message, index) => {
          const originalQuery = [...messages.slice(0, index)]
            .reverse()
            .find((item) => item.role === "user");
          const originalQuestion =
            originalQuery && "text" in originalQuery.content
              ? originalQuery.content.text
              : undefined;
          // Only the latest answer can be asked again; older ones would reorder the conversation.
          const canRegenerate = index === messages.length - 1 && Boolean(originalQuestion?.trim());
          return (
            <div
              key={message.id}
              data-message-id={message.id}
              data-role={message.role}
              className="animate-fade-up"
            >
              {message.role === "user" ? (
                <UserBubble text={(message.content as { text: string }).text} compact={compact} />
              ) : (
                <OptionAnswerMessageContext.Provider value={message.id}>
                  <AssistantBlock
                    block={message.content as AssistantChatBlock}
                    onSuggested={onSuggested}
                    actionsDisabled={streaming}
                    onPageChange={onPageChange}
                    onDisclosurePageChange={onDisclosurePageChange}
                    disclosureOriginalQuery={originalQuestion}
                    onRegenerate={canRegenerate ? () => onSuggested(originalQuestion!) : undefined}
                    showDiagnostics={showDiagnostics}
                    followedSymbols={followedSymbols}
                    onOpenQuestionCatalog={onOpenQuestionCatalog}
                    analysis={
                      analysis?.hint?.offer && analysis.messageId === message.id
                        ? analysis
                        : undefined
                    }
                  />
                </OptionAnswerMessageContext.Provider>
              )}
            </div>
          );
        })}
        {streaming && <StreamingPlaceholder />}
      </div>
    </AnswerDensityContext.Provider>
  );
  // Change 168 «option-answer-refresh»: only a conversation of the viewer gives its option cards a refresh.
  return threadId ? (
    <OptionAnswerRefreshScopeProvider threadId={threadId}>
      <ScreenPageScopeProvider threadId={threadId}>
        <FundPortfolioMonthScopeProvider>{list}</FundPortfolioMonthScopeProvider>
      </ScreenPageScopeProvider>
    </OptionAnswerRefreshScopeProvider>
  ) : (
    list
  );
}

function UserBubble({ text, compact = false }: { text: string; compact?: boolean }) {
  return (
    <div className="flex justify-end" dir="ltr">
      <div
        className={
          compact
            ? "max-w-[85%] bg-emerald-soft ring-1 ring-emerald/20 rounded-3xl rounded-ss-md px-4 py-2.5 text-foreground text-pretty text-m-body"
            : "max-w-[56ch] bg-surface ring-1 ring-hairline rounded-2xl px-5 py-3 text-foreground text-pretty text-sm"
        }
        dir="auto"
      >
        {text}
      </div>
    </div>
  );
}

/**
 * Feature 164: a stored answer exactly as the user saw it, for the admin conversation logs. Charts, tables and cards
 * render as in the chat; nothing that acts (follow-ups, regenerate, follow symbol, paging, the 163 offer) is shown.
 */
export function ReadOnlyAssistantAnswer({ block }: { block: AssistantChatBlock }) {
  return <AssistantBlock block={block} onSuggested={ignoreSuggestion} actionsDisabled readOnly />;
}

function ignoreSuggestion() {}

function AssistantBlock({
  block,
  onSuggested,
  actionsDisabled,
  onPageChange,
  onDisclosurePageChange,
  disclosureOriginalQuery,
  onRegenerate,
  showDiagnostics,
  followedSymbols,
  analysis,
  onOpenQuestionCatalog,
  readOnly = false,
}: {
  block: AssistantChatBlock;
  onSuggested: (q: string, actionId?: string) => void;
  actionsDisabled: boolean;
  onPageChange?: (page: number, originalQuery?: string, pageSize?: number) => void;
  onDisclosurePageChange?: (page: number, originalQuery: string) => void;
  disclosureOriginalQuery?: string;
  onRegenerate?: () => void;
  showDiagnostics?: boolean;
  followedSymbols?: ReadonlySet<string>;
  /** Set only on the answer that carries a live 163 offer. */
  analysis?: MessageListAnalysis;
  onOpenQuestionCatalog?: () => void;
  /** Feature 164: render the answer without any control that acts (see {@link ReadOnlyAssistantAnswer}). */
  readOnly?: boolean;
}) {
  const compact = useAnswerDensity() === "compact";
  const answerMessageId = useContext(OptionAnswerMessageContext);
  const suggestedActions = (block.suggestedActions ?? []).filter(
    (action) => action.kind !== OPEN_QUESTION_CATALOG_KIND || onOpenQuestionCatalog !== undefined,
  );
  const isSuccessfulProductTrend = block.monthlyProductTrendResult?.resolutionState === "Resolved";
  const tableMetadataLabel = block.tableMetadataLabel ?? getMonthlySalesMetadataLabel(block);
  // Feature 210: the screener shell shows the filters as chips in its own header.
  const showsScreenerTable = Boolean(
    !isSuccessfulProductTrend &&
    block.table &&
    (block.table.rows.length > 0 || isRenderableEmptyTable(block.table)),
  );
  const message =
    isSuccessfulProductTrend || block.monthlyProductComparisonResult
      ? ""
      : tableMetadataLabel && isTechnicalMonthlySalesUnitNote(block.message)
        ? ""
        : withInlineSources(
            replaceProviderDisplayNames(withoutImeMonthlyLines(block.message, block)),
            block.sources,
          );
  const typedQuarterly = block.financialStatementTableResult?.quarterlyResult;
  const typedQuarterlyTable = isRenderableQuarterlyResult(typedQuarterly)
    ? quarterlyFinancialTableModelFromTypedResult(typedQuarterly)
    : null;
  // Feature 154: the typed balance-sheet report replaces its text rendering on screen (the text stays for Telegram/history).
  const typedBalanceSheet = isRenderableBalanceSheet(
    block.financialStatementTableResult?.balanceSheetReport,
  )
    ? block.financialStatementTableResult!.balanceSheetReport!
    : null;
  const typedCashFlow = block.financialStatementTableResult?.cashFlowReport ?? null;
  // Feature 156: the card replaces its text rendering on screen (the text stays for Telegram and history).
  const symbolSnapshot = block.symbolSnapshotResult ?? null;
  // Feature 159 change «standalone-valuation-gauge-cards»: the cards replace their text on screen (the text stays for
  // Telegram and history). The API sends them only when at least one card has displayable data.
  const valuationGauges = block.valuationGaugeCards?.cards.length
    ? block.valuationGaugeCards
    : null;
  // Feature 168: the option comparison card replaces its text on screen (the text stays for Telegram and history).
  const optionComparison =
    block.optionComparison && optionViewsWithRows(block.optionComparison).length > 0
      ? block.optionComparison
      : null;
  // Feature 170: the contract analysis or volatility card replaces its text on screen (the text stays for Telegram
  // and history).
  const optionAnalytics = hasOptionAnalyticsCard(block.optionAnalytics)
    ? block.optionAnalytics
    : null;
  // Change «valuation-gauge-answer-image-share»: a gauge answer can leave the app as a picture of its cards. The picture
  // is wide enough for the side-by-side layout, so it shows every card also when the screen shows one at a time.
  const gaugeImage = valuationGauges
    ? {
        content: <ValuationGaugeCards data={valuationGauges} />,
        width: gaugePictureWidth(valuationGauges),
        fileName: gaugeImageFileName(valuationGauges.symbol),
      }
    : undefined;
  // Change 077 «production-sales-quantity-chart»: the card replaces its text on screen. The view is kept here so the
  // shared picture is the view on screen.
  const productionSales = block.productionSalesTrend ?? null;
  const [productionView, setProductionView] = useState<ProductionSalesView>(
    PRODUCTION_SALES_VIEWS[0].id,
  );
  const productionImage = productionSales
    ? {
        content: <ProductionSalesTrendCard data={productionSales} view={productionView} />,
        width: 800,
        fileName: productionSalesImageFileName(productionSales.companySymbol),
        variant: productionView,
      }
    : undefined;
  // Feature 179: the fund card replaces its text on screen. The month on screen is kept here, so the shared picture is
  // the month the reader chose.
  const [fundPortfolio, setFundPortfolio] = useState<FundPortfolioCardData | null>(
    block.fundPortfolio ?? null,
  );
  const fundImage = fundPortfolio ? fundPortfolioPicture(fundPortfolio) : undefined;
  // Feature 180: the fund holders card replaces its text on screen (the text stays for Telegram and history).
  const fundHolders = block.fundHolders ?? null;
  const fundHoldersImage = fundHolders ? fundHoldersPicture(fundHolders) : undefined;
  // Feature 182: the major shareholders card replaces its text on screen. The view and the period on screen are kept
  // here, so the pictures show what the reader chose.
  const majorShareholders = block.majorShareholders ?? null;
  const [shareholdersView, setShareholdersView] = useState<MajorShareholdersView>(
    majorShareholders?.view ?? "list",
  );
  const [shareholdersWindow, setShareholdersWindow] = useState<MajorShareholdersWindow>(
    majorShareholders?.window ?? "latest",
  );
  const shareholderFormats = majorShareholders
    ? majorShareholdersPictures(majorShareholders, shareholdersWindow)
    : undefined;
  // Change 182 «holder-holdings»: the holdings card replaces its text on screen; the holder on screen is the picture's.
  const shareholderHoldings = block.shareholderHoldings ?? null;
  const [holdingsKey, setHoldingsKey] = useState<string>(
    shareholderHoldings?.holders[0]?.key ?? "",
  );
  const shownHolder =
    shareholderHoldings?.holders.find((holder) => holder.key === holdingsKey) ??
    shareholderHoldings?.holders[0];
  const holdingsImage =
    shareholderHoldings && shownHolder
      ? shareholderHoldingsPicture(shareholderHoldings, shownHolder.key)
      : undefined;
  // Feature 184: the all-green buyers card replaces its text on screen; the picture shows the by-share view.
  const greenValueBuyers = block.greenValueBuyers ?? null;
  const [greenValueView, setGreenValueView] = useState<GreenValueView>("shares");
  const greenValueImage = greenValueBuyers ? greenValueBuyersPicture(greenValueBuyers) : undefined;
  // Feature 190: the all-green ranking replaces its text on screen; the picture shows the page without buttons.
  const greenRanking = block.greenValuationRanking ?? null;
  // Feature 212: two or three symbols side by side; the more-than-three reply has no columns and shows its text.
  const symbolComparison =
    block.symbolComparison && block.symbolComparison.columns.length >= 2
      ? block.symbolComparison
      : null;
  const greenRankingImage = greenRanking ? greenValuationRankingPicture(greenRanking) : undefined;
  // Feature 205 Slice C: the commodity-exchange card replaces its text on screen; the shared text stays the answer.
  const imeSalesPreview = block.imeSalesPreview ?? null;
  // Feature 208 Slice B: the product price card replaces its text on screen; the shared text stays the answer.
  const imeProductPrice = block.imeProductPrice ?? null;
  const imeImage = imeProductPrice
    ? imeProductPricePicture(imeProductPrice)
    : imeSalesPreview
      ? imeSalesPreviewPicture(imeSalesPreview)
      : undefined;
  // Feature 199 phase 1 D2: the technical overview card replaces its text on screen; the shared text stays the answer.
  const technicalOverview = block.technicalOverview ?? null;
  // Feature 199 phase 1 G2: the technical screen list replaces its text on screen.
  const technicalScreen = block.technicalScreen ?? null;
  const technicalRadar = block.technicalRadar ?? null;
  const technicalOverviewImage = technicalOverview
    ? technicalOverviewPicture(technicalOverview)
    : undefined;
  // Change «symbol-card-enrich» (owner 2026-12-16): the symbol-only card can leave the app as its picture.
  const symbolSnapshotImage = block.symbolSnapshotResult
    ? symbolSnapshotPicture(block.symbolSnapshotResult)
    : undefined;
  // Change «card-v2» (owner 2026-12-16): the comparison card's picture, one credit per symbol in it.
  const symbolComparisonImage = symbolComparison
    ? symbolComparisonPicture(symbolComparison)
    : undefined;
  // Feature 187: the fund category list replaces its text on screen; the picture shows the first page.
  const fundCategoryList = block.fundCategoryList ?? null;
  const fundCategoryImage = fundCategoryList
    ? fundCategoryListPicture(fundCategoryList)
    : undefined;
  const financialStatementAnalysis = block.financialStatementAnalysisResult;
  const dailyTradesSource = "منبع: آمار معاملات روزانه";
  const sourceMatch = message.match(/\s*(منبع: آمار معاملات روزانه)[.。]?\s*$/u);
  const hasDailyTradesSource = sourceMatch !== null;
  const renderedMessage = hasDailyTradesSource
    ? message.slice(0, sourceMatch.index).trimEnd()
    : message;
  const isRtlMessage =
    block.replyLanguage === "fa" || (!block.replyLanguage && containsPersianText(message));
  const localizedMessage = isRtlMessage
    ? isolateSignedNumbers(
        toPersianNumerals(
          renderedMessage.replace(
            /(قیمت(?:\s+نماد\s+\S+)?\s+برابر است با\s*)([\d,]+(?:\.\d+)?)(?:\s*ریال)?/u,
            (_match, label: string, rawPrice: string) => {
              const fractionDigits = rawPrice.split(".")[1]?.length ?? 0;
              const price = Number(rawPrice.replace(/,/g, ""));
              return `${label}${formatNumber(price, { maximumFractionDigits: fractionDigits })} ریال`;
            },
          ),
        ),
      )
    : renderedMessage;
  const tradingDateMatch = localizedMessage.match(
    /\s*(تاریخ معامله:\s*[\d۰-۹]{4}[/-][\d۰-۹]{1,2}[/-][\d۰-۹]{1,2}\.?)\s*$/u,
  );
  const tradingDate = tradingDateMatch?.[1].replace(/[.。]$/u, "");
  const mainMessage = tradingDateMatch
    ? localizedMessage.slice(0, tradingDateMatch.index).trimEnd()
    : localizedMessage;
  const displayMessage = mainMessage.replace(/[.。]\s*$/u, "").trimEnd();
  const showsMarkdown =
    displayMessage.length > 0 &&
    !typedQuarterlyTable &&
    !typedBalanceSheet &&
    !typedCashFlow &&
    !symbolSnapshot &&
    !valuationGauges &&
    !optionComparison &&
    !optionAnalytics &&
    !productionSales &&
    !fundPortfolio &&
    !fundHolders &&
    !majorShareholders &&
    !shareholderHoldings &&
    !greenValueBuyers &&
    !greenRanking &&
    !symbolComparison &&
    !imeSalesPreview &&
    !imeProductPrice &&
    !technicalOverview &&
    !technicalScreen &&
    !technicalRadar &&
    !fundCategoryList;
  // Feature 125 change «comparison-answer-image-share»: an own-industry comparison leaves the app as a picture of the
  // whole answer. The picture is recognised by the parser the screen uses and has a fixed width; inside it the
  // comparison renders its full table, also where the screen shows cards.
  const industryComparison = showsMarkdown ? parseIndustryComparison(displayMessage) : null;
  // Feature 075 change «product-mix-answer-image-share»: the product revenue mix table leaves the app the same way.
  const productMix =
    showsMarkdown && !industryComparison ? parseProductRevenueMix(displayMessage) : null;
  const markdownPicture = industryComparison
    ? {
        width: industryComparison.hasPriceEvidence ? 800 : 560,
        fileName: comparisonImageFileName(),
      }
    : productMix
      ? { width: 640, fileName: productMixImageFileName(productMix.symbol) }
      : null;
  const answerImage =
    gaugeImage ??
    productionImage ??
    fundImage ??
    fundHoldersImage ??
    holdingsImage ??
    greenValueImage ??
    greenRankingImage ??
    fundCategoryImage ??
    technicalOverviewImage ??
    symbolSnapshotImage ??
    symbolComparisonImage ??
    imeImage ??
    (markdownPicture
      ? {
          ...markdownPicture,
          content: (
            <MarkdownMessage content={displayMessage} direction={isRtlMessage ? "rtl" : "ltr"} />
          ),
        }
      : undefined);

  return (
    <div className={compact ? "flex" : "flex gap-4"} dir={isRtlMessage ? "rtl" : "ltr"}>
      {/* On phones the avatar column would take 44 px from every chart and table; the bubble layout identifies the speaker. */}
      {!compact && <AssistantAvatar />}
      <div
        className={`flex-1 space-y-5 min-w-0 ${isRtlMessage ? "text-right" : "text-left"}`}
        dir={isRtlMessage ? "rtl" : "ltr"}
      >
        {/* Feature 178: the answer's symbol was read from a mistyped word; say so before the answer. */}
        {block.entityCorrection && (
          <p
            className="text-xs leading-relaxed text-muted-foreground"
            data-testid="entity-correction-notice"
          >
            {isRtlMessage
              ? `«${block.entityCorrection.typed}» را «${block.entityCorrection.symbol}» در نظر گرفتم.`
              : `I read "${block.entityCorrection.typed}" as "${block.entityCorrection.symbol}".`}
          </p>
        )}
        {/* Feature 178 slice 2: the answer was computed for a rewritten question; show how it was understood. */}
        {block.questionRewrite && (
          <p
            className="text-xs leading-relaxed text-muted-foreground"
            data-testid="question-rewrite-notice"
          >
            {isRtlMessage
              ? `پرسش را این‌طور فهمیدم: «${block.questionRewrite.rewritten}»`
              : `I understood the question as: "${block.questionRewrite.rewritten}"`}
          </p>
        )}

        {block.monthlyActivityTrendResult && (
          <MonthlyTrendSummaryCards data={block.monthlyActivityTrendResult} />
        )}

        {(displayMessage.length > 0 ||
          tradingDate ||
          hasDailyTradesSource ||
          financialStatementAnalysis ||
          typedBalanceSheet ||
          typedCashFlow ||
          symbolSnapshot ||
          valuationGauges ||
          optionComparison ||
          optionAnalytics ||
          productionSales ||
          fundPortfolio ||
          fundHolders ||
          majorShareholders ||
          shareholderHoldings ||
          greenValueBuyers ||
          greenRanking ||
          symbolComparison ||
          imeSalesPreview ||
          imeProductPrice ||
          technicalOverview ||
          technicalScreen ||
          technicalRadar ||
          fundCategoryList) && (
          <div className="space-y-1">
            {showsMarkdown && (
              <MarkdownMessage content={displayMessage} direction={isRtlMessage ? "rtl" : "ltr"} />
            )}
            {typedQuarterlyTable && <QuarterlyFinancialTable model={typedQuarterlyTable} />}
            {typedBalanceSheet && <BalanceSheetReport result={typedBalanceSheet} />}
            {typedCashFlow && <CashFlowReport result={typedCashFlow} />}
            {symbolSnapshot && (
              <SymbolSnapshotCard
                data={symbolSnapshot}
                followed={followedSymbols?.has(symbolSnapshot.symbol) ?? false}
                showFollow={!readOnly}
                onAskTechnical={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {valuationGauges && <ValuationGaugeCards data={valuationGauges} />}
            {optionComparison && <OptionComparisonCard data={optionComparison} />}
            {optionAnalytics && <OptionAnalyticsCard data={optionAnalytics} />}
            {productionSales && (
              <ProductionSalesTrendCard
                data={productionSales}
                view={productionView}
                onViewChange={setProductionView}
              />
            )}
            {fundPortfolio && (
              <FundPortfolioCard data={fundPortfolio} onDataChange={setFundPortfolio} />
            )}
            {majorShareholders && (
              <MajorShareholdersCard
                data={majorShareholders}
                view={shareholdersView}
                window={shareholdersWindow}
                onViewChange={setShareholdersView}
                onWindowChange={setShareholdersWindow}
              />
            )}
            {shareholderHoldings && (
              <ShareholderHoldingsCard
                data={shareholderHoldings}
                holderKey={shownHolder?.key}
                onHolderChange={setHoldingsKey}
                onAskShare={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {greenValueBuyers && (
              <GreenValueBuyersCard
                data={greenValueBuyers}
                view={greenValueView}
                onViewChange={setGreenValueView}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {symbolComparison && (
              <SymbolComparisonCard
                data={symbolComparison}
                symbolMenu={
                  readOnly || actionsDisabled
                    ? undefined
                    : (symbol, companyName, trigger) => (
                        <SymbolActionsMenu
                          symbol={symbol}
                          companyName={companyName}
                          trigger={trigger}
                          side="bottom"
                          onAsk={(question) => onSuggested(question)}
                        />
                      )
                }
              />
            )}
            {greenRanking && (
              <GreenValuationRankingCard
                data={greenRanking}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {imeSalesPreview && <ImeSalesPreviewCard data={imeSalesPreview} />}
            {imeProductPrice && (
              <ImeProductPriceCard
                data={imeProductPrice}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {technicalOverview && (
              <TechnicalOverviewCard
                data={technicalOverview}
                chartLink={<ChartLink symbol={technicalOverview.symbol} label="نمودار تعاملی" />}
              />
            )}
            {technicalRadar && (
              <TechnicalRadarCard
                data={technicalRadar}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {technicalScreen && (
              <TechnicalScreenCard
                data={technicalScreen}
                screenPage={block.screenPage ?? undefined}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {fundCategoryList && (
              <FundCategoryListCard
                data={fundCategoryList}
                onAsk={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {fundHolders && (
              <FundHoldersCard
                data={fundHolders}
                onAskFund={
                  readOnly || actionsDisabled ? undefined : (question) => onSuggested(question)
                }
              />
            )}
            {financialStatementAnalysis && (
              <FinancialStatementAnalysisCard data={financialStatementAnalysis} />
            )}
            {tradingDate && (
              <p className="text-xs leading-relaxed text-muted-foreground">{tradingDate}</p>
            )}
            {hasDailyTradesSource && (
              <p className="text-xs leading-relaxed text-muted-foreground">{dailyTradesSource}</p>
            )}
          </div>
        )}

        {block.filters.length > 0 && !showsScreenerTable && (
          <div className="flex flex-wrap gap-2">
            {block.filters.map((filter) => (
              <span
                key={`${filter.label}:${filter.value}`}
                className="text-[11px] px-2.5 py-1 rounded-full bg-emerald-soft ring-1 ring-emerald/20 text-emerald"
              >
                {filter.label}: {filter.value}
              </span>
            ))}
          </div>
        )}

        {showsScreenerTable && block.table && (
          <ScannerResultTable
            table={block.table}
            metadataLabel={tableMetadataLabel}
            filters={block.filters}
            onAskSymbol={
              readOnly || actionsDisabled
                ? undefined
                : (symbol) =>
                    onSuggested(
                      block.table?.salesGrowthMetadata ? `روند فروش ماهانه ${symbol}` : symbol,
                    )
            }
            originalQuery={disclosureOriginalQuery}
            onPageChange={onPageChange}
            followedSymbols={followedSymbols}
            showFollow={!readOnly}
            screenPage={block.screenPage ?? undefined}
          />
        )}

        {block.monthlyActivityTrendResult && (
          <MonthlyActivityTrendChart
            data={block.monthlyActivityTrendResult}
            psVisualization={block.psVisualizationResult}
          />
        )}

        {block.monthlyActivityTrendResult && block.imeMonthlyPreview && (
          <ImeMonthlyPreviewLine row={block.imeMonthlyPreview} />
        )}

        {block.monthlyProductComparisonResult && (
          <MonthlyProductComparisonCard
            data={block.monthlyProductComparisonResult}
            sourceText={block.message}
          />
        )}

        {isSuccessfulProductTrend && block.monthlyProductTrendResult && (
          <MonthlyProductTrendChart data={block.monthlyProductTrendResult} />
        )}

        {block.psVisualizationResult && !block.monthlyActivityTrendResult && (
          <PsGauge data={block.psVisualizationResult} />
        )}

        {block.disclosureListingResult && (
          <DisclosureListingTable
            result={block.disclosureListingResult}
            originalQuery={disclosureOriginalQuery}
            onPageChange={onDisclosurePageChange}
          />
        )}

        {!readOnly && analysis?.hint?.offer && (
          <AnalysisOfferCard
            hint={analysis.hint}
            choice={analysis.choice}
            onChange={analysis.onChoiceChange}
            disabled={actionsDisabled}
            compact={compact}
            creditHref={compact ? "/m/account" : "/profile"}
            onConfirm={() => onSuggested(OFFER_CONFIRM_TEXT, analysis.hint!.offer!.confirmActionId)}
            onCancel={() => onSuggested(OFFER_CANCEL_TEXT, analysis.hint!.offer!.cancelActionId)}
          />
        )}

        {/* Citations are only shown for non-scanner responses (e.g. single-symbol analysis).
            When a scanner table is present the table's freshness indicators already
            show data provenance per cell — a separate citation list would duplicate every row. */}
        {!isSuccessfulProductTrend && !block.table && block.citations.length > 0 && (
          <div className="text-[11px] text-muted-foreground space-y-1">
            {block.citations.map((citation, index) => (
              <div key={`${citation.symbolCode}:${citation.metricCode}:${index}`}>
                {citation.symbolCode} · {citation.metricCode} · {citation.freshnessStatus}
              </div>
            ))}
          </div>
        )}

        <div className="flex items-center gap-3 text-[10px] text-muted-foreground">
          {typeof block.confidence === "number" && (
            <>
              <span className="flex items-center gap-1">
                <ShieldCheck className="size-3 text-emerald" />
                اطمینان {toPersianDigits(Math.round(block.confidence * 100))}٪
              </span>
              {/* BUG-166: spaces only for copied text («۵۸٪ · ۰ اعتبار»); the flex gap keeps the look. */}
              <span>
                <span className="sr-only"> </span>·<span className="sr-only"> </span>
              </span>
            </>
          )}
          <span>{toPersianDigits(block.creditsUsed)} اعتبار مصرف شد</span>
        </div>

        {block.fundFairUseNote && (
          <p className="text-[11px] text-muted-foreground" data-testid="fund-fair-use-note">
            {block.fundFairUseNote}
          </p>
        )}

        {!readOnly && (
          <AnswerActions
            text={displayMessage}
            onRegenerate={onRegenerate}
            image={answerImage}
            imageFormats={shareholderFormats}
            pictureKey={answerMessageId ? `answer:${answerMessageId}` : undefined}
            pictureMessageId={answerMessageId ?? undefined}
            pictureCredits={symbolComparisonImage ? symbolComparison?.columns.length : undefined}
            disabled={actionsDisabled}
          />
        )}

        {!readOnly && showDiagnostics && block.orchestration && (
          <OrchestrationDiagnosticsPanel orchestration={block.orchestration} />
        )}

        {!readOnly && suggestedActions.length > 0 && (
          <div
            className="flex flex-wrap gap-2 pt-1"
            role="group"
            aria-label={
              block.replyLanguage === "fa" ? "پیشنهادهای ادامه گفتگو" : "Suggested next actions"
            }
          >
            {suggestedActions.map((action) => (
              <button
                key={action.id}
                type="button"
                disabled={actionsDisabled}
                onClick={() => {
                  if (actionsDisabled) return;
                  if (action.kind === OPEN_QUESTION_CATALOG_KIND) onOpenQuestionCatalog?.();
                  else onSuggested(action.message, action.id);
                }}
                className="px-3 py-1.5 rounded-full ring-1 ring-emerald/30 bg-emerald-soft text-[11px] text-emerald hover:bg-emerald/15 focus-visible:outline-none focus-visible:ring-2 transition disabled:opacity-50 disabled:cursor-not-allowed"
              >
                {action.label}
              </button>
            ))}
          </div>
        )}

        {!readOnly && block.suggestedQuestions.length > 0 && (
          <div className="flex flex-wrap gap-2 pt-1">
            {block.suggestedQuestions.map((question) => (
              <button
                key={question}
                disabled={actionsDisabled}
                onClick={() => !actionsDisabled && onSuggested(question)}
                className="px-3 py-1.5 rounded-full ring-1 ring-hairline bg-white/5 text-[11px] text-muted-foreground hover:text-foreground hover:bg-white/10 transition"
              >
                {question}
              </button>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}

function MonthlyProductComparisonCard({
  data,
  sourceText,
}: {
  data: NonNullable<AssistantChatBlock["monthlyProductComparisonResult"]>;
  sourceText?: string;
}) {
  const format = (value?: number) =>
    value == null
      ? "—"
      : new Intl.NumberFormat("fa-IR", { maximumFractionDigits: 2 }).format(value);
  const currentPeriod = resolveJalaliPeriod(data.currentPeriod, sourceText, "جاری");
  const comparisonPeriod = resolveJalaliPeriod(data.comparisonPeriod, sourceText, "مقایسه");
  const currentSalesLabel = `فروش ${formatJalaliPeriod(currentPeriod) ?? "دوره جاری"}`;
  const comparisonSalesLabel = `فروش ${formatJalaliPeriod(comparisonPeriod) ?? "دوره مقایسه"}`;
  const visibleWarnings = data.warnings.filter((warning) => warning !== "PartialDecomposition");
  const visibleProducts = data.products
    .filter((item) => !(item.currentSales === 0 && item.comparisonSales === 0))
    .slice(0, 20);
  return (
    <section
      dir="rtl"
      className="space-y-3 rounded-xl border border-hairline p-3"
      aria-label="مقایسه فروش محصولات"
    >
      <div className="text-sm font-medium">مقایسه فروش محصولات {data.companyText}</div>
      {data.clarificationMessage && (
        <p role="status" className="text-amber-500">
          {data.clarificationMessage}
        </p>
      )}
      {data.currentTotalSales != null && (
        <div className="grid grid-cols-2 gap-2 text-xs">
          <span>
            {currentSalesLabel}: {format(data.currentTotalSales)}
          </span>
          <span>
            {comparisonSalesLabel}: {format(data.comparisonTotalSales)}
          </span>
          <span>تغییر فروش: {format(data.salesChange)}</span>
          <span>درصد تغییر: {format(data.salesChangePercent)}٪</span>
        </div>
      )}
      {visibleProducts.length > 0 && (
        <>
          <div className="hidden md:block overflow-x-auto">
            <table className="w-full text-xs text-right">
              <thead>
                <tr className="border-b border-hairline">
                  <th className="p-2">محصول</th>
                  <th className="p-2">{currentSalesLabel}</th>
                  <th className="p-2">{comparisonSalesLabel}</th>
                  <th className="p-2">تغییر</th>
                </tr>
              </thead>
              <tbody>
                {visibleProducts.map((item, index) => (
                  <tr key={`${item.title}:${index}`} className="border-b border-hairline/60">
                    <td className="p-2">
                      {item.title} {item.unit ? `(${item.unit})` : ""}
                    </td>
                    <td className="p-2">{format(item.currentSales)}</td>
                    <td className="p-2">{format(item.comparisonSales)}</td>
                    <td className="p-2">{format(item.salesChange)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="md:hidden space-y-2">
            {visibleProducts.map((item, index) => (
              <article
                key={`${item.title}:mobile:${index}`}
                className="rounded-lg border border-hairline/70 p-2.5 text-xs"
              >
                <div className="mb-2 font-medium">
                  {item.title} {item.unit ? `(${item.unit})` : ""}
                </div>
                <div className="grid grid-cols-2 gap-2">
                  <div className="rounded-md bg-muted/30 p-2">
                    <div className="text-[10px] text-muted-foreground">{currentSalesLabel}</div>
                    <div className="mt-1 font-medium">{format(item.currentSales)}</div>
                  </div>
                  <div className="rounded-md bg-muted/30 p-2">
                    <div className="text-[10px] text-muted-foreground">{comparisonSalesLabel}</div>
                    <div className="mt-1 font-medium">{format(item.comparisonSales)}</div>
                  </div>
                </div>
                <div className="mt-2 flex items-center justify-between rounded-md bg-emerald-soft/50 px-2 py-1.5">
                  <span>تغییر فروش</span>
                  <span className="font-medium">{format(item.salesChange)}</span>
                </div>
                {(item.quantityEffect != null || item.priceEffect != null) && (
                  <details className="mt-2">
                    <summary className="cursor-pointer text-[11px] text-muted-foreground">
                      جزئیات اثرگذاری
                    </summary>
                    <div className="mt-2 grid grid-cols-2 gap-2 text-[11px]">
                      <span>اثر مقدار: {format(item.quantityEffect)}</span>
                      <span>اثر نرخ: {format(item.priceEffect)}</span>
                    </div>
                  </details>
                )}
              </article>
            ))}
          </div>
        </>
      )}
      {visibleWarnings.length > 0 && (
        <div className="text-xs text-amber-500" role="status">
          {visibleWarnings.join(" · ")}
        </div>
      )}
      {data.evidence.length > 0 && (
        <div className="text-[11px] text-muted-foreground">منبع: نوآوران امین</div>
      )}
    </section>
  );
}

function formatJalaliPeriod(period?: string) {
  const match = period?.match(/^(\d{4})[/-](\d{1,2})/);
  if (!match) return undefined;
  const year = toPersianDigits(match[1]);
  const month = Number(match[2]);
  const monthName = [
    "فروردین",
    "اردیبهشت",
    "خرداد",
    "تیر",
    "مرداد",
    "شهریور",
    "مهر",
    "آبان",
    "آذر",
    "دی",
    "بهمن",
    "اسفند",
  ][month - 1];
  return monthName ? `${monthName} ${year}` : undefined;
}

function resolveJalaliPeriod(
  period: string | undefined,
  sourceText: string | undefined,
  qualifier: "جاری" | "مقایسه",
) {
  if (formatJalaliPeriod(period)) return period;
  const normalized = sourceText?.replace(/[۰-۹]/g, (digit) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)));
  const numericPeriod = normalized?.match(
    new RegExp(`دوره ${qualifier}:\\s*(\\d{4}[/-]\\d{1,2})`),
  )?.[1];
  if (numericPeriod) return numericPeriod;

  const monthNames = [
    "فروردین",
    "اردیبهشت",
    "خرداد",
    "تیر",
    "مرداد",
    "شهریور",
    "مهر",
    "آبان",
    "آذر",
    "دی",
    "بهمن",
    "اسفند",
  ];
  const monthPattern = monthNames.join("|");
  const monthPeriod = sourceText?.match(
    new RegExp(`دوره ${qualifier}:\\s*(${monthPattern})\\s*([۰-۹0-9]{4})`),
  );
  if (!monthPeriod) return undefined;
  const month = monthNames.indexOf(monthPeriod[1]) + 1;
  const year = monthPeriod[2].replace(/[۰-۹]/g, (digit) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)));
  return `${year}/${month}`;
}

function getMonthlySalesMetadataLabel(block: AssistantChatBlock) {
  if (!isTechnicalMonthlySalesUnitNote(block.message)) return undefined;
  if (
    !block.table?.columns.some((column) =>
      column.identifier.toUpperCase().startsWith("MONTHLY_SALES"),
    )
  ) {
    return undefined;
  }

  return "واحد: میلیون ریال";
}

function isTechnicalMonthlySalesUnitNote(message: string) {
  return message.trim() === "Unit: million Rials";
}

function DisclosureListingTable({
  result,
  originalQuery,
  onPageChange,
}: {
  result: DisclosureListingResult;
  originalQuery?: string;
  onPageChange?: (page: number, originalQuery: string) => void;
}) {
  const stale = result.freshnessReasonCode.toLowerCase().includes("stale");
  return (
    <section dir="rtl" className="space-y-3 rounded-xl border border-hairline p-3">
      {(stale || result.coverageStatus !== "Complete") && (
        <p role="status" className="text-xs text-amber-500">
          {stale ? "بخشی از داده‌ها ممکن است به‌روز نباشند." : "پوشش اطلاعیه‌ها کامل نیست."}
        </p>
      )}
      <div className="overflow-x-auto">
        <table className="min-w-[680px] w-full text-right text-xs">
          <thead>
            <tr className="border-b border-hairline">
              <th className="p-2">نماد</th>
              <th className="p-2">عنوان</th>
              <th className="p-2">نوع</th>
              <th className="p-2">انتشار</th>
              <th className="p-2">دریافت</th>
            </tr>
          </thead>
          <tbody>
            {result.items.map((item) => (
              <tr key={item.disclosureId} className="border-b border-hairline/60">
                <td className="p-2">
                  <bdi>{item.symbol ?? item.companyName ?? "—"}</bdi>
                </td>
                <td className="p-2">
                  {item.title}
                  {item.isRevised ? " (اصلاحی)" : ""} ({consolidationLabel(item.isComposing)})
                </td>
                <td className="p-2">{disclosureTypeLabels[item.type] ?? item.type}</td>
                <td className="p-2">{formatDisclosurePublicationDate(item.publishedAt)}</td>
                <td className="p-2">{formatDisclosureReceiptDate(item.receivedAt)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {result.items.length === 0 && (
        <p className="text-sm text-muted-foreground">اطلاعیه‌ای یافت نشد.</p>
      )}
      <nav aria-label="صفحه‌بندی اطلاعیه‌ها" className="flex items-center justify-between text-xs">
        <button
          type="button"
          disabled={!result.hasPreviousPage || !originalQuery}
          onClick={() => originalQuery && onPageChange?.(result.page - 1, originalQuery)}
        >
          صفحه قبل
        </button>
        <span>
          صفحه {result.page} از {result.totalPages || 1}
        </span>
        <button
          type="button"
          disabled={!result.hasNextPage || !originalQuery}
          onClick={() => originalQuery && onPageChange?.(result.page + 1, originalQuery)}
        >
          صفحه بعد
        </button>
      </nav>
    </section>
  );
}

function ScannerResultTable({
  table,
  metadataLabel,
  filters,
  originalQuery,
  onPageChange,
  followedSymbols,
  showFollow = true,
  onAskSymbol,
  screenPage,
}: {
  table: ScannerTable;
  metadataLabel?: string;
  filters?: AssistantChatBlock["filters"];
  originalQuery?: string;
  onPageChange?: (page: number, originalQuery?: string, pageSize?: number) => void;
  followedSymbols?: ReadonlySet<string>;
  showFollow?: boolean;
  onAskSymbol?: (symbol: string) => void;
  /** Feature 210: the answer shows ten saved rows and opens more on request; no re-sent question. */
  screenPage?: ScreenPage;
}) {
  const paging = useScreenPaging(screenPage, (result) => result.table?.rows ?? []);
  const { page, pageSize, totalPages, matchingSymbolCount } = table.executionFacts;
  const shown =
    paging.appended.length > 0 ? { ...table, rows: [...table.rows, ...paging.appended] } : table;
  const model = buildScreenerTableModel(shown, { filters, unitNote: metadataLabel });
  const rankFrom = (Math.max(1, page) - 1) * Math.max(1, pageSize) + 1;

  return (
    <ScreenerTable
      model={model}
      rankFrom={screenPage ? 1 : rankFrom}
      followedSymbols={followedSymbols}
      showFollow={showFollow}
      onAskSymbol={onAskSymbol}
      footer={
        screenPage ? (
          <ScreenPager paging={paging} />
        ) : (
          totalPages > 1 && (
            <div className="flex items-center justify-between gap-2">
              <span className="font-fanum">
                {toPersianDigits(matchingSymbolCount)} نتیجه · صفحه {toPersianDigits(page)} از{" "}
                {toPersianDigits(totalPages)}
              </span>
              <div className="flex items-center gap-1">
                <button
                  type="button"
                  disabled={page <= 1 || !onPageChange}
                  onClick={() => onPageChange?.(page - 1, originalQuery, pageSize)}
                  className="grid size-7 place-items-center rounded-md transition hover:bg-surface-2 disabled:cursor-not-allowed disabled:opacity-30"
                  aria-label="صفحه قبل"
                >
                  <ChevronRight className="size-3.5" />
                </button>
                <button
                  type="button"
                  disabled={page >= totalPages || !onPageChange}
                  onClick={() => onPageChange?.(page + 1, originalQuery, pageSize)}
                  className="grid size-7 place-items-center rounded-md transition hover:bg-surface-2 disabled:cursor-not-allowed disabled:opacity-30"
                  aria-label="صفحه بعد"
                >
                  <ChevronLeft className="size-3.5" />
                </button>
              </div>
            </div>
          )
        )
      }
    />
  );
}

function containsPersianText(text: string) {
  return /[\u0600-\u06ff\u0750-\u077f]/u.test(text);
}

function isRenderableEmptyTable(table: ScannerTable) {
  return Boolean(table.salesGrowthMetadata || table.missingDataWarnings.length > 0);
}

function StreamingPlaceholder() {
  return <AnalysisProgress className="animate-fade-up gap-4" />;
}
