// Feature 191 change «valuation-gauge-images»: the Telegram picture of a gauge answer is the web share picture. The API
// runs this file (bundled by `npm run build:telegram-image`) in headless Chromium. It mounts the same React components
// the web «دانلود تصویر» mounts (`AnswerSharePicture` + `ValuationGaugeCards`) and captures them with the same
// function (`renderNodeToPngBlob`), so the web owns the picture's layout.
import { flushSync } from "react-dom";
import { createRoot } from "react-dom/client";
import { AnswerSharePicture } from "@/components/app/answer-share-frame";
import { ValuationGaugeCards } from "@/components/app/valuation-gauge-cards";
import { renderNodeToPngBlob } from "@/lib/chat/answer-image";
import { gaugePictureWidth, type ValuationGaugeCardsResult } from "@/lib/chat/valuation-gauges";

export type AnswerPictureRequest = { kind: "valuationGauges"; data: ValuationGaugeCardsResult };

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
 * One layout turn. A timer, not requestAnimationFrame: headless Chromium under --virtual-time-budget draws no frames,
 * so a frame callback never runs there and the page would end with no result.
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
      throw new AnswerPictureError(
        "UnknownKind",
        `Unknown answer picture kind: ${String((request as { kind?: unknown })?.kind)}.`,
      );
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
