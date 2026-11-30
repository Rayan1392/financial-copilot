import { useState } from "react";
import { createRoot } from "react-dom/client";
import { AnswerDensityContext } from "../answer-density";
import { AnswerSharePicture } from "../answer-share-frame";
import { ProductionSalesTrendCard } from "../production-sales-trend-card";
import { bakablProductionSales } from "../../../lib/chat/__tests__/production-sales-trend-fixture";
import { renderNodeToPngBlob } from "../../../lib/chat/answer-image";
import {
  parseProductionSalesTrend,
  type ProductionSalesView,
} from "../../../lib/chat/production-sales-trend";
import "../../../styles.css";

// Change 077 «production-sales-quantity-chart» browser fixture:
// ?fixture=bakabl|large|gaps&theme=dark|light[&density=compact][&picture=1][&view=production-vs-sales]
const params = new URLSearchParams(window.location.search);
const base = parseProductionSalesTrend(bakablProductionSales)!;
const scaled = (value: number | null) => (value === null ? null : value * 12_345);
const fixtures = {
  bakabl: base,
  // Long name, nine-digit quantities and a material left-out share.
  large: {
    ...base,
    companyName: "گسترش صنایع و معادن سرمایه‌گذاری توسعه ملی خاورمیانه",
    unit: "هزار متر مکعب",
    notice:
      "فقط مقدارهای با واحد «هزار متر مکعب» جمع شده‌اند. ردیف‌های با واحد «تن» و «عدد» با سهم ۳۱٫۴٪ از مبلغ فروش در جمع نیامده‌اند.",
    months: base.months.map((item) => ({
      ...item,
      production: scaled(item.production),
      sales: scaled(item.sales),
    })),
    pairs: base.pairs.map((pair) => ({
      ...pair,
      current: {
        ...pair.current,
        production: scaled(pair.current.production),
        sales: scaled(pair.current.sales),
      },
      previous: {
        ...pair.previous,
        production: scaled(pair.previous.production),
        sales: scaled(pair.previous.sales),
      },
    })),
    latestProduction: { ...base.latestProduction, value: 13_653_570.25 },
    cumulative: {
      ...base.cumulative,
      production: { ...base.cumulative.production, current: 184_279_315.75 },
    },
  },
  // Missing values and a month with returns only; nothing to compare.
  gaps: {
    ...base,
    companyName: null,
    months: base.months.map((item, index) => ({
      ...item,
      production: index % 4 === 0 ? null : item.production,
      sales: index === 14 ? -300 : item.sales,
    })),
    pairs: base.pairs.map((pair, index) => ({
      ...pair,
      previous: {
        ...pair.previous,
        production: index % 4 === 0 ? null : pair.previous.production,
      },
      current: { ...pair.current, sales: index === 2 ? -300 : pair.current.sales },
    })),
    latestProduction: { value: null, sameMonthPreviousYearChangePercent: null },
    cumulative: {
      ...base.cumulative,
      production: { current: 4_200, changePercent: null },
      currentSalesToProductionPercent: null,
    },
  },
};
const data = fixtures[(params.get("fixture") as keyof typeof fixtures) ?? "bakabl"] ?? base;
const initialView = (params.get("view") as ProductionSalesView | null) ?? "year-comparison";
document.documentElement.classList.toggle("light", params.get("theme") === "light");

function Screen() {
  const [view, setView] = useState<ProductionSalesView>(initialView);
  return <ProductionSalesTrendCard data={data} view={view} onViewChange={setView} />;
}

declare global {
  interface Window {
    sharePicture: () => Promise<string>;
  }
}
window.sharePicture = async () => {
  const node = document.querySelector<HTMLElement>("[data-testid='answer-share-frame']")!;
  const bytes = new Uint8Array(await (await renderNodeToPngBlob(node)).arrayBuffer());
  let binary = "";
  for (const byte of bytes) binary += String.fromCharCode(byte);
  return btoa(binary);
};

createRoot(document.getElementById("root")!).render(
  params.get("picture") ? (
    <AnswerSharePicture width={800}>
      <ProductionSalesTrendCard data={data} view={initialView} />
    </AnswerSharePicture>
  ) : (
    <main className="mx-auto min-h-screen max-w-3xl bg-background p-3 sm:p-6">
      <AnswerDensityContext.Provider
        value={params.get("density") === "compact" ? "compact" : "default"}
      >
        <Screen />
      </AnswerDensityContext.Provider>
    </main>
  ),
);
