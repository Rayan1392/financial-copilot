/**
 * Feature 215 C1 task 4.6: the charting library stays out of every bundle but the chart's own lazy chunk. Only
 * `kline-adapter.ts` imports `klinecharts`, and nothing imports `kline-adapter` statically (`adapter.ts` loads it with
 * a dynamic import), so the main entry and the Telegram picture bundles never carry it.
 */
import { readdirSync, readFileSync, statSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

const src = path.resolve(__dirname, "../../..");

function sources(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const full = path.join(dir, name);
    if (statSync(full).isDirectory()) return name === "node_modules" ? [] : sources(full);
    return /\.(ts|tsx)$/.test(name) && !/\.test\.tsx?$/.test(name) ? [full] : [];
  });
}

const files = sources(src);
const staticImport = (specifier: RegExp) =>
  new RegExp(
    String.raw`^\s*(?:import|export)\s+(?!type\b)[^;]*?\sfrom\s+["']${specifier.source}["']`,
    "m",
  );

describe("chart library bundle guard", () => {
  it("only the KLineChart adapter imports klinecharts", () => {
    const importers = files.filter((file) =>
      /from\s+["']klinecharts["']|import\(["']klinecharts["']\)/.test(readFileSync(file, "utf8")),
    );
    expect(importers.map((file) => path.relative(src, file))).toEqual([
      path.join("lib", "chart", "kline-adapter.ts"),
    ]);
  });

  it("the adapter is loaded only by a dynamic import", () => {
    const pattern = staticImport(/[^"']*kline-adapter/);
    const offenders = files.filter((file) => pattern.test(readFileSync(file, "utf8")));
    expect(offenders.map((file) => path.relative(src, file))).toEqual([]);
    expect(readFileSync(path.join(src, "lib", "chart", "adapter.ts"), "utf8")).toMatch(
      /await import\("\.\/kline-adapter"\)/,
    );
  });
});
