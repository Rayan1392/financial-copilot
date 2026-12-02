import { act, renderHook, waitFor } from "@testing-library/react";
import { beforeEach, describe, expect, it } from "vitest";
import { useAppColumns } from "@/components/app/use-app-columns";

// Change 174 broker-style-terminal (OQ-268): the terminal route hides the market column and shows history as a rail,
// without changing the saved choice of either column.

const HISTORY_KEY = "sapio-history-sidebar-collapsed";
const MARKET_KEY = "sapio-market-sidebar-collapsed";

describe("useAppColumns", () => {
  beforeEach(() => {
    window.localStorage.clear();
    window.localStorage.setItem(HISTORY_KEY, "false");
    window.localStorage.setItem(MARKET_KEY, "false");
  });

  it("shows history as a rail and hides the market column on the terminal route", async () => {
    const { result } = renderHook(() => useAppColumns(true));
    await waitFor(() => expect(result.current.historyCollapsed).toBe(true));
    expect(result.current.showMarket).toBe(false);

    act(() => result.current.toggleHistory());
    expect(result.current.historyCollapsed).toBe(false);
    act(() => result.current.toggleMarket());

    expect(window.localStorage.getItem(HISTORY_KEY)).toBe("false");
    expect(window.localStorage.getItem(MARKET_KEY)).toBe("false");
  });

  it("returns to the saved columns when the route is left, and forgets the rail opened there", async () => {
    window.localStorage.setItem(HISTORY_KEY, "true");
    const { result, rerender } = renderHook(({ terminal }) => useAppColumns(terminal), {
      initialProps: { terminal: true },
    });
    act(() => result.current.toggleHistory());
    expect(result.current.historyCollapsed).toBe(false);

    rerender({ terminal: false });
    await waitFor(() => expect(result.current.historyCollapsed).toBe(true));
    expect(result.current.showMarket).toBe(true);
    expect(result.current.marketCollapsed).toBe(false);

    rerender({ terminal: true });
    expect(result.current.historyCollapsed).toBe(true);
    expect(window.localStorage.getItem(HISTORY_KEY)).toBe("true");
    expect(window.localStorage.getItem(MARKET_KEY)).toBe("false");
  });

  it("keeps the saved behaviour on every other route", async () => {
    const { result } = renderHook(() => useAppColumns(false));
    await waitFor(() => expect(result.current.showMarket).toBe(true));
    act(() => result.current.toggleMarket());
    expect(window.localStorage.getItem(MARKET_KEY)).toBe("true");
  });
});
