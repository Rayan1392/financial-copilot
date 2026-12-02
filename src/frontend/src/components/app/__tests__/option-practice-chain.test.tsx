import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type {
  PracticeAccount,
  PracticeChain,
  PracticeChainContract,
  PracticePosition,
} from "@/lib/option-practice.functions";
import { CHAIN_TEXT, failureText } from "@/lib/option-practice/wording";
import {
  SEARCH_MAX_SUGGESTIONS,
  defaultUnderlying,
  inTheMoney,
  readColumns,
  sameSymbol,
  suggestUnderlyings,
} from "@/lib/option-practice/chain";
import { PracticeChainSection } from "../option-practice/practice-chain";

// Change 174 broker-style-terminal, groups 1, 3 and 6: the two-sided chain, its selectors, search, columns and cards.

const api = vi.hoisted(() => ({
  getPracticeUnderlyings: vi.fn(),
  getPracticeChain: vi.fn(),
  getPracticeQuote: vi.fn(),
  placePracticeOrder: vi.fn(),
}));

vi.mock("@/lib/option-practice.functions", () => api);
vi.mock("@tanstack/react-start", () => ({ useServerFn: (fn: unknown) => fn }));

const contract = (overrides: Partial<PracticeChainContract>): PracticeChainContract => ({
  symbol: "ضمخا9001",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  lastPrice: 120,
  lastChangePercent: 4.35,
  closingPrice: 118,
  closingChangePercent: 2.61,
  sessionDate: "2026-12-01",
  bid: 119,
  bidDepth: 10,
  ask: 121,
  askDepth: 8,
  openInterest: 40,
  theoreticalValue: 125,
  impliedVolatility: 0.42,
  ...overrides,
});

const chain: PracticeChain = {
  underlyingSymbol: "اخابر",
  underlyingPrice: 1_480,
  underlyingTradingDate: "2026-12-01",
  underlyingChangePercent: -1.2,
  expiry: "2026-12-09",
  expiries: ["2026-12-09", "2027-01-06"],
  atTheMoneyStrike: 1_500,
  rows: [
    {
      strike: 1_400,
      call: contract({}),
      put: contract({
        symbol: "طمخا9001",
        side: "put",
        lastPrice: null,
        lastChangePercent: null,
        theoreticalValue: null,
      }),
    },
    { strike: 1_500, call: contract({ symbol: "ضمخا9002", strike: 1_500 }), put: null },
  ],
  orderBookObservedAt: "2026-12-01T08:00:00Z",
  figuresAvailable: true,
  computedAt: "2026-12-01T08:01:00Z",
};

const account: PracticeAccount = {
  accountId: "a",
  cycle: 1,
  today: "2026-12-01",
  orderTradingDate: "2026-12-02",
  cash: 1_000_000_000,
  reserved: 0,
  freeCash: 1_000_000_000,
  lastProcessedDate: null,
  positionsValue: null,
  positions: [],
  pendingOrders: [],
  decidedOrders: [],
  records: [],
  nextResetAt: null,
  resetAllowed: true,
  sessionCheckOn: true,
  endOfDayOn: true,
  tradeFeeRate: 0.001,
};

function renderChain(positions: PracticePosition[] = []) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <PracticeChainSection account={{ ...account, positions }} />
    </QueryClientProvider>,
  );
}

/** The rows of strikes, without the header rows and the line of the underlying's price. */
const strikeRows = (table: HTMLElement) =>
  within(table)
    .getAllByRole("row")
    .filter((row) => within(row).queryByRole("rowheader") !== null);

/** The one box of the underlying (change underlying-search-plain-balance-words). */
const underlyingBox = () => screen.getByRole("combobox", { name: CHAIN_TEXT.underlying });

/** The suggestions shown under the box; the selects of expiry and display have options too. */
const suggestions = () =>
  within(screen.getByRole("listbox", { name: CHAIN_TEXT.suggestions })).getAllByRole("option");

/** Types into the box and clicks the suggestion of `symbol`. */
async function chooseUnderlying(typed: string, symbol: string) {
  const box = underlyingBox();
  fireEvent.focus(box);
  fireEvent.change(box, { target: { value: typed } });
  fireEvent.click(await screen.findByRole("option", { name: new RegExp(`^${symbol}`) }));
}

/** Call side: symbol, actions, last, change, bid, ask, theoretical; the put side mirrored after the strike. */
const ACTIONS_TEXT = `${CHAIN_TEXT.buy}${CHAIN_TEXT.sell}`;

beforeEach(() => {
  Object.values(api).forEach((fn) => fn.mockReset());
  localStorage.clear();
  api.getPracticeUnderlyings.mockResolvedValue({
    ok: true,
    value: {
      symbols: ["اخابر", "فملي"],
      suggested: "فملي",
      // Stored names keep the Arabic Yeh.
      names: { اخابر: "مخابرات ايران", فملي: "ملي صنايع مس ايران" },
    },
  });
  api.getPracticeChain.mockResolvedValue({ ok: true, value: chain });
});

describe("practice chain", () => {
  it("shows calls and puts on the two sides of the strike in one real table", async () => {
    renderChain();
    const table = await screen.findByRole("table");

    expect(within(table).getByText(new RegExp(CHAIN_TEXT.caption))).toBeTruthy();
    expect(within(table).getByRole("columnheader", { name: CHAIN_TEXT.calls })).toBeTruthy();
    expect(within(table).getByRole("columnheader", { name: CHAIN_TEXT.puts })).toBeTruthy();
    const [first, second] = strikeRows(table);
    const strike = within(first).getByRole("rowheader");
    expect(strike.textContent).toBe("۱٬۴۰۰");
    const cells = within(first).getAllByRole("cell");
    // Calls first (the right side in RTL), puts mirrored after the strike.
    expect(cells[0].textContent).toBe(`ضمخا9001، ${CHAIN_TEXT.inTheMoney}`);
    expect(cells[cells.length - 1].textContent).toBe("طمخا9001");
    expect(within(second).getByRole("rowheader").textContent).toContain(CHAIN_TEXT.atTheMoney);
  });

  it("colours a price change with its sign, the same size for a rise and a fall (OQ-266)", async () => {
    renderChain();
    const table = await screen.findByRole("table");
    const [first] = strikeRows(table);
    const change = within(first).getByText("+۴٫۳۵٪");
    expect(change.className).toBe("gain-text");
    const fall = screen.getByText("−۱٫۲٪");
    expect(fall.className).toBe("loss-text");
    // Only the colour differs: no weight, size or motion class on either.
    for (const element of [change, fall])
      expect(element.className).not.toMatch(/font-|text-(xs|sm|base|lg)|animate|transition/);
  });

  it("writes a missing figure as a dash, never as zero", async () => {
    renderChain();
    const table = await screen.findByRole("table");
    const cells = within(strikeRows(table)[0]).getAllByRole("cell");
    // Put side: theoretical, ask, bid, change, last, actions, symbol.
    expect(cells.slice(7).map((cell) => cell.textContent)).toEqual([
      "—",
      "۱۲۱",
      "۱۱۹",
      "—",
      "—",
      ACTIONS_TEXT,
      "طمخا9001",
    ]);
    // An absent side is empty, not zeros.
    const empty = within(strikeRows(table)[1]).getAllByRole("cell").slice(7);
    expect(empty.every((cell) => cell.textContent === "")).toBe(true);
  });

  it("shows the time of the book and says when the figures are missing", async () => {
    api.getPracticeChain.mockResolvedValue({
      ok: true,
      value: { ...chain, figuresAvailable: false },
    });
    renderChain();
    await screen.findByRole("table");
    expect(screen.getByText(new RegExp(`${CHAIN_TEXT.book}: `))).toBeTruthy();
    expect(screen.getByText(CHAIN_TEXT.figuresMissing)).toBeTruthy();
    expect(screen.queryByText(/زنده/)).toBeNull();
  });

  it("opens the suggested underlying without a device choice or a position", async () => {
    renderChain();
    await screen.findByRole("table");
    expect(api.getPracticeChain).toHaveBeenCalledWith({ data: { underlying: "فملي" } });
  });

  it("prefers an open position's underlying, and the device's last choice above both", () => {
    expect(defaultUnderlying(["اخابر", "فملي"], ["فملی"], "اخابر")).toBe("فملي");
    localStorage.setItem("option-practice:underlying", "اخابر");
    expect(defaultUnderlying(["اخابر", "فملي"], ["فملی"], "فملي")).toBe("اخابر");
    localStorage.setItem("option-practice:underlying", "حذف‌شده");
    expect(defaultUnderlying(["اخابر"], [], null)).toBe("اخابر");
    expect(defaultUnderlying([], [], null)).toBeNull();
  });

  it("still opens a chain when the storage cannot be read or written", async () => {
    const read = vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    const write = vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
      throw new Error("blocked");
    });
    try {
      renderChain();
      await screen.findByRole("table");
      await chooseUnderlying("اخ", "اخابر");
      await waitFor(() =>
        expect(api.getPracticeChain).toHaveBeenLastCalledWith({ data: { underlying: "اخابر" } }),
      );
    } finally {
      read.mockRestore();
      write.mockRestore();
    }
  });

  it("asks for another expiry and remembers the chosen underlying on the device", async () => {
    renderChain();
    await screen.findByRole("table");
    await chooseUnderlying("اخابر", "اخابر");
    expect(underlyingBox()).toHaveProperty("value", "اخابر");
    expect(localStorage.getItem("option-practice:underlying")).toBe("اخابر");
    await waitFor(() =>
      expect(screen.getByLabelText(CHAIN_TEXT.expiry)).not.toHaveProperty("disabled", true),
    );
    fireEvent.change(screen.getByLabelText(CHAIN_TEXT.expiry), { target: { value: "2027-01-06" } });
    await waitFor(() =>
      expect(api.getPracticeChain).toHaveBeenLastCalledWith({
        data: { underlying: "اخابر", expiry: "2027-01-06" },
      }),
    );
    expect(screen.getByRole("option", { name: /۸ روز/ })).toBeTruthy();
  });

  it.each(["unknown_underlying", "unknown_expiry", "chain_unavailable"])(
    "says why the chain is missing: %s",
    async (code) => {
      api.getPracticeChain.mockResolvedValue({ ok: false, code });
      renderChain();
      expect((await screen.findByRole("alert")).textContent).toContain(failureText(code));
    },
  );

  it("offers a retry when the chain cannot be read", async () => {
    api.getPracticeChain.mockRejectedValueOnce(new Error("network"));
    renderChain();
    const alert = await screen.findByRole("alert");
    expect(alert.textContent).toContain(CHAIN_TEXT.loadFailed);
    fireEvent.click(within(alert).getByRole("button"));
    expect(await screen.findByRole("table")).toBeTruthy();
  });

  it("says so when no underlying has a listed option", async () => {
    api.getPracticeUnderlyings.mockResolvedValue({
      ok: true,
      value: { symbols: [], suggested: null },
    });
    renderChain();
    expect(await screen.findByText(CHAIN_TEXT.noUnderlyings)).toBeTruthy();
    expect(api.getPracticeChain).not.toHaveBeenCalled();
  });

  it("shades contracts in the money, names them in the legend and in words", async () => {
    renderChain();
    const table = await screen.findByRole("table");
    const [first, second] = strikeRows(table);
    const firstCells = within(first).getAllByRole("cell");
    // Call 1,400 under 1,480: in the money; put 1,400: out of it; call 1,500: out of it.
    expect(firstCells[0].className).toContain("bg-emerald/10");
    expect(firstCells[firstCells.length - 1].className).not.toContain("bg-emerald/10");
    expect(within(second).getAllByRole("cell")[0].textContent).toBe("ضمخا9002");
    expect(screen.getByText(CHAIN_TEXT.legend)).toBeTruthy();
    expect(inTheMoney("put", 1_500, 1_480)).toBe(true);
    expect(inTheMoney("call", 1_400, null)).toBe(false);
  });

  it("rounds the theoretical value to whole rial", async () => {
    api.getPracticeChain.mockResolvedValue({
      ok: true,
      value: {
        ...chain,
        rows: [{ strike: 1_400, call: contract({ theoreticalValue: 125.6 }), put: null }],
      },
    });
    renderChain();
    const table = await screen.findByRole("table");
    expect(within(strikeRows(table)[0]).getAllByRole("cell")[6].textContent).toBe("۱۲۶");
  });

  it("shows one side when asked, and remembers it on the device", async () => {
    renderChain();
    await screen.findByRole("table");
    fireEvent.change(screen.getByLabelText(CHAIN_TEXT.display), { target: { value: "puts" } });
    const table = screen.getByRole("table");
    expect(within(table).queryByRole("columnheader", { name: CHAIN_TEXT.calls })).toBeNull();
    expect(within(table).getByRole("columnheader", { name: CHAIN_TEXT.puts })).toBeTruthy();
    const cells = within(strikeRows(table)[0]).getAllByRole("cell");
    expect(cells.length).toBe(7);
    expect(cells[cells.length - 1].textContent).toBe("طمخا9001");
    expect(localStorage.getItem("option-practice:display")).toBe("puts");
  });

  it("adds optional columns, remembers them, and ignores a broken stored value", async () => {
    localStorage.setItem("option-practice:columns", "{not json");
    renderChain();
    const table = await screen.findByRole("table");
    expect(
      within(table).queryByRole("columnheader", { name: CHAIN_TEXT.impliedVolatility }),
    ).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: CHAIN_TEXT.columns }));
    fireEvent.click(screen.getByRole("checkbox", { name: CHAIN_TEXT.columnImpliedVolatility }));
    fireEvent.click(screen.getByRole("checkbox", { name: CHAIN_TEXT.columnDepth }));

    expect(
      within(table).getAllByRole("columnheader", { name: CHAIN_TEXT.impliedVolatility }),
    ).toHaveLength(2);
    expect(within(table).getAllByRole("columnheader", { name: CHAIN_TEXT.bidDepth })).toHaveLength(
      2,
    );
    expect(within(table).getAllByText("۴۲٪").length).toBeGreaterThan(0);
    expect(JSON.parse(localStorage.getItem("option-practice:columns")!)).toEqual([
      "depth",
      "impliedVolatility",
    ]);
    localStorage.setItem("option-practice:columns", JSON.stringify(["iv", 3, "openInterest"]));
    expect(readColumns()).toEqual(["openInterest"]);
  });

  it("shows the chosen underlying and suggests nothing below two letters", async () => {
    renderChain();
    await screen.findByRole("table");
    const box = underlyingBox();
    expect(box).toHaveProperty("value", "فملي");
    fireEvent.focus(box);
    fireEvent.change(box, { target: { value: "ف" } });
    expect(box.getAttribute("aria-expanded")).toBe("false");
    expect(screen.queryByRole("listbox", { name: CHAIN_TEXT.suggestions })).toBeNull();
    expect(screen.queryByText(CHAIN_TEXT.noSuggestion)).toBeNull();

    fireEvent.change(box, { target: { value: "فم" } });
    expect(box.getAttribute("aria-expanded")).toBe("true");
    const options = suggestions();
    expect(options.map((option) => option.textContent)).toEqual(["فمليملي صنايع مس ايران"]);
    // No request per letter: the list is the one already read.
    expect(api.getPracticeUnderlyings).toHaveBeenCalledTimes(1);
    expect(api.getPracticeQuote).not.toHaveBeenCalled();
  });

  it("finds an underlying by its company name typed with Persian letters", async () => {
    renderChain();
    await screen.findByRole("table");
    await chooseUnderlying("مخابرات ای", "اخابر");
    await waitFor(() =>
      expect(api.getPracticeChain).toHaveBeenLastCalledWith({ data: { underlying: "اخابر" } }),
    );
    expect(underlyingBox()).toHaveProperty("value", "اخابر");
    expect(underlyingBox().getAttribute("aria-expanded")).toBe("false");
  });

  it("is used by keyboard: arrows move, Enter chooses, Escape gives the chosen one back", async () => {
    renderChain();
    await screen.findByRole("table");
    const box = underlyingBox();
    fireEvent.focus(box);
    // «ای» is in both company names; the symbol order breaks the tie.
    fireEvent.change(box, { target: { value: "اي" } });
    expect(suggestions()).toHaveLength(2);
    fireEvent.keyDown(box, { key: "ArrowDown" });
    fireEvent.keyDown(box, { key: "ArrowDown" });
    const second = suggestions()[1];
    expect(box.getAttribute("aria-activedescendant")).toBe(second.id);
    expect(second.getAttribute("aria-selected")).toBe("true");
    fireEvent.keyDown(box, { key: "ArrowDown" });
    expect(box.getAttribute("aria-activedescendant")).toBe(suggestions()[0].id);

    fireEvent.keyDown(box, { key: "Escape" });
    expect(box).toHaveProperty("value", "فملي");
    expect(box.getAttribute("aria-expanded")).toBe("false");

    fireEvent.change(box, { target: { value: "اخا" } });
    fireEvent.keyDown(box, { key: "ArrowDown" });
    fireEvent.keyDown(box, { key: "Enter" });
    await waitFor(() =>
      expect(api.getPracticeChain).toHaveBeenLastCalledWith({ data: { underlying: "اخابر" } }),
    );
    expect(api.getPracticeQuote).not.toHaveBeenCalled();
  });

  it("opens a contract's chain and ticket by its full symbol", async () => {
    renderChain();
    await screen.findByRole("table");
    api.getPracticeQuote.mockResolvedValue({
      ok: true,
      value: {
        contractSymbol: "ضمخا9002",
        underlyingSymbol: "فملي",
        side: "call",
        strike: 1_500,
        contractSize: 1_000,
        expiry: "2027-01-06",
        bid: null,
        bidDepth: null,
        ask: 140,
        askDepth: 10,
        orderBookObservedAt: null,
        underlyingPrice: 1_480,
        underlyingTradingDate: "2026-12-01",
        orderTradingDate: "2026-12-02",
        tradeFeeRate: 0.001,
        breakEvenAtZero: 1_500,
        breakEvenPerRial: 1.002,
        underlyingRecentlyQuoted: true,
        theoreticalValue: null,
        impliedVolatility: null,
        delta: null,
      },
    });
    const box = underlyingBox();
    fireEvent.focus(box);
    fireEvent.change(box, { target: { value: "ضمخا9002" } });
    // Not an underlying: no suggestion, and the box says how to look for a contract.
    expect(screen.getByText(CHAIN_TEXT.noSuggestion).getAttribute("role")).toBe("status");
    fireEvent.keyDown(box, { key: "Enter" });
    await waitFor(() =>
      expect(api.getPracticeChain).toHaveBeenLastCalledWith({
        data: { underlying: "فملي", expiry: "2027-01-06" },
      }),
    );
    expect(api.getPracticeQuote).toHaveBeenCalledWith({ data: { contract: "ضمخا9002" } });
    // Requirement 13: the contract's ticket opens too.
    expect(await screen.findByRole("region", { name: /خرید مجازی ضمخا9002/ })).toBeTruthy();
  });

  it("says when a searched symbol is not listed, after its button", async () => {
    api.getPracticeQuote.mockResolvedValue({ ok: false, code: "unknown_contract" });
    renderChain();
    await screen.findByRole("table");
    const box = underlyingBox();
    fireEvent.focus(box);
    fireEvent.change(box, { target: { value: "نیست" } });
    fireEvent.click(screen.getByRole("button", { name: CHAIN_TEXT.searchGo }));
    expect((await screen.findByRole("alert")).textContent).toBe(CHAIN_TEXT.searchMissing);
  });

  it("ranks symbols before names, starts before the middle, and suggests at most eight", () => {
    const names = { خودرو: "ایران خودرو", ودی: "بانک دی", دیران: "ایران دارو" };
    expect(suggestUnderlyings("خو", ["ودی", "خودرو"], names).map((item) => item.symbol)).toEqual([
      "خودرو",
    ]);
    // Two names starting with the text: the symbol order breaks the tie.
    expect(
      suggestUnderlyings("ایران", ["خودرو", "دیران"], names).map((item) => item.symbol),
    ).toEqual(["خودرو", "دیران"]);
    // A symbol starting with the text before a symbol holding it.
    expect(suggestUnderlyings("دی", ["ودی", "دیران"], names)).toEqual([
      { symbol: "دیران", name: "ایران دارو" },
      { symbol: "ودی", name: "بانک دی" },
    ]);
    // Spaces do not count as letters.
    expect(suggestUnderlyings(" د ", ["دیران"], names)).toEqual([]);
    const many = Array.from({ length: 12 }, (_, index) => `شستا${index}`);
    expect(suggestUnderlyings("شس", many, {})).toHaveLength(SEARCH_MAX_SUGGESTIONS);
  });

  describe("below 640px (D4)", () => {
    beforeEach(() => {
      vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(375);
    });
    afterEach(() => vi.restoreAllMocks());

    it("shows each strike of one side as a two-line card with its buttons, and no table", async () => {
      renderChain();
      const list = await screen.findByRole("list", { name: `${CHAIN_TEXT.title} اخابر` });
      expect(screen.queryByRole("table")).toBeNull();
      const items = within(list).getAllByRole("listitem");
      // Calls of both strikes, with the underlying's price between them.
      expect(items).toHaveLength(3);
      const first = within(items[0]);
      expect(first.getByText(/ضمخا9001/)).toBeTruthy();
      expect(items[0].textContent).toContain(`${CHAIN_TEXT.strike} ۱٬۴۰۰`);
      expect(items[0].textContent).toContain(CHAIN_TEXT.last);
      expect(items[0].textContent).toContain(CHAIN_TEXT.bid);
      expect(first.getByRole("button", { name: `${CHAIN_TEXT.buy} ضمخا9001` })).toBeTruthy();
      expect(items[1].textContent).toContain(`${CHAIN_TEXT.priceLine} ۱٬۴۸۰`);
      expect(items[2].textContent).toContain(CHAIN_TEXT.atTheMoney);
      expect(screen.queryByText(/طمخا9001/)).toBeNull();
    });

    it("shows the puts when asked", async () => {
      renderChain();
      await screen.findByRole("list", { name: `${CHAIN_TEXT.title} اخابر` });
      fireEvent.change(screen.getByLabelText(CHAIN_TEXT.display), { target: { value: "puts" } });
      const list = screen.getByRole("list", { name: `${CHAIN_TEXT.title} اخابر` });
      expect(within(list).getByText(/طمخا9001/)).toBeTruthy();
      expect(within(list).queryByText(/ضمخا9001/)).toBeNull();
    });
  });

  it("compares symbols across Arabic and Persian letter forms", () => {
    expect(sameSymbol("فملي", "فملی")).toBe(true);
    expect(sameSymbol("كاوه", "کاوه")).toBe(true);
    expect(sameSymbol("اخابر", "خودرو")).toBe(false);
  });
});
