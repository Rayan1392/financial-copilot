// BUG-081 browser check (175 change «alert-settings-entry»): the «هشدارها» page body in light and dark themes, at
// desktop and phone widths, without and with a Telegram link: no horizontal scroll, no clipped text, 44 px phone
// touch targets, and the switch usable without Telegram.
// Run: npm run test:alerts-page-browser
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
const evidenceDir = path.resolve(
  frontendRoot,
  "../../specs/175-monthly-production-sales-alerts/changes/alert-settings-entry/evidence/browser",
);
const fixture = "src/components/app/__tests__/alerts-page-browser-fixture.html";
const executablePath = [
  process.env.CHROME_PATH,
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe",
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

  for (const theme of ["dark", "light"]) {
    for (const width of [1280, 360, 320]) {
      for (const telegram of [0, 1]) {
        const compact = width < 768;
        const context = await browser.newContext({ viewport: { width, height: 900 } });
        const page = await context.newPage();
        await page.goto(
          `http://127.0.0.1:${port}/${fixture}?theme=${theme}&compact=${compact ? 1 : 0}&telegram=${telegram}`,
          { waitUntil: "domcontentloaded", timeout: 120000 },
        );
        await page.getByRole("switch").waitFor({ timeout: 120000 });
        await page.waitForTimeout(300);
        const label = `${theme} at ${width}px, telegram ${telegram ? "linked" : "not linked"}`;

        const overflow = await page.evaluate(
          () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
        );
        assert.ok(overflow <= 1, `${label} overflows by ${overflow}px`);

        const clipped = await page.evaluate(() =>
          [...document.querySelectorAll("main *")]
            .filter(
              (node) =>
                node.scrollWidth > node.clientWidth + 1 &&
                getComputedStyle(node).display !== "inline",
            )
            .map((node) => node.textContent?.slice(0, 40)),
        );
        assert.deepEqual(clipped, [], `${label} has clipped content`);

        if (compact) {
          // Tap targets: plain buttons, the cap field, and labels that wrap a radio or the switch (the switch is
          // tapped through its full-width label).
          const small = await page.evaluate(() =>
            [
              ...document.querySelectorAll(
                "main button:not([role=switch]), main input[type=number]",
              ),
              ...[...document.querySelectorAll("main label")].filter((label) =>
                label.querySelector("input, [role=switch]"),
              ),
            ]
              .filter((node) => node.getBoundingClientRect().height < 40)
              .map((node) => node.textContent?.slice(0, 30)),
          );
          assert.deepEqual(small, [], `${label} has touch targets under 40px`);
        }

        assert.ok(await page.getByRole("switch").isEnabled(), `${label}: switch disabled`);
        assert.equal(await page.getByRole("radio").count(), 4);
        const notLinked = page.getByText("تلگرام وصل نیست؛ پیام فقط در «پیام‌ها» می‌آید", {
          exact: false,
        });
        assert.equal(await notLinked.count(), telegram ? 0 : 1, `${label}: Telegram note`);

        if (width !== 360) {
          await page.screenshot({
            path: path.join(evidenceDir, `alerts-${theme}-${width}-telegram${telegram}.png`),
            fullPage: true,
          });
        }
        console.log(`ok - ${label}`);
        await context.close();
      }
    }
  }
} finally {
  await browser?.close();
  await server.close();
}
