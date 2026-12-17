// Feature 191 change «answer-card-images»: the one owner of each answer card's share picture. The web share button
// (message-list.tsx, major-shareholders-pictures.tsx) and the Telegram picture (src/telegram-image) take the content,
// width and file name from here, so the two cannot drift.
import { FundCategoryListCard } from "@/components/app/fund-category-list-card";
import { FundHoldersCard } from "@/components/app/fund-holders-card";
import { FundPortfolioCard } from "@/components/app/fund-portfolio-card";
import { GreenValuationRankingCard } from "@/components/app/green-valuation-ranking-card";
import { GreenValueBuyersCard } from "@/components/app/green-value-buyers-card";
import { ImeProductPriceCard } from "@/components/app/ime-product-price-card";
import { ImeSalesPreviewCard } from "@/components/app/ime-sales-preview-card";
import { majorShareholdersPictures } from "@/components/app/major-shareholders-pictures";
import { ShareholderHoldingsCard } from "@/components/app/shareholder-holdings-card";
import { SymbolComparisonCard } from "@/components/app/symbol-comparison-card";
import { SymbolSnapshotCardView } from "@/components/app/symbol-snapshot-card-view";
import { TechnicalOverviewCard } from "@/components/app/technical-overview-card";
import type { SymbolSnapshotResult } from "@/lib/chat.functions";
import {
  fundCategoryListImageFileName,
  fundHoldersImageFileName,
  fundPortfolioImageFileName,
  greenValuationRankingImageFileName,
  greenValueBuyersImageFileName,
  imeProductPriceImageFileName,
  imeSalesPreviewImageFileName,
  shareholderHoldingsImageFileName,
  symbolComparisonImageFileName,
  symbolSnapshotImageFileName,
  technicalOverviewImageFileName,
} from "@/lib/chat/answer-image";
import {
  shamsiDate,
  type TechnicalOverviewCard as TechnicalOverviewData,
} from "@/lib/chat/technical-overview";
import type { FundCategoryListCard as FundCategoryListData } from "@/lib/chat/fund-category-list";
import type { FundHoldersCard as FundHoldersData } from "@/lib/chat/fund-holders";
import {
  fundDisplayName,
  type FundPortfolioCard as FundPortfolioData,
} from "@/lib/chat/fund-portfolio";
import type { GreenValuationRankingCard as GreenRankingData } from "@/lib/chat/green-valuation-ranking";
import type { GreenValueBuyersCard as GreenValueBuyersData } from "@/lib/chat/green-value-buyers";
import type {
  MajorShareholdersCard as MajorShareholdersData,
  MajorShareholdersView,
  MajorShareholdersWindow,
} from "@/lib/chat/major-shareholders";
import type { ShareholderHoldingsCard as ShareholderHoldingsData } from "@/lib/chat/shareholder-holdings";
import type { ImeProductPriceCard as ImeProductPriceData } from "@/lib/chat/ime-product-price";
import type { ImeSalesPreviewCard as ImeSalesPreviewData } from "@/lib/chat/ime-sales-preview";
import type { SymbolComparisonCard as SymbolComparisonData } from "@/lib/chat/symbol-comparison";
import type { AnswerImageSource } from "@/lib/chat/use-answer-image";

/** The phone layout every card picture uses. */
export const CARD_PICTURE_WIDTH = 560;

/** Feature 179: the month on screen. */
export function fundPortfolioPicture(card: FundPortfolioData): AnswerImageSource {
  return {
    content: <FundPortfolioCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: fundPortfolioImageFileName(fundDisplayName(card), card.periodEndJalali),
    variant: card.periodEndDate,
  };
}

/** Feature 180. */
export function fundHoldersPicture(card: FundHoldersData): AnswerImageSource {
  return {
    content: <FundHoldersCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: fundHoldersImageFileName(
      card.symbol,
      card.months[card.months.length - 1]?.periodEndJalali ?? null,
    ),
  };
}

/**
 * Feature 182: the picture of the view and period on screen; the changes picture only when that period has a change,
 * otherwise the full card (the web offers the changes picture disabled then).
 */
export function majorShareholdersPicture(
  card: MajorShareholdersData,
  view: MajorShareholdersView,
  window: MajorShareholdersWindow,
): AnswerImageSource {
  const formats = majorShareholdersPictures(card, window);
  const changes = formats.find((format) => format.id === "changes");
  const chosen =
    view === "changes" && changes && !changes.disabledReason
      ? changes
      : formats.find((format) => format.id === "card")!;
  return chosen.source;
}

/** Change 182 «holder-holdings»: the holder on screen (the first one when the answer opens). */
export function shareholderHoldingsPicture(
  card: ShareholderHoldingsData,
  holderKey?: string,
): AnswerImageSource | undefined {
  const holder = card.holders.find((item) => item.key === holderKey) ?? card.holders[0];
  if (!holder) return undefined;
  return {
    content: <ShareholderHoldingsCard data={card} holderKey={holder.key} />,
    width: CARD_PICTURE_WIDTH,
    fileName: shareholderHoldingsImageFileName(holder.name, holder.asOf.jalali),
    variant: holder.key,
  };
}

/** Feature 184: the by-share view. */
export function greenValueBuyersPicture(card: GreenValueBuyersData): AnswerImageSource {
  return {
    content: <GreenValueBuyersCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: greenValueBuyersImageFileName(card.valuedOnJalali, card.buyerKind),
  };
}

/** Feature 190: the page without buttons. */
export function greenValuationRankingPicture(card: GreenRankingData): AnswerImageSource {
  return {
    content: <GreenValuationRankingCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: greenValuationRankingImageFileName(card.valuedOnJalali),
  };
}

/** Feature 187: the first page. */
export function fundCategoryListPicture(card: FundCategoryListData): AnswerImageSource {
  return {
    content: <FundCategoryListCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: fundCategoryListImageFileName(card.categoryLabel, card.pricesAsOfJalali),
  };
}

/** Feature 199 phase 1 D3: the daily card without the timeframe switch, with the brand line. */
export function technicalOverviewPicture(card: TechnicalOverviewData): AnswerImageSource {
  return {
    content: <TechnicalOverviewCard data={card} picture />,
    width: CARD_PICTURE_WIDTH,
    fileName: technicalOverviewImageFileName(card.symbol, shamsiDate(card.tradingDate)),
  };
}

/** Change «symbol-card-enrich» (owner, 2026-12-16): the symbol-only card without its intro, follow button or links. */
export function symbolSnapshotPicture(card: SymbolSnapshotResult): AnswerImageSource {
  return {
    content: <SymbolSnapshotCardView data={card} picture />,
    width: CARD_PICTURE_WIDTH,
    fileName: symbolSnapshotImageFileName(card.symbol, card.price.tradingDateJalali),
  };
}

/**
 * Change «card-v2» (owner 2026-12-16): the comparison card without its intro or symbol menus. Its picture costs one
 * credit per symbol (the server counts them from the stored answer).
 */
export function symbolComparisonPicture(card: SymbolComparisonData): AnswerImageSource {
  const date = card.columns.find((column) => column.snapshot.price.tradingDateJalali)?.snapshot.price
    .tradingDateJalali;
  return {
    content: <SymbolComparisonCard data={card} picture />,
    width: CARD_PICTURE_WIDTH,
    fileName: symbolComparisonImageFileName(
      card.columns.map((column) => column.snapshot.symbol),
      date,
    ),
  };
}

/** Feature 205 Slice C: the commodity-exchange month card as it is on screen. */
export function imeSalesPreviewPicture(card: ImeSalesPreviewData): AnswerImageSource {
  return {
    content: <ImeSalesPreviewCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: imeSalesPreviewImageFileName(card.symbol, card.monthLabelFa),
  };
}

/** Feature 208 Slice B: the product price card (fixed-width chart) or the product list, without buttons. */
export function imeProductPricePicture(card: ImeProductPriceData): AnswerImageSource {
  return {
    content: <ImeProductPriceCard data={card} />,
    width: CARD_PICTURE_WIDTH,
    fileName: imeProductPriceImageFileName(
      card.symbol,
      card.mode === "Trend" ? card.productLabel : null,
    ),
  };
}
