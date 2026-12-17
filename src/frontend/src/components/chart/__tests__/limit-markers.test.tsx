import { act, renderHook } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { useLimitMarkers } from "../use-limit-markers";

afterEach(() => {
  vi.restoreAllMocks();
  localStorage.clear();
});

it("defaults to visible, ignores corrupt data and remembers both settings", () => {
  localStorage.setItem("sapio.chart.limitMarkers.v1", "invalid");
  const first = renderHook(useLimitMarkers);
  expect(first.result.current.showLimits).toBe(true);
  act(() => first.result.current.setShowLimits(false));
  expect(first.result.current.showLimits).toBe(false);
  first.unmount();
  const next = renderHook(useLimitMarkers);
  expect(next.result.current.showLimits).toBe(false);
  act(() => next.result.current.setShowLimits(true));
  next.unmount();
  expect(renderHook(useLimitMarkers).result.current.showLimits).toBe(true);
});

it("keeps the session choice when saving is blocked", () => {
  vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => {
    throw new Error("storage blocked");
  });
  const first = renderHook(useLimitMarkers);
  act(() => first.result.current.setShowLimits(false));
  first.unmount();
  expect(renderHook(useLimitMarkers).result.current.showLimits).toBe(false);
});
