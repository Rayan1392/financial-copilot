import { describe, expect, it } from "vitest";
import { csvField, reprocessCsv, reprocessValue } from "../stored-reprocess";

describe("stored reprocess CSV", () => {
  it("writes a BOM, the header, one row per change and one per review item", () => {
    const csv = reprocessCsv({
      mode: "dry-run",
      reports: 1,
      reportsChanged: 1,
      rowsChanged: 1,
      changes: [
        {
          reportId: "r1",
          fundName: "پرتو ابتکار هدف",
          month: "1405/08/30",
          sheet: "سهام",
          row: 14,
          name: "گلتاش (تقدم)",
          field: "instrument",
          before: "a",
          after: "b",
        },
      ],
      needsReview: [
        {
          reportId: "r1",
          fundName: "پرتو ابتکار هدف",
          month: "1405/08/30",
          sheet: "سهام",
          row: 20,
          name: "x, y",
          reason: "mapping-conflict",
        },
      ],
    });

    const lines = csv.split("\r\n");
    expect(csv.startsWith("﻿")).toBe(true);
    expect(lines[0]).toBe("﻿صندوق,ماه,شیت,ردیف,نام,فیلد,قبل,بعد,نیاز به بررسی");
    expect(lines[1]).toBe("پرتو ابتکار هدف,1405/08/30,سهام,14,گلتاش (تقدم),نماد,a,b,");
    expect(lines[2]).toBe(
      'پرتو ابتکار هدف,1405/08/30,سهام,20,"x, y",,,,نگاشت ذخیره‌شده با قاعدهٔ نماد تعارض دارد',
    );
  });

  it("neutralises spreadsheet formulas and quotes", () => {
    expect(csvField("=SUM(A1)")).toBe("'=SUM(A1)");
    expect(csvField('a"b')).toBe('"a""b"');
    expect(csvField(null)).toBe("");
  });

  it("shows kinds in Persian and empty values as a dash", () => {
    expect(reprocessValue("kind", "PreemptiveRight")).toBe("حق تقدم");
    expect(reprocessValue("capitalIncrease", null)).toBe("—");
    expect(reprocessValue("reconciliation", "12")).toBe("۱۲");
  });
});
