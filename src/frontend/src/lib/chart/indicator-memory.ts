/**
 * Feature 215 C1 task 4.5: the chart remembers the user's indicators on this device until C2 brings saved charts.
 * Stored under a versioned key; anything unreadable falls back to the default set (Gate B: MA 20/50/200, volume, RSI).
 */
import type { ActiveIndicator } from "./adapter";
import { INDICATORS, isIndicatorId, indicatorSpec, normalizeParams } from "./indicators/catalog";

export const INDICATOR_MEMORY_KEY = "sapio.chart.indicators.v1";

let counter = 0;
export function newIndicatorUid(): string {
  counter += 1;
  return `${Date.now().toString(36)}${counter.toString(36)}${Math.random().toString(36).slice(2, 6)}`;
}

export function defaultIndicators(): ActiveIndicator[] {
  return [
    { uid: "ma20", id: "sma", params: { period: 20 }, visible: true },
    { uid: "ma50", id: "sma", params: { period: 50 }, visible: true },
    { uid: "ma200", id: "sma", params: { period: 200 }, visible: true },
    { uid: "vol", id: "volume", params: {}, visible: true },
    { uid: "rsi", id: "rsi", params: { period: 14 }, visible: true },
  ];
}

/** Keeps only well-formed entries for known indicators, with clamped parameters. */
export function parseIndicators(raw: unknown): ActiveIndicator[] | null {
  if (!Array.isArray(raw)) return null;
  const seen = new Set<string>();
  const result: ActiveIndicator[] = [];
  for (const item of raw) {
    if (!item || typeof item !== "object") continue;
    const { uid, id, params, visible } = item as Record<string, unknown>;
    if (
      typeof uid !== "string" ||
      !uid ||
      seen.has(uid) ||
      typeof id !== "string" ||
      !isIndicatorId(id)
    )
      continue;
    seen.add(uid);
    result.push({
      uid,
      id,
      params: normalizeParams(indicatorSpec(id), (params ?? {}) as Record<string, number>),
      visible: visible !== false,
    });
  }
  return result.length <= INDICATORS.length * 4 ? result : result.slice(0, INDICATORS.length * 4);
}

export function loadIndicators(
  storage: Pick<Storage, "getItem"> | null = safeStorage(),
): ActiveIndicator[] {
  try {
    const text = storage?.getItem(INDICATOR_MEMORY_KEY);
    if (!text) return defaultIndicators();
    return parseIndicators(JSON.parse(text)) ?? defaultIndicators();
  } catch {
    return defaultIndicators();
  }
}

export function saveIndicators(
  list: ActiveIndicator[],
  storage: Pick<Storage, "setItem"> | null = safeStorage(),
) {
  try {
    storage?.setItem(INDICATOR_MEMORY_KEY, JSON.stringify(list));
  } catch {
    // Storage full or blocked (private mode): the choice lasts for this page view only.
  }
}

function safeStorage(): Storage | null {
  try {
    return typeof window === "undefined" ? null : window.localStorage;
  } catch {
    return null;
  }
}

/** Indicator panes in use (volume and oscillators), for the 5 (phone) / 8 (desktop) limit. */
export function paneCount(list: ActiveIndicator[]): number {
  return list.filter((item) => indicatorSpec(item.id).placement === "pane").length;
}
