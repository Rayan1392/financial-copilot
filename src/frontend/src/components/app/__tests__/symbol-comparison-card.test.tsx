import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { MessageList } from "../message-list";
import { SymbolComparisonCard } from "../symbol-comparison-card";
import { SymbolActionsMenu } from "../symbol-actions-menu";
import type { AssistantChatBlock, SymbolSnapshotResult } from "@/lib/chat.functions";
import {
  parseSymbolComparisonCard,
  type SymbolComparisonCard as ComparisonData,
} from "@/lib/chat/symbol-comparison";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";

vi.mock("@/components/app/follow-symbol-button", () => ({
  FollowSymbolButton: () => null,
}));

const gauge = (label: string) => ({
  value: 0.4,
  label,
  showNeedle: true,
  present: 10,
  applicable: 10,
  negative: 2,
  neutral: 3,
  positive: 5,
});


vi.mock("@/lib/chat/new-chat-intent", () => ({ useOpenNewChat: () => ({ ask: vi.fn(), askAbout: vi.fn() }) }));
vi.mock("@/lib/chat/use-capability-availability", () => ({
  useChatCapabilityAvailability: () => ({ technicalOverview: true, valuationGaugeCards: true }),
}));
vi.mock("@/lib/chat/use-option-underlyings", () => ({ useListedOptions: () => ({ any: false, puts: false }) }));
vi.mock("@/lib/chat/use-symbol-answer-scope", () => ({ useSymbolAnswerScope: () => undefined }));

function snapshot(symbol: string, company: string, empty = false): SymbolSnapshotResult {
  if (empty)
    return {
      symbol,
      companyName: company,
      introFa: "",
      price: { status: "NoData", noticeFa: "-" },
      monthlySales: { status: "NoData", noticeFa: "-" },
      quarterlyReport: { status: "NoData", noticeFa: "-" },
    };
  return {
    symbol,
    companyName: company,
    groupName: "برق",
    introFa: "",
    price: { status: "Available", latestPrice: 4820, dailyChangePercent: 1.24, tradingDateJalali: "1405/09/25" },
    monthlySales: {
      status: "Available",
      periodLabelFa: "آبان 1405",
      unitLabelFa: "میلیارد تومان",
      salesAmount: 3412,
      yearOverYearPercent: 62,
    },
    quarterlyReport: {
      status: "Available",
      periodLabelFa: "فصل دوم 1405",
      rows: [
        { labelFa: "سود خالص", unitLabelFa: "میلیون ریال", value: 1980412, yearOverYearPercent: 41, itemId: 143 },
        { labelFa: "سود هر سهم", unitLabelFa: "ریال", value: 264, yearOverYearPercent: null, itemId: 160 },
      ],
    },
    technical: {
      status: "Available",
      tradingDateJalali: "1405/09/25",
      summary: gauge("Positive"),
      oscillators: gauge("Neutral"),
      movingAverages: gauge("StrongPositive"),
    },
  } as SymbolSnapshotResult;
}

const two: ComparisonData = {
  version: 1,
  introFa: "مقایسهٔ آخرین داده‌های «بجهرم» و «بپیوند».",
  symbols: ["بجهرم", "بپیوند"],
  columns: [
    {
      snapshot: snapshot("بجهرم", "نیروگاه جهرم"),
      pe: { status: "Available", current: "5.9", distanceToAveragePercent: "-18.0" },
    },
    {
      snapshot: snapshot("بپیوند", "گسترش انرژی پاسارگاد"),
      pe: { status: "Available", current: "9.4", distanceToAveragePercent: "11.0" },
    },
  ],
};

describe("SymbolComparisonCard", () => {
  it("shows one column per symbol and every row", () => {
    render(<SymbolComparisonCard data={two} />);

    const card = screen.getByTestId("symbol-comparison-card");
    expect(within(card).getByRole("heading", { name: "بجهرم" })).toBeInTheDocument();
    expect(within(card).getByRole("heading", { name: "بپیوند" })).toBeInTheDocument();
    for (const row of ["comparison-price", "comparison-technical", "comparison-pe", "comparison-monthly", "comparison-quarterly"])
      expect(screen.getByTestId(row)).toBeInTheDocument();
    expect(screen.getByText("۱۸٪ زیر میانگین")).toBeInTheDocument();
    expect(screen.getByText("۱۱٪ بالای میانگین")).toBeInTheDocument();
    expect(screen.getAllByTestId("comparison-technical-label").map((label) => label.textContent)).toEqual([
      "مثبت",
      "مثبت",
    ]);
  });

  it("leaves out a row no symbol has data for and marks a missing cell", () => {
    const noPe: ComparisonData = {
      ...two,
      columns: [
        { snapshot: snapshot("بجهرم", "نیروگاه جهرم"), pe: { status: "NoData" } },
        { snapshot: snapshot("بپیوند", "گسترش انرژی پاسارگاد", true), pe: { status: "NoData" } },
      ],
    };

    render(<SymbolComparisonCard data={noPe} />);

    expect(screen.queryByTestId("comparison-pe")).not.toBeInTheDocument();
    expect(screen.getByText("قیمتی ثبت نشده")).toBeInTheDocument();
  });

  it("says a price that could not be read in time is unavailable, not missing", () => {
    const unavailable: ComparisonData = {
      ...two,
      columns: [
        {
          ...two.columns[0],
          snapshot: { ...two.columns[0].snapshot, price: { status: "Unavailable", noticeFa: "x" } },
        },
        two.columns[1],
      ],
    };

    render(<SymbolComparisonCard data={unavailable} />);

    expect(screen.getByText("فعلاً در دسترس نیست")).toBeInTheDocument();
    expect(screen.queryByText("قیمتی ثبت نشده")).not.toBeInTheDocument();
  });

  it("opens the symbol menu from a symbol name and asks in the same chat", async () => {
    const onAsk = vi.fn();
    render(
      <SymbolComparisonCard
        data={two}
        symbolMenu={(symbol, companyName, trigger) => (
          <SymbolActionsMenu symbol={symbol} companyName={companyName} trigger={trigger} onAsk={onAsk} />
        )}
      />,
    );

    fireEvent.keyDown(screen.getByRole("button", { name: "گزینه‌های بجهرم" }), { key: "Enter" });
    fireEvent.click(await screen.findByRole("menuitem", { name: /کارت خلاصهٔ/ }));
    expect(onAsk).toHaveBeenCalledWith("بجهرم");

    fireEvent.keyDown(screen.getByRole("button", { name: "گزینه‌های بپیوند" }), { key: "Enter" });
    fireEvent.click(await screen.findByRole("menuitem", { name: /تحلیل تکنیکال بپیوند/ }));
    expect(onAsk).toHaveBeenLastCalledWith("تحلیل تکنیکال بپیوند");
  });

  it("shows each symbol's market value in billion toman (change «market-value»)", () => {
    const withValue: ComparisonData = {
      ...two,
      columns: [
        {
          ...two.columns[0],
          snapshot: {
            ...two.columns[0].snapshot,
            price: { ...two.columns[0].snapshot.price, marketValueRials: 89_500 * 1e10 },
          },
        },
        two.columns[1],
      ],
    };

    render(<SymbolComparisonCard data={withValue} />);

    const row = screen.getByTestId("comparison-market-value");
    expect(within(row).getByText("۸۹٬۵۰۰")).toBeInTheDocument();
    expect(within(row).getByText("ارزش بازار ثبت نشده")).toBeInTheDocument();
  });

  it("leaves out the market value row when no symbol has one", () => {
    render(<SymbolComparisonCard data={two} />);

    expect(screen.queryByTestId("comparison-market-value")).not.toBeInTheDocument();
  });

  it("shows the equilibrium range under the price and P/S under P/E (change «card-v2»)", () => {
    const valued = (symbol: string, company: string, ps: string | null): SymbolSnapshotResult => ({
      ...snapshot(symbol, company),
      valuation: {
        status: "Available",
        pe: { current: "5.9", distanceToAveragePercent: "-18.0" },
        ps: ps ? { current: ps, distanceToAveragePercent: "4.0" } : null,
        equilibrium: { lower: "3200", midpoint: "3550", upper: "3900", position: "UpperHalf" },
      },
    });
    render(
      <SymbolComparisonCard
        data={{
          ...two,
          columns: [
            { snapshot: valued("بجهرم", "نیروگاه جهرم", "1.3"), pe: two.columns[0].pe },
            { snapshot: valued("بپیوند", "گسترش انرژی پاسارگاد", null), pe: two.columns[1].pe },
          ],
        }}
      />,
    );

    const order = Array.from(
      screen.getByTestId("symbol-comparison-card").querySelectorAll("[data-testid^='comparison-']"),
    )
      .map((row) => row.getAttribute("data-testid"))
      .filter((id) => id !== "comparison-technical-label");
    expect(order).toEqual([
      "comparison-price",
      "comparison-equilibrium",
      "comparison-technical",
      "comparison-pe",
      "comparison-ps",
      "comparison-monthly",
      "comparison-quarterly",
    ]);
    const equilibrium = within(screen.getByTestId("comparison-equilibrium"));
    expect(equilibrium.getAllByText("۳٬۲۰۰ تا ۳٬۹۰۰")).toHaveLength(2);
    expect(equilibrium.getAllByText("در نیمهٔ بالای بازه")).toHaveLength(2);
    const ps = within(screen.getByTestId("comparison-ps"));
    expect(ps.getByText("۱٫۳")).toBeInTheDocument();
    expect(ps.getByText("۴٪ بالای میانگین")).toBeInTheDocument();
    expect(ps.getByText("دادهٔ P/S ثبت نشده")).toBeInTheDocument();
  });

  it("has no equilibrium or P/S row on an answer stored before them", () => {
    render(<SymbolComparisonCard data={two} />);

    expect(screen.queryByTestId("comparison-equilibrium")).not.toBeInTheDocument();
    expect(screen.queryByTestId("comparison-ps")).not.toBeInTheDocument();
  });

  it("draws nothing without two to three columns", () => {
    const { container } = render(<SymbolComparisonCard data={{ ...two, columns: two.columns.slice(0, 1) }} />);

    expect(container).toBeEmptyDOMElement();
  });
});

describe("parseSymbolComparisonCard", () => {
  it("keeps readable columns and drops broken ones", () => {
    const parsed = parseSymbolComparisonCard({
      version: 1,
      introFa: "x",
      symbols: ["بجهرم", "بپیوند"],
      columns: [{ snapshot: two.columns[0].snapshot, pe: two.columns[0].pe }, { snapshot: { symbol: "" } }],
    });

    expect(parsed?.columns).toHaveLength(1);
    expect(parseSymbolComparisonCard({ symbols: "x" })).toBeNull();
  });

  it("is read from the assistant content", () => {
    const block = mapAssistantBlock({ textAnswer: "متن", symbolComparisonCard: two } as never, "");

    expect(block.symbolComparison?.columns).toHaveLength(2);
  });
});

describe("MessageList with a symbol comparison", () => {
  const block = (card: ComparisonData): AssistantChatBlock => ({
    message: "متن تلگرام و تاریخچه",
    intent: "SymbolComparison",
    replyLanguage: "fa",
    creditsUsed: 6,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    symbolComparison: card,
  });

  const renderBlock = (card: ComparisonData) =>
    render(
      <MessageList
        messages={[{ id: "m1", role: "assistant", content: block(card), created_at: "2026-12-16T00:00:00Z" }]}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

  it("shows the card instead of the text", () => {
    renderBlock(two);

    expect(screen.getByTestId("symbol-comparison-card")).toBeInTheDocument();
    expect(screen.queryByText("متن تلگرام و تاریخچه")).not.toBeInTheDocument();
  });

  it("shows the text of the more-than-three reply", () => {
    renderBlock({ ...two, symbols: ["الف", "ب", "ج", "د"], columns: [] });

    expect(screen.queryByTestId("symbol-comparison-card")).not.toBeInTheDocument();
    expect(screen.getByText("متن تلگرام و تاریخچه")).toBeInTheDocument();
  });
});
