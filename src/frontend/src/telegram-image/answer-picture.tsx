// Feature 191 change «valuation-gauge-images»: the Telegram picture of a gauge answer is the web share picture. The API
// runs this file (bundled by `npm run build:telegram-image`) in headless Chromium. It mounts the same React components
// the web «دانلود تصویر» mounts (`AnswerSharePicture` + `ValuationGaugeCards`) and captures them with the same
// function (`renderNodeToPngBlob`), so the web owns the picture's layout.
import { flushSync } from "react-dom";
import { createRoot } from "react-dom/client";
import { AnswerSharePicture } from "@/components/app/answer-share-frame";
import { ValuationGaugeCards } from "@/components/app/valuation-gauge-cards";
import {
  fundCategoryListPicture,
  fundHoldersPicture,
  fundPortfolioPicture,
  greenValuationRankingPicture,
  greenValueBuyersPicture,
  imeProductPricePicture,
  majorShareholdersPicture,
  shareholderHoldingsPicture,
  symbolSnapshotPicture,
  technicalOverviewPicture,
} from "@/components/app/answer-card-pictures";
import { parseSymbolSnapshotResult } from "@/lib/chat/symbol-snapshot";
import { renderNodeToPngBlob } from "@/lib/chat/answer-image";
import { parseFundCategoryListCard } from "@/lib/chat/fund-category-list";
import { parseFundHoldersCard } from "@/lib/chat/fund-holders";
import { parseFundPortfolioCard } from "@/lib/chat/fund-portfolio";
import { parseImeProductPriceCard } from "@/lib/chat/ime-product-price";
import { parseGreenValuationRankingCard } from "@/lib/chat/green-valuation-ranking";
import { parseGreenValueBuyersCard } from "@/lib/chat/green-value-buyers";
import { parseMajorShareholdersCard } from "@/lib/chat/major-shareholders";
import { parseShareholderHoldingsCard } from "@/lib/chat/shareholder-holdings";
import { parseTechnicalOverviewCard } from "@/lib/chat/technical-overview";
import type { AnswerImageSource } from "@/lib/chat/use-answer-image";
import { gaugePictureWidth, type ValuationGaugeCardsResult } from "@/lib/chat/valuation-gauges";

/** Change «answer-card-images»: the card kinds; `card` is the card exactly as the API sends it to the web. */
export type AnswerCardKind =
  | "fundPortfolio"
  | "fundHolders"
  | "majorShareholders"
  | "shareholderHoldings"
  | "greenValueBuyers"
  | "greenValuationRanking"
  | "fundCategoryList"
  | "technicalOverview"
  | "symbolSnapshot"
  | "imeCompanyProducts";

export type AnswerPictureRequest =
  | { kind: "valuationGauges"; data: ValuationGaugeCardsResult }
  | { kind: AnswerCardKind; card: unknown };

export class AnswerPictureError extends Error {
  constructor(
    readonly code: "UnknownKind" | "NotRenderable" | "RenderFailed",
    message: string,
  ) {
    super(message);
    this.name = "AnswerPictureError";
  }
}

/** The light theme: the owner's choice for Telegram pictures (Gate A, 2026-12-08). */
const THEME_CLASS = "light";

/**
 * One layout turn. A timer, not requestAnimationFrame, so the wait also ends in a headless page that draws no frames.
 */
function layoutTurn(): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, 16));
}

function blobToDataUrl(blob: Blob): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(reader.error ?? new Error("The picture could not be read."));
    reader.readAsDataURL(blob);
  });
}

/** The picture the web would share for this answer, as content and width; throws when there is nothing to draw. */
export function answerPictureContent(request: AnswerPictureRequest) {
  switch (request?.kind) {
    case "valuationGauges": {
      const data = request.data;
      if (!data || !Array.isArray(data.cards) || data.cards.length === 0)
        throw new AnswerPictureError("NotRenderable", "The gauge answer has no card.");
      return { content: <ValuationGaugeCards data={data} />, width: gaugePictureWidth(data) };
    }
    default:
      return cardPicture(request as { kind: AnswerCardKind; card: unknown });
  }
}

/**
 * The share picture of the answer as it opens on the web: the card goes through the web's own parser
 * (assistant-block-mapper.ts), then the web's picture function with the opening state.
 */
function cardPicture(request: { kind: AnswerCardKind; card: unknown }) {
  const source = cardSource(request);
  if (source === undefined)
    throw new AnswerPictureError(
      "UnknownKind",
      `Unknown answer picture kind: ${String((request as { kind?: unknown })?.kind)}.`,
    );
  if (source === null)
    throw new AnswerPictureError("NotRenderable", `The ${request.kind} card is not renderable.`);
  return { content: source.content, width: source.width };
}

function cardSource(request: {
  kind: AnswerCardKind;
  card: unknown;
}): AnswerImageSource | null | undefined {
  switch (request?.kind) {
    case "fundPortfolio": {
      const card = parseFundPortfolioCard(request.card);
      return card ? fundPortfolioPicture(card) : null;
    }
    case "fundHolders": {
      const card = parseFundHoldersCard(request.card);
      return card ? fundHoldersPicture(card) : null;
    }
    case "majorShareholders": {
      const card = parseMajorShareholdersCard(request.card);
      return card
        ? majorShareholdersPicture(card, card.view ?? "list", card.window ?? "latest")
        : null;
    }
    case "shareholderHoldings": {
      const card = parseShareholderHoldingsCard(request.card);
      return (card && shareholderHoldingsPicture(card)) ?? null;
    }
    case "greenValueBuyers": {
      const card = parseGreenValueBuyersCard(request.card);
      return card ? greenValueBuyersPicture(card) : null;
    }
    case "greenValuationRanking": {
      const card = parseGreenValuationRankingCard(request.card);
      return card ? greenValuationRankingPicture(card) : null;
    }
    case "fundCategoryList": {
      const card = parseFundCategoryListCard(request.card);
      return card ? fundCategoryListPicture(card) : null;
    }
    case "technicalOverview": {
      const card = parseTechnicalOverviewCard(request.card);
      return card ? technicalOverviewPicture(card) : null;
    }
    case "symbolSnapshot": {
      const card = parseSymbolSnapshotResult(request.card);
      return card ? symbolSnapshotPicture(card) : null;
    }
    // Feature 214 (AC-9): the company products card.
    case "imeCompanyProducts": {
      const card = parseImeProductPriceCard(request.card);
      return card?.mode === "CompanyProducts" ? imeProductPricePicture(card) : null;
    }
    default:
      return undefined;
  }
}

/** Draws the answer's share picture into `host` and returns it as a PNG data URL. */
export async function renderAnswerPicture(
  request: AnswerPictureRequest,
  host: HTMLElement = document.body,
): Promise<string> {
  const picture = answerPictureContent(request);
  document.documentElement.classList.remove("dark");
  document.documentElement.classList.add(THEME_CLASS);
  const container = document.createElement("div");
  host.appendChild(container);
  const root = createRoot(container);
  try {
    const mounted: { node: HTMLDivElement | null } = { node: null };
    flushSync(() =>
      root.render(
        <AnswerSharePicture
          width={picture.width}
          ref={(element) => {
            mounted.node = element;
          }}
        >
          {picture.content}
        </AnswerSharePicture>,
      ),
    );
    const node = mounted.node;
    if (!node) throw new AnswerPictureError("RenderFailed", "The picture did not mount.");
    // Fonts and layout settle before the capture, as on the web after the frame mounts.
    await document.fonts?.ready;
    await layoutTurn();
    await layoutTurn();
    return await blobToDataUrl(await renderNodeToPngBlob(node));
  } finally {
    root.unmount();
    container.remove();
  }
}
