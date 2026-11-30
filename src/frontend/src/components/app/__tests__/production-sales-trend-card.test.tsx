import { fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { MessageList, ReadOnlyAssistantAnswer } from "@/components/app/message-list";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { ProductionSalesTrendCard } from "@/components/app/production-sales-trend-card";
import { mapAssistantBlock } from "@/lib/chat/assistant-block-mapper";
import type { AssistantContentResponse, ChatMessage } from "@/lib/chat.functions";
import {
  parseProductionSalesTrend,
  type ProductionSalesTrend,
  type ProductionSalesView,
} from "@/lib/chat/production-sales-trend";
import { symbolAnalysisPrompts } from "@/lib/chat/symbol-prompts";
import { bakablProductionSales } from "@/lib/chat/__tests__/production-sales-trend-fixture";

const data = parseProductionSalesTrend(bakablProductionSales)!;

function Card({ value = data }: { value?: ProductionSalesTrend }) {
  const [view, setView] = useState<ProductionSalesView>("year-comparison");
  return <ProductionSalesTrendCard data={value} view={view} onViewChange={setView} />;
}

const bars = (container: HTMLElement, panel: string) =>
  container.querySelectorAll(`[data-panel='${panel}'] [data-bar]`).length;

describe("ProductionSalesTrendCard", () => {
  it("shows two panels with the previous and the current year, four tiles, the ratio and the notes", () => {
    const { container } = render(<Card />);

    expect(screen.getByRole("heading", { level: 3 }).textContent).toBe(
      "روند تولید و فروش سیم و کابل ابهر (بکابل)",
    );
    expect(screen.getByText("واحد: تن")).toBeTruthy();
    expect(container.querySelectorAll("[data-tile]")).toHaveLength(4);
    // 12 months of 1404 and 7 of 1405; the 5 months that are not reported have no bar.
    expect(bars(container, "production")).toBe(19);
    expect(bars(container, "sales")).toBe(19);
    expect(container.textContent).toContain("نسبت فروش به تولید، فروردین تا مهر ۱۴۰۵: ۹۹٫۶٪");
    for (const note of data.notes) expect(screen.getByText(note)).toBeTruthy();
    expect(screen.queryByRole("note")).toBeNull();
  });

  it("draws both panels with one scale", () => {
    const { container } = render(<Card />);
    const ticks = (panel: string) =>
      [...container.querySelectorAll(`[data-panel='${panel}'] .font-fanum.text-end`)].map(
        (item) => item.textContent,
      );
    expect(ticks("production")).toEqual(["۰", "۸۰۰", "۱٬۶۰۰"]);
    expect(ticks("sales")).toEqual(ticks("production"));
  });

  it("switches to production next to sales, every month of the window", () => {
    const { container } = render(<Card />);
    fireEvent.click(screen.getByRole("button", { name: "تولید در برابر فروش" }));

    expect(
      screen.getByRole("button", { name: "تولید در برابر فروش" }).getAttribute("aria-pressed"),
    ).toBe("true");
    expect(bars(container, "both")).toBe(38);
    expect(screen.getByText("فروردین ۱۴۰۴ تا مهر ۱۴۰۵")).toBeTruthy();
  });

  it("shows the last 12 months of the second view on the phone", () => {
    const { container } = render(
      <AnswerDensityContext.Provider value="compact">
        <Card />
      </AnswerDensityContext.Provider>,
    );
    fireEvent.click(screen.getByRole("button", { name: "تولید در برابر فروش" }));

    expect(bars(container, "both")).toBe(24);
    expect(screen.getByText("۱۲ ماه اخیر")).toBeTruthy();
    expect(screen.getByTestId("production-sales-detail").textContent).toContain("مهر ۱۴۰۵");
  });

  it("reads both panels of a month with the keyboard", () => {
    render(<Card />);
    const chart = screen.getByRole("slider");
    expect(chart.getAttribute("aria-valuetext")).toBe(
      "مهر: تولید ۱۴۰۵ ۱٬۱۰۶، تولید ۱۴۰۴ ۱٬۵۵۴، فروش ۱۴۰۵ ۹۳۷، فروش ۱۴۰۴ ۱٬۵۸۶ (تن)",
    );

    fireEvent.keyDown(chart, { key: "Home" });
    expect(chart.getAttribute("aria-valuetext")).toContain("فروردین: تولید ۱۴۰۵");
    expect(screen.getByTestId("production-sales-tooltip").textContent).toContain("فروش ۱۴۰۴۳۷۸");
    fireEvent.keyDown(chart, { key: "ArrowRight" });
    expect(chart.getAttribute("aria-valuenow")).toBe("2");
    fireEvent.keyDown(chart, { key: "Escape" });
    expect(screen.queryByTestId("production-sales-tooltip")).toBeNull();
  });

  it("selects a month by touch on the phone", () => {
    const { container } = render(
      <AnswerDensityContext.Provider value="compact">
        <Card />
      </AnswerDensityContext.Provider>,
    );
    const column = container.querySelector("[data-panel='sales'] [data-month-index='0']")!;
    fireEvent.pointerUp(column, { pointerType: "touch" });
    expect(screen.getByTestId("production-sales-detail").textContent).toContain("فروردین");
  });

  it("lists every number in a table, a missing one as a dash", () => {
    const months = [{ ...data.months[0], production: null }, ...data.months.slice(1)];
    render(<Card value={{ ...data, months }} />);
    const rows = within(screen.getByRole("table")).getAllByRole("row");
    expect(rows).toHaveLength(20);
    expect(rows[1].textContent).toBe("فروردین ۱۴۰۴—۳۷۸");
  });

  it("puts a material left-out share above the chart", () => {
    const { container } = render(<Card value={{ ...data, notice: "سهم ۳۰٪ در جمع نیست" }} />);
    const notice = screen.getByRole("note");
    const chart = container.querySelector("[data-panel]")!;
    expect(notice.compareDocumentPosition(chart) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it("says that a change is not available instead of showing a number", () => {
    const value = {
      ...data,
      latestProduction: { value: null, sameMonthPreviousYearChangePercent: null },
    };
    const { container } = render(<Card value={value} />);
    const tile = container.querySelector("[data-tile='latest-production']")!;
    expect(tile.textContent).toContain("—");
    expect(tile.textContent).toContain("در دسترس نیست");
  });

  it("marks the on-screen controls as hidden in the shared picture", () => {
    const { container } = render(
      <AnswerPictureContext.Provider value={true}>
        <AnswerDensityContext.Provider value="compact">
          <ProductionSalesTrendCard data={data} view="production-vs-sales" />
        </AnswerDensityContext.Provider>
      </AnswerPictureContext.Provider>,
    );
    expect(screen.queryByRole("button")).toBeNull();
    expect(bars(container, "both")).toBe(38);
    expect(container.querySelector("details")!.hasAttribute("data-share-hide")).toBe(true);
  });
});

describe("assistant answer", () => {
  const content = {
    intent: "ProductionSalesTrend",
    textAnswer: "تولید و فروش ماهانهٔ بکابل (تن)",
    productionSalesTrendResult: bakablProductionSales,
  } as unknown as AssistantContentResponse;

  it("shows the card instead of the text", () => {
    render(<ReadOnlyAssistantAnswer block={mapAssistantBlock(content, "")} />);
    expect(screen.getByTestId("production-sales-trend-card")).toBeTruthy();
    expect(screen.queryByText("تولید و فروش ماهانهٔ بکابل (تن)")).toBeNull();
  });

  it("shows the text of a payload it does not know", () => {
    const block = mapAssistantBlock(
      { ...content, productionSalesTrendResult: { schemaVersion: 2 } } as AssistantContentResponse,
      "",
    );
    render(<ReadOnlyAssistantAnswer block={block} />);
    expect(screen.queryByTestId("production-sales-trend-card")).toBeNull();
    expect(screen.getByText("تولید و فروش ماهانهٔ بکابل (تن)")).toBeTruthy();
  });

  it("sends the related question from its button", () => {
    const onSuggested = vi.fn();
    const block = mapAssistantBlock(
      {
        ...content,
        suggestedActions: [
          { id: "a1", label: "روند فروش ماهانه بکابل", message: "روند فروش ماهانه بکابل" },
        ],
      } as unknown as AssistantContentResponse,
      "",
    );
    const message = {
      id: "m1",
      role: "assistant",
      content: block,
      created_at: "2026-11-30T00:00:00Z",
    } as unknown as ChatMessage;
    render(
      <MessageList
        messages={[message]}
        loading={false}
        streaming={false}
        onSuggested={onSuggested}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "روند فروش ماهانه بکابل" }));
    expect(onSuggested).toHaveBeenCalledWith("روند فروش ماهانه بکابل", "a1");
  });
});

describe("symbol menu", () => {
  it("offers the production chart only while the answer is available", () => {
    const texts = (productionSales?: boolean) =>
      symbolAnalysisPrompts("بکابل", { productionSales }).map((prompt) => prompt.text);
    expect(texts(true)).toContain("روند تولید و فروش بکابل");
    expect(texts(false)).not.toContain("روند تولید و فروش بکابل");
    expect(texts()).toEqual(texts(false));
  });
});
