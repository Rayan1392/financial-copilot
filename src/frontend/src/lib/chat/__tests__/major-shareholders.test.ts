import { describe, expect, it } from "vitest";
import {
  baseLine,
  changeSetOf,
  changeWord,
  dayLabel,
  fullShareCount,
  jalaliDayText,
  parseMajorShareholdersCard,
  percentagePoints,
  shareCount,
  shareParts,
  sharePercent,
  tomanValue,
  windowTitle,
} from "@/lib/chat/major-shareholders";
import {
  bought,
  changeSet,
  entered,
  left,
  monthSet,
  shareholdersCard,
  sold,
} from "@/components/app/__tests__/major-shareholders-fixtures";

// Feature 182: the payload of the major shareholders card and its wording.

describe("parseMajorShareholdersCard", () => {
  it("accepts the card the server sends", () => {
    const card = shareholdersCard();
    expect(parseMajorShareholdersCard(JSON.parse(JSON.stringify(card)))).toEqual(card);
  });

  it("gives null for another version, a card without holders or a broken change set", () => {
    const card = shareholdersCard();
    expect(parseMajorShareholdersCard(null)).toBeNull();
    expect(parseMajorShareholdersCard({ ...card, schemaVersion: 2 })).toBeNull();
    expect(parseMajorShareholdersCard({ ...card, holders: [] })).toBeNull();
    expect(parseMajorShareholdersCard({ ...card, view: "overview" })).toBeNull();
    expect(parseMajorShareholdersCard({ ...card, window: "d5" })).toBeNull();
    expect(
      parseMajorShareholdersCard({
        ...card,
        changeSets: [{ ...changeSet(), items: [{ kind: "bought" }] }],
      }),
    ).toBeNull();
    expect(
      parseMajorShareholdersCard({ ...card, asOf: { date: "2026-12-02", jalali: "1405/09/11" } }),
    ).toBeNull();
  });

  it("accepts a share with one stored list (no change set)", () => {
    expect(parseMajorShareholdersCard(shareholdersCard({ changeSets: [] }))?.changeSets).toEqual(
      [],
    );
  });
});

describe("wording", () => {
  it("writes share counts in millions and billions, without the sign", () => {
    expect(shareParts(13_760_000_000)).toEqual({ figure: "۱۳٫۷۶", unit: "میلیارد سهم" });
    expect(shareCount(-48_000_000)).toBe("۴۸ میلیون سهم");
    expect(shareCount(12_500_000)).toBe("۱۲٫۵ میلیون سهم");
    expect(shareCount(850_000)).toBe("۸۵۰٬۰۰۰ سهم");
    expect(shareCount(null)).toBe("—");
    expect(fullShareCount(13_760_000_000)).toBe("۱۳٬۷۶۰٬۰۰۰٬۰۰۰ سهم");
  });

  it("writes percents, percentage points and Toman values", () => {
    expect(sharePercent(17.2)).toBe("۱۷٫۲٪");
    expect(sharePercent(8.314)).toBe("۸٫۳۱٪");
    expect(sharePercent(null)).toBe("—");
    expect(percentagePoints(-0.5)).toBe("۰٫۵ واحد درصد");
    expect(tomanValue(6_200_000_000)).toBe("۶٫۲ میلیارد تومان");
    expect(tomanValue(850_000_000)).toBe("۸۵۰ میلیون تومان");
    expect(tomanValue(12_000)).toBe("۱۲٬۰۰۰ تومان");
    expect(tomanValue(null)).toBeNull();
  });

  it("names a day by what it is: the session a list follows, or the day it was read", () => {
    expect(jalaliDayText("1405/09/11")).toBe("۱۱ آذر ۱۴۰۵");
    expect(jalaliDayText("نامعلوم")).toBe("نامعلوم");
    expect(dayLabel({ date: "2026-12-02", jalali: "1405/09/11", afterSession: true })).toBe(
      "پس از معاملات ۱۱ آذر ۱۴۰۵",
    );
    expect(dayLabel({ date: "2026-12-02", jalali: "1405/09/11", afterSession: false })).toBe(
      "دریافت‌شده در ۱۱ آذر ۱۴۰۵",
    );
  });

  it("says «خرید» and «فروش» only for a known change of share count", () => {
    expect(changeWord(bought)).toBe("خرید");
    expect(changeWord(sold)).toBe("فروش");
    expect(changeWord(entered)).toBe("ورود به فهرست");
    expect(changeWord(left)).toBe("خروج از فهرست");
    // A capital change: the percent of ownership moved, the share counts are not comparable.
    expect(changeWord({ ...bought, sharesDelta: null })).toBe("افزایش سهم");
    expect(changeWord({ ...sold, sharesDelta: null })).toBe("کاهش سهم");
  });

  it("titles a period and says what the newest list is compared with", () => {
    expect(windowTitle("latest")).toBe("آخرین تغییر");
    expect(windowTitle("d30")).toBe("۳۰ روز اخیر");
    expect(baseLine(changeSet())).toBe("نسبت به فهرست ۱۰ آذر ۱۴۰۵");
    expect(baseLine(changeSet({ partial: true }))).toBe(
      "نسبت به فهرست ۱۰ آذر ۱۴۰۵، که پایش این نماد از آن شروع شد",
    );
  });

  it("falls back to the first change set for a period the card does not have", () => {
    const card = shareholdersCard();
    expect(changeSetOf(card, "d30")).toBe(monthSet);
    expect(changeSetOf(card, "d90")?.window).toBe("latest");
    expect(changeSetOf(shareholdersCard({ changeSets: [] }), "latest")).toBeNull();
  });
});
