import { hasValue, type LineChoice } from "./import-choices";

// BUG-093 — the admin's line choices of a fund import, kept in this browser per file (SHA-256 of the workbook), so an
// expired preview or a page reload does not lose a long mapping session. A convenience only: storage may be
// unavailable or hold anything, so every read is checked and every failure is ignored.

const PREFIX = "fund-import-choices:";
const MAX_AGE_MS = 14 * 24 * 60 * 60 * 1000;

type Draft = { savedAt: number; choices: Record<string, LineChoice> };

function storage(): Storage | null {
  try {
    return typeof window === "undefined" ? null : window.localStorage;
  } catch {
    return null;
  }
}

function isText(value: unknown): value is string {
  return typeof value === "string";
}

function readChoice(value: unknown): LineChoice | null {
  if (typeof value !== "object" || value === null) return null;
  const item = value as Record<string, unknown>;
  if (item.mode === "none") return { mode: "none" };
  if (item.mode === "link")
    return isText(item.linkedName) ? { mode: "link", linkedName: item.linkedName } : null;
  if (item.mode !== "symbol" || typeof item.instrument !== "object" || item.instrument === null)
    return null;
  const instrument = item.instrument as Record<string, unknown>;
  if (
    !isText(instrument.tradingInstrumentId) ||
    !isText(instrument.symbol) ||
    !isText(instrument.name) ||
    !isText(instrument.isin)
  )
    return null;
  return {
    mode: "symbol",
    instrument: {
      tradingInstrumentId: instrument.tradingInstrumentId,
      symbol: instrument.symbol,
      name: instrument.name,
      isin: instrument.isin,
    },
  };
}

/** Drops drafts older than 14 days, so the storage does not grow with every file ever previewed. */
function pruneOld(store: Storage, now: number) {
  for (let index = store.length - 1; index >= 0; index--) {
    const key = store.key(index);
    if (!key?.startsWith(PREFIX)) continue;
    try {
      const savedAt = (JSON.parse(store.getItem(key) ?? "null") as Partial<Draft> | null)?.savedAt;
      if (typeof savedAt !== "number" || now - savedAt > MAX_AGE_MS) store.removeItem(key);
    } catch {
      store.removeItem(key);
    }
  }
}

/** The saved choices of a file; empty when there are none, they are older than 14 days, or cannot be read. */
export function loadChoiceDraft(fileSha256: string, now = Date.now()): Record<string, LineChoice> {
  const store = storage();
  if (!store || !fileSha256) return {};
  try {
    const raw = store.getItem(PREFIX + fileSha256);
    if (!raw) return {};
    const draft = JSON.parse(raw) as Partial<Draft> | null;
    if (!draft || typeof draft.savedAt !== "number" || now - draft.savedAt > MAX_AGE_MS) return {};
    if (typeof draft.choices !== "object" || draft.choices === null) return {};
    const choices: Record<string, LineChoice> = {};
    for (const [name, value] of Object.entries(draft.choices)) {
      const choice = readChoice(value);
      if (choice && hasValue(choice)) choices[name] = choice;
    }
    return choices;
  } catch {
    return {};
  }
}

/** Saves the choices that carry a value; removes the draft when there is none. */
export function saveChoiceDraft(
  fileSha256: string,
  choices: Record<string, LineChoice>,
  now = Date.now(),
) {
  const store = storage();
  if (!store || !fileSha256) return;
  try {
    const kept = Object.fromEntries(
      Object.entries(choices).filter(([, choice]) => hasValue(choice)),
    );
    if (Object.keys(kept).length === 0) {
      store.removeItem(PREFIX + fileSha256);
      return;
    }
    pruneOld(store, now);
    store.setItem(
      PREFIX + fileSha256,
      JSON.stringify({ savedAt: now, choices: kept } satisfies Draft),
    );
  } catch {
    // Storage is full or unavailable; the import still works, only the draft is not kept.
  }
}

export function clearChoiceDraft(fileSha256: string) {
  try {
    storage()?.removeItem(PREFIX + fileSha256);
  } catch {
    // Nothing to clean up.
  }
}
