import { describe, expect, it } from "vitest";
import { formatDuration, formatStageTimings } from "../ai-conversation-log-format";

describe("answer stage timings (change «first-answer-speed»)", () => {
  it("puts the total first and names each stage in Persian", () => {
    expect(
      formatStageTimings([
        { stage: "gate", milliseconds: 310 },
        { stage: "valuation_read", milliseconds: 900 },
        { stage: "snapshots_read", milliseconds: 2_600 },
        { stage: "new_stage", milliseconds: 12 },
        { stage: "total", milliseconds: 4_210 },
      ]),
    ).toBe(
      "کل ۴٫۲ ث · مسیریابی ۳۱۰ م‌ث · P/E و P/S ۹۰۰ م‌ث · دادهٔ تکنیکال ۲٫۶ ث · new_stage ۱۲ م‌ث",
    );
  });

  it("shows nothing for an answer stored before timings existed", () => {
    expect(formatStageTimings(null)).toBeNull();
    expect(formatStageTimings([])).toBeNull();
    expect(formatDuration(999)).toBe("۹۹۹ م‌ث");
    expect(formatDuration(12_000)).toBe("۱۲ ث");
  });
});
