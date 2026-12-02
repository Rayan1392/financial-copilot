import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { PracticeChain, PracticeChainContract } from "@/lib/option-practice.functions";
import { CHAIN_TEXT, failureText } from "@/lib/option-practice/wording";
import { defaultUnderlying, sameSymbol } from "@/lib/option-practice/chain";
import { PracticeChainSection } from "../option-practice/practice-chain";

// Change 174 broker-style-terminal, group 1: the read-only two-sided chain.

const api = vi.hoisted(() => ({
  getPracticeUnderlyings: vi.fn(),
  getPracticeChain: vi.fn(),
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

function renderChain(held: string[] = []) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <PracticeChainSection today="2026-12-01" heldUnderlyings={held} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  Object.values(api).forEach((fn) => fn.mockReset());
  localStorage.clear();
  api.getPracticeUnderlyings.mockResolvedValue({
    ok: true,
    value: { symbols: ["اخابر", "فملي"], suggested: "فملي" },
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
    const [first, second] = within(table).getAllByRole("row").slice(2);
    const strike = within(first).getByRole("rowheader");
    expect(strike.textContent).toBe("۱٬۴۰۰");
    const cells = within(first).getAllByRole("cell");
    // Calls first (the right side in RTL), puts mirrored after the strike.
    expect(cells[0].textContent).toBe("ضمخا9001");
    expect(cells[cells.length - 1].textContent).toBe("طمخا9001");
    expect(within(second).getByRole("rowheader").textContent).toContain(CHAIN_TEXT.atTheMoney);
  });

  it("writes a missing figure as a dash, never as zero", async () => {
    renderChain();
    const table = await screen.findByRole("table");
    const cells = within(within(table).getAllByRole("row")[2]).getAllByRole("cell");
    // Put side: theoretical, ask, bid, change, last, symbol.
    expect(cells.slice(6).map((cell) => cell.textContent)).toEqual([
      "—",
      "۱۲۱",
      "۱۱۹",
      "—",
      "—",
      "طمخا9001",
    ]);
    // An absent side is empty, not zeros.
    const empty = within(within(table).getAllByRole("row")[3]).getAllByRole("cell").slice(6);
    expect(empty.every((cell) => cell.textContent === "")).toBe(true);
  });

  it("shows the time of the book and says when the figures are missing", async () => {
    api.getPracticeChain.mockResolvedValue({
      ok: true,
      value: { ...chain, figuresAvailable: false },
    });
    renderChain();
    await screen.findByRole("table");
    expect(screen.getByText(/^دفتر سفارش: /)).toBeTruthy();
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
      fireEvent.change(await screen.findByLabelText(CHAIN_TEXT.underlying), {
        target: { value: "اخابر" },
      });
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
    fireEvent.change(screen.getByLabelText(CHAIN_TEXT.underlying), { target: { value: "اخابر" } });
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

  it("compares symbols across Arabic and Persian letter forms", () => {
    expect(sameSymbol("فملي", "فملی")).toBe(true);
    expect(sameSymbol("كاوه", "کاوه")).toBe(true);
    expect(sameSymbol("اخابر", "خودرو")).toBe(false);
  });
});
