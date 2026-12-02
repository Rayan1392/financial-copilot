import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type {
  PracticeAccount,
  PracticeHistoryKind,
  PracticeOrder,
  PracticePosition,
} from "@/lib/option-practice.functions";
import { positionFigures, sumOf } from "@/lib/option-practice/positions";
import {
  PANEL_TEXT,
  PRACTICE_TEXT,
  TERMINAL_TEXT,
  TICKET_TEXT,
} from "@/lib/option-practice/wording";
import { OptionPracticePage } from "../option-practice/option-practice-page";
import { Signed } from "../option-practice/practice-ui";

// Change 174 broker-style-terminal, group 5: the lower panel of the terminal.

const api = vi.hoisted(() => ({
  getPractice: vi.fn(),
  startPractice: vi.fn(),
  getPracticeQuote: vi.fn(),
  placePracticeOrder: vi.fn(),
  cancelPracticeOrder: vi.fn(),
  requestPracticeExercise: vi.fn(),
  withdrawPracticeExercise: vi.fn(),
  getPracticeHistory: vi.fn(),
  resetPractice: vi.fn(),
  erasePractice: vi.fn(),
  getPracticeUnderlyings: vi.fn(),
  getPracticeChain: vi.fn(),
}));

vi.mock("@/lib/option-practice.functions", () => api);
vi.mock("@/integrations/financial-copilot/auth", () => ({
  getStoredAuthenticatedUser: () => ({ tenantId: "t", userId: "u" }),
  subscribeToAuthChanges: () => () => {},
}));
vi.mock("@tanstack/react-start", () => ({ useServerFn: (fn: unknown) => fn }));

/** Five days to expiry: the reminder shows. Priced at the last processed date, and traded since. */
const held: PracticePosition = {
  id: "p1",
  contractSymbol: "ضمخا9001",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_400,
  contractSize: 1_000,
  expiry: "2026-12-06",
  quantity: 2,
  sellableQuantity: 2,
  cost: 280_280,
  openedOn: "2026-11-28",
  lastPrice: 138,
  lastPriceDate: "2026-11-30",
  value: 276_000,
  exerciseRequested: false,
  exerciseClosed: false,
  latestPrice: 152,
  latestTradingDate: "2026-12-01",
};

/** Bought today: nothing to sell yet, and no price of any kind. */
const unpriced: PracticePosition = {
  ...held,
  id: "p2",
  contractSymbol: "طمخا9002",
  side: "put",
  expiry: "2027-01-30",
  quantity: 1,
  sellableQuantity: 0,
  cost: 50_050,
  openedOn: "2026-12-01",
  lastPrice: null,
  lastPriceDate: null,
  value: null,
  latestPrice: null,
  latestTradingDate: null,
};

const order: PracticeOrder = {
  id: "o1",
  cycle: 1,
  action: "buy",
  contractSymbol: "ضمخا9003",
  underlyingSymbol: "اخابر",
  side: "call",
  strike: 1_500,
  expiry: "2027-01-30",
  quantity: 2,
  limitPrice: 150,
  reserve: 300_300,
  reason: "روند دارایی پایه",
  createdAt: "2026-12-01T06:30:00Z",
  tradingDate: "2026-12-02",
  status: "pending",
  outcome: null,
  sessionCheckedAt: null,
  sessionOutcome: null,
  decidedOn: null,
  fillPrice: null,
  fee: null,
  cancellable: true,
};

const filled: PracticeOrder = {
  ...order,
  id: "o2",
  contractSymbol: "ضمخا9001",
  status: "filled",
  outcome: "filled",
  decidedOn: "2026-11-29",
  fillPrice: 140,
  fee: 280,
  cancellable: null,
};

const account: PracticeAccount = {
  accountId: "a",
  cycle: 1,
  today: "2026-12-01",
  orderTradingDate: "2026-12-02",
  cash: 999_669_670,
  reserved: 300_300,
  freeCash: 999_369_370,
  lastProcessedDate: "2026-11-30",
  positionsValue: 276_000,
  positions: [held, unpriced],
  pendingOrders: [order],
  decidedOrders: [],
  records: [
    {
      date: "2026-11-30",
      cycle: 1,
      cash: 999_669_670,
      positionsValue: 276_000,
      positionsNotCurrent: 0,
    },
  ],
  nextResetAt: null,
  resetAllowed: true,
  sessionCheckOn: true,
  endOfDayOn: true,
  tradeFeeRate: 0.001,
};

const emptyPage = (kind: PracticeHistoryKind) => ({
  kind,
  orders: [],
  events: [],
  ledger: [],
  records: [],
  next: null,
});

function renderTerminal() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <OptionPracticePage layout="terminal" />
    </QueryClientProvider>,
  );
}

/** The whole page with its panels renders slowly in jsdom. */
const panel = () => screen.findByRole("region", { name: PANEL_TEXT.tabs }, { timeout: 5_000 });
const tab = (name: RegExp | string) => screen.getByRole("tab", { name });
const historyKinds = () =>
  api.getPracticeHistory.mock.calls.map(([call]) => (call as { data: { kind: string } }).data.kind);

beforeEach(() => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  );
  Object.values(api).forEach((fn) => fn.mockReset());
  api.getPractice.mockResolvedValue({ ok: true, value: account });
  api.getPracticeUnderlyings.mockResolvedValue({
    ok: true,
    value: { symbols: [], suggested: null },
  });
  api.getPracticeQuote.mockReturnValue(new Promise(() => {}));
  api.getPracticeHistory.mockImplementation(
    async ({ data }: { data: { kind: PracticeHistoryKind } }) => {
      const page = emptyPage(data.kind);
      switch (data.kind) {
        case "trades":
          return { ok: true, value: { ...page, orders: [filled] } };
        case "orders":
          return { ok: true, value: { ...page, orders: [filled] } };
        case "ledger":
          return {
            ok: true,
            value: {
              ...page,
              ledger: [
                {
                  sequence: 2,
                  cycle: 1,
                  date: "2026-11-29",
                  kind: "buy",
                  amount: -280_280,
                  balanceAfter: 999_719_720,
                },
              ],
            },
          };
        case "records":
          return {
            ok: true,
            value: {
              ...page,
              records: [
                {
                  date: "2026-11-30",
                  cycle: 1,
                  cash: 999_669_670,
                  positionsValue: 276_000,
                  positionsNotCurrent: 1,
                },
              ],
            },
          };
        default:
          return { ok: true, value: page };
      }
    },
  );
});

afterEach(() => vi.unstubAllGlobals());

describe("lower panel tabs", () => {
  it("names six tabs, selects with the arrow keys of RTL, and loads a history only when its tab is first opened", async () => {
    renderTerminal();
    const tabs = within(await panel()).getAllByRole("tab");
    expect(tabs.map((item) => item.textContent)).toEqual([
      `${PANEL_TEXT.positions} (۲)`,
      `${PANEL_TEXT.orders} (۱)`,
      PANEL_TEXT.ledger,
      PANEL_TEXT.trades,
      PANEL_TEXT.records,
      PANEL_TEXT.events,
    ]);
    expect(tabs.map((item) => item.getAttribute("tabindex"))).toEqual([
      "0",
      "-1",
      "-1",
      "-1",
      "-1",
      "-1",
    ]);
    expect(api.getPracticeHistory).not.toHaveBeenCalled();

    // The next tab is on the left in RTL; Home and End jump; the ends wrap.
    fireEvent.keyDown(tabs[0], { key: "ArrowLeft" });
    expect(tab(/^سفارش‌ها/).getAttribute("aria-selected")).toBe("true");
    expect(document.activeElement).toBe(tab(/^سفارش‌ها/));
    fireEvent.keyDown(document.activeElement!, { key: "End" });
    expect(document.activeElement).toBe(tab(PANEL_TEXT.events));
    fireEvent.keyDown(document.activeElement!, { key: "ArrowLeft" });
    expect(document.activeElement).toBe(tab(/^موقعیت‌های باز/));
    fireEvent.keyDown(document.activeElement!, { key: "ArrowRight" });
    expect(document.activeElement).toBe(tab(PANEL_TEXT.events));
    expect(historyKinds()).toEqual(["events"]);

    fireEvent.click(tab(PANEL_TEXT.trades));
    const trades = await screen.findByRole("table", { name: PANEL_TEXT.trades });
    const [, row] = within(trades).getAllByRole("row");
    expect(within(row).getByRole("rowheader").textContent).toBe("۱۴۰۵/۰۹/۰۸");
    expect(row.textContent).toContain("۱۴۰ ریال");
    expect(row.textContent).toContain("۲۸۰ ریال");
    // Going back and forth loads nothing again.
    fireEvent.click(tab(/^موقعیت‌های باز/));
    fireEvent.click(tab(PANEL_TEXT.trades));
    expect(historyKinds()).toEqual(["events", "trades"]);
    expect(screen.getByRole("tabpanel", { name: PANEL_TEXT.trades }).hidden).toBe(false);
    const events = document.getElementById(tab(PANEL_TEXT.events).getAttribute("aria-controls")!);
    expect(events?.hidden).toBe(true);
  });

  it("shows the ledger and the days as tables with row and column headers", async () => {
    renderTerminal();
    await panel();
    fireEvent.click(tab(PANEL_TEXT.ledger));
    const ledger = await screen.findByRole("table", { name: PANEL_TEXT.ledger });
    const [head, entry] = within(ledger).getAllByRole("row");
    expect(
      within(head)
        .getAllByRole("columnheader")
        .map((cell) => cell.textContent),
    ).toEqual([
      PANEL_TEXT.date,
      PANEL_TEXT.kind,
      PANEL_TEXT.amount,
      PANEL_TEXT.balanceAfter,
      PANEL_TEXT.cycle,
    ]);
    expect(entry.textContent).toContain("−۲۸۰٬۲۸۰ ریال");
    expect(entry.textContent).toContain("۹۹۹٬۷۱۹٬۷۲۰ ریال");

    fireEvent.click(tab(PANEL_TEXT.records));
    const days = await screen.findByRole("table", { name: PANEL_TEXT.records });
    const [, record] = within(days).getAllByRole("row");
    expect(within(record).getByRole("rowheader").textContent).toBe("۱۴۰۵/۰۹/۰۹");
    expect(record.textContent).toContain("۹۹۹٬۹۴۵٬۶۷۰ ریال");
  });
});

describe("open positions", () => {
  it("shows average price, both values, the estimate with its date, and sums only over known values", async () => {
    renderTerminal();
    const table = await screen.findByRole(
      "table",
      { name: PANEL_TEXT.positions },
      { timeout: 5_000 },
    );
    expect(
      within(table)
        .getAllByRole("columnheader")
        .map((cell) => cell.textContent),
    ).toEqual([
      PANEL_TEXT.contract,
      PANEL_TEXT.contracts,
      PANEL_TEXT.averagePrice,
      PANEL_TEXT.latestTrade,
      PANEL_TEXT.value,
      PANEL_TEXT.profit,
      PANEL_TEXT.estimate,
      PANEL_TEXT.actions,
    ]);
    const row = within(table)
      .getByRole("rowheader", { name: /ضمخا9001/ })
      .closest("tr")!;
    const cells = within(row).getAllByRole("cell");
    expect(cells.map((cell) => cell.textContent)).toEqual([
      "۲",
      "۱۴۰٫۱۴",
      "۱۵۲۱۴۰۵/۰۹/۱۰",
      "۲۷۶٬۰۰۰ ریال",
      "−۴٬۲۸۰ ریال",
      // 2 × 1,000 × 152 − fee 304 − cost 280,280.
      "+۲۳٬۴۱۶ ریال" + `${PANEL_TEXT.priceOf} ۱۴۰۵/۰۹/۱۰`,
      PANEL_TEXT.close,
    ]);

    const unpricedRow = within(table)
      .getByRole("rowheader", { name: /طمخا9002/ })
      .closest("tr")!;
    expect(
      within(unpricedRow)
        .getAllByRole("cell")
        .slice(2, 6)
        .map((cell) => cell.textContent),
    ).toEqual(["—", "—", "—", "—"]);

    const sum = within(table).getByRole("rowheader", { name: PANEL_TEXT.sum }).closest("tr")!;
    const left = `۱ ${PANEL_TEXT.leftOut}`;
    expect(
      within(sum)
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual([`۲۷۶٬۰۰۰ ریال${left}`, `−۴٬۲۸۰ ریال${left}`, `+۲۳٬۴۱۶ ریال${left}`, ""]);
    // The estimate is in no balance: the strip's total is the last record's.
    expect(screen.getByText(PANEL_TEXT.estimateNote)).toBeTruthy();
    const strip = screen.getByRole("region", { name: "موجودی مجازی" });
    expect(within(strip).getByText(TERMINAL_TEXT.total).nextElementSibling?.textContent).toBe(
      "۹۹۹٬۹۴۵٬۶۷۰ ریال",
    );
  });

  it("keeps the reminder, the missing price, the exercise request and why nothing can be sold in the rows", async () => {
    renderTerminal();
    const table = await screen.findByRole(
      "table",
      { name: PANEL_TEXT.positions },
      { timeout: 5_000 },
    );
    expect(within(table).getByText(PRACTICE_TEXT.lapses)).toBeTruthy();
    expect(within(table).getAllByRole("button", { name: "ثبت درخواست اعمال" })).toHaveLength(2);
    expect(within(table).getByText(PRACTICE_TEXT.noPrice)).toBeTruthy();
    expect(within(table).getByText(PRACTICE_TEXT.nothingSellable)).toBeTruthy();
    expect(within(table).getByText(PANEL_TEXT.notSellable)).toBeTruthy();
    expect(
      within(table).queryByRole("button", { name: `${PANEL_TEXT.close} طمخا9002` }),
    ).toBeNull();
  });

  it("opens the sell ticket with the sellable quantity from «بستن موقعیت», sends nothing, and returns the focus", async () => {
    renderTerminal();
    const close = await screen.findByRole(
      "button",
      { name: `${PANEL_TEXT.close} ضمخا9001` },
      { timeout: 5_000 },
    );
    close.focus();
    fireEvent.click(close);
    const ticket = await screen.findByRole("region", {
      name: `${TICKET_TEXT.sellTitle} ضمخا9001`,
    });
    expect(
      (within(ticket).getByLabelText(TICKET_TEXT.sellQuantity) as HTMLInputElement).value,
    ).toBe("2");
    expect(screen.getByRole("region", { name: PANEL_TEXT.tabs }).contains(ticket)).toBe(false);
    expect(api.placePracticeOrder).not.toHaveBeenCalled();
    fireEvent.keyDown(ticket, { key: "Escape" });
    expect(screen.queryByRole("region", { name: `${TICKET_TEXT.sellTitle} ضمخا9001` })).toBeNull();
    expect(document.activeElement).toBe(close);
  });
});

describe("orders tab", () => {
  it("shows active orders with reserve, reason and cancel, and loads the results only when asked", async () => {
    renderTerminal();
    await panel();
    fireEvent.click(tab(/^سفارش‌ها/));
    const orders = screen.getByRole("tabpanel", { name: /^سفارش‌ها/ });
    expect(within(orders).getByText(/کنار گذاشته برای این سفارش/).textContent).toContain(
      "۳۰۰٬۳۰۰ ریال",
    );
    expect(within(orders).getByText(/روند دارایی پایه/)).toBeTruthy();
    expect(within(orders).getByRole("button", { name: "لغو سفارش خرید ضمخا9003" })).toBeTruthy();
    expect(api.getPracticeHistory).not.toHaveBeenCalled();

    fireEvent.click(within(orders).getByRole("button", { name: PANEL_TEXT.results }));
    expect(await within(orders).findByText(/خرید ۲ قرارداد ضمخا9001/)).toBeTruthy();
    expect(historyKinds()).toEqual(["orders"]);
    expect(
      within(orders).getByRole("button", { name: PANEL_TEXT.results }).getAttribute("aria-pressed"),
    ).toBe("true");
  });
});

describe("settings dialog", () => {
  it("opens reset, erase and the limits from a standing button and closes with «بستن»", async () => {
    renderTerminal();
    await panel();
    fireEvent.click(screen.getByRole("button", { name: PANEL_TEXT.settings }));
    const dialog = await screen.findByRole("dialog", { name: PANEL_TEXT.settingsTitle });
    expect(within(dialog).getByRole("region", { name: "محدودیت‌های شبیه‌سازی" })).toBeTruthy();
    expect(within(dialog).getByRole("button", { name: "شروع دوباره" })).toBeTruthy();
    expect(within(dialog).getByRole("button", { name: "پاک کردن همیشگی" })).toBeTruthy();
    fireEvent.click(within(dialog).getByRole("button", { name: PANEL_TEXT.closeDialog }));
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});

describe("narrow layout (D4)", () => {
  function renderPhone(width: number) {
    vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(width);
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return render(
      <QueryClientProvider client={client}>
        <OptionPracticePage />
      </QueryClientProvider>,
    );
  }
  const figure = (scope: ReturnType<typeof within>, label: string) =>
    scope.getByText(label).nextElementSibling?.textContent;

  afterEach(() => vi.restoreAllMocks());

  it("shows each position below 640px as a card with the table's figures, then a card of the sums", async () => {
    renderPhone(375);
    fireEvent.click(await screen.findByRole("tab", { name: /^موقعیت‌ها/ }));
    const list = await screen.findByRole("list", { name: PANEL_TEXT.positions });
    expect(screen.queryByRole("table", { name: PANEL_TEXT.positions })).toBeNull();
    const [first, second, sum] = within(list)
      .getAllByRole("listitem")
      .map((item) => within(item));
    expect(first.getByRole("heading", { level: 3 }).textContent).toContain("ضمخا9001");
    expect(figure(first, PANEL_TEXT.contracts)).toBe("۲");
    expect(figure(first, PANEL_TEXT.averagePrice)).toBe("۱۴۰٫۱۴");
    expect(figure(first, PANEL_TEXT.value)).toBe("۲۷۶٬۰۰۰ ریال");
    expect(figure(first, PANEL_TEXT.profit)).toBe("−۴٬۲۸۰ ریال");
    expect(first.getByRole("button", { name: `${PANEL_TEXT.close} ضمخا9001` })).toBeTruthy();
    expect(figure(second, PANEL_TEXT.value)).toBe("—");
    expect(second.getByText(PANEL_TEXT.notSellable)).toBeTruthy();
    expect(sum.getByRole("heading", { level: 3 }).textContent).toBe(PANEL_TEXT.sum);
    expect(figure(sum, PANEL_TEXT.profit)).toBe(`−۴٬۲۸۰ ریال۱ ${PANEL_TEXT.leftOut}`);
  });

  it("keeps the tables from 640px up", async () => {
    renderPhone(700);
    fireEvent.click(await screen.findByRole("tab", { name: /^موقعیت‌ها/ }));
    expect(await screen.findByRole("table", { name: PANEL_TEXT.positions })).toBeTruthy();
  });

  it("keeps a hidden part as cards, so going back shows no flash of a table", async () => {
    const observers: ((entries: unknown[]) => void)[] = [];
    vi.stubGlobal(
      "ResizeObserver",
      class {
        constructor(callback: (entries: unknown[]) => void) {
          observers.push(callback);
        }
        observe() {}
        unobserve() {}
        disconnect() {}
      },
    );
    // A hidden element has no width in a browser.
    vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockImplementation(function (
      this: HTMLElement,
    ) {
      return this.closest("[hidden]") ? 0 : 375;
    });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={client}>
        <OptionPracticePage />
      </QueryClientProvider>,
    );
    fireEvent.click(await screen.findByRole("tab", { name: PANEL_TEXT.more }));
    const parts = await screen.findByRole("group", { name: PANEL_TEXT.more });
    fireEvent.click(within(parts).getByRole("button", { name: PANEL_TEXT.ledger }));
    await screen.findByText(/۹۹۹٬۷۱۹٬۷۲۰/);
    fireEvent.click(within(parts).getByRole("button", { name: PANEL_TEXT.records }));
    await screen.findByText(/۱٬۰۰۰٬۰۰۰٬۰۰۰|۹۹۹٬۹۴۵٬۶۷۰/);
    act(() => observers.forEach((callback) => callback([])));
    expect(document.querySelector("table")).toBeNull();
  });

  it("puts the ledger, trades, days and events under «بیشتر», each read when first chosen", async () => {
    renderPhone(375);
    fireEvent.click(await screen.findByRole("tab", { name: PANEL_TEXT.more }));
    const parts = await screen.findByRole("group", { name: PANEL_TEXT.more });
    expect(
      within(parts)
        .getAllByRole("button")
        .map((part) => part.textContent),
    ).toEqual([PANEL_TEXT.ledger, PANEL_TEXT.trades, PANEL_TEXT.records, PANEL_TEXT.events]);
    expect(historyKinds()).toEqual([]);
    fireEvent.click(within(parts).getByRole("button", { name: PANEL_TEXT.ledger }));
    expect(await screen.findByText(/۹۹۹٬۷۱۹٬۷۲۰/)).toBeTruthy();
    // A list on the phone, not a table.
    expect(screen.queryByRole("table")).toBeNull();
    expect(historyKinds()).toEqual(["ledger"]);
    expect(
      within(parts).getByRole("button", { name: PANEL_TEXT.ledger }).getAttribute("aria-pressed"),
    ).toBe("true");
  });
});

describe("profit and loss (OQ-266, amends D10 of 174)", () => {
  it("carries the sign and a colour, the same size and weight for both, and nothing for zero", () => {
    const { container } = render(
      <p>
        <Signed amount={4_280} />
        <Signed amount={-4_280} />
        <Signed amount={0} />
      </p>,
    );
    const [gain, loss, zero] = Array.from(container.querySelectorAll("p > span"));
    expect([gain.textContent, loss.textContent, zero.textContent]).toEqual([
      "+۴٬۲۸۰ ریال",
      "−۴٬۲۸۰ ریال",
      "۰ ریال",
    ]);
    expect([gain.className, loss.className, zero.className]).toEqual([
      "gain-text",
      "loss-text",
      "",
    ]);
  });

  it("works out the row figures and the sums", () => {
    const figures = positionFigures(held, 0.001);
    expect(figures).toEqual({
      averagePrice: 140.14,
      value: 276_000,
      profit: -4_280,
      estimate: 23_416,
    });
    expect(positionFigures(unpriced, 0.001)).toMatchObject({
      value: null,
      profit: null,
      estimate: null,
    });
    expect(sumOf([1, null, 2])).toEqual({ total: 3, leftOut: 1 });
    expect(sumOf([null])).toEqual({ total: null, leftOut: 1 });
  });
});
