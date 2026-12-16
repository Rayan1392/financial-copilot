import { createRoot } from "react-dom/client";
import type { ScannerTable } from "@/lib/chat.functions";
import { buildScreenerTableModel } from "@/lib/chat/screener-table-model";
import { ScreenerTable } from "../screener-table";
import { ScreenPager } from "../screen-pager";
import { ScreenPageContext } from "../screen-page-context";
import { OptionAnswerMessageContext } from "../option-answer-refresh-context";
import { TechnicalScreenCard } from "../technical-screen-card";
import type { ScreenPage } from "@/lib/chat/screen-paging";
import type { TechnicalScreenCard as TechnicalCard } from "@/lib/chat/technical-screen";
import "../../../styles.css";

// Feature 210 browser fixture: ?kind=sales|pe|expression|technical&theme=light|dark. Illustrative numbers.
const params = new URLSearchParams(location.search);
document.documentElement.classList.add(params.get("theme") === "dark" ? "dark" : "light");
const facts = {
  matchingSymbolCount: 47,
  totalSymbolsEvaluated: 902,
  fromCache: false,
  page: 1,
  pageSize: 10,
  totalPages: 5,
};
const cell = (value: number) => ({ value, freshnessStatus: "Persisted" });
const names: Array<[string, string]> = [
  ["کی بی سی", "کی‌بی‌سی"],
  ["فاراک", "ماشین‌سازی اراک"],
  ["کاوه", "فولاد کاوه جنوب کیش"],
  ["ثامان", "سرمایه‌گذاری مسکن شمال‌غرب با نام بسیار طولانی برای آزمون"],
  ["شبندر", "پالایش نفت بندرعباس"],
];

function sales(): ScannerTable {
  return {
    columns: [
      "SYMBOL",
      "COMPANY",
      "MONTHLY_SALES",
      "MONTHLY_SALES_BASELINE_PREVIOUS_MONTH",
      "MONTHLY_SALES_GROWTH_PERCENT",
    ].map((identifier) => ({ identifier, displayName: identifier })),
    rows: names.map(([symbolCode, companyName], index) => ({
      symbolCode,
      companyName,
      score: 1,
      cells: {
        MONTHLY_SALES: cell(14_845_199_123 / (index + 1)),
        MONTHLY_SALES_BASELINE_PREVIOUS_MONTH: cell(1_765_270_000 / (index + 1)),
        MONTHLY_SALES_GROWTH_PERCENT: cell(888.75 - index * 150),
      },
      salesGrowthMetadata: {
        currentPeriod: "2026-10-23",
        baselinePeriod: "2026-09-23",
        baselineWindow: [],
        unit: "currency",
        scale: "raw",
        evidence: [],
        operator: ">",
        origin: "Explicit",
        targetPeriodPolicyVersion: "v1",
        calculationPolicyVersion: "v1",
        matchReason: "",
      },
    })),
    executionFacts: facts,
    missingDataWarnings: [],
    salesGrowthMetadata: {
      targetCommonPeriod: "2026-10-23",
      coverageNumerator: 534,
      coverageDenominator: 902,
      coveragePercent: 59.2,
      selectionStatus: "Partial",
      targetPeriodPolicyVersion: "v1",
      calculationPolicyVersion: "v1",
      mixedPeriods: true,
    },
  };
}

function pe(): ScannerTable {
  const ids = [
    "PE_TTM",
    "PS_TTM",
    "LATEST_PRICE",
    "DAILY_CHANGE_PERCENT",
    "MARKET_CAP",
    "AVG_12M_MONTHLY_SALES",
  ];
  return {
    columns: [
      { identifier: "SYMBOL", displayName: "نماد" },
      { identifier: "COMPANY", displayName: "شرکت" },
      ...ids.map((identifier) => ({ identifier, displayName: identifier })),
    ],
    rows: names.map(([symbolCode, companyName], index) => ({
      symbolCode,
      companyName,
      score: 1,
      cells: {
        PE_TTM: cell(4.21 + index),
        PS_TTM: cell(0.55 + index),
        LATEST_PRICE: {
          value: 123_456 * (index + 1),
          formattedValue: (123_456 * (index + 1)).toLocaleString("en-US"),
          freshnessStatus: "Persisted",
        },
        DAILY_CHANGE_PERCENT: cell(index % 2 ? -4.99 : 5),
        MARKET_CAP: cell(987_654_321_000_000),
        AVG_12M_MONTHLY_SALES: cell(99_999_999),
      },
    })),
    executionFacts: facts,
    missingDataWarnings: ["برای یک نماد دادهٔ ارزش بازار کامل نبود."],
  };
}

function expression(): ScannerTable {
  return {
    columns: [
      { identifier: "SYMBOL", displayName: "نماد" },
      { identifier: "COMPANY", displayName: "شرکت" },
    ],
    rows: names.map(([symbolCode, companyName]) => ({
      symbolCode,
      companyName,
      score: 0,
      cells: {},
      expressionExplanations: [
        {
          expression: "volume > 2 * avg(volume, 20) and close_pct > 0",
          asOf: "2026-12-15",
          priceBasis: "adjusted",
          values: {
            volume: 412_000_000,
            "avg(volume, 20)": 118_000_000,
            close_pct: 4.6,
            rsi: 71.25,
          },
        },
      ],
    })),
    executionFacts: { ...facts, matchingSymbolCount: 5, totalPages: 1 },
    missingDataWarnings: [],
  };
}

const screenPage: ScreenPage = {
  rowsShown: 10,
  storedRows: 100,
  totalMatches: 347,
  hasMore: true,
  expired: false,
  creditsPerPage: 2,
  pageSize: 10,
};

function technical(): TechnicalCard {
  return {
    titleFa: "فیلتر ترکیبی بنیادی و تکنیکال بازار",
    asOf: "2026-12-15",
    scope: "Market",
    conditions: ["RSI روزانه زیر ۳۰", "قیمت بالای میانگین ۲۰۰ روزه"],
    fundamentalConditions: ["P/E کمتر از ۸"],
    rows: names.map(([symbol, name], index) => ({
      symbol,
      name,
      tradingDate: "2026-12-15",
      summaryLabel: index % 2 ? "Negative" : "StrongPositive",
      explanations: [
        "RSI روزانه ۲۴٫۶ (زیر ۳۰)",
        "قیمت ۱۲٬۴۵۰ ریال، ۴٫۲٪ بالای میانگین ۲۰۰ روزه ۱۱٬۹۵۰ ریال",
        "P/E ۶٫۲",
      ],
    })),
    total: 347,
    ineligible: 23,
    disclaimer: "فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.",
  };
}

const kind = params.get("kind");
const table = kind === "pe" ? pe() : kind === "expression" ? expression() : sales();
const filters =
  kind === "expression"
    ? [{ label: "شرط", value: "حجم > ۲ × میانگین ۲۰ روزه و قیمت مثبت" }]
    : [{ label: "رشد فروش", value: "> 30" }];
const pager = (
  <ScreenPager
    paging={{
      appended: [],
      page: screenPage,
      pending: false,
      failure: "insufficient_credit",
      openNext: () => undefined,
    }}
  />
);

createRoot(document.getElementById("root")!).render(
  <div className="bg-background p-2 text-foreground">
    {kind === "technical" ? (
      <ScreenPageContext.Provider value={() => new Promise(() => undefined)}>
        <OptionAnswerMessageContext.Provider value="fixture">
          <TechnicalScreenCard data={technical()} screenPage={screenPage} onAsk={() => undefined} />
        </OptionAnswerMessageContext.Provider>
      </ScreenPageContext.Provider>
    ) : (
      <ScreenerTable
        model={buildScreenerTableModel(table, {
          filters,
          unitNote: kind === "pe" ? "واحد: میلیون ریال" : undefined,
        })}
        followedSymbols={new Set(["فاراک"])}
        onAskSymbol={() => undefined}
        footer={pager}
      />
    )}
  </div>,
);
