import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { MessageList } from "../message-list";
import { SymbolSnapshotCard } from "../symbol-snapshot-card";
import type { AssistantChatBlock, SymbolSnapshotResult } from "@/lib/chat.functions";

vi.mock("@/components/app/follow-symbol-button", () => ({
  FollowSymbolButton: ({ symbol, followed }: { symbol: string; followed?: boolean }) => (
    <button type="button">{followed ? `دنبال‌شده ${symbol}` : `دنبال کردن ${symbol}`}</button>
  ),
}));

const snapshot: SymbolSnapshotResult = {
  symbol: "اخابر",
  companyName: "مخابرات ایران",
  marketName: "بورس",
  groupName: "مخابرات",
  introFa: "خلاصهٔ آخرین داده‌های «اخابر».",
  price: {
    status: "Available",
    latestPrice: 3450,
    dailyChangePercent: -2.1,
    tradingDateJalali: "1405/08/18",
  },
  monthlySales: {
    status: "Available",
    periodLabelFa: "مهر 1405",
    unitLabelFa: "میلیارد ریال",
    salesAmount: 12340,
    monthOverMonthPercent: 4,
    yearOverYearPercent: 31,
  },
  quarterlyReport: {
    status: "Available",
    periodLabelFa: "فصل دوم 1405",
    isAudited: false,
    rows: [
      { labelFa: "فروش", unitLabelFa: "میلیون ریال", value: 1000, yearOverYearPercent: 12 },
      { labelFa: "سود هر سهم", unitLabelFa: "ریال", value: null, yearOverYearPercent: null },
    ],
  },
};

const card = () => screen.getByRole("region", { name: "خلاصهٔ نماد اخابر" });

describe("SymbolSnapshotCard", () => {
  it("shows the three sections with their periods", () => {
    render(<SymbolSnapshotCard data={snapshot} />);

    const region = within(card());
    expect(region.getByRole("heading", { name: /آخرین قیمت/ })).toBeInTheDocument();
    expect(region.getByRole("heading", { name: /فروش ماهانه.*مهر ۱۴۰۵/ })).toBeInTheDocument();
    expect(
      region.getByRole("heading", { name: /گزارش فصلی.*فصل دوم ۱۴۰۵.*حسابرسی‌نشده/ }),
    ).toBeInTheDocument();
    expect(region.getByText("۱۴۰۵/۰۸/۱۸")).toBeInTheDocument();
    expect(region.getByText(/۳٬۴۵۰/)).toBeInTheDocument();
  });

  it("shows the market value in billion toman under the price (change «market-value»)", () => {
    render(
      <SymbolSnapshotCard
        data={{ ...snapshot, price: { ...snapshot.price, marketValueRials: 8_970 * 1e10 } }}
      />,
    );

    const line = screen.getByTestId("symbol-snapshot-market-value");
    expect(line).toHaveTextContent("ارزش بازار: ۸٬۹۷۰ میلیارد تومان");
  });

  it("shows the equilibrium range under the price and a valuation section with P/E then P/S (change «card-v2»)", () => {
    render(
      <SymbolSnapshotCard
        data={{
          ...snapshot,
          valuation: {
            status: "Available",
            pe: { current: "5.9", distanceToAveragePercent: "-18.0" },
            ps: { current: "1.25" },
            equilibrium: { lower: "3200", midpoint: "3550", upper: "3900", position: "LowerHalf" },
          },
        }}
      />,
    );

    expect(screen.getByTestId("symbol-snapshot-equilibrium")).toHaveTextContent(
      "قیمت تعادلی: ۳٬۲۰۰ تا ۳٬۹۰۰ ریال (میانه ۳٬۵۵۰) — در نیمهٔ پایین بازه",
    );
    const valuation = screen.getByTestId("symbol-snapshot-valuation");
    expect(within(valuation).getByTestId("symbol-snapshot-pe")).toHaveTextContent("P/E۵٫۹۱۸٪ زیر میانگین");
    expect(within(valuation).getByTestId("symbol-snapshot-ps")).toHaveTextContent("P/S۱٫۲۵");
    const ids = Array.from(card().querySelectorAll("[data-testid]")).map((node) => node.getAttribute("data-testid"));
    expect(ids.indexOf("symbol-snapshot-equilibrium")).toBeLessThan(ids.indexOf("symbol-snapshot-valuation"));
    expect(ids.indexOf("symbol-snapshot-pe")).toBeLessThan(ids.indexOf("symbol-snapshot-ps"));
    expect(within(card()).getByRole("heading", { name: "ارزش‌گذاری" })).toBeInTheDocument();
  });

  it("has no valuation lines on an answer stored before them or when the read failed", () => {
    render(<SymbolSnapshotCard data={{ ...snapshot, valuation: { status: "Unavailable" } }} />);

    expect(screen.queryByTestId("symbol-snapshot-equilibrium")).not.toBeInTheDocument();
    expect(screen.queryByTestId("symbol-snapshot-valuation")).not.toBeInTheDocument();
  });

  it("has no market value line without a value", () => {
    render(<SymbolSnapshotCard data={snapshot} />);

    expect(screen.queryByTestId("symbol-snapshot-market-value")).not.toBeInTheDocument();
  });

  it("keeps the sign of a change in text and shows a dash for a missing value", () => {
    render(<SymbolSnapshotCard data={snapshot} />);

    expect(screen.getByText("-۲٫۱۰٪")).toBeInTheDocument();
    expect(screen.getByText("—")).toBeInTheDocument();
  });

  it("replaces a missing section with its notice and keeps the others", () => {
    render(
      <SymbolSnapshotCard
        data={{
          ...snapshot,
          monthlySales: { status: "NoData", noticeFa: "گزارش ماهانه‌ای ثبت نشده است." },
        }}
      />,
    );

    expect(screen.getByText("گزارش ماهانه‌ای ثبت نشده است.")).toBeInTheDocument();
    expect(screen.queryByText("نسبت به ماه قبل")).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: /آخرین قیمت/ })).toBeInTheDocument();
  });

  it("omits the audit label when the report status is unknown", () => {
    render(
      <SymbolSnapshotCard
        data={{ ...snapshot, quarterlyReport: { ...snapshot.quarterlyReport, isAudited: null } }}
      />,
    );

    expect(screen.queryByText(/حسابرسی/)).not.toBeInTheDocument();
  });
});

const gauge = (value: number, label: "Positive" | "Neutral" | "StrongNegative") => ({
  value,
  label,
  showNeedle: true,
  present: 10,
  applicable: 10,
  negative: 2,
  neutral: 3,
  positive: 5,
});

const withTechnical: SymbolSnapshotResult = {
  ...snapshot,
  technical: {
    status: "Available",
    tradingDateJalali: "1405/08/18",
    summary: gauge(0.3, "Positive"),
    oscillators: gauge(0, "Neutral"),
    movingAverages: gauge(-0.8, "StrongNegative"),
  },
};

describe("SymbolSnapshotCard technical gauges (change symbol-card-enrich)", () => {
  it("shows the three daily gauges and sends «تحلیل تکنیکال X» when pressed", () => {
    const onAsk = vi.fn();
    render(<SymbolSnapshotCard data={withTechnical} onAskTechnical={onAsk} />);

    const section = screen.getByRole("button", { name: "تحلیل تکنیکال اخابر" });
    expect(within(section).getAllByTestId("snapshot-gauge-label")).toHaveLength(3);
    fireEvent.click(section);
    expect(onAsk).toHaveBeenCalledWith("تحلیل تکنیکال اخابر");
  });

  it("shows the gauges without a button in a read-only card or a picture", () => {
    render(<SymbolSnapshotCard data={withTechnical} picture />);
    expect(screen.getAllByTestId("snapshot-gauge-label")).toHaveLength(3);
    expect(screen.queryByRole("button", { name: "تحلیل تکنیکال اخابر" })).not.toBeInTheDocument();
  });

  it("leaves the section out without technical data or for an old stored answer", () => {
    const { rerender } = render(<SymbolSnapshotCard data={snapshot} onAskTechnical={vi.fn()} />);
    expect(screen.queryByTestId("snapshot-technical-gauges")).not.toBeInTheDocument();

    rerender(
      <SymbolSnapshotCard
        data={{ ...snapshot, technical: { status: "NoData" } as SymbolSnapshotResult["technical"] }}
        onAskTechnical={vi.fn()}
      />,
    );
    expect(screen.queryByTestId("snapshot-technical-gauges")).not.toBeInTheDocument();
  });
});

describe("MessageList with a symbol snapshot", () => {
  const block: AssistantChatBlock = {
    message: "متن تلگرام و تاریخچه",
    intent: "SymbolSnapshot",
    replyLanguage: "fa",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [
      {
        id: "a1",
        kind: "RunRelatedCapability",
        label: "روند فروش ماهانه",
        message: "روند فروش ماهانه اخابر را نشان بده",
      },
    ] as unknown as AssistantChatBlock["suggestedActions"],
    filters: [],
    citations: [],
    symbolSnapshotResult: snapshot,
  };

  const renderBlock = (onSuggested = vi.fn(), followedSymbols?: ReadonlySet<string>) => {
    render(
      <MessageList
        messages={[
          { id: "m1", role: "assistant", content: block, created_at: "2026-11-09T00:00:00Z" },
        ]}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
        followedSymbols={followedSymbols}
      />,
    );
    return onSuggested;
  };

  it("shows the card instead of the text", () => {
    renderBlock();

    expect(card()).toBeInTheDocument();
    expect(screen.queryByText("متن تلگرام و تاریخچه")).not.toBeInTheDocument();
  });

  it("sends the suggested action when a button is pressed", () => {
    const onSuggested = renderBlock();

    fireEvent.click(screen.getByRole("button", { name: "روند فروش ماهانه" }));

    expect(onSuggested).toHaveBeenCalledWith("روند فروش ماهانه اخابر را نشان بده", "a1");
  });

  it("marks a followed symbol", () => {
    renderBlock(vi.fn(), new Set(["اخابر"]));

    expect(screen.getByRole("button", { name: "دنبال‌شده اخابر" })).toBeInTheDocument();
  });
});
