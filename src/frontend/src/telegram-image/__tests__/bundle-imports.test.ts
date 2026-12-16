import { existsSync, readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

// v2.0.0 deploy failure (2026-12-16): the Telegram picture bundle (vite.telegram-*.config.ts, built in api.Dockerfile)
// is a plain browser IIFE without the TanStack Start plugin, so a value import of a server function module breaks its
// build. This walks the bundle's value imports (type-only imports are erased) and fails on such a module.
const src = path.resolve(__dirname, "../..");
const entries = ["telegram-image/answer-picture-entry.tsx", "telegram-image/entry.ts"]
  .map((entry) => path.join(src, entry))
  .filter(existsSync);
const forbidden = [
  /[/\\]lib[/\\]chat\.functions\.ts$/,
  /\.functions\.ts$/,
  /follow-symbol-button\.tsx$/,
];

function resolve(from: string, specifier: string): string | null {
  const base = specifier.startsWith("@/")
    ? path.join(src, specifier.slice(2))
    : specifier.startsWith(".")
      ? path.resolve(path.dirname(from), specifier)
      : null;
  if (!base) return null;
  for (const candidate of [base, `${base}.ts`, `${base}.tsx`, path.join(base, "index.ts")]) {
    if (existsSync(candidate) && /\.tsx?$/.test(candidate)) return candidate;
  }
  return null;
}

function valueImports(file: string): string[] {
  const code = readFileSync(file, "utf8");
  const found: string[] = [];
  for (const match of code.matchAll(
    /^\s*(import|export)\s+(?!type\b)([^;]*?)\s+from\s+"([^"]+)"/gms,
  )) {
    const clause = match[2].trim();
    // `import { type A, type B } from` imports nothing at run time.
    if (
      /^\{[^}]*\}$/.test(clause) &&
      clause
        .slice(1, -1)
        .split(",")
        .every((part) => /^\s*(type\s|$)/.test(part))
    )
      continue;
    found.push(match[3]);
  }
  for (const match of code.matchAll(/^\s*import\s+"([^"]+)"/gm)) found.push(match[1]);
  return found;
}

describe("Telegram picture bundle", () => {
  it("imports no server function module", () => {
    expect(entries.length).toBeGreaterThan(0);
    const seen = new Set<string>();
    const offenders: string[] = [];
    const walk = (file: string, chain: string[]) => {
      if (seen.has(file)) return;
      seen.add(file);
      for (const specifier of valueImports(file)) {
        const target = resolve(file, specifier);
        if (!target) continue;
        const next = [...chain, path.relative(src, target)];
        if (forbidden.some((pattern) => pattern.test(target))) offenders.push(next.join(" → "));
        else walk(target, next);
      }
    };
    for (const entry of entries) walk(entry, [path.relative(src, entry)]);
    expect(offenders).toEqual([]);
  });
});
