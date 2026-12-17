// Feature 188 change «investor-centric-hedge-answer» browser check: the version-2 hedge answer (effective, limited and
// no effective cover) in both themes at 1280, 700, 390 and 320 px, and as an answer picture. It asserts that nothing
// scrolls sideways, that the verdict comes first, that the payoff chart fills its block and its tooltip stays inside
// the card, that the details are collapsed and that the console stays clean; it saves screenshots as evidence.
// Run: npm run test:option-hedge-answer-browser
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
  "../../specs/188-protective-put-planner/changes/investor-centric-hedge-answer/evidence/browser",
);
const fixture = "src/components/app/__tests__/option-hedge-answer-browser-fixture.html";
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
    for (const width of [1280, 700, 390, 320])
      cases.push({ theme, width, kind: "effective", picture: false });
    cases.push({ theme, width: 700, kind: "effective", picture: true });
    cases.push({ theme, width: 390, kind: "limited", picture: false });
    cases.push({ theme, width: 390, kind: "none", picture: false });
    // Change «hedge-answer-clarity»: a fund with a shorter expiry and a cheaper plan.
    cases.push({ theme, width: 1280, kind: "fund", picture: false });
    cases.push({ theme, width: 390, kind: "fund", picture: false });
    // Change «hedge-targets» (BUG-131): budget and maximum-loss target, target above budget.
    cases.push({ theme, width: 1280, kind: "targets", picture: false });
    cases.push({ theme, width: 390, kind: "targets", picture: false });
    // Change «hedge-profiles-and-explainability»: three profile columns, a very high cost, a longer expiry.
    for (const width of [1280, 390, 320])
      cases.push({ theme, width, kind: "profiles", picture: false });
  }

  for (const { theme, width, kind, picture } of cases) {
    const label = `${kind}/${theme}/${width}px${picture ? "/picture" : ""}`;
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
      `http://127.0.0.1:${port}/${fixture}?case=${kind}&theme=${theme}${picture ? "&picture=1" : ""}`,
      { waitUntil: "domcontentloaded", timeout: 120000 },
    );
    const card = page.getByTestId("option-hedge-card");
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
    const cardBox = await card.boundingBox();
    const verdict = await page.getByTestId("hedge-verdict").boundingBox();
    assert.ok(verdict.y < cardBox.y + 160, `${label}: the verdict comes first`);
    assert.equal(
      await page.getByTestId("hedge-details").count(),
      picture ? 0 : 1,
      `${label}: details`,
    );

    const payoff = page.getByTestId("hedge-payoff");
    if (await payoff.count()) {
      await payoff.scrollIntoViewIfNeeded();
      const block = await payoff.boundingBox();
      const svg = await page.getByTestId("hedge-payoff-chart").boundingBox();
      assert.ok(
        Math.abs(svg.width - block.width) <= 1,
        `${label}: the payoff chart fills its block`,
      );
      if (!picture) {
        const x = svg.x + svg.width * 0.3;
        const y = svg.y + svg.height / 2;
        if (width < 500) await page.touchscreen.tap(x, y);
        else await page.mouse.move(x, y);
        const tooltip = page.getByTestId("hedge-payoff-tooltip");
        await tooltip.waitFor({ timeout: 5000 });
        const tip = await tooltip.boundingBox();
        const shownCard = await card.boundingBox();
        assert.ok(
          tip.x >= shownCard.x - 1 && tip.x + tip.width <= shownCard.x + shownCard.width + 1,
          `${label}: payoff tooltip stays inside the card`,
        );
      }
    }

    await card.screenshot({
      path: path.join(
        evidenceDir,
        `answer-${kind}-${theme}-${width}${picture ? "-picture" : ""}.png`,
      ),
    });
    if (kind === "fund") {
      assert.equal(
        await page.getByTestId("hedge-shorter-expiry").count(),
        1,
        `${label}: shorter expiry`,
      );
      const before = await page.getByTestId("hedge-verdict").getAttribute("data-verdict");
      await page.getByTestId("hedge-plan-switch").getByRole("button").nth(1).click();
      const after = await page.getByTestId("hedge-verdict").getAttribute("data-verdict");
      assert.notEqual(after, before, `${label}: the cheaper plan owns the verdict`);
      assert.ok(
        (await page.getByTestId("hedge-drops").textContent()).includes("افزایش زیان"),
        `${label}: loss increase`,
      );
      await card.screenshot({
        path: path.join(evidenceDir, `answer-${kind}-cheaper-${theme}-${width}.png`),
      });
    }
    if (kind === "profiles") {
      const table = page.getByTestId("hedge-profiles");
      await table.scrollIntoViewIfNeeded();
      const box = await table.boundingBox();
      const shownCard = await card.boundingBox();
      assert.ok(
        box.x >= shownCard.x - 1 && box.x + box.width <= shownCard.x + shownCard.width + 1,
        `${label}: the profiles table stays inside the card`,
      );
      const wide = await page.getByTestId("hedge-profile-column").first().isVisible();
      const stacked = await page.getByTestId("hedge-profiles-stacked").isVisible();
      assert.ok(wide !== stacked, `${label}: one layout of the profiles`);
      assert.equal(await page.getByTestId("hedge-profile-column").count(), 3, `${label}: columns`);
      assert.equal(
        await page.getByTestId("hedge-longer-expiry").count(),
        1,
        `${label}: longer expiry`,
      );
      await table.screenshot({
        path: path.join(evidenceDir, `answer-profiles-table-${theme}-${width}.png`),
      });
    }
    if (kind === "targets") {
      assert.ok(
        (await page.getByTestId("hedge-targets").textContent()).includes("هدف شما"),
        `${label}: target block`,
      );
      await page
        .getByTestId("hedge-plan-switch")
        .getByRole("button", { name: "رسیدن به هدف" })
        .click();
      await card.screenshot({
        path: path.join(evidenceDir, `answer-${kind}-reach-${theme}-${width}.png`),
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
