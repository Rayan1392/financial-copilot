import { fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import { parseTechnicalScreenCard } from "@/lib/chat/technical-screen";
import { parseTechnicalRadarCard } from "@/lib/chat/technical-radar";
import { TechnicalScreenCard } from "../technical-screen-card";
import { TechnicalRadarCard } from "../technical-radar-card";

// Feature 199 phase 1 G2: the technical screen list, its parser and its place in the chat payload.
const wire = {
  titleFa: "فیلتر تکنیکال بازار",
  asOf: "2026-12-14",
  scope: "Market",
  conditions: ["RSI روزانه زیر ۳۰"],
  rows: [
    {
      symbol: "فولاد",
      name: "فولاد مبارکه",
      insCode: 1,
      tradingDate: "2026-12-14",
      summaryLabel: "Positive",
      summary: 0.3,
      explanations: ["RSI روزانه ۲۵ (زیر ۳۰)"],
    },
  ],
  total: 3,
  ineligible: 2,
  disclaimer: "فقط برای آگاهی است؛ توصیهٔ خرید یا فروش نیست.",
};

describe("technical screen card", () => {
  it("parses the wire shape and rejects an unknown one", () => {
    const card = parseTechnicalScreenCard(wire);
    expect(card?.rows[0].summaryLabel).toBe("Positive");
    expect(card?.total).toBe(3);
    expect(parseTechnicalScreenCard({ titleFa: "x" })).toBeNull();
    expect(parseTechnicalScreenCard({ ...wire, rows: [{}] })).toBeNull();
  });

  it("is mapped from the assistant payload", () => {
    const block = mapAssistantBlock({ message: "x", technicalScreenCard: wire } as never, "x");
    expect(block.technicalScreen?.rows).toHaveLength(1);
  });

  it("shows rows, reasons, counts and the guide link, and a tap asks for the overview", () => {
    const onAsk = vi.fn();
    render(<TechnicalScreenCard data={parseTechnicalScreenCard(wire)!} onAsk={onAsk} />);
    // Feature 210: the same table shell as the other filter answers (table from 576 px, list below).
    expect(screen.getByTestId("screener-table")).toBeTruthy();
    expect(screen.getByText("RSI روزانه زیر ۳۰")).toBeTruthy();
    expect(screen.getAllByText(/RSI روزانه ۲۵/).length).toBeGreaterThan(0);
    expect(screen.getAllByText("مثبت").length).toBeGreaterThan(0);
    expect(screen.getByText(/۲ نماد کم‌معامله/)).toBeTruthy();
    expect(screen.getByText(/از ۳ نماد نشان داده شده/)).toBeTruthy();
    expect(screen.getByText("روش محاسبه و محدودیت‌ها").getAttribute("href")).toBe(
      "/technical-guide",
    );
    fireEvent.click(screen.getAllByText("فولاد")[0]);
    expect(onAsk).toHaveBeenCalledWith("وضعیت تکنیکال فولاد");
  });

  it("shows the fundamental conditions of a combined screen", () => {
    render(
      <TechnicalScreenCard
        data={parseTechnicalScreenCard({ ...wire, fundamentalConditions: ["P/E کمتر از ۸"] })!}
        onAsk={vi.fn()}
      />,
    );
    expect(screen.getByText("بنیادی: P/E کمتر از ۸")).toBeTruthy();
    expect(screen.getByText("تکنیکال: RSI روزانه زیر ۳۰")).toBeTruthy();
  });

  it("says so when nothing matches", () => {
    render(
      <TechnicalScreenCard
        data={{ ...parseTechnicalScreenCard(wire)!, rows: [], total: 0, ineligible: 0 }}
      />,
    );
    expect(screen.getByText("هیچ نمادی همهٔ شرط‌ها را ندارد.")).toBeTruthy();
  });

  it("names the lowest RSI under an empty oversold list (BUG-167)", () => {
    const hint = "پایین‌ترین RSI روزانه در این روز: ولکار با ۴۲٫۳";
    const empty = parseTechnicalScreenCard({ ...wire, rows: [], total: 0, ineligible: 0, emptyHint: hint })!;
    expect(empty.emptyHint).toBe(hint);
    expect(parseTechnicalScreenCard(wire)!.emptyHint).toBeNull();
    render(<TechnicalScreenCard data={empty} />);
    expect(screen.getByText(hint)).toBeTruthy();
  });
});

describe("technical radar card", () => {
  const radar = {
    asOf: "2026-12-14",
    eligible: 700,
    families: [
      {
        code: "GOLDEN_CROSS",
        titleFa: "تقاطع طلایی",
        questionFa: "کدام سهم‌ها امروز تقاطع طلایی داشتند؟",
        count: 12,
        averageCount: 3,
        anomalyFa: "امروز ۱۲ نماد؛ بیش از دو برابر میانگین",
      },
      {
        code: "RSI_OVERSOLD",
        titleFa: "RSI زیر ۳۰",
        questionFa: "سهم‌های با RSI زیر ۳۰",
        count: 40,
      },
    ],
    disclaimer: "فقط برای آگاهی است.",
  };

  it("parses, maps and shows counts; a tile asks its question", () => {
    expect(parseTechnicalRadarCard({ asOf: "x" })).toBeNull();
    const block = mapAssistantBlock({ message: "x", technicalRadarCard: radar } as never, "x");
    expect(block.technicalRadar?.families).toHaveLength(2);
    const onAsk = vi.fn();
    render(<TechnicalRadarCard data={parseTechnicalRadarCard(radar)!} onAsk={onAsk} />);
    expect(screen.getByText("۱۲")).toBeTruthy();
    expect(screen.getByText(/بیش از دو برابر/)).toBeTruthy();
    fireEvent.click(screen.getByText("RSI زیر ۳۰"));
    expect(onAsk).toHaveBeenCalledWith("سهم‌های با RSI زیر ۳۰");
    expect(screen.queryByText(/شاخص کل:/)).toBeNull();
  });

  it("shows the total index line when the server sends it; a tap opens the index card", () => {
    const withIndex = {
      ...radar,
      totalIndex: {
        nameFa: "شاخص کل",
        tradingDate: "2026-12-14",
        summary: "Positive",
        movingAverages: "StrongPositive",
        oscillators: null,
        questionFa: "تحلیل تکنیکال شاخص کل",
      },
    };
    const onAsk = vi.fn();
    render(<TechnicalRadarCard data={parseTechnicalRadarCard(withIndex)!} onAsk={onAsk} />);
    expect(screen.getByText(/خلاصه مثبت، میانگین‌ها\s+مثبت قوی، نوسان‌نماها نامشخص/)).toBeTruthy();
    fireEvent.click(screen.getByText("شاخص کل:"));
    expect(onAsk).toHaveBeenCalledWith("تحلیل تکنیکال شاخص کل");
  });
});
