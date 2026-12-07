import { createRoot } from "react-dom/client";
import type {
  GreenRankingOrder,
  GreenValuationRankingCard as CardData,
  GreenValuationRankingRow,
} from "@/lib/chat/green-valuation-ranking";
import { GreenValuationRankingCard } from "../green-valuation-ranking-card";
import "../../../styles.css";

// Feature 190 change «paged-paid-list» browser fixture (scripts/green-valuation-ranking.browser.mjs).
// ?order=average|weakest|pe|ps|equilibrium   the order of the page
// Rows 98–100 of the owner's 2026-12-07 screenshot (زقیام, غچین, غپونه) plus two wide prices.
const params = new URLSearchParams(location.search);
const order = (params.get("order") ?? "average") as GreenRankingOrder;

function row(
  rank: number,
  symbol: string,
  companyName: string,
  pe: [number, number],
  ps: [number, number],
  price: [number, number],
): GreenValuationRankingRow {
  const below = ([value, middle]: [number, number]) => Math.max(0, (middle - value) / middle);
  const discounts = [below(pe), below(ps), below(price)];
  return {
    rank,
    symbol,
    companyName,
    isin: `IR${symbol}`,
    gauges: {
      pe: pe[0],
      peMean: pe[1],
      ps: ps[0],
      psMean: ps[1],
      price: price[0],
      equilibriumMedian: price[1],
    },
    priceDate: "2026-12-07",
    peDiscount: discounts[0],
    psDiscount: discounts[1],
    equilibriumDiscount: discounts[2],
    averageDiscount: (discounts[0] + discounts[1] + discounts[2]) / 3,
    weakestDiscount: Math.min(...discounts),
  };
}

const rows = [
  row(96, "شصفها", "پتروشیمی اصفهان", [2.3, 7.67], [0.3, 1.71], [3_600, 14_769]),
  row(97, "فن آوا", "گروه فن آوا", [2.5, 34.39], [2.4, 33.59], [4_490, 9_107]),
  row(98, "زقیام", "کشت و دام قیام اصفهان", [8.5, 13.33], [2.2, 2.92], [14_290, 14_664]),
  row(99, "غچین", "کشت و صنعت چین چین", [10.3, 10.62], [1.1, 2.35], [8_450, 9_034]),
  row(100, "غپونه", "نوش پونه مشهد", [6.5, 10.94], [1.055, 1.1], [13_170, 15_384]),
];

const card: CardData = {
  schemaVersion: 2,
  order,
  offset: 95,
  valuedAtUtc: "2026-12-07T08:30:00Z",
  valuedOnJalali: "1405/09/16",
  gaugesFetchedAtUtc: "2026-12-07T02:30:00Z",
  greenShares: 113,
  coverage: {
    tickersRead: 700,
    unmatched: 3,
    missingGauge: 12,
    noPrice: 0,
    notGreen: 572,
    green: 113,
  },
  rows,
  nextQuestion: "سهام سه‌سبز، ردیف ۱۰۱ تا ۱۰۵",
  orderChoices: (["average", "weakest", "pe", "ps", "equilibrium"] as const).map((item) => ({
    order: item,
    label: item,
    question: `سهام سه‌سبز ${item}`,
  })),
  creditsPerPage: 3,
};

createRoot(document.getElementById("root")!).render(
  <div data-testid="fixture" className="mx-auto max-w-2xl bg-background p-2 text-foreground">
    <GreenValuationRankingCard data={card} onAsk={() => undefined} />
  </div>,
);
