// Feature 186 change «telegram-connect-illustrated»: renders the Sapio screens of the Telegram connect steps from
// telegram-guide-pictures-fixture.tsx at 2x, light and dark, into public/guide/telegram/*.png (then WebP, see below).
// Run: node scripts/telegram-guide-pictures.browser.mjs
import { existsSync } from "node:fs";
import { mkdir } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { chromium } from "playwright-core";
import { createServer } from "vite";

const frontendRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const outDir = path.resolve(
  frontendRoot,
  process.env.GUIDE_PICTURES_OUT ?? "public/guide/telegram",
);
const fixture = "src/components/app/product-guide/__tests__/telegram-guide-pictures-fixture.html";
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

await mkdir(outDir, { recursive: true });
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
  for (const theme of ["light", "dark"]) {
    const page = await browser.newPage({
      viewport: { width: 800, height: 1600 },
      deviceScaleFactor: 2,
    });
    await page.goto(`http://127.0.0.1:${port}/${fixture}?theme=${theme}`, { timeout: 120000 });
    await page.locator("[data-picture=link]").waitFor({ timeout: 120000 });
    await page.evaluate(() => document.fonts.ready);
    await page.waitForTimeout(300);
    for (const name of ["menu", "connect", "link"]) {
      await page
        .locator(`[data-picture=${name}]`)
        .screenshot({ path: path.join(outDir, `${name}-${theme}.png`) });
    }
    await page.close();
  }
} finally {
  await browser?.close();
  await server.close();
}
