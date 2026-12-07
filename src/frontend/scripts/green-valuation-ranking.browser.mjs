// Feature 190 change «paged-paid-list» browser check: the one-page all-green card at a phone and a desktop width, in the
// dark and the light theme, for the average and the weakest order. It asserts what a screenshot cannot be trusted for
// by eye alone: no sideways scroll, three gauge cells side by side in every row, no gauge cell wider than its column,
// no text cut short inside a cell, and that each value carries its own label. Screenshots are written for a look.
// Run: node scripts/green-valuation-ranking.browser.mjs [--evidence <dir relative to the repository root>]
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import { mkdir } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { chromium } from "playwright-core";
import { createServer } from "vite";

const frontendRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const evidenceArgument = process.argv.indexOf("--evidence");
const evidenceDir = path.resolve(
  frontendRoot,
  "../..",
  evidenceArgument > 0 && process.argv[evidenceArgument + 1]
    ? process.argv[evidenceArgument + 1]
    : "specs/190-green-valuation-ranking/changes/paged-paid-list/evidence/browser",
);
const fixturePath = "src/components/app/__tests__/green-valuation-ranking-browser-fixture.html";
const executablePath = [
  process.env.CHROME_PATH,
  "/opt/pw-browsers/chromium",
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
]
  .filter(Boolean)
  .find(existsSync);
if (!executablePath) throw new Error("A local Chrome or Chromium executable is required.");

const server = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: { alias: [{ find: "@", replacement: path.join(frontendRoot, "src") }] },
  server: { host: "127.0.0.1", port: 0 },
});

let browser;
try {
  await mkdir(evidenceDir, { recursive: true });
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });
  for (const theme of ["dark", "light"]) {
    for (const order of ["average", "weakest"]) {
      for (const viewport of [
        { width: 360, height: 900 },
        { width: 1024, height: 900 },
      ]) {
        const context = await browser.newContext({ viewport, deviceScaleFactor: 2 });
        const page = await context.newPage();
        await page.goto(`http://127.0.0.1:${port}/${fixturePath}?order=${order}`, {
          waitUntil: "domcontentloaded",
          timeout: 120000,
        });
        await page
          .locator("[data-testid='green-valuation-ranking-card']")
          .waitFor({ timeout: 120000 });
        await page.evaluate(
          (light) => document.documentElement.classList.toggle("light", light),
          theme === "light",
        );
        await page.evaluate(() => document.fonts.ready);
        const facts = await page.evaluate(() => {
          const rows = [...document.querySelectorAll("[data-testid='green-ranking-row']")];
          return {
            sideways: document.documentElement.scrollWidth > window.innerWidth,
            rows: rows.map((row) => {
              const cells = [...row.querySelectorAll("li[data-testid^='green-ranking-gauge-']")];
              const tops = new Set(
                cells.map((cell) => Math.round(cell.getBoundingClientRect().top)),
              );
              return {
                cells: cells.length,
                oneLine: tops.size === 1,
                overflow: cells.some((cell) =>
                  [cell, ...cell.querySelectorAll("*")].some(
                    (node) => node.scrollWidth > node.clientWidth + 1 && node.clientWidth > 0,
                  ),
                ),
                lines: cells.map((cell) =>
                  [...cell.querySelectorAll("[data-testid='green-ranking-gauge-values'] > div")]
                    .map((line) => line.textContent)
                    .join(" / "),
                ),
              };
            }),
          };
        });
        assert.equal(facts.sideways, false, "no sideways scroll");
        for (const row of facts.rows) {
          assert.equal(row.cells, 3);
          assert.ok(row.oneLine, "three gauge cells side by side");
          assert.ok(!row.overflow, `no cell wider than its column: ${row.lines.join(" | ")}`);
          for (const line of row.lines)
            assert.match(line, /^امروز\S+ \/ (میانگین|میانه)\S+$/u, `labelled values: ${line}`);
        }
        const file = path.join(evidenceDir, `ranking-${order}-${viewport.width}-${theme}.png`);
        await page
          .locator("[data-testid='green-valuation-ranking-card']")
          .screenshot({ path: file });
        console.log(`ok - ${order} ${viewport.width}px ${theme}`);
        await context.close();
      }
    }
  }
} finally {
  await browser?.close();
  await server.close();
}
