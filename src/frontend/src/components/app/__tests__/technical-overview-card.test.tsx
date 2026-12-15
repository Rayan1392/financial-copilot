import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  crossingText,
  parseTechnicalOverviewCard,
  shamsiDate,
} from "@/lib/chat/technical-overview";
import { MessageList } from "../message-list";
import { TechnicalOverviewCard } from "../technical-overview-card";

// Feature 199 phase 1 D2: the technical overview card, its parser and its place in the chat.
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

const DISCLAIMER =
  "این خلاصه با قواعد ثابت از داده‌های گذشته محاسبه شده و فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.";

const gauge = (extra: Record<string, unknown> = {}) => ({
  value: 0.4,
  label: "Positive",
  showNeedle: true,
  present: 25,
  applicable: 26,
  negative: 3,
  neutral: 8,
  positive: 14,
  ...extra,
});

const frame = (timeframe: string, extra: Record<string, unknown> = {}) => ({
  timeframe,
  tradingDate: "2026-12-14",
  summary: gauge(),
  oscillators: gauge({ value: 0.09, label: "Neutral", present: 11, applicable: 11 }),
  movingAverages: gauge({ value: 0.73, label: "StrongPositive", present: 14, applicable: 15 }),
  votes: [],
  indicators: [
    { code: "ATR_PERCENT", value: 2.9, state: "Ok" },
    { code: "MFI", value: 64.2, state: "Ok" },
    { code: "SUPERTREND", value: 5900, state: "Ok", direction: 1, since: "2026-12-10" },
    { code: "RVOL", value: null, state: "WarmUp" },
  ],
  distanceToSma200Percent: 6.3,
  ...extra,
});

function cardJson(extra: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    symbol: "فولاد",
    name: "فولاد مبارکه اصفهان",
    insCode: 46348559193224090,
    tradingDate: "2026-12-14",
    basis: "Close",
    close: 6120,
    changePercent: 1.8,
    timeframes: [
      frame("Daily"),
      frame("Weekly", {
        summary: gauge({
          value: null,
          label: null,
          showNeedle: false,
          present: 12,
          applicable: 26,
        }),
      }),
    ],
    pivots: [
      {
        kind: "Classic",
        period: "Monthly",
        basedOnFrom: "2026-10-23",
        basedOnTo: "2026-11-21",
        levels: [
          { name: "S1", value: 5790 },
          { name: "P", value: 6040 },
          { name: "R1", value: 6270 },
        ],
      },
    ],
    recentCrossings: [
      {
        signalType: "PRICE_X_SMA50",
        timeframe: "Daily",
        direction: "Up",
        occurredOn: "2026-12-10",
        confirmedOn: "2026-12-14",
        state: "Confirmed",
        distancePercent: 1.2,
      },
    ],
    notes: [{ code: "halt", textFa: "توقف ۱۲۰ روزه در دورهٔ اخیر." }],
    eligible: true,
    haltMarketDays: 120,
    algorithmVersion: "199.1.0",
    dataVersion: "v",
    disclaimer: DISCLAIMER,
    ...extra,
  };
}

describe("parseTechnicalOverviewCard", () => {
  it("reads the server card and rejects an unknown shape", () => {
    const card = parseTechnicalOverviewCard(cardJson())!;
    expect(card.timeframes.map((item) => item.timeframe)).toEqual(["Daily", "Weekly"]);
    expect(card.timeframes[1].summary.showNeedle).toBe(false);
    expect(parseTechnicalOverviewCard({ symbol: "فولاد" })).toBeNull();
    expect(parseTechnicalOverviewCard(cardJson({ timeframes: [] }))).toBeNull();
    expect(
      parseTechnicalOverviewCard(cardJson({ timeframes: [{ timeframe: "Hourly" }] })),
    ).toBeNull();
  });

  it("words dates and crossings", () => {
    expect(shamsiDate("2026-12-14")).toBe("۱۴۰۵/۰۹/۲۳");
    expect(crossingText(parseTechnicalOverviewCard(cardJson())!.recentCrossings[0])).toBe(
      "قیمت به بالای SMA ۵۰ رفت",
    );
  });

  it("is mapped from the stored message content", () => {
    const block = mapAssistantBlock(
      { message: "x", technicalOverviewCard: cardJson() } as never,
      "x",
    );
    expect(block.technicalOverview?.symbol).toBe("فولاد");
  });
});

describe("TechnicalOverviewCard", () => {
  it("shows the live price beside the closed-day close the gauges use", () => {
    const data = parseTechnicalOverviewCard(
      cardJson({
        close: 3390,
        livePrice: { price: 3570, changePercent: 1.4, tradingDate: "2026-12-15", live: true },
      }),
    )!;
    render(<TechnicalOverviewCard data={data} />);

    expect(screen.getByTestId("technical-live")).toHaveTextContent("لحظه‌ای");
    expect(screen.getByTestId("technical-live")).toHaveTextContent("۳٬۵۷۰");
    expect(screen.getByTestId("technical-close")).toHaveTextContent("پایانی");
  });

  it("shows three crossings in the share picture and counts the rest", () => {
    const crossing = (day: number) => ({
      signalType: "PRICE_X_SMA50",
      timeframe: "Daily",
      direction: "Up",
      occurredOn: `2026-12-${String(day).padStart(2, "0")}`,
      confirmedOn: null,
      state: "Occurred",
      distancePercent: 1.2,
    });
    const data = parseTechnicalOverviewCard(
      cardJson({ recentCrossings: [1, 2, 3, 4, 5].map(crossing) }),
    )!;
    render(<TechnicalOverviewCard data={data} picture />);

    expect(screen.queryByTestId("technical-crossings-drawer")).toBeNull();
    expect(screen.getByTestId("technical-crossings").querySelectorAll("li")).toHaveLength(3);
    expect(screen.getByText("و ۲ عبور دیگر")).toBeInTheDocument();
  });

  it("shows the gauges, vote counts, indicators, crossings, pivots, notes and disclaimer", () => {
    render(<TechnicalOverviewCard data={parseTechnicalOverviewCard(cardJson())!} />);

    expect(screen.getByTestId("technical-asof")).toHaveTextContent("۱۴۰۵/۰۹/۲۳");
    expect(screen.getAllByTestId("technical-gauge-label").map((item) => item.textContent)).toEqual([
      "خنثی",
      "مثبت",
      "مثبت قوی",
    ]);
    expect(screen.getAllByTestId("technical-gauge-votes")[1]).toHaveTextContent("۲۵ از ۲۶ رأی");
    expect(screen.getByTestId("technical-indicators")).toHaveTextContent("صعودی از ۰۹/۱۹");
    expect(screen.getByTestId("technical-indicators")).not.toHaveTextContent("RVOL");
    expect(screen.getByTestId("technical-crossings")).toHaveTextContent("تأییدشده");
    // Owner 2026-12-15: the crossings fold away and start closed on the web card.
    expect(screen.getByTestId("technical-crossings-drawer")).not.toHaveAttribute("open");
    expect(screen.getByTestId("technical-pivots")).toHaveTextContent("۶٬۰۴۰");
    expect(screen.getByTestId("technical-notes")).toHaveTextContent("توقف ۱۲۰ روزه");
    expect(screen.getByTestId("technical-disclaimer")).toHaveTextContent(DISCLAIMER);
    expect(screen.getByRole("link", { name: "روش محاسبه و محدودیت‌ها" })).toHaveAttribute(
      "href",
      "/technical-guide",
    );
  });

  it("switches to weekly and shows no needle without enough votes", () => {
    render(<TechnicalOverviewCard data={parseTechnicalOverviewCard(cardJson())!} />);

    fireEvent.click(
      within(screen.getByRole("tablist", { name: "بازهٔ زمانی" })).getByRole("tab", {
        name: "هفتگی",
      }),
    );

    expect(screen.getAllByTestId("technical-gauge-label")[1]).toHaveTextContent(
      "پوشش ناکافی اندیکاتورها",
    );
    expect(screen.getAllByTestId("technical-gauge-votes")[1]).toHaveTextContent("۱۲ از ۲۶ رأی");
    expect(screen.getByTestId("technical-gauge-summary")).toHaveTextContent("بدون عقربه");
    // Crossings are listed under their own timeframe.
    expect(screen.queryByText("قیمت به بالای SMA ۵۰ رفت")).toBeNull();
  });
});

describe("TechnicalOverviewCard pivot tabs", () => {
  const pivotSet = (period: string, p: number) => ({
    kind: "Classic",
    period,
    basedOnFrom: "2026-12-13",
    basedOnTo: "2026-12-13",
    levels: [
      { name: "S1", value: p - 100 },
      { name: "P", value: p },
      { name: "R1", value: p + 100 },
    ],
  });
  const withAllPivots = () =>
    parseTechnicalOverviewCard(
      cardJson({
        pivots: [pivotSet("Daily", 7000), pivotSet("Weekly", 6500), pivotSet("Monthly", 6040)],
      }),
    )!;

  it("starts on monthly and switches to weekly and daily (owner 2026-12-15)", () => {
    render(<TechnicalOverviewCard data={withAllPivots()} />);

    const tabs = within(screen.getByTestId("technical-pivot-tabs")).getAllByRole("tab");
    expect(tabs.map((tab) => tab.textContent)).toEqual(["ماهانه", "هفتگی", "روزانه"]);
    expect(tabs[0]).toHaveAttribute("aria-selected", "true");
    expect(screen.getByTestId("technical-pivots")).toHaveTextContent("۶٬۰۴۰");

    fireEvent.click(tabs[1]);
    expect(screen.getByTestId("technical-pivots")).toHaveTextContent("۶٬۵۰۰");
    fireEvent.click(tabs[2]);
    expect(screen.getByTestId("technical-pivots")).toHaveTextContent("۷٬۰۰۰");
  });

  it("shows only the monthly pivots in the share picture", () => {
    render(<TechnicalOverviewCard data={withAllPivots()} picture />);

    expect(screen.queryByTestId("technical-pivot-tabs")).toBeNull();
    expect(screen.getByText("نقاط پیوت (کلاسیک، ماهانه)")).toBeInTheDocument();
    expect(screen.getByTestId("technical-pivots")).toHaveTextContent("۶٬۰۴۰");
  });
});

describe("MessageList with a technical overview card", () => {
  it("shows the card instead of its text", () => {
    const block: AssistantChatBlock = {
      message: "خلاصهٔ تکنیکال فولاد — ۱۴۰۵/۰۹/۲۳",
      intent: "TechnicalOverview",
      creditsUsed: 1,
      suggestedQuestions: [],
      suggestedActions: [],
      filters: [],
      citations: [],
      technicalOverview: parseTechnicalOverviewCard(cardJson())!,
    };
    render(
      <MessageList
        messages={[
          { id: "m1", role: "assistant", content: block, created_at: "2026-12-14T00:00:00Z" },
        ]}
        loading={false}
        streaming={false}
        onSuggested={() => undefined}
      />,
    );
    expect(screen.getByTestId("technical-overview-card")).toBeInTheDocument();
    expect(screen.queryByText("خلاصهٔ تکنیکال فولاد — ۱۴۰۵/۰۹/۲۳")).toBeNull();
  });
});
