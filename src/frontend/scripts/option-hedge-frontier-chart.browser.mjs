// Feature 188 change «frontier-chart-redesign» browser check: the hedge card's insurance-cost chart in both themes at
// 1280, 700, 390 and 320 px, and as an answer picture. It asserts that the chart fills the card width, that nothing
// scrolls sideways, that both axis titles and tick labels are drawn, that certified points are solid and approximate
// ones hollow, that the unhedged marker is on the top edge, that hovering shows the tooltip inside the card and that
// tapping a point shows its contract mix, and that the console stays clean; it saves screenshots as evidence.
// Run: npm run test:option-hedge-chart-browser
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
  "../../specs/188-protective-put-planner/changes/frontier-chart-redesign/evidence/browser",
);
const fixture = "src/components/app/__tests__/option-hedge-browser-fixture.html";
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
    for (const width of [1280, 700, 390, 320]) cases.push({ theme, width, picture: false });
    cases.push({ theme, width: 700, picture: true });
  }

  for (const { theme, width, picture } of cases) {
    const label = `${theme}/${width}px${picture ? "/picture" : ""}`;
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
    await page.goto(
      `http://127.0.0.1:${port}/${fixture}?theme=${theme}${picture ? "&picture=1" : ""}`,
      { waitUntil: "domcontentloaded", timeout: 120000 },
    );
    const card = page.getByTestId("option-hedge-card");
    await card.waitFor({ timeout: 120000 });
    const chart = page.getByTestId("hedge-frontier");
    const svg = page.getByTestId("hedge-frontier-chart");
    await page.waitForTimeout(300);

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
    const cardBox = await card.boundingBox();
    const chartBox = await chart.boundingBox();
    const svgBox = await svg.boundingBox();
    assert.ok(
      Math.abs(svgBox.width - chartBox.width) <= 1,
      `${label}: the chart fills its block (${svgBox.width} of ${chartBox.width})`,
    );
    assert.ok(
      svgBox.x >= cardBox.x - 1 && svgBox.x + svgBox.width <= cardBox.x + cardBox.width + 1,
    );
    assert.equal(svgBox.height, svgBox.width >= 520 ? 300 : 240, `${label}: chart height`);

    assert.ok(await page.getByTestId("hedge-chart-axis-x").isVisible(), `${label}: x title`);
    assert.ok(await page.getByTestId("hedge-chart-axis-y").isVisible(), `${label}: y title`);
    assert.ok((await page.getByTestId("hedge-chart-xtick").count()) >= 3, `${label}: x ticks`);
    assert.ok((await page.getByTestId("hedge-chart-ytick").count()) >= 3, `${label}: y ticks`);
    const fills = await svg
      .locator("circle[data-certified]")
      .evaluateAll((circles) =>
        circles.map((circle) => [circle.dataset.certified, getComputedStyle(circle).fill]),
      );
    assert.equal(fills.length, 32, `${label}: every frontier point drawn`);
    const solid = new Set(fills.filter(([c]) => c === "true").map(([, f]) => f));
    const hollow = new Set(fills.filter(([c]) => c === "false").map(([, f]) => f));
    assert.equal(solid.size, 1);
    assert.equal(hollow.size, 1);
    assert.notDeepEqual([...solid], [...hollow], `${label}: solid and hollow differ`);
    const marker = await page.getByTestId("hedge-chart-unhedged").boundingBox();
    assert.ok(marker.y <= svgBox.y + 22, `${label}: unhedged marker on the top edge`);

    await chart.screenshot({
      path: path.join(evidenceDir, `chart-${theme}-${width}${picture ? "-picture" : ""}.png`),
    });

    if (!picture) {
      const target = svg.locator('circle[data-key="p10"]');
      if (width < 500) await target.tap();
      else await target.hover();
      const tooltip = page.getByTestId("hedge-chart-tooltip");
      await tooltip.waitFor({ timeout: 5000 });
      const tip = await tooltip.boundingBox();
      assert.ok(
        tip.x >= cardBox.x - 1 && tip.x + tip.width <= cardBox.x + cardBox.width + 1,
        `${label}: tooltip stays inside the card`,
      );
      if (width >= 500) await target.click();
      const selection = page.getByTestId("hedge-chart-selection");
      assert.match(await selection.textContent(), /ضملت2003/u, `${label}: selected mix shown`);
      await chart.screenshot({
        path: path.join(evidenceDir, `chart-${theme}-${width}-selected.png`),
      });
    } else {
      assert.equal(await page.getByTestId("hedge-chart-tooltip").count(), 0);
      assert.equal(await page.getByTestId("hedge-chart-chips").count(), 0);
    }

    assert.deepEqual(consoleErrors, [], `${label}: console errors`);
    console.log(`ok ${label}`);
    await context.close();
  }
} finally {
  await browser?.close();
  await server.close();
}
