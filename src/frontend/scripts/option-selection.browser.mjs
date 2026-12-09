// Feature 196 S2 browser check: the contract selection card (sized with the fit line, capital only with hypothetical
// rows, acquisition with unconfirmed settlement terms, simulation) in both themes at 1280, 390 and 360 px. It asserts
// that nothing scrolls sideways, the neutrality line and no banned word, the collapsed full list, a recalculation that
// marks a changed leader, and a clean console; it saves screenshots as evidence.
// Run: npm run test:option-selection-browser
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
  "../../specs/196-option-decision-support/evidence/browser",
);
const fixture = "src/components/app/__tests__/option-selection-browser-fixture.html";
const executablePath = [
  process.env.CHROME_PATH,
  "/opt/pw-browsers/chromium",
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "/usr/bin/google-chrome",
  "/usr/bin/chromium",
]
  .filter(Boolean)
  .find(existsSync);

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
  browser = await chromium.launch({
    ...(executablePath ? { executablePath } : {}),
    headless: true,
    args: ["--no-sandbox"],
  });
  const cases = [];
  for (const theme of ["light", "dark"]) {
    for (const width of [1280, 390, 360]) cases.push({ theme, width, kind: "sized" });
    cases.push({ theme, width: 360, kind: "capital" });
    cases.push({ theme, width: 360, kind: "acquire" });
    cases.push({ theme, width: 1280, kind: "simulation" });
  }

  for (const { theme, width, kind } of cases) {
    const label = `${kind}/${theme}/${width}px`;
    const context = await browser.newContext({
      viewport: { width, height: 1000 },
      deviceScaleFactor: 2,
      hasTouch: width < 500,
    });
    const page = await context.newPage();
    const consoleErrors = [];
    page.on(
      "console",
      (message) => message.type() === "error" && consoleErrors.push(message.text()),
    );
    page.on("pageerror", (error) => consoleErrors.push(error.message));
    await page.goto(`http://127.0.0.1:${port}/${fixture}?case=${kind}&theme=${theme}`, {
      waitUntil: "domcontentloaded",
      timeout: 120000,
    });
    const card = page.getByTestId("option-selection-card");
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
    const text = await card.textContent();
    assert.ok(text.includes("توصیهٔ قطعی خرید یا فروش نیست"), `${label}: neutrality line`);
    for (const word of ["بهترین", "فرصت", "بخرید", "تضمینی"])
      assert.ok(!text.includes(word), `${label}: banned word ${word}`);
    assert.equal(
      await page.getByTestId("option-selection-table").count(),
      0,
      `${label}: collapsed`,
    );
    assert.equal(
      await page.getByTestId("option-selection-simulation").count(),
      kind === "simulation" ? 1 : 0,
      `${label}: simulation note`,
    );
    if (kind === "capital")
      assert.equal(
        await page.getByTestId("option-selection-hypothetical").count(),
        1,
        `${label}: hypothetical`,
      );
    await card.screenshot({
      path: path.join(evidenceDir, `selection-${kind}-${theme}-${width}.png`),
    });

    if (kind === "sized") {
      await page.getByTestId("option-selection-allocation").fill("40000000");
      await page.getByText("تغییر کرد").first().waitFor({ timeout: 5000 });
      await page.getByTestId("option-selection-all").click();
      const table = page.getByTestId("option-selection-table");
      await table.waitFor({ timeout: 5000 });
      const box = await table.boundingBox();
      const shown = await card.boundingBox();
      assert.ok(
        box.x >= shown.x - 1 && box.x + box.width <= shown.x + shown.width + 1,
        `${label}: table scrolls inside the card`,
      );
      const after = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      assert.ok(after <= 1, `${label}: the open table overflows the page by ${after}px`);
      await card.screenshot({
        path: path.join(evidenceDir, `selection-${kind}-recalculated-${theme}-${width}.png`),
      });
    }
    assert.deepEqual(consoleErrors, [], `${label}: console errors`);
    console.log(`ok ${label}`);
    await context.close();
  }
} finally {
  await browser?.close();
  await server.close();
}
