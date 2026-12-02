import { render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { QuarterlyFinancialReportTableResult } from "@/lib/chat.functions";
import { AnswerDensityContext } from "../answer-density";
import {
  parseQuarterlyFinancialTable,
  QuarterlyFinancialTable,
  quarterlyFinancialTableModelFromTypedResult,
  type QuarterlyFinancialTableModel,
} from "../quarterly-financial-table";
import { downloadQuarterlyFinancialTableImage } from "../quarterly-financial-table-image";

vi.mock("../quarterly-financial-chart", () => ({ QuarterlyFinancialChart: () => null }));

// Feature 144 change «market-share-count-eps-basis»: the share basis line is visible wherever the table goes.
const NOTE =
  "مبنای EPS مقایسه‌ای: تعداد سهام بازار (TSETMC) ۶۰٬۰۰۰٬۰۰۰ هزار سهم، معادل سرمایهٔ ۶۰٬۰۰۰٬۰۰۰ میلیون ریال با ارزش اسمی ۱٬۰۰۰ ریال برای هر سهم. گزارش آخر: ۴۷٬۶۱۶٬۳۴۳ هزار سهم.";
const QUARTER_BASIS_LINE = "مبنای EPS مقایسه‌ای: 1405 Q1: سود قابل انتساب 100 میلیون ریال.";

function typedResult(
  templateId: string,
  shareBasisNoteFa?: string,
): QuarterlyFinancialReportTableResult {
  return {
    templateId,
    companySymbol: "فولاد",
    status: "Available",
    periodsNewestFirst: [
      { fiscalYear: 1405, quarter: 1, start: "2026-03-21", end: "2026-06-21", label: "1405 Q1" },
    ],
    rows: [
      {
        rowId: "source_160",
        order: 1,
        labelFa: "سود هر سهم",
        sourceItemId: 160,
        policy: 5,
        unit: "rial_per_share",
        cells: {
          "1405 Q1": { value: 79, state: 0, unit: "rial_per_share", renderZeroAsDash: false },
        },
      },
    ],
    comparisons: [],
    shareBasisNoteFa,
  };
}

const MARKDOWN = [
  "### جدول گزارش فصلی فولاد",
  "",
  "| شرح | سال مالی 1405، فصل 1 | درصد تغییر به فصل قبل |",
  "|---|---:|---:|",
  "| سود هر سهم پس از کسر مالیات | 79 | - |",
  NOTE,
  QUARTER_BASIS_LINE,
].join("\n");

describe("quarterly share basis note", () => {
  afterEach(() => vi.restoreAllMocks());

  it.each(["GeneralIncomeStatement", "BankingIncomeStatement"])(
    "carries the note of a typed %s result and shows it outside the collapsed notes",
    (templateId) => {
      const model = quarterlyFinancialTableModelFromTypedResult(typedResult(templateId, NOTE));

      expect(model.shareBasisNote).toBe(NOTE);
      render(<QuarterlyFinancialTable model={model} />);
      expect(screen.getByText(NOTE).closest("details")).toBeNull();
    },
  );

  it("adds nothing when the result has no note", () => {
    const model = quarterlyFinancialTableModelFromTypedResult(
      typedResult("GeneralIncomeStatement"),
    );

    expect(model.shareBasisNote).toBeUndefined();
    const { container } = render(<QuarterlyFinancialTable model={model} />);
    expect(container.textContent).not.toContain("تعداد سهام بازار");
  });

  it("takes the note out of the answer text apart from the per-quarter basis lines", () => {
    const parsed = parseQuarterlyFinancialTable(MARKDOWN)!;

    expect(parsed.after).toBe("");
    expect(parsed.model.shareBasisNote).toBe(NOTE);
    expect(parsed.model.provenanceNotes).toHaveLength(1);
    render(<QuarterlyFinancialTable model={parsed.model} />);
    expect(screen.getAllByText(NOTE)).toHaveLength(1);
    expect(screen.getByText(NOTE).closest("details")).toBeNull();
  });

  it("shows the note on the phone layout", () => {
    const model = quarterlyFinancialTableModelFromTypedResult(
      typedResult("GeneralIncomeStatement", NOTE),
    );

    render(
      <AnswerDensityContext.Provider value="compact">
        <QuarterlyFinancialTable model={model} />
      </AnswerDensityContext.Provider>,
    );

    expect(screen.getByText(NOTE).closest("details")).toBeNull();
  });

  it("draws the whole note on the picture and grows the picture only for it", async () => {
    const drawn: string[] = [];
    const context = {
      scale: vi.fn(),
      fillRect: vi.fn(),
      strokeRect: vi.fn(),
      beginPath: vi.fn(),
      moveTo: vi.fn(),
      lineTo: vi.fn(),
      stroke: vi.fn(),
      fillText: vi.fn((text: string) => drawn.push(text)),
      measureText: vi.fn((text: string) => ({ width: text.length * 12 })),
    } as unknown as CanvasRenderingContext2D;
    vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue(context);
    const toBlob = vi
      .spyOn(HTMLCanvasElement.prototype, "toBlob")
      .mockImplementation((done) => done(new Blob()));
    vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:share-basis");
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    const model: QuarterlyFinancialTableModel = {
      title: "گزارش فولاد",
      symbol: "فولاد",
      summary: "میلیون ریال",
      quarters: [{ label: "سال مالی ۱۴۰۵، فصل ۱", year: 1405, quarter: 1, sourceIndex: 1 }],
      rows: [{ label: "سود هر سهم", sourceItemId: 160, values: ["۷۹", "-"], grossMargin: false }],
    };

    await downloadQuarterlyFinancialTableImage(model);
    const textWithoutNote = [...drawn];
    drawn.length = 0;
    await downloadQuarterlyFinancialTableImage({ ...model, shareBasisNote: NOTE });

    const added = drawn.filter((text) => !textWithoutNote.includes(text));
    expect(added.length).toBeGreaterThan(1);
    expect(added.join(" ")).toBe(NOTE);
    const [without, withNote] = toBlob.mock.instances as unknown as HTMLCanvasElement[];
    expect(withNote.height).toBeGreaterThan(without.height);
  });
});
