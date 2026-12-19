import {
  act,
  cleanup,
  fireEvent,
  render,
  renderHook,
  screen,
  waitFor,
} from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PriceNotice, PriceSelector, usePriceSource } from "../price-source";
import { useChartSeries } from "@/lib/chart/use-chart-series";
import type { ChartBarsPage } from "@/lib/chart/types";
const mocks = vi.hoisted(() => ({ user: "one", bars: vi.fn() }));
vi.mock("@/integrations/financial-copilot/auth", () => ({
  getStoredAuthenticatedUser: () => ({ tenantId: "test", userId: mocks.user }),
  subscribeToAuthChanges: () => () => {},
}));
vi.mock("@/lib/chart/chart.functions", () => ({ getChartBars: mocks.bars }));
afterEach(() => {
  cleanup();
  localStorage.clear();
  mocks.bars.mockReset();
});
describe("historical price source", () => {
  it("defaults to Close, persists the choice only for the current account", () => {
    function Picker() {
      const { priceSource, setPriceSource } = usePriceSource();
      return <PriceSelector value={priceSource} onChange={setPriceSource} />;
    }
    const first = render(<Picker />);
    const selected = () => screen.getByRole("radio", { checked: true }).textContent;
    expect(selected()).toBe("پایانی");
    fireEvent.click(screen.getByText("آخرین معامله"));
    first.unmount();
    const second = render(<Picker />);
    expect(selected()).toBe("آخرین معامله");
    second.unmount();
    mocks.user = "two";
    render(<Picker />);
    expect(selected()).toBe("پایانی");
  });
  it("explains fallback dates only on Last", () => {
    const page = {
      priceSource: "Last",
      bars: [{ fallbackDates: ["1405/01/30"] }],
    } as ChartBarsPage;
    const { rerender } = render(<PriceNotice page={page} />);
    expect(screen.getByText("۱۴۰۵/۰۱/۳۰")).toBeTruthy();
    rerender(<PriceNotice page={{ ...page, priceSource: "Close" }} />);
    expect(screen.queryByText("۱۴۰۵/۰۱/۳۰")).toBeNull();
  });
  it("discards a late Close response and pages with Last", async () => {
    let finish!: (value: unknown) => void;
    const reply = (priceSource: string) => ({
      kind: "ok",
      page: { priceSource, instrument: { insCode: 1 }, bars: [], version: priceSource },
    });
    mocks.bars
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            finish = resolve;
          }),
      )
      .mockResolvedValue(reply("Last"));
    const { result, rerender } = renderHook(
      ({ source }: { source: "Close" | "Last" }) => useChartSeries("فولاد", "D", "raw", source),
      { initialProps: { source: "Close" as "Close" | "Last" } },
    );
    rerender({ source: "Last" });
    await waitFor(() => expect(result.current.state.status).toBe("ready"));
    await act(async () => finish(reply("Close")));
    expect(result.current.state).toMatchObject({ page: { priceSource: "Last" } });
    await result.current.loadOlder("2026-01-02");
    expect(mocks.bars).toHaveBeenLastCalledWith({
      data: expect.objectContaining({ priceSource: "Last", basis: "raw", before: "2026-01-02" }),
    });
  });
});
