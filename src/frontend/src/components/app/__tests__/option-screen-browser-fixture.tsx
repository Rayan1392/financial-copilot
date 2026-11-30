import { createRoot } from "react-dom/client";
import type { OptionVolatilityAnalysis } from "@/lib/chat/option-analytics";
import { AnswerDensityContext } from "../answer-density";
import { OptionVolatilityCard } from "../option-analytics-card";
import { OptionScreenCard } from "../option-screen-card";
import {
  IV_HISTORY_FIXTURES,
  SCREEN_FIXTURES,
  type IvHistoryFixtureName,
  type ScreenFixtureName,
} from "./option-screen-fixture";
import "../../../styles.css";

// Feature 172 browser fixture: ?fixture=full|stale|partial|empty|iv-full|iv-backfilled|iv-insufficient
// &theme=dark|light[&density=compact]. «full» is 50 rows of a whole-market screen with long symbols, large values and
// missing figures; «stale» a one-underlying screen whose book is not current; «partial» six rows that each miss some
// figures; «empty» no matching row. The iv-* fixtures are the volatility card with its IV history: full, backfilled
// (with a flat range on the put side), and insufficient (37 days for calls, none for puts).
const params = new URLSearchParams(window.location.search);
const fixture = params.get("fixture") ?? "full";
document.documentElement.classList.toggle("light", params.get("theme") === "light");

function volatility(name: IvHistoryFixtureName): OptionVolatilityAnalysis {
  return {
    underlyingSymbol: "اخابر",
    underlyingPrice: 10_000,
    underlyingTradingDate: "2026-11-29",
    underlyingObservedAt: "2026-11-30T08:41:00Z",
    historicalVolatility: [30, 60, 90].map((windowReturns, index) => ({
      windowReturns,
      volatility: [0.35, 0.38, 0.4][index],
      returnsUsed: windowReturns,
      missing: null,
      limitHitShare: 0.05,
      daysWithBand: windowReturns,
      limitHitNote: false,
      adjustmentDays: 0,
      provisionalAdjustment: false,
    })),
    atTheMoney: [
      {
        expiryDate: "2027-01-13",
        daysToExpiry: 44,
        side: "Call",
        contractSymbol: "ضخابر9020",
        strikePrice: 10_000,
        basisKind: "mid",
        impliedVolatility: { value: 0.4412 },
        flags: [],
      },
      {
        expiryDate: "2027-01-13",
        daysToExpiry: 44,
        side: "Put",
        contractSymbol: "طخابر9020",
        strikePrice: 10_000,
        basisKind: "mid",
        impliedVolatility: { value: 0.5236 },
        flags: [],
      },
    ],
    flags: [],
    inputs: {
      riskFreeAnnualRate: 0.415,
      riskFreeEffectiveFrom: "2026-11-01",
      modelVolatilityWindow: 90,
      modelVolatility: 0.4,
      model: "black_scholes_merton_q0",
      modelVersion: 1,
      fees: { trade: 0.001, exercise: 0.0005, shareTransferTax: 0.005 },
      underlyingClass: "Share",
      orderBookObservedAt: "2026-11-30T08:41:00Z",
    },
    impliedVolatilityHistory: IV_HISTORY_FIXTURES[name](),
  };
}

const screenName: ScreenFixtureName =
  fixture in SCREEN_FIXTURES ? (fixture as ScreenFixtureName) : "full";
const card = fixture.startsWith("iv-") ? (
  <OptionVolatilityCard data={volatility(fixture.slice(3) as IvHistoryFixtureName)} />
) : (
  <OptionScreenCard data={SCREEN_FIXTURES[screenName]()} />
);

createRoot(document.getElementById("root")!).render(
  <main className="mx-auto min-h-screen max-w-4xl bg-background p-3 sm:p-6 md:p-8">
    <AnswerDensityContext.Provider
      value={params.get("density") === "compact" ? "compact" : "default"}
    >
      {card}
    </AnswerDensityContext.Provider>
  </main>,
);
