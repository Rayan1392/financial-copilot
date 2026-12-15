import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type {
  PracticeAccount,
  PracticeChain,
  PracticeChainContract,
  PracticeOrder,
  PracticePosition,
  PracticeQuote,
} from "@/lib/option-practice.functions";
import { buyCost, sellProceeds } from "@/lib/option-practice/cost";
import { isMarketRefreshTime } from "@/lib/option-practice/market-hours";
import {
  MAX_CONTRACTS,
  affordableContracts,
  orderRefusal,
  shareOf,
} from "@/lib/option-practice/order";
import { CHAIN_TEXT, PRACTICE_TEXT, TICKET_TEXT, failureText } from "@/lib/option-practice/wording";
import { PracticeChainSection } from "../option-practice/practice-chain";

// Change 174 broker-style-terminal, group 4: the chain's actions and marks, the ticket, and the refresh.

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
  expiries: ["2026-12-09"],
  atTheMoneyStrike: 1_500,
  rows: [
    {
      strike: 1_400,
      call: contract({}),
      put: contract({ symbol: "طمخا9001", side: "put" }),
    },
    {
      strike: 1_500,
      call: contract({ symbol: "ضمخا9002", strike: 1_500 }),
      put: contract({ symbol: "طمخا9002", side: "put", strike: 1_500 }),
    },
  ],
  orderBookObservedAt: "2026-12-01T08:00:00Z",
  figuresAvailable: true,
  computedAt: "2026-12-01T08:01:00Z",
};

const quote: PracticeQuote = {
  contractSymbol: "ضمخا9001",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  expiry: "2026-12-09",
  bid: 119,
  bidDepth: 10,
  ask: 140,
  askDepth: 10,
  orderBookObservedAt: null,
  underlyingPrice: 1_480,
  underlyingTradingDate: "2026-12-01",
  orderTradingDate: "2026-12-02",
  tradeFeeRate: 0.001,
  breakEvenAtZero: 1_400,
  breakEvenPerRial: 1.002,
  underlyingRecentlyQuoted: true,
  theoreticalValue: 131.6,
  impliedVolatility: 0.412,
  delta: 0.63,
};

const position: PracticePosition = {
  id: "p",
  contractSymbol: "ضمخا9001",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  expiry: "2026-12-09",
  quantity: 2,
  sellableQuantity: 2,
  cost: 280_280,
  openedOn: "2026-11-28",
  lastPrice: 138,
  lastPriceDate: "2026-12-01",
  value: 276_000,
  exerciseRequested: false,
  exerciseClosed: false,
  latestPrice: null,
  latestTradingDate: null,
};

const order: PracticeOrder = {
  id: "o",
  cycle: 1,
  action: "buy",
  side: "call",
  strike: 1_400,
  expiry: "2026-12-09",
  contractSymbol: "ضمخا9001",
  underlyingSymbol: "اخابر",
  quantity: 2,
  limitPrice: 150,
  reserve: 300_300,
  reason: null,
  createdAt: "2026-12-01T06:30:00Z",
  tradingDate: "2026-12-01",
  status: "pending",
  sessionCheckedAt: null,
  sessionOutcome: null,
  cancellable: true,
  outcome: null,
  decidedOn: null,
  fillPrice: null,
  fee: null,
};

const account: PracticeAccount = {
  accountId: "a",
  cycle: 1,
  today: "2026-12-01",
  orderTradingDate: "2026-12-02",
  cash: 1_000_000,
  reserved: 0,
  freeCash: 1_000_000,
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

function renderChain(change: Partial<PracticeAccount> = {}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <PracticeChainSection account={{ ...account, ...change }} />
    </QueryClientProvider>,
  );
}

const strikeRows = (table: HTMLElement) =>
  within(table)
    .getAllByRole("row")
    .filter((row) => within(row).queryByRole("rowheader") !== null);

const figure = (scope: HTMLElement, label: string) =>
  within(scope).getByText(label).nextElementSibling?.textContent;

async function openBuy(symbol = "ضمخا9001") {
  await screen.findByRole("table");
  fireEvent.click(screen.getByRole("button", { name: `${CHAIN_TEXT.buy} ${symbol}` }));
  const ticket = await screen.findByRole("region", {
    name: `${TICKET_TEXT.buyTitle} ${symbol}`,
  });
  await within(ticket).findByText(/قیمت اعمال/);
  return ticket;
}

function write(ticket: HTMLElement, label: string, value: string) {
  fireEvent.change(within(ticket).getByLabelText(label), { target: { value } });
}

beforeEach(() => {
  Object.values(api).forEach((fn) => fn.mockReset());
  localStorage.clear();
  api.getPracticeUnderlyings.mockResolvedValue({
    ok: true,
    value: { symbols: ["اخابر"], suggested: "اخابر" },
  });
  api.getPracticeChain.mockResolvedValue({ ok: true, value: chain });
  api.getPracticeQuote.mockResolvedValue({ ok: true, value: quote });
});

afterEach(() => vi.useRealTimers());

describe("chain marks and actions", () => {
  it("marks a held contract and a pending order, in words too, and draws the underlying's price", async () => {
    renderChain({
      positions: [position],
      pendingOrders: [{ ...order, contractSymbol: "ضمخا9002" }],
    });
    const table = await screen.findByRole("table");
    const [first, second] = strikeRows(table);
    expect(within(first).getAllByRole("cell")[0].textContent).toBe(
      `ضمخا9001، ${CHAIN_TEXT.heldSpoken} ۲ ${CHAIN_TEXT.held}، ${CHAIN_TEXT.inTheMoney}`,
    );
    expect(within(second).getAllByRole("cell")[0].textContent).toBe(
      `ضمخا9002، ${CHAIN_TEXT.pending}`,
    );
    // The price line sits between the strikes around 1,480.
    const rows = within(table).getAllByRole("row");
    const line = rows.findIndex((row) => row.textContent === `${CHAIN_TEXT.priceLine} ۱٬۴۸۰`);
    expect(rows[line - 1]).toBe(first);
    expect(rows[line + 1]).toBe(second);
  });

  it("refuses a sale of a contract not held, with its reason for the keyboard and a screen reader", async () => {
    renderChain();
    await screen.findByRole("table");
    const sell = screen.getByRole("button", { name: `${CHAIN_TEXT.sell} طمخا9001` });
    expect(sell.getAttribute("aria-disabled")).toBe("true");
    expect(document.getElementById(sell.getAttribute("aria-describedby")!)?.textContent).toBe(
      CHAIN_TEXT.notHeld,
    );
    fireEvent.click(sell);
    expect((await screen.findByRole("status")).textContent).toBe(CHAIN_TEXT.notHeld);
    expect(screen.queryByRole("region", { name: /فروش مجازی/ })).toBeNull();
  });

  it("says why a held contract cannot be sold yet", async () => {
    renderChain({ positions: [{ ...position, sellableQuantity: 0 }] });
    await screen.findByRole("table");
    const sell = screen.getByRole("button", { name: `${CHAIN_TEXT.sell} ضمخا9001` });
    expect(document.getElementById(sell.getAttribute("aria-describedby")!)?.textContent).toBe(
      PRACTICE_TEXT.nothingSellable,
    );
    fireEvent.click(sell);
    expect((await screen.findByRole("status")).textContent).toBe(PRACTICE_TEXT.nothingSellable);
  });

  it("opens the buy ticket with a price of the book as its limit", async () => {
    renderChain();
    await screen.findByRole("table");
    fireEvent.click(
      screen.getByRole("button", {
        name: `${CHAIN_TEXT.buy} ضمخا9001 ${CHAIN_TEXT.atPrice} ۱۱۹ ریال`,
      }),
    );
    const ticket = await screen.findByRole("region", {
      name: `${TICKET_TEXT.buyTitle} ضمخا9001`,
    });
    expect(
      ((await within(ticket).findByLabelText(TICKET_TEXT.buyLimit)) as HTMLInputElement).value,
    ).toBe("119");
    // A price of the ticket's own book does the same.
    fireEvent.click(
      await within(ticket).findByRole("button", {
        name: `۱۴۰ ریال (۱۰ قرارداد)، ${TICKET_TEXT.usePrice}`,
      }),
    );
    expect((within(ticket).getByLabelText(TICKET_TEXT.buyLimit) as HTMLInputElement).value).toBe(
      "140",
    );
    expect(api.placePracticeOrder).not.toHaveBeenCalled();
  });
});

describe("ticket", () => {
  it("places a buy with Persian digits and shows its total, fee, largest loss and break-even", async () => {
    api.placePracticeOrder.mockResolvedValue({ ok: true, value: order });
    renderChain();
    const ticket = await openBuy();
    expect(document.activeElement?.textContent).toBe(`${TICKET_TEXT.buyTitle} ضمخا9001`);
    write(ticket, TICKET_TEXT.quantity, "۲");
    write(ticket, TICKET_TEXT.buyLimit, "۱۵۰");
    expect(figure(ticket, TICKET_TEXT.value)).toBe("۳۰۰٬۰۰۰ ریال");
    expect(figure(ticket, TICKET_TEXT.fee)).toBe("۳۰۰ ریال");
    expect(figure(ticket, TICKET_TEXT.largestLoss)).toBe("۳۰۰٬۳۰۰ ریال");
    expect(figure(ticket, TICKET_TEXT.breakEvenCall)).toBe("۱٬۵۵۰ ریال");
    expect(within(ticket).getByText(/روز بررسی: ۱۴۰۵\/۰۹\/۱۱/)).toBeTruthy();
    expect(within(ticket).getByText(PRACTICE_TEXT.mayNotFill)).toBeTruthy();

    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.submit }));
    expect((await within(ticket).findByRole("status")).textContent).toBe(
      `${TICKET_TEXT.placed} ۱۴۰۵/۰۹/۱۰`,
    );
    expect(api.placePracticeOrder.mock.calls[0][0].data).toMatchObject({
      action: "buy",
      contractSymbol: "ضمخا9001",
      quantity: 2,
      limitPrice: 150,
    });
  });

  it("sends the same key again after a lost answer and a new one after a change", async () => {
    api.placePracticeOrder.mockRejectedValue(new Error("lost"));
    renderChain();
    const ticket = await openBuy();
    write(ticket, TICKET_TEXT.buyLimit, "150");
    const submit = within(ticket).getByRole("button", { name: TICKET_TEXT.submit });
    fireEvent.click(submit);
    await within(ticket).findByRole("alert");
    fireEvent.click(submit);
    await waitFor(() => expect(api.placePracticeOrder).toHaveBeenCalledTimes(2));
    write(ticket, TICKET_TEXT.quantity, "3");
    fireEvent.click(submit);
    await waitFor(() => expect(api.placePracticeOrder).toHaveBeenCalledTimes(3));
    const keys = api.placePracticeOrder.mock.calls.map((call) => call[0].data.idempotencyKey);
    expect(keys[0]).toBe(keys[1]);
    expect(keys[2]).not.toBe(keys[0]);
  });

  it.each([
    ["0", "150", "quantity_out_of_range"],
    ["1001", "150", "quantity_out_of_range"],
    ["1", "0", "price_out_of_range"],
    ["1", "1.5", "price_out_of_range"],
  ])("refuses %s contracts at %s before asking the API", async (quantity, limit, code) => {
    renderChain();
    const ticket = await openBuy();
    write(ticket, TICKET_TEXT.quantity, quantity);
    write(ticket, TICKET_TEXT.buyLimit, limit);
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.submit }));
    expect((await within(ticket).findByRole("alert")).textContent).toBe(failureText(code));
    expect(api.placePracticeOrder).not.toHaveBeenCalled();
  });

  it("steps the quantity and fills it from the free balance once a price is written", async () => {
    renderChain();
    const ticket = await openBuy();
    const quantity = () =>
      (within(ticket).getByLabelText(TICKET_TEXT.quantity) as HTMLInputElement).value;
    const fewer = within(ticket).getByRole("button", { name: TICKET_TEXT.fewer });
    expect(fewer).toHaveProperty("disabled", true);
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.more }));
    expect(quantity()).toBe("2");
    fireEvent.click(fewer);
    expect(quantity()).toBe("1");

    const all = within(ticket).getByRole("button", { name: `۱۰۰٪ ${TICKET_TEXT.shareOfCash}` });
    expect(all).toHaveProperty("disabled", true);
    expect(within(ticket).getByText(TICKET_TEXT.needPrice)).toBeTruthy();
    write(ticket, TICKET_TEXT.buyLimit, "150");
    // 1,000,000 free: six contracts of 150 × 1,000 with fee (900,900); a seventh would pass it.
    fireEvent.click(all);
    expect(quantity()).toBe("6");
    fireEvent.click(within(ticket).getByRole("button", { name: `۵۰٪ ${TICKET_TEXT.shareOfCash}` }));
    expect(quantity()).toBe("3");
    fireEvent.click(within(ticket).getByRole("button", { name: `۲۵٪ ${TICKET_TEXT.shareOfCash}` }));
    expect(quantity()).toBe("1");
  });

  it("sells a held contract with the least it brings, and refuses more than can be sold", async () => {
    api.placePracticeOrder.mockResolvedValue({ ok: true, value: { ...order, action: "sell" } });
    renderChain({ positions: [position] });
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("button", { name: `${CHAIN_TEXT.sell} ضمخا9001` }));
    const ticket = await screen.findByRole("region", {
      name: `${TICKET_TEXT.sellTitle} ضمخا9001`,
    });
    const quantity = within(ticket).getByLabelText(TICKET_TEXT.sellQuantity) as HTMLInputElement;
    expect(quantity.value).toBe("2");
    fireEvent.click(
      within(ticket).getByRole("button", { name: `۵۰٪ ${TICKET_TEXT.shareOfSellable}` }),
    );
    expect(quantity.value).toBe("1");
    write(ticket, TICKET_TEXT.sellQuantity, "3");
    write(ticket, TICKET_TEXT.sellLimit, "130");
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.submit }));
    expect((await within(ticket).findByRole("alert")).textContent).toBe(
      failureText("not_sellable"),
    );

    write(ticket, TICKET_TEXT.sellQuantity, "2");
    await within(ticket).findByText(TICKET_TEXT.leastReceived);
    expect(figure(ticket, TICKET_TEXT.leastReceived)).toBe("۲۵۹٬۷۴۰ ریال");
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.submit }));
    await waitFor(() => expect(api.placePracticeOrder).toHaveBeenCalledTimes(1));
    expect(api.placePracticeOrder.mock.calls[0][0].data).toMatchObject({
      action: "sell",
      contractSymbol: "ضمخا9001",
      quantity: 2,
      limitPrice: 130,
    });
  });

  it("closes with Escape, returns the focus, and keeps a written reason until another contract", async () => {
    renderChain();
    let ticket = await openBuy();
    const opener = screen.getByRole("button", { name: `${CHAIN_TEXT.buy} ضمخا9001` });
    write(ticket, TICKET_TEXT.buyReason, "روند صعودی");
    write(ticket, TICKET_TEXT.buyLimit, "150");
    opener.focus();
    fireEvent.click(opener);
    ticket = screen.getByRole("region", { name: `${TICKET_TEXT.buyTitle} ضمخا9001` });
    fireEvent.keyDown(within(ticket).getByLabelText(TICKET_TEXT.buyLimit), { key: "Escape" });
    expect(screen.queryByRole("region", { name: /خرید مجازی/ })).toBeNull();
    expect(document.activeElement).toBe(opener);

    // The same contract: the draft is back.
    ticket = await openBuy();
    expect(
      (within(ticket).getByLabelText(TICKET_TEXT.buyReason) as HTMLTextAreaElement).value,
    ).toBe("روند صعودی");
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.close }));

    // Another contract: a new draft.
    ticket = await openBuy("ضمخا9002");
    expect(
      (within(ticket).getByLabelText(TICKET_TEXT.buyReason) as HTMLTextAreaElement).value,
    ).toBe("");
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.close }));
    ticket = await openBuy();
    expect(
      (within(ticket).getByLabelText(TICKET_TEXT.buyReason) as HTMLTextAreaElement).value,
    ).toBe("");
  });

  it("forgets a ticket closed without a reason", async () => {
    renderChain();
    let ticket = await openBuy();
    write(ticket, TICKET_TEXT.buyLimit, "150");
    fireEvent.click(within(ticket).getByRole("button", { name: TICKET_TEXT.close }));
    ticket = await openBuy();
    expect((within(ticket).getByLabelText(TICKET_TEXT.buyLimit) as HTMLInputElement).value).toBe(
      "",
    );
  });

  it("says why the contract could not be read, with a retry", async () => {
    api.getPracticeQuote.mockResolvedValueOnce({ ok: false, code: "unknown_contract" });
    renderChain();
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("button", { name: `${CHAIN_TEXT.buy} ضمخا9001` }));
    const ticket = await screen.findByRole("region", { name: /خرید مجازی/ });
    const alert = await within(ticket).findByRole("alert");
    expect(alert.textContent).toContain(failureText("unknown_contract"));
    fireEvent.click(within(alert).getByRole("button", { name: PRACTICE_TEXT.retry }));
    expect(await within(ticket).findByLabelText(TICKET_TEXT.buyLimit)).toBeTruthy();
  });
});

describe("refresh", () => {
  // 2026-12-01 is a Tuesday; Tehran is UTC+3:30.
  const tuesdayAt = (utc: string) => new Date(`2026-12-01T${utc}Z`);

  it("reads the chain again each minute while the market is open, and keeps it when that fails", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval", "Date"] });
    vi.setSystemTime(tuesdayAt("06:30:00"));
    renderChain();
    const ticket = await openBuy();
    write(ticket, TICKET_TEXT.buyReason, "نیمه‌کاره");
    expect(api.getPracticeChain).toHaveBeenCalledTimes(1);

    api.getPracticeChain.mockResolvedValue({ ok: false, code: "chain_unavailable" });
    // Testing Library polls with the faked interval, so the waits below rest on changes of the page.
    await act(async () => {
      vi.advanceTimersByTime(60_000);
    });
    expect((await screen.findByText(CHAIN_TEXT.stale)).closest("[role=alert]")).toBeTruthy();
    expect(api.getPracticeChain).toHaveBeenCalledTimes(2);
    expect(screen.getByRole("table")).toBeTruthy();
    // The half-written ticket survives the refresh.
    expect(
      (within(ticket).getByLabelText(TICKET_TEXT.buyReason) as HTMLTextAreaElement).value,
    ).toBe("نیمه‌کاره");

    api.getPracticeChain.mockResolvedValue({ ok: true, value: chain });
    fireEvent.click(
      within(screen.getByText(CHAIN_TEXT.stale).closest("[role=alert]") as HTMLElement).getByRole(
        "button",
      ),
    );
    await waitFor(() => expect(screen.queryByText(CHAIN_TEXT.stale)).toBeNull());
  });

  it("does not read again after the session or while the tab is hidden", async () => {
    vi.useFakeTimers({ toFake: ["setInterval", "clearInterval", "Date"] });
    vi.setSystemTime(tuesdayAt("10:00:00"));
    renderChain();
    await screen.findByRole("table");
    await act(async () => {
      vi.advanceTimersByTime(120_000);
    });
    expect(api.getPracticeChain).toHaveBeenCalledTimes(1);

    vi.setSystemTime(tuesdayAt("06:30:00"));
    const visibility = vi.spyOn(document, "visibilityState", "get").mockReturnValue("hidden");
    try {
      await act(async () => {
        vi.advanceTimersByTime(60_000);
      });
      expect(api.getPracticeChain).toHaveBeenCalledTimes(1);
    } finally {
      visibility.mockRestore();
    }
  });

  it("knows the session hours of the practice calendar", () => {
    expect(isMarketRefreshTime(tuesdayAt("05:30:00"))).toBe(true); // 09:00
    expect(isMarketRefreshTime(tuesdayAt("05:29:00"))).toBe(false); // 08:59
    expect(isMarketRefreshTime(tuesdayAt("09:05:00"))).toBe(true); // 12:35
    expect(isMarketRefreshTime(tuesdayAt("09:06:00"))).toBe(false); // 12:36
    expect(isMarketRefreshTime(new Date("2026-12-03T06:30:00Z"))).toBe(false); // Thursday
    expect(isMarketRefreshTime(new Date("2026-12-05T06:30:00Z"))).toBe(true); // Saturday
  });

  it("keeps the 12:30 close until 1405/10/07 and closes at 13:00 from 1405/10/08 (Feature 207)", () => {
    expect(isMarketRefreshTime(new Date("2026-12-28T09:05:00Z"))).toBe(true); // Monday 10/07 12:35
    expect(isMarketRefreshTime(new Date("2026-12-28T09:06:00Z"))).toBe(false); // Monday 10/07 12:36
    expect(isMarketRefreshTime(new Date("2026-12-29T09:06:00Z"))).toBe(true); // Tuesday 10/08 12:36
    expect(isMarketRefreshTime(new Date("2026-12-29T09:35:00Z"))).toBe(true); // Tuesday 10/08 13:05
    expect(isMarketRefreshTime(new Date("2026-12-29T09:36:00Z"))).toBe(false); // Tuesday 10/08 13:06
  });
});

describe("one side when both do not fit", () => {
  it("shows the ticket's side and says so, with nothing to scroll sideways", async () => {
    // jsdom has no layout: the chain's box is 800px and two sides need 1,200px.
    const client = vi.spyOn(Element.prototype, "clientWidth", "get").mockReturnValue(800);
    const scroll = vi.spyOn(Element.prototype, "scrollWidth", "get").mockImplementation(function (
      this: Element,
    ) {
      return this.querySelectorAll("th[scope=colgroup]").length === 2 ? 1_200 : 800;
    });
    try {
      renderChain();
      const table = await screen.findByRole("table");
      await waitFor(() =>
        expect(within(table).queryByRole("columnheader", { name: CHAIN_TEXT.puts })).toBeNull(),
      );
      expect(screen.getByText(CHAIN_TEXT.oneSideCalls)).toBeTruthy();
      fireEvent.click(screen.getByRole("button", { name: `${CHAIN_TEXT.buy} ضمخا9001` }));
      await screen.findByRole("region", { name: /خرید مجازی/ });

      // A put's ticket shows the put side.
      fireEvent.change(screen.getByLabelText(CHAIN_TEXT.display), { target: { value: "puts" } });
      fireEvent.click(screen.getByRole("button", { name: `${CHAIN_TEXT.buy} طمخا9001` }));
      fireEvent.change(screen.getByLabelText(CHAIN_TEXT.display), { target: { value: "both" } });
      await waitFor(() => expect(screen.getByText(CHAIN_TEXT.oneSidePuts)).toBeTruthy());
      expect(
        within(screen.getByRole("table")).getByRole("columnheader", { name: CHAIN_TEXT.puts }),
      ).toBeTruthy();
    } finally {
      client.mockRestore();
      scroll.mockRestore();
    }
  });
});

describe("order arithmetic", () => {
  it("refuses what the API would refuse, with its codes", () => {
    expect(orderRefusal("buy", 1, 150)).toBeNull();
    expect(orderRefusal("buy", MAX_CONTRACTS + 1, 150)).toBe("quantity_out_of_range");
    expect(orderRefusal("buy", null, 150)).toBe("quantity_out_of_range");
    expect(orderRefusal("buy", 1, 0)).toBe("price_out_of_range");
    expect(orderRefusal("sell", 3, 150, 2)).toBe("not_sellable");
    expect(orderRefusal("sell", 2, null, 2)).toBe("price_out_of_range");
    expect(orderRefusal("sell", 2, 150, 2)).toBeNull();
  });

  it("finds the most contracts the balance pays for, fee rounded up", () => {
    expect(affordableContracts(1_000_000, 150, 1_000, 0.001)).toBe(6);
    expect(buyCost(6, 150, 1_000, 0.001)).toBe(900_900);
    // Exactly enough for one, fee included; a rial less is none.
    expect(affordableContracts(150_150, 150, 1_000, 0.001)).toBe(1);
    expect(affordableContracts(150_149, 150, 1_000, 0.001)).toBe(0);
    expect(affordableContracts(1e12, 1, 1_000, 0.001)).toBe(MAX_CONTRACTS);
    expect(affordableContracts(1_000_000, 0, 1_000, 0.001)).toBe(0);
  });

  it("takes shares of at least one contract while there is any", () => {
    expect(shareOf(6, 25)).toBe(1);
    expect(shareOf(6, 50)).toBe(3);
    expect(shareOf(3, 25)).toBe(1);
    expect(shareOf(0, 100)).toBe(0);
    expect(sellProceeds(2, 130, 1_000, 0.001)).toBe(259_740);
  });
});
