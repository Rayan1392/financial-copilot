// Feature 182 browser check (tasks.md, checkpoint B): in a real Chrome, the major shareholders card and its pictures
// are rendered from fixtures at a phone and a desktop width, in the dark and the light theme. It asserts what a
// screenshot cannot be trusted for by eye alone: no sideways scroll on a phone, the table on a wide card, touch
// targets of 44 px, the exact size of the Instagram pictures, and that no change row leaves a poster. The screenshots
// are written for a look at them.
// Run: npm run test:major-shareholders-browser [-- --evidence <dir relative to the repository root>]
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import { mkdir, writeFile } from "node:fs/promises";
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
    : "specs/182-major-shareholders-answers/evidence/browser",
);
const fixturePath = "src/components/app/__tests__/major-shareholders-browser-fixture.html";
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

const record = (line) => console.log(`ok - ${line}`);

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

  async function open(viewport, query, theme) {
    const context = await browser.newContext({ viewport, deviceScaleFactor: 2 });
    const page = await context.newPage();
    await page.goto(`http://127.0.0.1:${port}/${fixturePath}?${query}`, {
      waitUntil: "domcontentloaded",
      timeout: 120000,
    });
    await page.locator("[data-testid='fixture'] > *").first().waitFor({ timeout: 120000 });
    await page.evaluate(
      (light) => document.documentElement.classList.toggle("light", light),
      theme === "light",
    );
    await page.evaluate(() => document.fonts.ready);
    return { context, page };
  }

  for (const theme of ["dark", "light"]) {
    // The card on a phone: both views, no sideways scroll, names in full, touch targets.
    for (const view of ["list", "changes"]) {
      const { context, page } = await open(
        { width: 375, height: 800 },
        `show=card&view=${view}`,
        theme,
      );
      const facts = await page.evaluate(() => ({
        scroll: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        table: document.querySelector("[data-testid='major-shareholders-table']") !== null,
        targets: [...document.querySelectorAll("[role='tab'], [role='group'] button")].map(
          (element) => Math.round(element.getBoundingClientRect().height),
        ),
        clipped: [
          ...document.querySelectorAll(
            "[data-testid='major-shareholders-card'] p, [data-testid='major-shareholders-card'] span",
          ),
        ].filter(
          (element) =>
            element.scrollWidth > element.clientWidth + 1 &&
            getComputedStyle(element).overflow !== "visible",
        ).length,
      }));
      assert.equal(facts.scroll, 0, `phone ${view} ${theme}: sideways scroll`);
      assert.equal(facts.table, false, `phone ${view} ${theme}: the phone shows rows, not a table`);
      assert.ok(
        facts.targets.length >= 2 && facts.targets.every((height) => height >= 44),
        `phone ${view} ${theme}: touch targets ${facts.targets}`,
      );
      assert.equal(facts.clipped, 0, `phone ${view} ${theme}: clipped text`);
      await page.screenshot({
        path: path.join(evidenceDir, `card-phone-375-${view}-${theme}.png`),
        fullPage: true,
      });
      record(
        `card phone 375 ${view} ${theme}: no sideways scroll, rows, targets ${Math.min(...facts.targets)} px`,
      );
      await context.close();
    }

    // The card on a wide screen: the list is a table and the tiles are one row.
    {
      const { context, page } = await open(
        { width: 1100, height: 900 },
        "show=card&view=list",
        theme,
      );
      await page.locator("[data-testid='major-shareholders-table']").waitFor({ timeout: 30000 });
      const columns = await page.locator("[data-testid='major-shareholders-table'] th").count();
      const tileTops = await page.evaluate(() =>
        [...document.querySelectorAll("[data-testid='major-shareholders-tiles'] > div")].map(
          (element) => Math.round(element.getBoundingClientRect().top),
        ),
      );
      assert.equal(columns, 6, `wide ${theme}: six columns`);
      assert.equal(new Set(tileTops).size, 1, `wide ${theme}: tiles in one row`);
      await page.screenshot({
        path: path.join(evidenceDir, `card-wide-1100-list-${theme}.png`),
        fullPage: true,
      });
      record(`card wide 1100 list ${theme}: table with six columns, tiles in one row`);
      await context.close();
    }

    // The two card pictures at their fixed width.
    for (const show of ["picture-changes", "picture-card"]) {
      const { context, page } = await open({ width: 800, height: 900 }, `show=${show}`, theme);
      const frame = page.locator("[data-share-frame]");
      const box = await frame.boundingBox();
      assert.equal(Math.round(box.width), 560, `${show} ${theme}: width`);
      assert.equal(await frame.locator("button").count(), 0, `${show} ${theme}: no control`);
      await frame.screenshot({ path: path.join(evidenceDir, `${show}-${theme}.png`) });
      record(`${show} ${theme}: 560 px wide, ${Math.round(box.height)} px high, no control`);
      await context.close();
    }

    // The Instagram pictures: exact size, and every row inside the picture also with nine changes.
    for (const [format, size] of [
      ["post", [540, 675]],
      ["story", [540, 960]],
    ]) {
      for (const data of ["default", "many", "capital"]) {
        const { context, page } = await open(
          { width: 800, height: 1100 },
          `show=${format}&data=${data}`,
          theme,
        );
        const frame = page.locator("[data-share-frame]");
        const box = await frame.boundingBox();
        assert.deepEqual(
          [Math.round(box.width), Math.round(box.height)],
          size,
          `${format} ${data} ${theme}: size`,
        );
        const overflow = await page.evaluate(() => {
          const poster = document.querySelector("[data-testid^='major-shareholders-poster-']");
          const bounds = poster.getBoundingClientRect();
          const style = getComputedStyle(poster);
          const bottom = bounds.bottom - parseFloat(style.paddingBottom);
          const footer = poster.lastElementChild.getBoundingClientRect();
          const rows = [...poster.querySelectorAll("li")].map((row) => row.getBoundingClientRect());
          return {
            footerInside: footer.bottom <= bottom + 0.5,
            rowsAboveFooter: rows.every((row) => row.bottom <= footer.top + 0.5),
            rows: rows.length,
          };
        });
        assert.ok(
          overflow.footerInside,
          `${format} ${data} ${theme}: the footer leaves the picture`,
        );
        assert.ok(
          overflow.rowsAboveFooter,
          `${format} ${data} ${theme}: a row runs into the footer`,
        );
        await frame.screenshot({ path: path.join(evidenceDir, `${format}-${data}-${theme}.png`) });
        record(
          `${format} ${data} ${theme}: ${size.join(" × ")} CSS px, ${overflow.rows} rows inside`,
        );
        await context.close();
      }
    }
  }

  // States of the card; «akhaber» is a list the latest session left unchanged (BUG-102).
  for (const data of ["single", "capital", "akhaber"]) {
    const { context, page } = await open(
      { width: 375, height: 800 },
      `show=card&view=changes&data=${data}`,
      "dark",
    );
    await page.screenshot({
      path: path.join(evidenceDir, `card-phone-375-${data}-dark.png`),
      fullPage: true,
    });
    if (data === "akhaber") {
      const facts = await page.evaluate(() => ({
        scroll: document.documentElement.scrollWidth - document.documentElement.clientWidth,
        text: document.querySelector("[data-testid='major-shareholders-card']").textContent,
        chips: [...document.querySelectorAll("[role='group'] button")].map((button) => ({
          text: button.textContent,
          height: Math.round(button.getBoundingClientRect().height),
        })),
      }));
      assert.equal(facts.scroll, 0, "akhaber phone: sideways scroll");
      assert.match(facts.text, /پس از معاملات ۱۲ آذر ۱۴۰۵ · بدون تغییر از ۱۱ آذر ۱۴۰۵/);
      assert.match(facts.text, /در آخرین روز معاملاتی \(۱۲ آذر ۱۴۰۵\) فهرست تغییری نکرد/);
      assert.deepEqual(
        facts.chips.map((chip) => chip.text),
        ["آخرین روز", "۳۰ روز"],
      );
      assert.ok(
        facts.chips.every((chip) => chip.height >= 44),
        "akhaber phone: touch targets",
      );
    }
    record(`card phone 375 state ${data} dark`);
    await context.close();
  }

  // BUG-098: the PNG keeps each element's on-screen size. Another browser lays the text out a little wider; extra word
  // spacing in the picture library's clone stands in for it, and no short label may take a second line. The PNG of the
  // owner's case is drawn through the real renderer and saved.
  // Change 181 «latest-session-date»: the as-of header and the version-2 titles, of an unchanged latest session
  // («akhaber», whose posters show the 30-day period) and of a changed one («session»).
  for (const show of ["picture-card", "picture-changes", "post", "story"]) {
    for (const data of ["khazamia", "default", "many", "capital", "akhaber", "session"]) {
      const period = data === "akhaber" && (show === "post" || show === "story") ? "d30" : "latest";
      const { context, page } = await open(
        { width: 800, height: 1100 },
        `show=${show}&data=${data}&window=${period}`,
        "light",
      );
      for (const spacing of ["0px", "2px", "4px"]) {
        const wrapped = await page.evaluate((value) => window.cloneLabelLines(value), spacing);
        assert.deepEqual(
          wrapped,
          [],
          `${show} ${data} word spacing ${spacing}: labels on two lines`,
        );
      }
      if (data === "khazamia" && show.startsWith("picture")) {
        const png = await page.evaluate(() => window.picturePng());
        await writeFile(
          path.join(evidenceDir, `bug-098-${show}-khazamia.png`),
          Buffer.from(png, "base64"),
        );
      }
      record(`${show} ${data}: short labels stay on one line in the picture, also laid out wider`);
      await context.close();
    }
  }

  // BUG-103: the whole-card picture of the owner's case («akhaber», 30 days) names its period above the tiles, and the
  // changes picture keeps its own title instead. The PNG is drawn through the real renderer and saved.
  for (const [show, period, expected] of [
    ["picture-card", "d30", /^تغییرها در ۳۰ روز اخیر · نسبت به فهرست /],
    ["picture-card", "latest", /^تغییرها در آخرین روز معاملاتی$/],
    ["picture-changes", "d30", null],
  ]) {
    const { context, page } = await open(
      { width: 800, height: 1100 },
      `show=${show}&data=akhaber&window=${period}`,
      "light",
    );
    const facts = await page.evaluate(() => {
      const line = document.querySelector(
        "[data-share-frame] [data-testid='major-shareholders-period']",
      );
      const tiles = document.querySelector(
        "[data-share-frame] [data-testid='major-shareholders-tiles']",
      );
      return {
        text: line?.textContent ?? null,
        visible: line ? line.getBoundingClientRect().height > 0 : false,
        before:
          line && tiles
            ? line.getBoundingClientRect().bottom <= tiles.getBoundingClientRect().top
            : false,
      };
    });
    if (expected) {
      assert.match(facts.text ?? "", expected, `${show} akhaber ${period}: period line`);
      assert.ok(
        facts.visible && facts.before,
        `${show} akhaber ${period}: line shown above the tiles`,
      );
      if (period === "d30") {
        const png = await page.evaluate(() => window.picturePng());
        await writeFile(
          path.join(evidenceDir, `bug-103-${show}-akhaber-d30.png`),
          Buffer.from(png, "base64"),
        );
      }
      record(`${show} akhaber ${period}: «${facts.text}» above the tiles`);
    } else {
      assert.equal(
        facts.text,
        null,
        `${show} akhaber ${period}: no period line in the changes view`,
      );
      record(`${show} akhaber ${period}: the changes picture keeps its own title`);
    }
    await context.close();
  }

  console.log(`\nScreenshots: ${evidenceDir}`);
} finally {
  await browser?.close();
  await server.close();
}
