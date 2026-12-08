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
  percentMove,
  periodLine,
  shareCount,
  shareParts,
  sharePercent,
  tomanValue,
  isUnchangedLatest,
  unchangedLatestSentence,
  unchangedSinceLabel,
  windowLabel,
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
  unchangedCard,
  unchangedLatestSet,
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
    expect(parseMajorShareholdersCard({ ...card, schemaVersion: 3 })).toBeNull();
    expect(
      parseMajorShareholdersCard({ ...card, schemaVersion: 2, lastChange: { date: "2026-12-02" } }),
    ).toBeNull();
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

  it("accepts version 2 with the day of the last change, and reads version 1 without one", () => {
    const card = unchangedCard();
    expect(parseMajorShareholdersCard(JSON.parse(JSON.stringify(card)))).toEqual(card);
    const { lastChange: _, ...stored } = shareholdersCard();
    expect(parseMajorShareholdersCard(stored)?.lastChange).toBeNull();
    // A version-1 card never carries one, whatever the payload says.
    expect(
      parseMajorShareholdersCard({ ...stored, lastChange: unchangedCard().lastChange })?.lastChange,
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
  });

  it("shows three decimals when two would hide a change of percent (BUG-126, شگل «شخص حقیقی»)", () => {
    expect(percentMove(2.261, 2.263)).toBe("۲٫۲۶۱٪ ← ۲٫۲۶۳٪");
    expect(percentMove(1.25, 1.342)).toBe("۱٫۲۵٪ ← ۱٫۳۴٪");
    expect(percentMove(69.328, 69.328)).toBe("۶۹٫۳۳٪ ← ۶۹٫۳۳٪");
    expect(percentMove(null, 1.102)).toBe("— ← ۱٫۱٪");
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
    // Version 1 keeps «آخرین تغییر»; version 2 names the latest trading session.
    expect(windowTitle(shareholdersCard(), "latest")).toBe("آخرین تغییر");
    expect(windowLabel(shareholdersCard(), "latest")).toBe("آخرین تغییر");
    expect(windowTitle(unchangedCard(), "latest")).toBe("آخرین روز معاملاتی");
    expect(windowLabel(unchangedCard(), "latest")).toBe("آخرین روز");
    expect(windowTitle(unchangedCard(), "d30")).toBe("۳۰ روز اخیر");
    expect(windowLabel(unchangedCard(), "d7")).toBe("۷ روز");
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

describe("a list the latest session left unchanged (BUG-102)", () => {
  it("names the session and the day of the last change", () => {
    const card = unchangedCard();
    expect(unchangedSinceLabel(card)).toBe("بدون تغییر از ۱۱ آذر ۱۴۰۵");
    expect(unchangedSinceLabel(shareholdersCard())).toBeNull();
    expect(isUnchangedLatest(card, unchangedLatestSet)).toBe(true);
    expect(isUnchangedLatest(card, card.changeSets[1])).toBe(false);
    expect(isUnchangedLatest(shareholdersCard(), unchangedLatestSet)).toBe(false);
    expect(unchangedLatestSentence(card)).toBe(
      "در آخرین روز معاملاتی (۱۲ آذر ۱۴۰۵) فهرست تغییری نکرد؛ آخرین تغییر در ۱۱ آذر ۱۴۰۵ بود.",
    );
  });
});

describe("periodLine (BUG-103)", () => {
  it("names the period and the base list of a change set", () => {
    const card = shareholdersCard();
    expect(periodLine(card, monthSet)).toBe("تغییرها در ۳۰ روز اخیر · نسبت به فهرست ۱۱ آبان ۱۴۰۵");
    expect(periodLine(card, changeSet({ window: "d7" }))).toBe(
      "تغییرها در ۷ روز اخیر · نسبت به فهرست ۱۰ آذر ۱۴۰۵",
    );
    expect(periodLine(card, changeSet())).toBe("آخرین تغییر · نسبت به فهرست ۱۰ آذر ۱۴۰۵");
    expect(periodLine(shareholdersCard({ schemaVersion: 2 }), changeSet())).toBe(
      "تغییرها در آخرین روز معاملاتی · نسبت به فهرست ۱۰ آذر ۱۴۰۵",
    );
  });

  it("names only the session when the latest session brought no change", () => {
    expect(periodLine(unchangedCard(), unchangedLatestSet)).toBe("تغییرها در آخرین روز معاملاتی");
  });
});
