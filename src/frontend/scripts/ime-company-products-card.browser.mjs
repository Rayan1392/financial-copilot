// Feature 214 browser check: the IME company products card from 320 to 1000 px, light and dark, no horizontal page scroll.
// Run: node scripts/ime-company-products-card.browser.mjs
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
const evidenceDir = path.resolve(frontendRoot, "../../specs/214-ime-company-products/evidence");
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
  const runs = ["light", "dark"].flatMap((theme) =>
    [1000, 760, 360, 320].map((width) => ({ theme, width })),
  );
  for (const { theme, width } of runs) {
    const context = await browser.newContext({
      viewport: { width, height: 900 },
      deviceScaleFactor: 2,
    });
    const page = await context.newPage();
    await page.goto(
      `http://127.0.0.1:${port}/${fixtureDir}/ime-company-products-browser-fixture.html?theme=${theme}`,
      {
        waitUntil: "domcontentloaded",
        timeout: 120000,
      },
    );
    const card = page.getByTestId("ime-company-products-card");
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);
    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${width}px overflows by ${overflow}px`);
    if (width === 1000 || width === 360) {
      if (width === 1000) await card.getByRole("button", { name: "گریدها" }).first().click();
      await page.screenshot({
        path: path.join(evidenceDir, `card-${width}-${theme}.png`),
        fullPage: true,
      });
    }
    console.log(`ok - ${width}px (${theme})`);
    await context.close();
  }
  const context = await browser.newContext({
    viewport: { width: 600, height: 900 },
    deviceScaleFactor: 2,
  });
  const page = await context.newPage();
  await page.goto(
    `http://127.0.0.1:${port}/${fixtureDir}/ime-company-products-browser-fixture.html?theme=light&picture=1`,
    {
      waitUntil: "domcontentloaded",
      timeout: 120000,
    },
  );
  const card = page.getByTestId("ime-company-products-card");
  await card.waitFor({ timeout: 120000 });
  await page.waitForTimeout(300);
  assert.equal(await card.locator("button").count(), 0, "the picture has no buttons");
  await card.screenshot({ path: path.join(evidenceDir, "picture-light.png") });
  console.log("ok - picture");
  await context.close();
} finally {
  await browser?.close();
  await server.close();
}
