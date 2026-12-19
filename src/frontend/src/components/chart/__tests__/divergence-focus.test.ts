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

it("switches between pattern and oscillator focus without losing the cached analysis", () => {
  const page = { version: "one" } as ChartBarsPage;
  const scan = { version: "one" } as ChartFocus["result"];
  const pattern = {
    pattern: { kind: "Top" },
    data: { events: [] },
  } as unknown as import("@/lib/chart/patterns").PatternFocus;
  const { result } = renderHook(() => useDivergenceFocus(page, [], 5));
  act(() => {
    result.current.show({ id: "one" } as ChartFocus["event"], scan, []);
  });
  act(() => {
    result.current.storePatterns(pattern.data);
    result.current.showPattern(pattern);
  });
  expect(result.current.focus).toBe(pattern);
  expect(result.current.cache?.result).toBe(scan);
  act(() => {
    result.current.show({ id: "two" } as ChartFocus["event"], scan, []);
  });
  expect(result.current.focus).not.toBe(pattern);
  expect(result.current.patterns).toBe(pattern.data);
});
