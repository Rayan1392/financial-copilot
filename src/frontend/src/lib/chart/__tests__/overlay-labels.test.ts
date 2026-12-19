import { expect, it, vi } from "vitest";
import { fibLabel, labelLayout, labelStyle, liveTag } from "../overlay-labels";
function luminance(hex: string) {
  const [r, g, b] = hex
    .slice(1)
    .match(/../g)!
    .map((x) => parseInt(x, 16) / 255)
    .map((v) => (v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4));
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}
it.each([true, false])(
  "keeps foreground contrast independent of drawing color, dark=%s",
  (dark) => {
    const style = labelStyle({ dark, fontFamily: "sans-serif" });
    const a = luminance(style.color),
      b = luminance(style.backgroundColor);
    expect((Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)).toBeGreaterThanOrEqual(4.5);
  },
);
it("formats retracement and extension without rounding to whole rials", () => {
  expect(fibLabel(61.8, 2469.25)).toContain("۶۱٫۸٪  ·  ۲٬۴۶۹٫۲۵");
});
it("staggered labels stay within a narrow pane", () => {
  const mock = vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue({
    measureText: () => ({ width: 100 }),
  } as unknown as CanvasRenderingContext2D);
  try {
    const place = labelLayout({ width: 300, height: 180 }, null);
    const positions = [1, 3, 6, 9, 12, 16, 178].map((y) => place(295, y, "x").attrs);
    positions.forEach(({ x, y }, i) => {
      expect(x >= 0 && x + 112 <= 300 && y >= 0 && y + 19 <= 180).toBe(true);
      for (const other of positions.slice(0, i))
        expect(Math.abs(x - other.x) >= 112 || Math.abs(y - other.y) >= 19).toBe(true);
    });
  } finally {
    mock.mockRestore();
  }
});

it("keeps the quote clear of the legend and price axis", () => {
  const measure = (v: string) => v.length * 8;
  for (const y of [0, 20, 53, 108, 300]) {
    const tag = liveTag(323, y, "۱۲٬۳۴۵", measure)!;
    expect(tag.left).toBeGreaterThanOrEqual(172);
    expect(tag.left + measure(tag.text) + 10).toBeLessThanOrEqual(317);
    expect(tag.top).toBeGreaterThanOrEqual(0);
  }
  expect(liveTag(225, 40, "۱۲۳", measure)?.text).toBe("۱۲۳");
  expect(liveTag(185, 40, "۱۲۳", measure)).toBeNull();
});
