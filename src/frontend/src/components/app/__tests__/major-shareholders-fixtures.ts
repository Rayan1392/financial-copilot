import type {
  MajorShareholdersCard,
  MajorShareholdersChange,
  MajorShareholdersChangeSet,
} from "@/lib/chat/major-shareholders";

// Feature 182 test data: four holders of فولاد; one bought, one sold, one entered the list and one left it.

const day = (date: string, jalali: string, afterSession = true) => ({ date, jalali, afterSession });

export const bought: MajorShareholdersChange = {
  key: "k2",
  name: "صندوق بازنشستگی",
  kind: "increased",
  previousShares: 6_635_500_000,
  currentShares: 6_648_000_000,
  previousPercent: 8.29,
  currentPercent: 8.31,
  sharesDelta: 12_500_000,
  percentDelta: 0.02,
  valueToman: 6_200_000_000,
};

export const sold: MajorShareholdersChange = {
  key: "k3",
  name: "سرمایه‌گذاری صدرتأمین",
  kind: "decreased",
  previousShares: 5_568_000_000,
  currentShares: 5_520_000_000,
  previousPercent: 6.96,
  currentPercent: 6.9,
  sharesDelta: -48_000_000,
  percentDelta: -0.06,
  valueToman: 23_800_000_000,
};

export const entered: MajorShareholdersChange = {
  key: "k4",
  name: "صندوق سرمایه‌گذاری تازه",
  kind: "entered",
  previousShares: null,
  currentShares: 864_000_000,
  previousPercent: null,
  currentPercent: 1.08,
  sharesDelta: null,
  percentDelta: null,
  valueToman: null,
};

export const left: MajorShareholdersChange = {
  key: "k5",
  name: "سرمایه‌گذاری قدیمی",
  kind: "left",
  previousShares: 824_000_000,
  currentShares: null,
  previousPercent: 1.03,
  currentPercent: null,
  sharesDelta: null,
  percentDelta: null,
  valueToman: null,
};

export function changeSet(
  overrides: Partial<MajorShareholdersChangeSet> = {},
): MajorShareholdersChangeSet {
  return {
    window: "latest",
    base: day("2026-12-01", "1405/09/10"),
    current: day("2026-12-02", "1405/09/11"),
    partial: false,
    capitalChanged: false,
    priceDate: "2026-12-02",
    items: [entered, bought, left, sold],
    bought: { holders: 1, shares: 12_500_000, valueToman: 6_200_000_000 },
    sold: { holders: 1, shares: 48_000_000, valueToman: 23_800_000_000 },
    entered: 1,
    left: 1,
    ...overrides,
  };
}

/** The last 30 days: one purchase and nothing else, without a price on file. */
export const monthSet = changeSet({
  window: "d30",
  base: day("2026-11-02", "1405/08/11", false),
  priceDate: null,
  items: [
    {
      ...bought,
      previousShares: 6_618_000_000,
      previousPercent: 8.27,
      sharesDelta: 30_000_000,
      percentDelta: 0.04,
      valueToman: null,
    },
  ],
  bought: { holders: 1, shares: 30_000_000, valueToman: null },
  sold: { holders: 0, shares: 0, valueToman: null },
  entered: 0,
  left: 0,
});

export function shareholdersCard(
  overrides: Partial<MajorShareholdersCard> = {},
): MajorShareholdersCard {
  return {
    schemaVersion: 1,
    symbol: "فولاد",
    companyName: "فولاد مبارکه اصفهان",
    view: "list",
    window: "latest",
    asOf: day("2026-12-02", "1405/09/11"),
    trackedSince: day("2026-10-19", "1405/07/27"),
    totals: { holderCount: 4, totalPercent: 33.49, othersPercent: 66.51 },
    holders: [
      {
        rank: 1,
        key: "k1",
        name: "سرمایه‌گذاری توسعهٔ معادن",
        shares: 13_760_000_000,
        percent: 17.2,
      },
      { rank: 2, key: "k2", name: "صندوق بازنشستگی", shares: 6_648_000_000, percent: 8.31 },
      { rank: 3, key: "k3", name: "سرمایه‌گذاری صدرتأمین", shares: 5_520_000_000, percent: 6.9 },
      { rank: 4, key: "k4", name: "صندوق سرمایه‌گذاری تازه", shares: 864_000_000, percent: 1.08 },
    ],
    changeSets: [changeSet(), monthSet],
    lastChange: null,
    ...overrides,
  };
}

/** The latest session of the card's day brought no change. */
export const unchangedLatestSet = changeSet({
  base: day("2026-12-03", "1405/09/12"),
  current: day("2026-12-03", "1405/09/12"),
  priceDate: null,
  items: [],
  bought: { holders: 0, shares: 0, valueToman: null },
  sold: { holders: 0, shares: 0, valueToman: null },
  entered: 0,
  left: 0,
});

/**
 * Change 181 «latest-session-date» (BUG-102), version 2: «اخابر»-like, the list of 11 آذر was read unchanged after the
 * session of 12 آذر; the 30-day period still has its purchase.
 */
export function unchangedCard(
  overrides: Partial<MajorShareholdersCard> = {},
): MajorShareholdersCard {
  return shareholdersCard({
    schemaVersion: 2,
    asOf: day("2026-12-03", "1405/09/12"),
    lastChange: day("2026-12-02", "1405/09/11"),
    changeSets: [unchangedLatestSet, { ...monthSet, current: day("2026-12-03", "1405/09/12") }],
    ...overrides,
  });
}

/** Nine changes: more than a post (6 rows) or a story (8 rows) holds. */
export function manyChanges(): MajorShareholdersChangeSet {
  const items = Array.from({ length: 9 }, (_, index) => ({
    ...bought,
    key: `m${index}`,
    name: `سهامدار شمارهٔ ${(index + 1).toLocaleString("fa-IR")}`,
    sharesDelta: (9 - index) * 1_000_000,
  }));
  return changeSet({ items, bought: { holders: 9, shares: 45_000_000, valueToman: null } });
}
