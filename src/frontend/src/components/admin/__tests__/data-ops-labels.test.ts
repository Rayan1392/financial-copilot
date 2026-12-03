import { describe, expect, it } from "vitest";
import {
  archiveActionLabel,
  cyclicalWavesScopeLabel,
  faDigits,
  faNumber,
  opsDateTime,
  opsDuration,
  opsElapsed,
  runStatusLabel,
  shamsiMonthLabel,
  triggerLabel,
} from "../data-ops-labels";

// Change 055 data-operations-redesign: OQ-318 (Tehran time, UTC in the tooltip) and OQ-319 (Persian names for codes).

describe("data-ops-labels", () => {
  it("names known run statuses in Persian with a tone, and keeps unknown codes as they are", () => {
    expect(runStatusLabel("Succeeded")).toEqual({
      code: "Succeeded",
      label: "موفق",
      tone: "success",
    });
    expect(runStatusLabel("CompletedWithErrors")).toMatchObject({
      label: "پایان با خطا",
      tone: "warning",
    });
    expect(runStatusLabel("Running").tone).toBe("running");
    expect(runStatusLabel("SomethingNew")).toEqual({
      code: "SomethingNew",
      label: "SomethingNew",
      tone: "neutral",
    });
    expect(runStatusLabel(null).label).toBe("—");
  });

  it("names triggers, scopes and archive actions", () => {
    expect(triggerLabel("CodalAnnouncement")).toBe("اطلاعیهٔ کدال");
    expect(triggerLabel("Unknown")).toBe("Unknown");
    expect(triggerLabel(null)).toBe("—");
    expect(cyclicalWavesScopeLabel("EquilibriumDetails")).toBe("بازه‌های قیمت تعادلی");
    expect(cyclicalWavesScopeLabel("Analysis", "incremental")).toBe("تحلیل جامع (افزایشی)");
    expect(archiveActionLabel("ReImport")).toBe("ورود دوباره");
  });

  it("writes Persian numbers and Shamsi months", () => {
    expect(faNumber(12345)).toBe("۱۲٬۳۴۵");
    expect(faNumber(null)).toBe("—");
    expect(faDigits(1403)).toBe("۱۴۰۳");
    expect(shamsiMonthLabel(1403, 7)).toBe("۱۴۰۳/۰۷");
  });

  it("shows Tehran time and keeps UTC for the tooltip", () => {
    const value = opsDateTime("2026-10-31T05:30:00Z");
    expect(value.text).toMatch(/۱۴۰۵\/۰۸\/۰۹.*۰۹:۰۰/);
    expect(value.title).toBe("UTC: 2026-10-31T05:30:00.000Z");
    expect(opsDateTime(null)).toEqual({ text: "—" });
    expect(opsDateTime("not a date")).toEqual({ text: "not a date" });
  });

  it("writes durations in Persian", () => {
    expect(opsDuration(850)).toBe("۸۵۰ میلی‌ثانیه");
    expect(opsDuration(130_000)).toBe("۲ دقیقه و ۱۰ ثانیه");
    expect(opsDuration(3_900_000)).toBe("۱ ساعت و ۵ دقیقه");
    expect(opsElapsed("2026-10-30T10:00:05Z", "2026-10-30T10:02:00Z")).toBe("۱ دقیقه و ۵۵ ثانیه");
    expect(opsElapsed("2026-10-30T10:00:05Z", null)).toBe("—");
  });
});
