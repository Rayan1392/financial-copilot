import { renderHook, act } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { useDivergenceFocus } from "../use-divergence-focus";
import type { ChartBarsPage } from "@/lib/chart/types";
import type { ChartFocus } from "@/lib/chart/divergences";

it("requires consent before borrowing a pane and clears focus on revision change", () => {
  const page = { version: "one" } as ChartBarsPage;
  const indicator = { uid: "custom", id: "rsi" as const, visible: true, params: { length: 24 } };
  const scan = { version: "one" } as ChartFocus["result"];
  const event = { id: "signal" } as ChartFocus["event"];
  const { result, rerender } = renderHook(
    (p: ChartBarsPage) => useDivergenceFocus(p, [indicator], 1),
    { initialProps: page },
  );
  const confirm = vi.spyOn(window, "confirm").mockReturnValueOnce(false).mockReturnValueOnce(true);
  try {
    act(() => {
      expect(result.current.show(event, scan, ["RSI"])).toBe(false);
    });
    expect(result.current.focus).toBeUndefined();
    act(() => {
      result.current.show(event, scan, ["RSI"]);
    });
    expect(result.current.focus?.swap).toBe("custom");
    expect(indicator.params.length).toBe(24);
    act(() => result.current.close());
    expect(result.current.cache?.result).toBe(scan);
    rerender({ ...page, version: "two" });
    expect(result.current.cache).toBeUndefined();
    expect(result.current.show(event, scan, [])).toBe(false);
  } finally {
    confirm.mockRestore();
  }
});
