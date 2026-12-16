import { useState } from "react";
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
  formatPercent,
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
import { FollowSymbolButton } from "@/components/app/follow-symbol-button";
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
  technicalOverviewPicture,
  greenValueBuyersPicture,
  shareholderHoldingsPicture,
} from "@/components/app/answer-card-pictures";
import { OptionComparisonCard } from "@/components/app/option-comparison-card";
import { OptionAnswerMessageContext } from "@/components/app/option-answer-refresh-context";
import { OptionAnswerRefreshScopeProvider } from "@/components/app/option-answer-refresh-scope";
import { ProductionSalesTrendCard } from "@/components/app/production-sales-trend-card";
import { FundHoldersCard } from "@/components/app/fund-holders-card";
import { MajorShareholdersCard } from "@/components/app/major-shareholders-card";
import { ShareholderHoldingsCard } from "@/components/app/shareholder-holdings-card";
import { GreenValueBuyersCard } from "@/components/app/green-value-buyers-card";
import { GreenValuationRankingCard } from "@/components/app/green-valuation-ranking-card";
import {
  ImeMonthlyPreviewLine,
  ImeSalesPreviewCard,
} from "@/components/app/ime-sales-preview-card";
import { ImeProductPriceCard } from "@/components/app/ime-product-price-card";
import { withoutImeMonthlyLines } from "@/lib/chat/ime-sales-preview";
import { TechnicalOverviewCard } from "@/components/app/technical-overview-card";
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
}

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
      <FundPortfolioMonthScopeProvider>{list}</FundPortfolioMonthScopeProvider>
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
  /** Feature 164: render the answer without any control that acts (see {@link ReadOnlyAssistantAnswer}). */
  readOnly?: boolean;
}) {
  const compact = useAnswerDensity() === "compact";
  const isSuccessfulProductTrend = block.monthlyProductTrendResult?.resolutionState === "Resolved";
  const tableMetadataLabel = block.tableMetadataLabel ?? getMonthlySalesMetadataLabel(block);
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
            {technicalOverview && <TechnicalOverviewCard data={technicalOverview} />}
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

        {block.filters.length > 0 && (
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

        {!isSuccessfulProductTrend &&
          block.table &&
          (block.table.rows.length > 0 || isRenderableEmptyTable(block.table)) && (
            <ScannerResultTable
              table={block.table}
              metadataLabel={tableMetadataLabel}
              originalQuery={disclosureOriginalQuery}
              onPageChange={onPageChange}
              followedSymbols={followedSymbols}
              showFollow={!readOnly}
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
              <span>·</span>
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
            disabled={actionsDisabled}
          />
        )}

        {!readOnly && showDiagnostics && block.orchestration && (
          <OrchestrationDiagnosticsPanel orchestration={block.orchestration} />
        )}

        {!readOnly && (block.suggestedActions ?? []).length > 0 && (
          <div
            className="flex flex-wrap gap-2 pt-1"
            role="group"
            aria-label={
              block.replyLanguage === "fa" ? "پیشنهادهای ادامه گفتگو" : "Suggested next actions"
            }
          >
            {(block.suggestedActions ?? []).map((action) => (
              <button
                key={action.id}
                type="button"
                disabled={actionsDisabled}
                onClick={() => !actionsDisabled && onSuggested(action.message, action.id)}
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
  originalQuery,
  onPageChange,
  followedSymbols,
  showFollow = true,
}: {
  table: ScannerTable;
  metadataLabel?: string;
  originalQuery?: string;
  onPageChange?: (page: number, originalQuery?: string, pageSize?: number) => void;
  followedSymbols?: ReadonlySet<string>;
  showFollow?: boolean;
}) {
  const isPersianTable = isRtlFinancialTable(table);
  const { page, pageSize, totalPages, matchingSymbolCount } = table.executionFacts;
  const hasPagination = totalPages > 1;
  const isSalesGrowth = Boolean(table.salesGrowthMetadata);

  return (
    <div className="space-y-2">
      <div
        className="rounded-2xl overflow-x-auto ring-1 ring-hairline bg-surface/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
        dir={isPersianTable ? "rtl" : "ltr"}
        // Focusable so keyboard users can scroll a table wider than a phone screen (WCAG 2.1.1).
        tabIndex={0}
        role="region"
        aria-label="جدول نتایج"
      >
        {metadataLabel && (
          <div
            className="flex justify-start px-4 pt-2 text-[10px] text-muted-foreground"
            data-testid="table-metadata"
            dir="ltr"
          >
            <span dir="rtl">{metadataLabel}</span>
          </div>
        )}

        {isSalesGrowth && <SalesGrowthTableStatus table={table} />}
        <table className={`w-full text-sm ${isPersianTable ? "text-right" : "text-left"}`}>
          <thead className="bg-white/5">
            <tr>
              {table.columns.map((column) => (
                <th
                  key={column.identifier}
                  className={`px-4 py-2.5 font-medium text-muted-foreground text-xs ${
                    isPersianTable ? "text-right" : "text-left"
                  }`}
                >
                  {isPersianTable ? localizeColumnDisplayName(column) : column.displayName}
                </th>
              ))}
            </tr>
          </thead>
          <tbody className="divide-y divide-hairline">
            {table.rows.map((row) => (
              <tr key={row.symbolCode}>
                {table.columns.map((column) => {
                  const cell = getRenderableCell(row, column.identifier);
                  return (
                    <td
                      key={column.identifier}
                      className={`px-4 py-2.5 text-foreground/80 mono ${
                        isPersianTable ? "text-right" : "text-left"
                      }`}
                    >
                      {formatScannerCell(cell, column.identifier, isSalesGrowth)}
                      {shouldShowFreshnessStatus(cell?.freshnessStatus) && (
                        <span className="block text-[9px] text-muted-foreground">
                          {cell.freshnessStatus}
                        </span>
                      )}
                      {column.identifier.toUpperCase() === "SYMBOL" && (
                        <ExpressionValues row={row} />
                      )}
                      {showFollow &&
                        column.identifier.toUpperCase() === "SYMBOL" &&
                        row.symbolCode && (
                          <span className="mt-1 block">
                            <FollowSymbolButton
                              symbol={row.symbolCode}
                              compact
                              followed={followedSymbols?.has(row.symbolCode) ?? false}
                            />
                          </span>
                        )}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      {hasPagination && (
        <div
          className="flex items-center justify-between px-1 text-xs text-muted-foreground"
          dir="rtl"
        >
          <span>
            {toPersianDigits(matchingSymbolCount)} نتیجه · صفحه {toPersianDigits(page)} از{" "}
            {toPersianDigits(totalPages)}
          </span>
          <div className="flex items-center gap-1">
            <button
              disabled={page <= 1 || !onPageChange}
              onClick={() => onPageChange?.(page - 1, originalQuery, pageSize)}
              className="p-1 rounded-md hover:bg-white/10 disabled:opacity-30 disabled:cursor-not-allowed transition"
              aria-label="صفحه قبل"
            >
              <ChevronRight className="size-3.5" />
            </button>
            <button
              disabled={page >= totalPages || !onPageChange}
              onClick={() => onPageChange?.(page + 1, originalQuery, pageSize)}
              className="p-1 rounded-md hover:bg-white/10 disabled:opacity-30 disabled:cursor-not-allowed transition"
              aria-label="صفحه بعد"
            >
              <ChevronLeft className="size-3.5" />
            </button>
          </div>
        </div>
      )}
    </div>
  );
}

/** Feature 204 phase 4: the values that made a row match a market filter expression (e.g. volume, avg(volume,20)). */
function ExpressionValues({ row }: { row: ScannerTable["rows"][number] }) {
  const values = (row.expressionExplanations ?? [])
    .flatMap((item) => Object.entries(item.values))
    .filter((entry): entry is [string, number] => entry[1] !== null && entry[1] !== undefined)
    .slice(0, 4);
  if (values.length === 0) return null;
  return (
    <span
      className="mt-1 block text-[10px] text-muted-foreground"
      dir="ltr"
      data-testid="expression-values"
    >
      {values.map(([name, value]) => `${name} = ${formatExpressionValue(value)}`).join(" · ")}
    </span>
  );
}

function formatExpressionValue(value: number) {
  const magnitude = Math.abs(value);
  if (magnitude >= 1e9) return `${toPersianNumerals(Number((value / 1e9).toFixed(1)))} میلیارد`;
  if (magnitude >= 1e6) return `${toPersianNumerals(Number((value / 1e6).toFixed(1)))} میلیون`;
  return toPersianNumerals(Number(value.toFixed(2)));
}

function containsPersianText(text: string) {
  return /[\u0600-\u06ff\u0750-\u077f]/u.test(text);
}

function isRenderableEmptyTable(table: ScannerTable) {
  return Boolean(table.salesGrowthMetadata || table.missingDataWarnings.length > 0);
}

function SalesGrowthTableStatus({ table }: { table: ScannerTable }) {
  const metadata = table.salesGrowthMetadata;
  const rowMetadata = table.rows[0]?.salesGrowthMetadata;
  if (!metadata) return null;

  const statusLabel =
    metadata.selectionStatus === "Available"
      ? "قابل استفاده"
      : metadata.selectionStatus === "Partial"
        ? "ناقص"
        : "در دسترس نیست";
  const baseline = rowMetadata?.baselinePeriod
    ? `مبنای مقایسه: ${formatPeriod(rowMetadata.baselinePeriod)}`
    : rowMetadata?.baselineWindow.length
      ? `پنجره مبنا: ${formatPeriod(rowMetadata.baselineWindow[0])} تا ${formatPeriod(rowMetadata.baselineWindow[rowMetadata.baselineWindow.length - 1])}`
      : undefined;

  return (
    <div
      className="space-y-1 px-4 py-2 text-[11px] text-muted-foreground"
      dir="rtl"
      data-testid="sales-growth-table-status"
    >
      <div>
        دوره هدف: {formatPeriod(metadata.targetCommonPeriod)} · پوشش:{" "}
        {toPersianDigits(metadata.coverageNumerator)} از{" "}
        {toPersianDigits(metadata.coverageDenominator)} (
        {toPersianNumerals(metadata.coveragePercent)}
        ٪) · وضعیت: {statusLabel}
      </div>
      {baseline && <div>{baseline}</div>}
      {rowMetadata?.freshnessSource && <div>منبع تازگی: {rowMetadata.freshnessSource}</div>}
      {rowMetadata?.latestObservedAtUtc && (
        <div>آخرین مشاهده: {formatPeriod(rowMetadata.latestObservedAtUtc)}</div>
      )}
      {metadata.mixedPeriods && (
        <div className="text-amber-500">هشدار: نتایج دوره‌های ترکیبی دارند.</div>
      )}
      {table.missingDataWarnings.map((warning) => (
        <div key={warning} className="text-amber-500" role="status">
          {warning}
        </div>
      ))}
      {table.rows.length === 0 && <div>داده‌ای برای نمایش وجود ندارد.</div>}
    </div>
  );
}

function formatPeriod(value: string) {
  const match = value.match(/^(\d{4})-(\d{2})-(\d{2})/u);
  return toPersianDigits(match ? `${match[1]}/${match[2]}` : value);
}

function formatScannerCell(
  cell: ScannerTable["rows"][number]["cells"][string] | undefined,
  columnIdentifier: string,
  isSalesGrowth: boolean,
) {
  if (!cell || (cell.formattedValue === undefined && cell.value === undefined)) {
    return isSalesGrowth ? "در دسترس نیست" : "—";
  }
  if (cell.formattedValue !== undefined) return cell.formattedValue;
  if (cell.value === undefined) return isSalesGrowth ? "در دسترس نیست" : "—";

  const key = columnIdentifier.toUpperCase();
  return key.includes("GROWTH_PERCENT") || key.includes("CHANGE_PCT")
    ? formatPercent(cell.value, false)
    : formatNumber(cell.value, { maximumFractionDigits: 2 });
}

function shouldShowFreshnessStatus(status?: string) {
  return Boolean(status && status !== "Persisted");
}

function getRenderableCell(row: ScannerTable["rows"][number], columnIdentifier: string) {
  const key = columnIdentifier.toUpperCase();
  if (key === "SYMBOL") {
    return {
      ...row.cells[columnIdentifier],
      formattedValue: row.symbolCode || row.cells[columnIdentifier]?.formattedValue,
      freshnessStatus: row.cells[columnIdentifier]?.freshnessStatus ?? "Persisted",
    };
  }

  if (key === "COMPANY_NAME" || key === "COMPANY") {
    return {
      ...row.cells[columnIdentifier],
      formattedValue: row.companyName || row.cells[columnIdentifier]?.formattedValue,
      freshnessStatus: row.cells[columnIdentifier]?.freshnessStatus ?? "Persisted",
    };
  }

  return row.cells[columnIdentifier];
}

function localizeColumnDisplayName(column: ScannerTable["columns"][number]) {
  const key = column.identifier.toUpperCase();
  const displayName = column.displayName.toUpperCase();
  if (key === "PE_TTM" || displayName === "PE_TTM") return "PE_TTM";
  if (key === "PS_TTM" || displayName === "PS_TTM") return "PS_TTM";

  const localizedLabels: Record<string, string> = {
    SYMBOL: "نماد",
    COMPANY: "شرکت",
    PE_TTM: "نسبت قیمت به درآمد دوازده‌ماهه",
    PS_TTM: "نسبت قیمت به فروش دوازده‌ماهه",
    LATEST_PRICE: "آخرین قیمت",
    DAILY_CHANGE_PERCENT: "تغییر روزانه %",
    MARKET_CAP: "ارزش بازار",
    AVG_12M_MONTHLY_SALES: "متوسط فروش ۱۲ ماهه",
  };

  const salesGrowthLabels: Record<string, string> = {
    MONTHLY_SALES: "فروش آخرین دوره",
    MONTHLY_SALES_BASELINE_PREVIOUS_MONTH: "فروش ماه قبل",
    MONTHLY_SALES_BASELINE_SAME_MONTH_PREVIOUS_YEAR: "فروش ماه مشابه سال قبل",
    MONTHLY_SALES_BASELINE_AVERAGE_PREVIOUS_12_MONTHS: "میانگین فروش ۱۲ ماه قبل",
    MONTHLY_SALES_GROWTH_PERCENT: "درصد رشد",
    MONTHLY_SALES_GROWTH_MULTIPLE: "نسبت فروش",
  };

  return (
    salesGrowthLabels[key] ??
    localizedLabels[key] ??
    localizedLabels[displayName] ??
    column.displayName
  );
}

function isRtlFinancialTable(table: ScannerTable) {
  if (table.columns.some((column) => containsPersianText(column.displayName))) return true;

  return table.rows.some((row) => {
    if (containsPersianText(row.symbolCode) || containsPersianText(row.companyName ?? "")) {
      return true;
    }

    return Object.values(row.cells).some((cell) =>
      containsPersianText(String(cell?.formattedValue ?? cell?.value ?? "")),
    );
  });
}

function StreamingPlaceholder() {
  return <AnalysisProgress className="animate-fade-up gap-4" />;
}
