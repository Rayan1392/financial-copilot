import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { PracticeAccount } from "@/lib/option-practice.functions";
import { PANEL_TEXT, PRACTICE_LABEL, TERMINAL_TEXT } from "@/lib/option-practice/wording";
import { OptionPracticePage } from "../option-practice/option-practice-page";

// Change 174 broker-style-terminal, groups 3 and 6: the frame of the desktop page and its narrow layout.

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

const account: PracticeAccount = {
  accountId: "a",
  cycle: 1,
  today: "2026-12-01",
  orderTradingDate: "2026-12-02",
  cash: 1_000_000_000,
  reserved: 300_300,
  freeCash: 999_699_700,
  lastProcessedDate: "2026-11-30",
  positionsValue: 276_000,
  positions: [],
  pendingOrders: [],
  decidedOrders: [],
  records: [
    {
      date: "2026-11-30",
      cycle: 1,
      cash: 999_000_000,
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

const chainCall = {
  symbol: "ضمخا9001",
  side: "call" as const,
  strike: 1_400,
  contractSize: 1_000,
  lastPrice: 120,
  lastChangePercent: null,
  closingPrice: null,
  closingChangePercent: null,
  sessionDate: "2026-12-01",
  bid: 119,
  bidDepth: 10,
  ask: 121,
  askDepth: 8,
  openInterest: null,
  theoreticalValue: null,
  impliedVolatility: null,
};

function renderPage(layout: "terminal" | "phone") {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <OptionPracticePage layout={layout} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  // The divider's library measures its panels; jsdom has no ResizeObserver.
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
  api.getPracticeHistory.mockResolvedValue({
    ok: true,
    value: { kind: "ledger", orders: [], events: [], ledger: [], records: [], next: null },
  });
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe("terminal frame", () => {
  it("shows the label, the balance strip with the judging date, and a divider between chain and lower part", async () => {
    renderPage("terminal");
    const strip = await screen.findByRole("region", { name: "موجودی مجازی" });
    expect(screen.getByText(PRACTICE_LABEL)).toBeTruthy();
    const figure = (label: string) =>
      within(strip).getByText(label).nextElementSibling?.textContent ?? "";
    expect(figure(TERMINAL_TEXT.freeCash)).toContain("۹۹۹٬۶۹۹٬۷۰۰");
    expect(figure(TERMINAL_TEXT.reserved)).toContain("۳۰۰٬۳۰۰");
    expect(figure(TERMINAL_TEXT.total)).toContain("۹۹۹٬۲۷۶٬۰۰۰");
    expect(figure(TERMINAL_TEXT.judgingDate)).toBe("۱۴۰۵/۰۹/۱۱");

    const divider = screen.getByRole("separator", { name: TERMINAL_TEXT.divider });
    expect(divider.getAttribute("tabindex")).toBe("0");
    // The chain comes before the divider and the lower part after it.
    const chain = screen.getByRole("region", { name: "زنجیرهٔ اختیار معامله" });
    expect(chain.compareDocumentPosition(divider) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(
      divider.compareDocumentPosition(screen.getByRole("region", { name: PANEL_TEXT.tabs })) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    // Settings and limits are one click away, in a dialog (requirement 24).
    expect(screen.queryByRole("region", { name: "محدودیت‌های شبیه‌سازی" })).toBeNull();
    // Orders come from the chain's ticket; the slice 1 symbol form is gone (the chain's search finds a contract).
    expect(screen.queryByLabelText("نماد قرارداد")).toBeNull();
    expect(screen.queryByRole("tablist", { name: PANEL_TEXT.narrowTabs })).toBeNull();
  });

  it("opens the ticket in its own column beside the chain and the lower part, and keeps it there", async () => {
    api.getPracticeUnderlyings.mockResolvedValue({
      ok: true,
      value: { symbols: ["اخابر"], suggested: "اخابر" },
    });
    api.getPracticeChain.mockResolvedValue({
      ok: true,
      value: {
        underlyingSymbol: "اخابر",
        underlyingPrice: 1_480,
        underlyingTradingDate: "2026-12-01",
        underlyingChangePercent: null,
        expiry: "2026-12-09",
        expiries: ["2026-12-09"],
        atTheMoneyStrike: 1_400,
        rows: [{ strike: 1_400, call: chainCall, put: null }],
        orderBookObservedAt: null,
        figuresAvailable: true,
        computedAt: "2026-12-01T08:01:00Z",
      },
    });
    api.getPracticeQuote.mockReturnValue(new Promise(() => {}));
    renderPage("terminal");
    // The whole page with its panels renders slowly in jsdom.
    fireEvent.click(
      await screen.findByRole("button", { name: "خرید ضمخا9001" }, { timeout: 5_000 }),
    );
    const ticket = await screen.findByRole("region", { name: "خرید مجازی ضمخا9001" });
    const chain = screen.getByRole("region", { name: "زنجیرهٔ اختیار معامله" });
    expect(chain.contains(ticket)).toBe(false);
    expect(screen.getByRole("region", { name: PANEL_TEXT.tabs }).contains(ticket)).toBe(false);
    expect(
      screen.getByRole("separator").compareDocumentPosition(ticket) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
    fireEvent.click(within(ticket).getByRole("button", { name: "بستن" }));
    expect(screen.queryByRole("region", { name: "خرید مجازی ضمخا9001" })).toBeNull();
  });

  it("shows the phone route as tabs without a divider", async () => {
    renderPage("phone");
    const tabs = await screen.findByRole("tablist", { name: PANEL_TEXT.narrowTabs });
    expect(
      within(tabs)
        .getAllByRole("tab")
        .map((tab) => tab.textContent),
    ).toEqual([
      PANEL_TEXT.chain,
      `${PANEL_TEXT.positionsShort} (۰)`,
      `${PANEL_TEXT.orders} (۰)`,
      PANEL_TEXT.more,
    ]);
    await screen.findByRole("region", { name: "زنجیرهٔ اختیار معامله" });
    expect(screen.queryByRole("separator")).toBeNull();
    expect(screen.getByRole("region", { name: "موجودی مجازی" })).toBeTruthy();
  });

  it.each([
    [900, true],
    [1023, true],
    [1024, false],
    [1440, false],
  ])("is the narrow layout at %ipx of content width: %s", async (width, narrow) => {
    vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockReturnValue(width);
    renderPage("terminal");
    await screen.findByRole("region", { name: "موجودی مجازی" });
    expect(screen.queryByRole("tablist", { name: PANEL_TEXT.narrowTabs }) !== null).toBe(narrow);
    expect(screen.queryByRole("separator") === null).toBe(narrow);
  });

  it("keeps a half-written ticket when the window narrows past 1024px", async () => {
    let width = 1280;
    vi.spyOn(HTMLElement.prototype, "clientWidth", "get").mockImplementation(() => width);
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
    api.getPracticeUnderlyings.mockResolvedValue({
      ok: true,
      value: { symbols: ["اخابر"], suggested: "اخابر" },
    });
    api.getPracticeChain.mockResolvedValue({
      ok: true,
      value: {
        underlyingSymbol: "اخابر",
        underlyingPrice: 1_480,
        underlyingTradingDate: "2026-12-01",
        underlyingChangePercent: null,
        expiry: "2026-12-09",
        expiries: ["2026-12-09"],
        atTheMoneyStrike: 1_400,
        rows: [{ strike: 1_400, call: chainCall, put: null }],
        orderBookObservedAt: null,
        figuresAvailable: true,
        computedAt: "2026-12-01T08:01:00Z",
      },
    });
    api.getPracticeQuote.mockReturnValue(new Promise(() => {}));
    renderPage("terminal");
    fireEvent.click(
      await screen.findByRole("button", { name: "خرید ضمخا9001" }, { timeout: 5_000 }),
    );
    expect(await screen.findByRole("region", { name: "خرید مجازی ضمخا9001" })).toBeTruthy();
    expect(screen.queryByRole("dialog")).toBeNull();
    width = 800;
    act(() => observers.forEach((callback) => callback([])));
    // The same ticket, now in the bottom sheet.
    expect(await screen.findByRole("dialog", { name: "خرید مجازی ضمخا9001" })).toBeTruthy();
    // Behind the modal sheet, the page is the narrow layout.
    expect(screen.getByRole("tablist", { name: PANEL_TEXT.narrowTabs, hidden: true })).toBeTruthy();
  });
});
