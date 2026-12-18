import { afterEach, expect, it, vi } from "vitest";
import { LayoutWriter, type LayoutDoc, type Update } from "../layout-writer";
const doc: LayoutDoc = { version: 1, indicators: [], items: [], hidden: false };
afterEach(() => {
  vi.useRealTimers();
});
it("coalesces edits and waits a second", async () => {
  vi.useFakeTimers();
  const send = vi.fn(async (u: Update) => ({ revision: 1, id: u.id }));
  const w = new LayoutWriter({ revision: 0 }, send, vi.fn());
  w.edit(doc);
  await vi.advanceTimersByTimeAsync(500);
  w.edit({ ...doc, hidden: true });
  await vi.advanceTimersByTimeAsync(999);
  expect(send).not.toHaveBeenCalled();
  await vi.advanceTimersByTimeAsync(1);
  expect(send).toHaveBeenCalledOnce();
  expect(send.mock.calls[0][0].document.hidden).toBe(true);
  expect(w.dirty).toBe(false);
});
it("serializes writes against the acknowledged revision", async () => {
  const send = vi.fn(async (u: Update) => ({ revision: u.revision + 1, id: u.id }));
  const w = new LayoutWriter({ revision: 3, id: "slot" }, send, vi.fn());
  w.edit(doc);
  const p = w.flush();
  w.edit({ ...doc, hidden: true });
  await p;
  expect(send.mock.calls.map(([u]) => u.revision)).toEqual([3, 4]);
});
it("replays the same mutation after a lost response", async () => {
  const send = vi.fn(async (u: Update) => ({ revision: 1, id: u.id })).mockRejectedValueOnce(503);
  const w = new LayoutWriter({ revision: 0 }, send, vi.fn());
  w.edit(doc);
  await w.flush();
  await w.flush();
  expect(send.mock.calls[0][0]).toEqual(send.mock.calls[1][0]);
});
it.each([403, 409])("stops automatic retries for %i", async (code) => {
  const send = vi.fn().mockRejectedValue(code);
  const w = new LayoutWriter({ revision: 1 }, send, vi.fn());
  w.edit(doc);
  await w.flush();
  w.edit(doc);
  await w.flush();
  expect(send).toHaveBeenCalledOnce();
  expect(w.dirty).toBe(true);
});
it("does not save over a corrected history", async () => {
  const send = vi.fn();
  const w = new LayoutWriter({ revision: 1 }, send, vi.fn());
  w.edit(doc);
  w.pause();
  await w.flush();
  expect(send).not.toHaveBeenCalled();
});

it("keeps all six contexts separate even for adjacent Int64 instruments", async () => {
  const { documentKey } = await import("../drawings");
  const keys = new Set<string>();
  for (const insCodeKey of ["9007199254740992", "9007199254740993"])
    for (const timeframe of ["Daily", "Weekly", "Monthly"])
      for (const basis of ["Adjusted", "Raw"])
        keys.add(
          documentKey({
            instrument: { insCodeKey, insCode: Number(insCodeKey) },
            timeframe,
            basis,
          } as import("../types").ChartBarsPage),
        );
  expect(keys.size).toBe(12);
});
