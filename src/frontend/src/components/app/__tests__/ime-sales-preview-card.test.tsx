import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import {
  billionTomanText,
  parseImeMonthlyPreviewRow,
  parseImeSalesPreviewCard,
  withoutImeMonthlyLines,
} from "@/lib/chat/ime-sales-preview";
import { MessageList } from "../message-list";
import { ImeSalesPreviewCard } from "../ime-sales-preview-card";

// Feature 205 Slice C (AC-6, AC-8): the commodity-exchange card, its parser, the monthly-answer row and their place
// in the chat. Money arrives in thousand rial (÷ 1e7 = billion toman).
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));

const DISCLAIMER =
  "فقط فروش داخلی و صادراتی از طریق بورس کالا؛ فروش مستقیم و خارج از بورس در این عدد نیست. تخمین است، نه گزارش رسمی.";

function cardJson(extra: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    symbol: "فولاد",
    companyName: "فولاد مبارکه اصفهان",
    yearMonth: 140509,
    monthLabelFa: "آذر ۱۴۰۵",
    monthClosed: false,
    elapsedTradingDays: 12,
    previousMonthTradingDays: 21,
    spotValue: 300_000_000_000,
    exportValue: 20_000_000_000,
    forwardValue: 0,
    spotQuantity: 1_200_000,
    unit: "تن",
    averagePriceThousandRial: 250_000,
    previousAveragePriceThousandRial: 240_000,
    versusPreviousMonth: {
      yearMonth: 140508,
      tradingDaysCompared: 12,
      wholeMonthUsed: false,
      value: 280_000_000_000,
      quantity: 1_100_000,
      valueChangePercent: 14.3,
    },
    previousMonthLabelFa: "آبان ۱۴۰۵",
    versusSameMonthLastYear: null,
    sameMonthLastYearLabelFa: null,
    projectedValue: 560_000_000_000,
    estimate: { low: 560_000_000_000, mid: 600_000_000_000, high: 640_000_000_000 },
    estimateBlock: null,
    estimateBlockFa: null,
    coverageSharePercent: 94,
    calibrationMonths: 6,
    codalSales: null,
    salesValue: 320_000_000_000,
    history: [
      {
        yearMonth: 140508,
        monthLabelFa: "آبان ۱۴۰۵",
        imeValue: 560_000_000_000,
        codalSales: 600_000_000_000,
        sharePercent: 93.3,
      },
    ],
    disclaimerFa: DISCLAIMER,
    coverageLineFa: "در ۶ ماه گذشته حدود ۹۴٪ فروش کدال در بورس کالا بوده است.",
    ...extra,
  };
}

describe("parseImeSalesPreviewCard", () => {
  it("reads the server card", () => {
    const card = parseImeSalesPreviewCard(cardJson());
    expect(card?.symbol).toBe("فولاد");
    expect(card?.estimate?.mid).toBe(600_000_000_000);
    expect(card?.versusPreviousMonth?.valueChangePercent).toBe(14.3);
    expect(card?.history).toHaveLength(1);
  });

  it("gives null on an unknown shape", () => {
    expect(parseImeSalesPreviewCard(null)).toBeNull();
    expect(parseImeSalesPreviewCard(cardJson({ spotValue: "x" }))).toBeNull();
    expect(parseImeSalesPreviewCard(cardJson({ history: [{ yearMonth: 1 }] }))).toBeNull();
  });

  it("shows thousand rial as billion toman", () => {
    expect(billionTomanText(320_000_000_000)).toBe("۳۲٬۰۰۰ میلیارد تومان");
    expect(billionTomanText(25_000_000)).toBe("۲٫۵ میلیارد تومان");
  });
});

describe("ImeSalesPreviewCard", () => {
  it("shows the sales, period, estimate band, comparison and disclaimer", () => {
    render(<ImeSalesPreviewCard data={parseImeSalesPreviewCard(cardJson())!} />);
    expect(screen.getByTestId("ime-sales-value")).toHaveTextContent("۳۲٬۰۰۰ میلیارد تومان");
    expect(screen.getByTestId("ime-period")).toHaveTextContent("۱۲ روز معاملاتی تا امروز");
    expect(screen.getByTestId("ime-estimate")).toHaveTextContent("۶۰٬۰۰۰ میلیارد تومان");
    expect(screen.getByTestId("ime-comparisons")).toHaveTextContent("۱۲ روز اول آبان ۱۴۰۵");
    expect(screen.getByTestId("ime-disclaimer")).toHaveTextContent("تخمین است، نه گزارش رسمی");
  });

  it("counts سلف in the sales and splits the markets (BUG-168)", () => {
    const data = parseImeSalesPreviewCard(
      cardJson({ spotValue: 0, exportValue: 0, forwardValue: 620_110_000_000 }),
    )!;
    render(<ImeSalesPreviewCard data={data} />);
    expect(screen.getByTestId("ime-sales-value")).toHaveTextContent("۶۲٬۰۱۱ میلیارد تومان");
    expect(screen.queryByTestId("ime-sales-parts")).toBeNull();
    expect(screen.queryByText(/در برآورد نیست/)).toBeNull();
  });

  it("lists each market when there are several", () => {
    render(
      <ImeSalesPreviewCard
        data={parseImeSalesPreviewCard(cardJson({ forwardValue: 100_000_000_000 }))!}
      />,
    );
    expect(screen.getByTestId("ime-sales-value")).toHaveTextContent("۴۲٬۰۰۰ میلیارد تومان");
    expect(screen.getByTestId("ime-sales-parts")).toHaveTextContent("سلف ۱۰٬۰۰۰");
  });

  it("says why the estimate is withheld", () => {
    const data = parseImeSalesPreviewCard(
      cardJson({ estimate: null, estimateBlockFa: "کمتر از ۵ روز معاملاتی گذشته است." }),
    )!;
    render(<ImeSalesPreviewCard data={data} />);
    expect(screen.queryByTestId("ime-estimate")).toBeNull();
    expect(screen.getByTestId("ime-estimate-block")).toHaveTextContent("کمتر از ۵ روز");
  });
});

describe("FR-10 monthly-answer row", () => {
  const rowJson = {
    yearMonth: 140509,
    monthLabelFa: "آذر ۱۴۰۵",
    monthClosed: false,
    elapsedTradingDays: 12,
    salesValue: 320_000_000_000,
    spotQuantity: 1_200_000,
    unit: "تن",
    averagePriceChangePercent: 4.2,
    previousMonthLabelFa: "آبان ۱۴۰۵",
    estimate: null,
    textFa: "بورس کالا، آذر ۱۴۰۵ تا امروز: ۳۲٬۰۰۰ میلیارد تومان",
    disclaimerFa: DISCLAIMER,
    coverageLineFa: null,
  };

  it("removes the row's lines from the text and draws them under the chart", () => {
    const row = parseImeMonthlyPreviewRow(rowJson)!;
    const text = `**فروش آبان:** ۱۰۰\n\n${row.textFa}\n*${DISCLAIMER}*\n\n*منبع: کدال*`;
    const cleaned = withoutImeMonthlyLines(text, { imeMonthlyPreview: row });
    expect(cleaned).not.toContain(row.textFa);
    expect(cleaned).not.toContain(DISCLAIMER);
    expect(cleaned).toContain("منبع: کدال");
  });

  it("is mapped from monthlyActivityTrendResult.imePreview", () => {
    const block = mapAssistantBlock(
      {
        message: "x",
        monthlyActivityTrendResult: {
          companySymbol: "فولاد",
          latestReportYear: 1405,
          latestReportMonth: 8,
          unitLabelFa: "میلیون ریال",
          chartPoints: [],
          insights: [],
          missingDataPoints: [],
          sourceProviderName: "Codal",
          calculatedAtUtc: "2026-12-14T00:00:00Z",
          imePreview: rowJson,
        },
      } as never,
      "x",
    );
    expect(block.imeMonthlyPreview?.textFa).toBe(rowJson.textFa);
  });
});

describe("MessageList with a commodity-exchange card", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "فروش فولاد در بورس کالا — آذر ۱۴۰۵",
    intent: "ImeSalesPreview",
    creditsUsed: 2,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  it("shows the card instead of its text", () => {
    render(
      <MessageList
        messages={[
          {
            id: "m1",
            role: "assistant",
            content: block({ imeSalesPreview: parseImeSalesPreviewCard(cardJson())! }),
            created_at: "2026-12-14T00:00:00Z",
          },
        ]}
        loading={false}
        streaming={false}
        onSuggested={() => undefined}
      />,
    );
    expect(screen.getByTestId("ime-sales-preview-card")).toBeInTheDocument();
    expect(screen.queryByText("فروش فولاد در بورس کالا — آذر ۱۴۰۵")).toBeNull();
  });
});
