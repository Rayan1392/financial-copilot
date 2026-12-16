import { describe, expect, it } from "vitest";
import {
  formatIndexPoints,
  formatTradeValue,
  limitLine,
  sessionBadge,
  tradeValueTile,
} from "@/lib/market/market-summary-view";
import type { MarketSummarySession } from "@/lib/market-view.functions";

// Monday 1405/09/24, 10:45 Tehran.
const now = new Date("2026-12-14T07:15:00Z");

function session(overrides: Partial<MarketSummarySession>): MarketSummarySession {
  return {
    state: "Open",
    lastDataAtUtc: "2026-12-14T07:12:00Z",
    lastTradingDate: "2026-12-14",
    isLagging: false,
    ...overrides,
  };
}

describe("sessionBadge (Feature 213 FR-12)", () => {
  it("shows the Tehran time of the newest data while open", () => {
    expect(sessionBadge(session({}), now)).toEqual({ text: "باز، ۱۰:۴۲", tone: "open" });
  });

  it("marks lagging data in gold", () => {
    expect(
      sessionBadge(session({ isLagging: true, lastDataAtUtc: "2026-12-14T06:00:00Z" }), now),
    ).toEqual({
      text: "باز، داده ۰۹:۳۰",
      tone: "lagging",
    });
  });

  it("names the day when an open market still shows yesterday's data", () => {
    const badge = sessionBadge(
      session({ isLagging: true, lastDataAtUtc: "2026-12-13T09:05:00Z" }),
      now,
    );
    expect(badge?.text).toBe("باز، داده یکشنبه");
  });

  it("words pre-open and after-close", () => {
    expect(sessionBadge(session({ state: "PreOpen" }), now)?.text).toBe("پیش‌گشایش");
    expect(sessionBadge(session({ state: "AfterClose" }), now)?.text).toBe("بعد از معاملات");
  });

  it("names the last session when closed or on a holiday", () => {
    expect(sessionBadge(session({ state: "Closed" }), now)?.text).toBe("بسته، آخرین معامله امروز");
    expect(
      sessionBadge(session({ state: "Holiday", lastTradingDate: "2026-12-09" }), now)?.text,
    ).toBe("بسته، آخرین معامله چهارشنبه");
  });

  it("is absent without a session", () => {
    expect(sessionBadge(undefined, now)).toBeNull();
  });
});

describe("tradeValueTile (Feature 213 FR-14)", () => {
  const activity = {
    tradingDate: "2026-12-13",
    tradeValue: 90_000_000_000_000,
    tradeValueAverage: 100_000_000_000_000,
    advancing: 1,
    declining: 1,
    unchanged: 0,
  };

  it("compares a finished session with the 20-session average and names its day", () => {
    expect(tradeValueTile(activity, session({ state: "Open" }), now)).toEqual({
      value: "۹٬۰۰۰ میلیارد تومان",
      amount: "۹٬۰۰۰",
      unit: "میلیارد تومان",
      comparison: "▼ ۱۰٪ از میانگین ۲۰ روز",
      direction: -1,
      day: "یکشنبه",
    });
  });

  it("does not compare a running session with full-day averages", () => {
    const tile = tradeValueTile({ ...activity, tradingDate: "2026-12-14" }, session({}), now);
    expect(tile?.comparison).toBe("تا این لحظه");
    expect(tile?.day).toBeNull();
  });

  it("is absent without value traded", () => {
    expect(tradeValueTile(null, session({}), now)).toBeNull();
    expect(tradeValueTile({ ...activity, tradeValue: 0 }, session({}), now)).toBeNull();
  });
});

describe("small formatters", () => {
  it("formats rials as billion tomans", () => {
    expect(formatTradeValue(123_456_000_000_000)).toBe("۱۲٬۳۴۶ میلیارد تومان");
  });

  it("formats index points without sign", () => {
    expect(formatIndexPoints(186_560.4)).toBe("۱۸۶٬۵۶۰");
    expect(formatIndexPoints(-42)).toBe("۴۲");
    expect(formatIndexPoints(null)).toBeNull();
  });

  it("shows the limit line only when more companies share the limit than the list shows", () => {
    expect(limitLine(3, "gainers")).toBeNull();
    expect(limitLine(4, "losers")).toBe("۴ نماد در کف دامنه");
  });
});
