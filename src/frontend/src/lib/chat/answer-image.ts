import { exportDate, safeFileSymbol } from "@/components/app/png-brand";

/** A slow or stuck draw must end in the visible failure state, not in a button that waits forever. */
const RENDER_TIMEOUT_MS = 15_000;
/** Twice the CSS size, so the picture stays sharp when a chat app scales it. */
const PIXEL_RATIO = 2;

/**
 * Draws a mounted element as a PNG. This is the only module that knows the capture library, which is loaded on demand
 * so it stays out of the initial bundle. The node may still be mounting: the time limit covers that wait too.
 */
export async function renderNodeToPngBlob(node: HTMLElement | Promise<HTMLElement>): Promise<Blob> {
  let timer: number | undefined;
  const timeout = new Promise<never>((_, reject) => {
    timer = window.setTimeout(
      () => reject(new Error("The answer image was not ready in time.")),
      RENDER_TIMEOUT_MS,
    );
  });
  try {
    const blob = await Promise.race([draw(node), timeout]);
    if (!blob || blob.size === 0 || blob.type !== "image/png") {
      throw new Error("The answer image is empty.");
    }
    return blob;
  } finally {
    window.clearTimeout(timer);
  }
}

async function draw(node: HTMLElement | Promise<HTMLElement>): Promise<Blob> {
  // Text drawn before the web font is ready would be captured in the fallback face.
  const [{ domToBlob }, element] = await Promise.all([
    import("modern-screenshot"),
    node,
    document.fonts?.ready,
  ]);
  return domToBlob(element, { scale: PIXEL_RATIO, type: "image/png" });
}

/** Whether this browser can put an image on the clipboard. */
export function canCopyImage(): boolean {
  return (
    typeof ClipboardItem !== "undefined" &&
    typeof navigator !== "undefined" &&
    typeof navigator.clipboard?.write === "function"
  );
}

/** Whether this browser's share sheet accepts the file. */
export function canShareFile(file: File): boolean {
  if (typeof navigator === "undefined" || typeof navigator.share !== "function") return false;
  if (typeof navigator.canShare !== "function") return false;
  try {
    return navigator.canShare({ files: [file] });
  } catch {
    return false;
  }
}

/** Whether the share sheet takes PNG files at all, asked with an empty file so nothing is drawn to find out. */
export function canSharePngFiles(): boolean {
  return canShareFile(new File([], "probe.png", { type: "image/png" }));
}

/** File name of a shared gauge picture: the symbol and today's Jalali date. */
export function gaugeImageFileName(symbol: string): string {
  return `گیج-ارزش‌گذاری-${safeFileSymbol(symbol)}-${exportDate().replaceAll("/", "-")}.png`;
}

/** Feature 179: file name of a shared fund card picture: the fund and the report's month end («1405-08-30»). */
export function fundPortfolioImageFileName(fund: string, periodEndJalali: string | null): string {
  const month = periodEndJalali
    ? periodEndJalali.replaceAll("/", "-")
    : exportDate().replaceAll("/", "-");
  return `پرتفوی-صندوق-${safeFileSymbol(fund)}-${month}.png`;
}

/** Feature 180: file name of a shared fund holders picture: the share and the window's last month end. */
export function fundHoldersImageFileName(symbol: string, periodEndJalali: string | null): string {
  const month = periodEndJalali
    ? periodEndJalali.replaceAll("/", "-")
    : exportDate().replaceAll("/", "-");
  return `صندوق‌ها-و-${safeFileSymbol(symbol)}-${month}.png`;
}

/** Change 182 «holder-holdings»: file name of a shared holdings picture: the holder and the day of its lists. */
export function shareholderHoldingsImageFileName(holder: string, jalali: string): string {
  return `سهام-${safeFileSymbol(holder)}-${jalali.replaceAll("/", "-")}.png`;
}

/** Feature 184: file name of a shared all-green buyers picture: the buyers' kind and the day the shares were valued. */
export function greenValueBuyersImageFileName(
  valuedOnJalali: string,
  kind: "funds" | "major_holders" = "funds",
): string {
  const buyers = kind === "major_holders" ? "سهامداران-عمده" : "صندوق‌ها";
  return `خرید-${buyers}-در-سهم‌های-سبز-${valuedOnJalali.replaceAll("/", "-")}.png`;
}

/** Feature 190: file name of a shared all-green ranking picture: the day the shares were valued. */
/** Feature 199 phase 1 D3: «تکنیکال-فولاد-1405-09-23.png». */
export function technicalOverviewImageFileName(symbol: string, tradingDateJalali: string): string {
  return `تکنیکال-${symbol}-${tradingDateJalali.replaceAll("/", "-")}.png`;
}

/** Change «symbol-card-enrich»: «نماد-فولاد-۱۴۰۵-۰۹-۲۵.png» (the price's trading day when known). */
export function symbolSnapshotImageFileName(
  symbol: string,
  tradingDateJalali?: string | null,
): string {
  const date = tradingDateJalali ? `-${tradingDateJalali.replaceAll("/", "-")}` : "";
  return `نماد-${safeFileSymbol(symbol)}${date}.png`;
}

/** Change «card-v2»: «مقایسه-فولاد-فملی-۱۴۰۵-۰۹-۲۵.png». */
export function symbolComparisonImageFileName(
  symbols: string[],
  tradingDateJalali?: string | null,
): string {
  const date = tradingDateJalali ? `-${tradingDateJalali.replaceAll("/", "-")}` : "";
  return `مقایسه-${symbols.map(safeFileSymbol).join("-")}${date}.png`;
}

/** Feature 205 Slice C: «بورس‌کالا-فولاد-آذر-۱۴۰۵.png». */
export function imeSalesPreviewImageFileName(symbol: string, monthLabelFa: string): string {
  return `بورس‌کالا-${safeFileSymbol(symbol)}-${monthLabelFa.replaceAll(" ", "-")}.png`;
}

/** Feature 208 Slice B: «قیمت-گندله-کگهر-بورس‌کالا.png», or the product list. */
export function imeProductPriceImageFileName(symbol: string, productLabel: string | null): string {
  const product = productLabel ? `قیمت-${productLabel.replaceAll(" ", "-")}` : "محصولات";
  return `${product}-${safeFileSymbol(symbol)}-بورس‌کالا.png`;
}

export function greenValuationRankingImageFileName(valuedOnJalali: string): string {
  return `سهام-سه‌سبز-${valuedOnJalali.replaceAll("/", "-")}.png`;
}

/**
 * Feature 182: file name of a shared major shareholders picture: the share, the day of the list («1405-09-11») and,
 * for every picture but the whole card, what it shows.
 */
export function majorShareholdersImageFileName(
  symbol: string,
  jalali: string,
  kind: "card" | "changes" | "post" | "story",
): string {
  const suffix = { card: "", changes: "-تغییرها", post: "-پست", story: "-استوری" }[kind];
  return `سهامداران-عمده-${safeFileSymbol(symbol)}-${jalali.replaceAll("/", "-")}${suffix}.png`;
}

/** File name of a shared production and sales picture: the symbol and today's Jalali date. */
export function productionSalesImageFileName(symbol: string): string {
  return `تولید-و-فروش-${safeFileSymbol(symbol)}-${exportDate().replaceAll("/", "-")}.png`;
}

/** File name of a shared own-industry comparison picture: today's Jalali date. The answer names no asked symbol. */
export function comparisonImageFileName(): string {
  return `مقایسه-با-صنعت-${exportDate().replaceAll("/", "-")}.png`;
}

/** File name of a shared product revenue mix picture: the symbol and today's Jalali date. */
export function productMixImageFileName(symbol: string): string {
  return `ترکیب-فروش-${safeFileSymbol(symbol)}-${exportDate().replaceAll("/", "-")}.png`;
}

/** Feature 187: file name of a shared fund category list picture: the category and the day of its prices. */
export function fundCategoryListImageFileName(
  categoryLabel: string,
  pricesAsOfJalali: string | null,
): string {
  const day = pricesAsOfJalali ? `-${pricesAsOfJalali.replaceAll("/", "-")}` : "";
  return `صندوق‌های-${categoryLabel.replaceAll(" ", "-")}${day}.png`;
}
