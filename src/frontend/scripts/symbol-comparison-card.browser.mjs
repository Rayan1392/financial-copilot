// Feature 212 browser check: the comparison card from 320 to 1000 px, light and dark, with no horizontal scroll.
// Run: npm run test:symbol-comparison-browser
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
// Change «card-v2»: the fixture has the equilibrium and P/S rows; new pictures go to the change's folder.
const evidenceDir = path.resolve(frontendRoot, "../../specs/212-symbol-comparison-card/changes/card-v2/evidence");
const fixtureDir = "src/components/app/__tests__";
const executablePath = [
  process.env.CHROME_PATH,
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
  "/opt/pw-browsers/chromium",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
]
  .filter(Boolean)
  .find(existsSync);
if (!executablePath) throw new Error("A local Chrome or Chromium executable is required.");

await mkdir(evidenceDir, { recursive: true });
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
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });
  const runs = [2, 3].flatMap((columns) =>
    ["light", "dark"].flatMap((theme) => [1000, 760, 560, 360, 320].map((width) => ({ columns, theme, width }))),
  );
  for (const { columns, theme, width } of runs) {
    const context = await browser.newContext({ viewport: { width, height: 900 }, deviceScaleFactor: 2 });
    const page = await context.newPage();
    await page.goto(
      `http://127.0.0.1:${port}/${fixtureDir}/symbol-comparison-browser-fixture.html?columns=${columns}&theme=${theme}`,
      { waitUntil: "domcontentloaded", timeout: 120000 },
    );
    const card = page.getByTestId("symbol-comparison-card");
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${columns} columns at ${width}px overflow by ${overflow}px`);
    const clipped = await card.evaluate((element) =>
      [...element.querySelectorAll("*")]
        .filter(
          (node) =>
            !node.classList.contains("truncate") &&
            node.scrollWidth > node.clientWidth + 1 &&
            getComputedStyle(node).display !== "inline",
        )
        .map((node) => node.textContent?.slice(0, 40)),
    );
    assert.deepEqual(clipped, [], `${columns} columns at ${width}px have clipped content`);
    const headings = await card.locator("header h2").evaluateAll((nodes) =>
      nodes.map((node) => Math.round(node.getBoundingClientRect().top)),
    );
    assert.equal(headings.length, columns);
    assert.ok(Math.max(...headings) - Math.min(...headings) <= 2, `${width}px: the symbols are not in one row`);
    // Change «card-v2»: the equilibrium row right under the price, the P/S row right under the P/E.
    const rows = await card.locator(":scope > div[data-testid]").evaluateAll((nodes) =>
      nodes.map((node) => node.getAttribute("data-testid")),
    );
    assert.equal(rows[rows.indexOf("comparison-price") + 1], "comparison-equilibrium", rows.join());
    assert.equal(rows[rows.indexOf("comparison-pe") + 1], "comparison-ps", rows.join());

    if (width === 1000 || width === 560 || width === 360)
      await page.screenshot({ path: path.join(evidenceDir, `${columns}-${width}-${theme}.png`), fullPage: true });
    console.log(`ok - ${columns} columns at ${width}px (${theme})`);
    await context.close();
  }
} finally {
  await browser?.close();
  await server.close();
}
