import { createRoot } from "react-dom/client";
import type { ReactNode } from "react";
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
} from "./major-shareholders-fixtures";
import "../../../styles.css";

// Feature 182 browser fixture (checkpoint B and scripts/major-shareholders.browser.mjs).
// ?show=card|picture-changes|picture-card|post|story   what is rendered
// &data=default|many|capital|single                   which answer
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

const cards: Record<string, CardData> = {
  default: longNames,
  many: shareholdersCard({ changeSets: [manyChanges()] }),
  capital: shareholdersCard({ changeSets: [capital] }),
  single: shareholdersCard({ changeSets: [] }),
};

const data = { ...(cards[params.get("data") ?? "default"] ?? longNames) };
if (params.get("view") === "changes" || params.get("view") === "list")
  data.view = params.get("view") as CardData["view"];
const set = changeSetOf(data, "latest");

const shown: Record<string, ReactNode> = {
  card: <MajorShareholdersCard data={data} />,
  "picture-changes": (
    <AnswerSharePicture width={560}>
      <MajorShareholdersCard data={data} view="changes" window="latest" />
    </AnswerSharePicture>
  ),
  "picture-card": (
    <AnswerSharePicture width={560}>
      <MajorShareholdersCard data={data} view="list" window="latest" />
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
