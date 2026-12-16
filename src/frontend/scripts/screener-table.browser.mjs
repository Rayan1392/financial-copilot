// Feature 210 browser check (owner's Gate A condition): the screener table never scrolls sideways.
// Every answer type, light and dark, every width from 300 to 1000 px in 10 px steps.
// Run: npm run test:screener-table-browser
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { chromium } from "playwright-core";
import { createServer } from "vite";

const frontendRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const fixtureDir = "src/components/app/__tests__";
const executablePath = [
  process.env.CHROME_PATH,
  "/opt/pw-browsers/chromium",
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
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
  logLevel: "warn",
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: [
      {
        find: "@/components/app/follow-symbol-button",
        replacement: path.join(frontendRoot, fixtureDir, "symbol-snapshot-browser-follow-stub.tsx"),
      },
      { find: "@", replacement: path.join(frontendRoot, "src") },
    ],
  },
  server: { host: "127.0.0.1", port: 0 },
});

let browser;
try {
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });
  const context = await browser.newContext({ viewport: { width: 1000, height: 900 } });
  const page = await context.newPage();
  for (const kind of ["sales", "pe", "expression", "technical"]) {
    for (const theme of ["light", "dark"]) {
      await page.setViewportSize({ width: 1000, height: 900 });
      await page.goto(
        `http://127.0.0.1:${port}/${fixtureDir}/screener-table-browser-fixture.html?kind=${kind}&theme=${theme}`,
        {
          waitUntil: "domcontentloaded",
          timeout: 120000,
        },
      );
      const card = page.getByTestId("screener-table");
      await card.waitFor({ timeout: 120000 });
      for (let width = 300; width <= 1000; width += 10) {
        await page.setViewportSize({ width, height: 900 });
        await page.waitForTimeout(30);
        const result = await page.evaluate(() => {
          const section = document.querySelector("[data-testid='screener-table']");
          const page = document.documentElement.scrollWidth - document.documentElement.clientWidth;
          const own = section.scrollWidth - section.clientWidth;
          const right = section.getBoundingClientRect().right;
          const left = section.getBoundingClientRect().left;
          const escaping = [...section.querySelectorAll("*")]
            .filter((node) => !node.closest(".truncate") && !node.classList.contains("sr-only"))
            .filter((node) => {
              const box = node.getBoundingClientRect();
              return box.width > 0 && (box.right > right + 1 || box.left < left - 1);
            })
            .map((node) => `${node.tagName}:${node.textContent?.slice(0, 30)}`)
            .slice(0, 3);
          return { page, own, escaping };
        });
        assert.ok(
          result.page <= 1,
          `${kind}/${theme} at ${width}px: the page scrolls sideways by ${result.page}px`,
        );
        assert.ok(
          result.own <= 1,
          `${kind}/${theme} at ${width}px: the card scrolls sideways by ${result.own}px`,
        );
        assert.deepEqual(
          result.escaping,
          [],
          `${kind}/${theme} at ${width}px: content leaves the card`,
        );
      }
      console.log(`ok - ${kind} ${theme}: no sideways scroll from 300 to 1000 px`);
    }
  }
  await context.close();
} finally {
  await browser?.close();
  await server.close();
}
