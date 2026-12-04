import { createRoot } from "react-dom/client";
import type { ReactNode } from "react";
import { renderNodeToPngBlob } from "@/lib/chat/answer-image";
import { changeSetOf, type MajorShareholdersCard as CardData } from "@/lib/chat/major-shareholders";
import { AnswerSharePicture } from "../answer-share-frame";
import { MajorShareholdersCard } from "../major-shareholders-card";
import { MajorShareholdersPoster } from "../major-shareholders-poster";
import {
  bought,
  changeSet,
  manyChanges,
  shareholdersCard,
  sold,
  unchangedCard,
} from "./major-shareholders-fixtures";
import "../../../styles.css";

// Feature 182 browser fixture (checkpoint B and scripts/major-shareholders.browser.mjs).
// ?show=card|picture-changes|picture-card|post|story   what is rendered
// &data=default|many|capital|single|khazamia|akhaber|session   which answer
// &window=latest|d7|d30|d90                           the period a picture shows (default latest)
// window.cloneLabelLines(wordSpacing): BUG-098, see the end of this file
// &view=list|changes                                  the view a card opens on
const params = new URLSearchParams(location.search);

const capital = changeSet({
  capitalChanged: true,
  priceDate: null,
  items: [
    { ...bought, sharesDelta: null, percentDelta: 0.5, valueToman: null },
    { ...sold, sharesDelta: null, percentDelta: -0.5, valueToman: null },
  ],
  bought: { holders: 1, shares: null, valueToman: null },
  sold: { holders: 1, shares: null, valueToman: null },
  entered: 0,
  left: 0,
});

// Twelve holders with long names, as TSETMC lists them, to check wrapping on a phone.
const longNames = shareholdersCard({
  totals: { holderCount: 12, totalPercent: 67.08, othersPercent: 32.92 },
  holders: [
    ["شرکت سرمایه‌گذاری و توسعهٔ صنایع معدنی و فلزات خاورمیانه (سهامی عام)", 17.2],
    ["سازمان توسعه و نوسازی معادن و صنایع معدنی ایران", 12.05],
    ["صندوق بازنشستگی", 8.31],
    ["سرمایه‌گذاری صدرتأمین", 6.9],
    ["بانک رفاه کارگران", 5.12],
    ["شرکت گروه مالی و اقتصادی دی (سهامی عام)", 4.48],
    ["صندوق سرمایه‌گذاری اختصاصی بازارگردانی توسعهٔ بازار سرمایهٔ تمدن", 3.2],
    ["شرکت بیمهٔ مرکزی", 2.95],
    ["شرکت سرمایه‌گذاری توسعهٔ ملی", 2.4],
    ["شخص حقیقی", 1.87],
    ["شرکت کارگزاری بانک صادرات", 1.52],
    ["صندوق سرمایه‌گذاری تازه", 1.08],
  ].map(([name, percent], index) => ({
    rank: index + 1,
    key:
      name === "صندوق بازنشستگی"
        ? "k2"
        : name === "سرمایه‌گذاری صدرتأمین"
          ? "k3"
          : name === "صندوق سرمایه‌گذاری تازه"
            ? "k4"
            : `x${index}`,
    name: String(name),
    shares: Number(percent) * 800_000_000,
    percent: Number(percent),
  })),
});

// BUG-098: the owner's case, three holders whose labels only just fit on one line.
const khazamia = shareholdersCard({
  symbol: "خزامیا",
  companyName: "زامیاد",
  totals: { holderCount: 3, totalPercent: 49.004, othersPercent: 50.996 },
  holders: [
    ["شرکت ایرانی تولیداتومبیل سایپا-سهامی عام -", 35_148_558_984, 38.266],
    ["شرکت سرمایه گذاری وتوسعه صنعتی نیوان ابتکارس .ع", 8_704_130_304, 9.476],
    ["BFMصندوق .س .ا.بازارگردانی امیدلوتوس پارسیان", 1_159_338_155, 1.262],
  ].map(([name, shares, percent], index) => ({
    rank: index + 1,
    key: `z${index}`,
    name: String(name),
    shares: Number(shares),
    percent: Number(percent),
  })),
  changeSets: [
    changeSet({
      items: [
        {
          ...sold,
          key: "z2",
          name: "BFMصندوق .س .ا.بازارگردانی امیدلوتوس پارسیان",
          sharesDelta: -43_384_000,
          previousShares: 1_202_722_155,
          currentShares: 1_159_338_155,
          previousPercent: 1.309,
          currentPercent: 1.262,
          percentDelta: -0.047,
          valueToman: null,
        },
      ],
      bought: { holders: 0, shares: 0, valueToman: null },
      sold: { holders: 1, shares: 43_384_000, valueToman: null },
      entered: 0,
      left: 0,
    }),
  ],
});

// Change 181 «latest-session-date» (BUG-102): the owner's case, a list the latest session left unchanged (version 2).
const akhaber = unchangedCard({
  symbol: "اخابر",
  companyName: "مخابرات ایران",
  view: "changes",
});

const cards: Record<string, CardData> = {
  default: longNames,
  many: shareholdersCard({ changeSets: [manyChanges()] }),
  capital: shareholdersCard({ changeSets: [capital] }),
  single: shareholdersCard({ changeSets: [] }),
  khazamia,
  akhaber,
  // Version 2 with a change on the latest session: the longer title «آخرین روز معاملاتی».
  session: { ...longNames, schemaVersion: 2 },
};

const data = { ...(cards[params.get("data") ?? "default"] ?? longNames) };
if (params.get("view") === "changes" || params.get("view") === "list")
  data.view = params.get("view") as CardData["view"];
const pictureWindow = (params.get("window") ?? "latest") as CardData["window"];
const set = changeSetOf(data, pictureWindow);

const shown: Record<string, ReactNode> = {
  card: <MajorShareholdersCard data={data} />,
  "picture-changes": (
    <AnswerSharePicture width={560}>
      <MajorShareholdersCard data={data} view="changes" window={pictureWindow} />
    </AnswerSharePicture>
  ),
  "picture-card": (
    <AnswerSharePicture width={560}>
      <MajorShareholdersCard data={data} view="list" window={pictureWindow} />
    </AnswerSharePicture>
  ),
  post: set && (
    <AnswerSharePicture width={540} height={675}>
      <MajorShareholdersPoster data={data} set={set} format="post" />
    </AnswerSharePicture>
  ),
  story: set && (
    <AnswerSharePicture width={540} height={960}>
      <MajorShareholdersPoster data={data} set={set} format="story" />
    </AnswerSharePicture>
  ),
};

const show = params.get("show") ?? "card";
createRoot(document.getElementById("root")!).render(
  <div className={show === "card" ? "min-h-dvh bg-background p-3 text-foreground" : "inline-block"}>
    <div data-testid="fixture">{shown[show] ?? shown.card}</div>
  </div>,
);

// BUG-098: the picture library clones the node with every computed size fixed. A browser that lays the text out a little
// wider than this one wraps a label inside its fixed width. This puts the library's clone, with extra word spacing as
// that wider layout, into the page and returns the short runs of text (two to seven words, no block inside) that take
// more than one line.
// Holder names may wrap and are not checked.
declare global {
  interface Window {
    cloneLabelLines: (wordSpacing: string) => Promise<string[]>;
    picturePng: () => Promise<string>;
  }
}
window.cloneLabelLines = async (wordSpacing) => {
  const { domToForeignObjectSvg } = await import("modern-screenshot");
  const node = document.querySelector<HTMLElement>("[data-share-frame]")!;
  await document.fonts.ready;
  const svg = await domToForeignObjectSvg(node, { style: { wordSpacing } });
  svg.style.position = "absolute";
  svg.style.top = "0";
  svg.style.left = "0";
  document.body.append(svg);
  const names = [...data.holders, ...data.changeSets.flatMap((item) => item.items)].map((item) =>
    item.name.trim(),
  );
  const wrapped = new Set<string>();
  // Each text node, and each element that holds only a run of text (an element with a block, flex or grid child stacks
  // its children by design).
  const runs: Node[] = [...svg.querySelectorAll("foreignObject *")].filter(
    (element) =>
      ![...element.querySelectorAll("*")].some(
        (child) => !getComputedStyle(child).display.startsWith("inline"),
      ),
  );
  const walker = document.createTreeWalker(svg, NodeFilter.SHOW_TEXT);
  for (let text = walker.nextNode(); text; text = walker.nextNode()) runs.push(text);
  for (const run of runs) {
    const text = (run.textContent ?? "").replace(/\s+/g, " ").trim();
    const words = text.split(" ").filter(Boolean).length;
    if (words < 2 || words > 7 || names.some((name) => text.includes(name))) continue;
    const range = document.createRange();
    range.selectNodeContents(run);
    // Rectangles that overlap in height are on one line; an icon next to the text is on the text's line.
    const rects = [...range.getClientRects()]
      .filter((rect) => rect.width > 0 && rect.height > 0)
      .sort((a, b) => a.top - b.top);
    let lines = 0;
    let bottom = -Infinity;
    for (const rect of rects) {
      if (rect.top >= bottom - 1) lines++;
      bottom = Math.max(bottom, rect.bottom);
    }
    if (lines > 1) wrapped.add(text);
  }
  svg.remove();
  return [...wrapped];
};

/** The picture as the app draws it, base64. */
window.picturePng = async () => {
  const blob = await renderNodeToPngBlob(
    document.querySelector<HTMLElement>("[data-share-frame]")!,
  );
  const bytes = new Uint8Array(await blob.arrayBuffer());
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary);
};
