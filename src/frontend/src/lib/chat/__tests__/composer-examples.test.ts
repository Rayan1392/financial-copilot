import { renderHook, act } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  COMPOSER_EXAMPLE_LIMIT,
  DEFAULT_COMPOSER_EXAMPLE,
  composerExamples,
} from "@/lib/chat/composer-examples";
import { useRotatingIndex } from "@/lib/chat/use-rotating-index";
import { catalogFixture } from "./question-catalog-fixture";

describe("composerExamples (Feature 213)", () => {
  it("falls back to the fixed example before the catalog arrives", () => {
    expect(composerExamples(undefined, ["شگل"])).toEqual({
      texts: [DEFAULT_COMPOSER_EXAMPLE],
      fromWatchlist: false,
    });
  });

  it("fills symbol questions with the user's watchlist symbols in turn", () => {
    const examples = composerExamples(catalogFixture, ["شگل", "اخابر"]);
    expect(examples.fromWatchlist).toBe(true);
    expect(examples.texts).toContain("روند فروش ماهانه شگل را نشان بده");
    expect(examples.texts.join(" ")).toContain("اخابر");
    expect(examples.texts.join(" ")).not.toContain("کگهر");
    expect(examples.texts.length).toBeLessThanOrEqual(COMPOSER_EXAMPLE_LIMIT);
  });

  it("uses each question's own example without a watchlist, and never a fund or no-slot question", () => {
    const examples = composerExamples(catalogFixture, []);
    expect(examples.fromWatchlist).toBe(false);
    expect(examples.texts).toContain("روند فروش ماهانه کگهر را نشان بده");
    expect(examples.texts.some((text) => text.includes("اهرم"))).toBe(false);
    expect(examples.texts).not.toContain("رتبه‌بندی گزارش‌های ماهانه را نشان بده");
  });
});

describe("useRotatingIndex", () => {
  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it("steps every interval and wraps around", () => {
    vi.useFakeTimers();
    const { result } = renderHook(() => useRotatingIndex(3, 8000, false));
    expect(result.current).toBe(0);
    act(() => vi.advanceTimersByTime(8000));
    expect(result.current).toBe(1);
    act(() => vi.advanceTimersByTime(16000));
    expect(result.current).toBe(0);
  });

  it("stays put while paused", () => {
    vi.useFakeTimers();
    const { result } = renderHook(() => useRotatingIndex(3, 8000, true));
    act(() => vi.advanceTimersByTime(30000));
    expect(result.current).toBe(0);
  });

  it("does not rotate when the user prefers reduced motion", () => {
    vi.useFakeTimers();
    vi.stubGlobal("matchMedia", (query: string) => ({ matches: query.includes("reduce") }));
    const { result } = renderHook(() => useRotatingIndex(3, 8000, false));
    act(() => vi.advanceTimersByTime(30000));
    expect(result.current).toBe(0);
  });
});
