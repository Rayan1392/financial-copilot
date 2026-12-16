import { createRoot } from "react-dom/client";
import type { SymbolSnapshotResult } from "@/lib/chat.functions";
import type { SymbolComparisonCard as ComparisonData } from "@/lib/chat/symbol-comparison";
import { SymbolComparisonCard } from "../symbol-comparison-card";
import "../../../styles.css";

// Feature 212 browser fixture: ?columns=2|3&theme=dark|light. The numbers are illustrative.
const gauge = (value: number, label: string) => ({
  value,
  label,
  showNeedle: true,
  present: 10,
  applicable: 10,
  negative: 2,
  neutral: 3,
  positive: 5,
});

function snapshot(
  symbol: string,
  company: string,
  price: number,
  change: number,
  sales: number,
  salesYoY: number,
  profit: number,
  profitYoY: number,
  eps: number,
  summary: [number, string],
  valuation: SymbolSnapshotResult["valuation"] = null,
): SymbolSnapshotResult {
  return {
    symbol,
    companyName: company,
    marketName: "فرابورس",
    groupName: "عرضه برق، گاز، بخار و آب گرم",
    introFa: "",
    price: {
      status: "Available",
      latestPrice: price,
      dailyChangePercent: change,
      tradingDateJalali: "1405/09/25",
      marketValueRials: price * 2.5e10,
    },
    monthlySales: {
      status: "Available",
      periodLabelFa: "آبان 1405",
      unitLabelFa: "میلیارد تومان",
      salesAmount: sales,
      yearOverYearPercent: salesYoY,
    },
    quarterlyReport: {
      status: "Available",
      periodLabelFa: "فصل دوم 1405",
      isAudited: false,
      rows: [
        { labelFa: "سود (زیان) خالص", unitLabelFa: "میلیارد تومان", value: profit, yearOverYearPercent: profitYoY, itemId: 143 },
        { labelFa: "سود (زیان) پایه هر سهم", unitLabelFa: "ریال", value: eps, yearOverYearPercent: null, itemId: 160 },
      ],
    },
    technical: {
      status: "Available",
      tradingDateJalali: "1405/09/25",
      summary: gauge(...summary),
      oscillators: gauge(0.1, "Neutral"),
      movingAverages: gauge(0.73, "StrongPositive"),
    },
    valuation,
  } as SymbolSnapshotResult;
}

const all = [
  {
    snapshot: snapshot("بجهرم", "نیروگاه جهرم", 4820, 1.24, 3412, 62, 198, 41, 264, [0.45, "Positive"], {
      status: "Available",
      pe: { current: "5.9", distanceToAveragePercent: "-18.0" },
      ps: { current: "1.32", distanceToAveragePercent: "-6.5" },
      equilibrium: { lower: "4100", midpoint: "4750", upper: "5400", position: "UpperHalf" },
    }),
    pe: { status: "Available", current: "5.9", distanceToAveragePercent: "-18.0" },
  },
  {
    snapshot: snapshot("بپیوند", "گسترش انرژی پاسارگاد", 2136, -0.88, 1075, -7, 62.1, 9, 98, [-0.05, "Neutral"], {
      status: "Available",
      pe: { current: "9.4", distanceToAveragePercent: "11.0" },
      ps: { current: "2.7", distanceToAveragePercent: "21.0" },
      equilibrium: { lower: "1650", midpoint: "1900", upper: "2150", position: "AboveRange" },
    }),
    pe: { status: "Available", current: "9.4", distanceToAveragePercent: "11.0" },
  },
  {
    snapshot: snapshot("بکهنوج", "تولید برق ماه تاب کهنوج", 2291, 2.97, 117.7, 111, 89.5, 48, 157, [0.6, "StrongPositive"], {
      status: "NoData",
    }),
    pe: { status: "NoData" },
  },
] as ComparisonData["columns"];

const params = new URLSearchParams(location.search);
const count = Number(params.get("columns") ?? "2");
const columns = all.slice(0, count);
const data: ComparisonData = {
  version: 1,
  introFa: `مقایسهٔ آخرین داده‌های ${columns
    .map((column) => `«${column.snapshot.symbol}»`)
    .join("، ")
    .replace(/، (?=[^،]*$)/u, " و ")}. برای جزئیات هر نماد، نامش را از پیشنهادهای زیر بزنید.`,
  symbols: columns.map((column) => column.snapshot.symbol),
  columns,
};
document.documentElement.classList.add(params.get("theme") === "light" ? "light" : "dark");

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto max-w-3xl p-2 sm:p-4">
    <SymbolComparisonCard data={data} />
  </main>,
);
