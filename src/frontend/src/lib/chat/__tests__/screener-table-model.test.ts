import { describe, expect, it } from "vitest";
import type { ScannerTable } from "@/lib/chat.functions";
import {
  billionToman,
  buildScreenerTableModel,
  expressionLabel,
  jalaliPeriod,
  signedPercent,
} from "@/lib/chat/screener-table-model";

const facts = {
  matchingSymbolCount: 47,
  totalSymbolsEvaluated: 902,
  fromCache: false,
  page: 1,
  pageSize: 20,
  totalPages: 3,
};

function salesGrowthTable(): ScannerTable {
  const row = (symbolCode: string, companyName: string, current: number, previous: number) => ({
    symbolCode,
    companyName,
    score: 1,
    cells: {
      SYMBOL: { formattedValue: symbolCode, freshnessStatus: "Persisted" },
      COMPANY: { formattedValue: companyName, freshnessStatus: "Persisted" },
      MONTHLY_SALES: {
        value: current,
        formattedValue: current.toLocaleString("en-US"),
        freshnessStatus: "Persisted",
      },
      MONTHLY_SALES_BASELINE_PREVIOUS_MONTH: { value: previous, freshnessStatus: "Persisted" },
      MONTHLY_SALES_GROWTH_PERCENT: {
        value: (current / previous - 1) * 100,
        freshnessStatus: "Persisted",
      },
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
  });
  return {
    columns: [
      { identifier: "SYMBOL", displayName: "SYMBOL" },
      { identifier: "COMPANY", displayName: "COMPANY" },
      { identifier: "MONTHLY_SALES", displayName: "MONTHLY_SALES" },
      {
        identifier: "MONTHLY_SALES_BASELINE_PREVIOUS_MONTH",
        displayName: "MONTHLY_SALES_BASELINE_PREVIOUS_MONTH",
      },
      { identifier: "MONTHLY_SALES_GROWTH_PERCENT", displayName: "MONTHLY_SALES_GROWTH_PERCENT" },
    ],
    rows: [
      row("کی بی سی", "کی‌بی‌سی", 8_818_637, 890_995),
      row("فاراک", "ماشین‌سازی اراک", 14_845_199, 1_765_270),
    ],
    executionFacts: facts,
    missingDataWarnings: [],
    salesGrowthMetadata: {
      targetCommonPeriod: "2026-10-23",
      coverageNumerator: 534,
      coverageDenominator: 902,
      coveragePercent: 59.2,
      selectionStatus: "Available",
      targetPeriodPolicyVersion: "v1",
      calculationPolicyVersion: "v1",
      mixedPeriods: false,
    },
  };
}

describe("screener table model (Feature 210)", () => {
  it("names the Jalali month instead of the Gregorian period", () => {
    expect(jalaliPeriod("2026-10-23")).toBe("آبان ۱۴۰۵");
    expect(jalaliPeriod("2026-09-23", false)).toBe("مهر");
  });

  it("reads a Jalali period as is (BUG-160 periods are «1405-08-01», never «مرداد ۷۸۴»)", () => {
    expect(jalaliPeriod("1405-08-01")).toBe("آبان ۱۴۰۵");
    expect(jalaliPeriod("1405-07-01", false)).toBe("مهر");

    const table = salesGrowthTable();
    table.salesGrowthMetadata!.targetCommonPeriod = "1405-08-01";
    table.rows = table.rows.map((row) => ({
      ...row,
      salesGrowthMetadata: {
        ...row.salesGrowthMetadata!,
        currentPeriod: "1405-08-01",
        baselinePeriod: "1405-07-01",
      },
    }));
    const model = buildScreenerTableModel(table);
    expect(model.title).toBe("بیشترین رشد فروش آبان ۱۴۰۵ نسبت به مهر");
    expect(model.columns.map((column) => column.label)).toEqual(["فروش آبان", "فروش مهر"]);
  });

  it("shows million-rial sales in billion tomans with Persian digits", () => {
    expect(billionToman(8_818_637)).toBe("۸۸۱٫۹");
    expect(billionToman(14_845_199)).toBe("۱٬۴۸۵");
  });

  it("signs percents and drops decimals of big growth", () => {
    expect(signedPercent(4.61)).toBe("+۴٫۶٪");
    expect(signedPercent(-1.8)).toBe("−۱٫۸٪");
    expect(signedPercent(889.75, false)).toBe("۸۹۰٪");
  });

  it("builds the sales-growth card: title, chips, month columns and a growth headline", () => {
    const model = buildScreenerTableModel(salesGrowthTable(), {
      filters: [{ label: "رشد فروش", value: "> 30" }],
    });

    expect(model.title).toBe("بیشترین رشد فروش آبان ۱۴۰۵ نسبت به مهر");
    expect(model.columns.map((column) => column.label)).toEqual(["فروش آبان", "فروش مهر"]);
    expect(model.headlineLabel).toBe("رشد");
    expect(model.unitNote).toBe("ارقام فروش به میلیارد تومان");
    expect(model.total).toBe(47);
    expect(model.chips.map((chip) => chip.label)).toEqual([
      "رشد فروش: > ۳۰",
      "مبنا: ماه قبل",
      "پوشش",
    ]);
    expect(model.chips[2].coverage).toEqual({ have: 534, of: 902 });

    const [first, second] = model.rows;
    expect(first.values.MONTHLY_SALES?.text).toBe("۸۸۱٫۹");
    expect(first.values.MONTHLY_SALES_BASELINE_PREVIOUS_MONTH).toMatchObject({
      text: "۸۹٫۱",
      muted: true,
    });
    expect(first.headline).toMatchObject({ text: "۸۹۰٪", tone: "up" });
    expect(first.headline?.bar).toBe(1);
    expect(second.headline?.bar).toBeLessThan(1);
  });

  it("does not repeat a company name equal to the symbol", () => {
    const model = buildScreenerTableModel(salesGrowthTable());
    expect(model.rows[0].company).toBeUndefined();
    expect(model.rows[1].company).toBe("ماشین‌سازی اراک");
  });

  it("warns on partial coverage and mixed periods", () => {
    const table = salesGrowthTable();
    table.salesGrowthMetadata = {
      ...table.salesGrowthMetadata!,
      selectionStatus: "Partial",
      mixedPeriods: true,
    };
    const labels = buildScreenerTableModel(table)
      .chips.filter((chip) => chip.tone === "warn")
      .map((chip) => chip.label);
    expect(labels).toEqual(["گزارش‌های این ماه هنوز کامل نیست", "دوره‌های ترکیبی"]);
  });

  it("keeps at most four data columns and moves the rest under the symbol", () => {
    const columns = ["PE_TTM", "PS_TTM", "LATEST_PRICE", "DAILY_CHANGE_PERCENT", "MARKET_CAP"];
    const table: ScannerTable = {
      columns: [
        { identifier: "SYMBOL", displayName: "نماد" },
        ...columns.map((id) => ({ identifier: id, displayName: id })),
      ],
      rows: [
        {
          symbolCode: "خودرو",
          score: 1,
          cells: {
            PE_TTM: { value: 4.236, freshnessStatus: "Persisted" },
            PS_TTM: { value: 0.5, freshnessStatus: "Persisted" },
            LATEST_PRICE: { value: 2045, formattedValue: "2,045", freshnessStatus: "Persisted" },
            DAILY_CHANGE_PERCENT: { value: -1.8, freshnessStatus: "Persisted" },
            MARKET_CAP: { value: 250_000_000_000, freshnessStatus: "Persisted" },
          },
        },
      ],
      executionFacts: { ...facts, matchingSymbolCount: 1 },
      missingDataWarnings: [],
    };

    const model = buildScreenerTableModel(table);
    expect(model.title).toBeUndefined();
    expect(model.columns.map((column) => column.label)).toEqual([
      "P/E",
      "P/S",
      "آخرین قیمت",
      "تغییر روزانه",
    ]);
    const row = model.rows[0];
    expect(row.values.PE_TTM?.text).toBe("۴٫۲۴");
    expect(row.values.LATEST_PRICE?.text).toBe("۲٬۰۴۵");
    expect(row.values.DAILY_CHANGE_PERCENT).toMatchObject({ text: "−۱٫۸٪", tone: "down" });
    expect(row.extra).toBe("ارزش بازار ۲۵۰ میلیارد");
  });
});

describe("expressionLabel", () => {
  it("reads expression values in Persian (owner 2026-12-16: raw header broke in RTL)", () => {
    expect(expressionLabel("volume")).toBe("حجم");
    expect(expressionLabel("avg(volume, 20)")).toBe("میانگین حجم ۲۰ روزه");
    expect(expressionLabel("2 * avg(volume, 20)")).toBe("۲ × میانگین حجم ۲۰ روزه");
    expect(expressionLabel("max(high,20)")).toBe("سقف ۲۰ روزه");
    expect(expressionLabel("close[1]")).toBe("قیمت پایانی ۱ روز قبل");
    expect(expressionLabel("1.5 * close[20]")).toBe("۱٫۵ × قیمت پایانی ۲۰ روز قبل");
  });

  it("isolates what it cannot read so RTL does not reorder it", () => {
    expect(expressionLabel("foo(bar) + 1")).toBe("\u2066foo(bar) + 1\u2069");
  });
});

describe("BUG-166 missing cells", () => {
  it("never prints «null» for a cell whose value and formatted value are null", () => {
    const nullCell = {
      value: null,
      formattedValue: null,
      freshnessStatus: "Missing",
    } as unknown as {
      freshnessStatus: string;
    };
    const table = {
      columns: [
        { identifier: "SYMBOL", displayName: "SYMBOL" },
        { identifier: "COMPANY", displayName: "COMPANY" },
        { identifier: "LATEST_PRICE", displayName: "آخرین قیمت" },
        { identifier: "PE_TTM", displayName: "P/E" },
        { identifier: "PS_TTM", displayName: "P/S" },
        { identifier: "EPS", displayName: "EPS" },
        { identifier: "MONTHLY_SALES", displayName: "فروش آخرین ماه" },
      ],
      rows: [
        {
          symbolCode: "شاراک",
          companyName: "پتروشیمی شازند",
          score: 1,
          cells: {
            LATEST_PRICE: { value: 58080, formattedValue: "58,080", freshnessStatus: "Persisted" },
            PE_TTM: nullCell,
            PS_TTM: nullCell,
            EPS: nullCell,
            MONTHLY_SALES: {
              value: 147250829,
              formattedValue: "147,250,829",
              freshnessStatus: "Persisted",
            },
          },
        },
      ],
      executionFacts: facts,
      missingDataWarnings: ["P/E، P/S و EPS برای شاراک در دسترس نیست."],
    } as unknown as ScannerTable;

    const model = buildScreenerTableModel(table);
    const row = model.rows[0];

    expect(JSON.stringify(row)).not.toContain("null");
    expect(row.extra ?? "").not.toContain("null");
    expect(row.values.PE_TTM).toBeUndefined();
    expect(model.notes).toEqual(["P/E، P/S و EPS برای شاراک در دسترس نیست."]);
  });
});
