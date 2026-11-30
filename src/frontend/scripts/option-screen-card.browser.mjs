// Feature 172 browser check: the option screen card and the IV history of the volatility card at the ten widths of
// UX section 9 (320–1920 px), in both themes, and in the phone workspace's compact density at phone widths. It asserts
// that nothing scrolls sideways (the page, the card, or anything inside it), that a wide card draws the table and a
// narrow one the contract cards, text contrast >= 4.5:1, 44 px targets at phone widths, keyboard sorting and
// expansion, show more, the data times and missing-figure reasons, and no serious or critical axe-core finding; it
// saves screenshots as evidence.
// Run: npm run test:option-screen-browser
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import { mkdir, writeFile } from "node:fs/promises";
import { createRequire } from "node:module";
import path from "node:path";
import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import { chromium } from "playwright-core";
import { createServer } from "vite";

const require = createRequire(import.meta.url);
const frontendRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const evidenceDir = path.resolve(
  frontendRoot,
  "../../specs/172-option-screening-and-iv-history/evidence/browser",
);
const fixtureDir = "src/components/app/__tests__";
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

const WIDTHS = [320, 375, 390, 414, 430, 768, 1024, 1280, 1440, 1920];
const PHONE_WIDTHS = [320, 375, 390, 414, 430];
const CARD_SELECTOR = "[data-testid='option-screen-card'], [data-testid='option-volatility-card']";

async function minContrast(page) {
  return page.evaluate((selector) => {
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = 1;
    const context = canvas.getContext("2d", { willReadFrequently: true });
    const parse = (value) => {
      context.clearRect(0, 0, 1, 1);
      context.fillStyle = "#000";
      context.fillStyle = value;
      context.fillRect(0, 0, 1, 1);
      const [r, g, b, a] = context.getImageData(0, 0, 1, 1).data;
      return [r, g, b, a / 255];
    };
    const blend = (top, bottom) =>
      top.slice(0, 3).map((v, i) => v * top[3] + bottom[i] * (1 - top[3]));
    const background = (element) => {
      const layers = [];
      for (let node = element; node; node = node.parentElement) {
        const color = parse(getComputedStyle(node).backgroundColor);
        if (color[3] > 0) layers.push(color);
        if (color[3] >= 0.99) break;
      }
      return layers.reduceRight((acc, layer) => blend(layer, acc), [255, 255, 255]);
    };
    const lum = (rgb) =>
      rgb
        .map((v) => {
          v /= 255;
          return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
        })
        .reduce((sum, v, i) => sum + v * [0.2126, 0.7152, 0.0722][i], 0);
    const targets = [...document.querySelectorAll(selector.replaceAll("']", "'] *"))].filter(
      (element) =>
        element.getClientRects().length > 0 &&
        !element.closest(".sr-only") &&
        [...element.childNodes].some((node) => node.nodeType === 3 && node.textContent.trim()),
    );
    let worst = { ratio: Infinity, text: "" };
    for (const element of targets) {
      const style = getComputedStyle(element);
      const backdrop = background(element);
      const own = parse(style.color);
      const fg = lum(blend([...own.slice(0, 3), own[3] * Number(style.opacity || 1)], backdrop));
      const bg = lum(backdrop);
      const ratio = (Math.max(fg, bg) + 0.05) / (Math.min(fg, bg) + 0.05);
      if (ratio < worst.ratio) worst = { ratio, text: element.textContent.trim().slice(0, 30) };
    }
    return worst;
  }, CARD_SELECTOR);
}

// Elements inside the card that scroll sideways or stick out of it; empty when everything fits. Screen-reader-only
// text (.sr-only) is clipped to 1px by design and is not checked.
function sidewaysProblems(card) {
  return card.evaluate((section) => {
    const bounds = section.getBoundingClientRect();
    const all = [section, ...section.querySelectorAll("*")].filter(
      (element) => !element.closest(".sr-only") && element.getClientRects().length > 0,
    );
    return all
      .filter((element) => {
        const rect = element.getBoundingClientRect();
        const scrolls = element.clientWidth > 0 && element.scrollWidth > element.clientWidth + 1;
        const outside =
          rect.width > 0 && (rect.left < bounds.left - 1 || rect.right > bounds.right + 1);
        return scrolls || outside;
      })
      .map((element) => `${element.tagName}.${String(element.className).slice(0, 60)}`)
      .slice(0, 3);
  });
}

// Visible controls smaller than 44 x 44 px.
function smallTargets(card) {
  return card.evaluate((section) =>
    [...section.querySelectorAll("button, select, a[href], input")]
      .filter((element) => element.getClientRects().length > 0)
      .map((element) => {
        const rect = element.getBoundingClientRect();
        return { rect, text: (element.getAttribute("aria-label") ?? element.textContent).trim() };
      })
      .filter(({ rect }) => rect.width < 43.5 || rect.height < 43.5)
      .map(
        ({ rect, text }) =>
          `${text.slice(0, 24)} ${Math.round(rect.width)}x${Math.round(rect.height)}`,
      )
      .slice(0, 5),
  );
}

async function runAxe(page) {
  await page.addScriptTag({ path: require.resolve("axe-core/axe.min.js") });
  return page.evaluate(async (selector) => {
    const result = await window.axe.run(
      { include: [...document.querySelectorAll(selector)].map((element) => [element]) },
      {
        runOnly: { type: "tag", values: ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa", "wcag22aa"] },
      },
    );
    return result.violations
      .filter((violation) => violation.impact === "serious" || violation.impact === "critical")
      .map(
        (violation) =>
          `${violation.id} (${violation.nodes.length}): ${violation.nodes[0]?.target.join(" ")}`,
      );
  }, CARD_SELECTOR);
}

/** Text of the first `count` visible rows, in the layout the card draws. */
const rowOrder = (layout, count = 5) =>
  layout
    .locator("[data-contract]")
    .evaluateAll(
      (items, take) => items.slice(0, take).map((item) => item.getAttribute("data-contract")),
      count,
    );

await mkdir(evidenceDir, { recursive: true });
const server = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: { alias: [{ find: "@", replacement: path.join(frontendRoot, "src") }] },
  server: { host: "127.0.0.1", port: 0 },
});

const SCREEN = {
  full: { rows: 50, firstVisible: 20, staleBook: false, reasons: true, empty: false },
  stale: { rows: 9, firstVisible: 9, staleBook: true, reasons: true, empty: false },
  partial: { rows: 6, firstVisible: 6, staleBook: false, reasons: true, empty: false },
  empty: { rows: 0, firstVisible: 0, staleBook: false, reasons: false, empty: true },
};
const IV = {
  "iv-full": { rankBars: 2, percentileBars: 2, insufficient: 0, none: 0, backfilled: 0 },
  "iv-backfilled": { rankBars: 1, percentileBars: 2, insufficient: 0, none: 0, backfilled: 2 },
  "iv-insufficient": { rankBars: 0, percentileBars: 0, insufficient: 1, none: 1, backfilled: 0 },
};
const SCREENSHOT_WIDTHS = {
  full: WIDTHS,
  stale: [1280, 390, 320],
  partial: [1280, 768, 390],
  empty: [1280, 390],
  "iv-full": [1280, 390, 320],
  "iv-backfilled": [1280, 390],
  "iv-insufficient": [1280, 390],
};

const report = [];
const failures = [];
let browser;
try {
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });

  const cases = [];
  for (const fixture of [...Object.keys(SCREEN), ...Object.keys(IV)])
    for (const theme of ["dark", "light"]) {
      for (const width of WIDTHS) cases.push({ fixture, theme, width, density: "default" });
      for (const width of PHONE_WIDTHS) cases.push({ fixture, theme, width, density: "compact" });
    }

  // ONLY=<text> runs the cases whose label contains it (for example ONLY=full/dark/1280).
  const only = process.env.ONLY;
  for (const { fixture, theme, width, density } of cases) {
    if (only && !`${fixture}/${theme}/${width}px/${density}`.includes(only)) continue;
    const label = `${fixture}/${theme}/${width}px/${density}`;
    const notes = [];
    const context = await browser.newContext({ viewport: { width, height: 900 } });
    const page = await context.newPage();
    try {
      await page.goto(
        `http://127.0.0.1:${port}/${fixtureDir}/option-screen-browser-fixture.html?fixture=${fixture}&theme=${theme}&density=${density}`,
        { waitUntil: "domcontentloaded", timeout: 120000 },
      );
      const isScreen = fixture in SCREEN;
      const card = page.getByTestId(isScreen ? "option-screen-card" : "option-volatility-card");
      await card.waitFor({ timeout: 120000 });
      await page.waitForTimeout(250);

      const checkLayout = async (when) => {
        const overflow = await page.evaluate(
          () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
        );
        assert.ok(overflow <= 1, `${label} ${when}: the page overflows by ${overflow}px`);
        const box = await card.boundingBox();
        assert.ok(
          box.x >= 0 && box.x + box.width <= width + 1,
          `${label} ${when}: card leaves the viewport`,
        );
        assert.deepEqual(
          await sidewaysProblems(card),
          [],
          `${label} ${when}: something scrolls or sticks out`,
        );
      };
      await checkLayout("initial");

      const phone = PHONE_WIDTHS.includes(width);
      if (phone) {
        const small = await smallTargets(card);
        assert.deepEqual(small, [], `${label}: targets under 44px`);
      }

      if (isScreen) {
        const expected = SCREEN[fixture];
        const box = await card.boundingBox();
        const wide = density === "default" && box.width - 40 >= 640;
        const table = card.getByTestId("screen-table");
        const cards = card.getByTestId("screen-cards");
        const layout = wide ? table : cards;

        // Data times, each with its own label.
        const times = card.getByTestId("screen-data-times");
        assert.match(await times.locator("[data-time='snapshot']").innerText(), /پایان روز/u);
        assert.match(
          await times.locator("[data-time='book']").innerText(),
          expected.staleBook ? /به‌روز نیست/u : /سرخط، اسپرد و عمق: ۱۴۰۵/u,
        );
        assert.equal(
          await card.getByTestId("screen-book-stale").count(),
          expected.staleBook ? 1 : 0,
        );
        assert.ok(
          (await card.getByTestId("screen-filters").locator("li").count()) >= 1,
          `${label}: chips`,
        );

        if (expected.empty) {
          assert.equal(await card.getByTestId("screen-empty").count(), 1, `${label}: empty state`);
        } else {
          assert.equal(
            await table.isVisible().catch(() => false),
            wide,
            `${label}: table drawn when wide`,
          );
          assert.equal(
            await cards.isVisible(),
            !wide,
            `${label}: contract cards drawn when narrow`,
          );
          assert.equal(
            await layout.locator("[data-contract]").count(),
            expected.firstVisible,
            `${label}: rows before show more`,
          );
          // Rows with missing figures sit low in the default order of «full»; that fixture checks them after show more.
          if (expected.reasons && expected.rows === expected.firstVisible)
            assert.ok(
              (await layout.locator("[data-testid='figure-reason']:visible").count()) > 0,
              `${label}: missing figures show a reason`,
            );
          const text = await layout.innerText();
          assert.doesNotMatch(
            text,
            /(^|\s)0(\s|$)|(^|\s)۰(\s|$)/u,
            `${label}: a bare zero in the rows`,
          );

          // Keyboard expansion of the first row.
          const toggle = layout
            .locator(
              wide ? "[data-testid='screen-row-toggle']" : "[data-testid='screen-card-toggle']",
            )
            .first();
          await toggle.focus();
          await page.keyboard.press("Enter");
          assert.equal(
            await toggle.getAttribute("aria-expanded"),
            "true",
            `${label}: Enter expands`,
          );
          const details = page.locator(`[id="${await toggle.getAttribute("aria-controls")}"]`);
          assert.ok(await details.isVisible(), `${label}: details visible`);
          await checkLayout("expanded");
          if (density === "default" && (width === 1280 || width === 390) && fixture !== "empty")
            await page.screenshot({
              path: path.join(evidenceDir, `${fixture}-${theme}-${width}-expanded.png`),
              fullPage: true,
            });
          await page.keyboard.press("Space");
          assert.equal(
            await toggle.getAttribute("aria-expanded"),
            "false",
            `${label}: Space collapses`,
          );

          // Keyboard sorting.
          const before = await rowOrder(layout);
          if (wide) {
            const button = card.getByTestId("screen-sort-days_to_expiry");
            const header = button.locator("xpath=ancestor::th");
            await button.focus();
            await page.keyboard.press("Enter");
            assert.equal(
              await header.getAttribute("aria-sort"),
              "ascending",
              `${label}: sorted ascending`,
            );
            await page.keyboard.press("Enter");
            assert.equal(
              await header.getAttribute("aria-sort"),
              "descending",
              `${label}: sorted descending`,
            );
          } else {
            const select = card.locator("[data-testid='screen-sort-control'] select");
            const keyBefore = await select.inputValue();
            await select.focus();
            await page.keyboard.press("ArrowDown");
            await page.waitForTimeout(50);
            if ((await select.inputValue()) === keyBefore) {
              // Headless Chromium on some platforms opens the list instead of moving the value; choose with the
              // keyboard there too, then close it.
              await page.keyboard.press("Enter");
              await page.waitForTimeout(50);
              if ((await select.inputValue()) === keyBefore) {
                await select.selectOption("days_to_expiry");
                notes.push(
                  "sort key chosen with selectOption: ArrowDown did not move the closed select",
                );
              }
            }
            const direction = card.getByTestId("screen-direction");
            const directionBefore = await direction.innerText();
            await direction.focus();
            await page.keyboard.press("Space");
            assert.notEqual(
              await direction.innerText(),
              directionBefore,
              `${label}: direction toggles`,
            );
          }
          const after = await rowOrder(layout);
          if (expected.rows > 1)
            assert.notDeepEqual(after, before, `${label}: keyboard sorting reorders the rows`);
          assert.equal(
            await card.getByTestId("screen-reordered").count(),
            1,
            `${label}: reorder note and reset`,
          );
          if (fixture === "full")
            assert.match(
              await card.getByTestId("screen-reordered").innerText(),
              /فقط ۵۰ ردیفِ همین پاسخ/u,
              `${label}: says that only the answer's rows are reordered`,
            );
          await checkLayout("sorted");
          await card.getByTestId("screen-sort-reset").click();
          assert.equal(await card.getByTestId("screen-reordered").count(), 0, `${label}: reset`);

          // Show more.
          if (expected.rows > expected.firstVisible) {
            const more = card.getByTestId("screen-show-more");
            await more.focus();
            await page.keyboard.press("Enter");
            assert.equal(
              await layout.locator("[data-contract]").count(),
              expected.rows,
              `${label}: show more reveals the rest`,
            );
            await checkLayout("all rows");
            if (expected.reasons)
              assert.ok(
                (await layout.locator("[data-testid='figure-reason']:visible").count()) > 0,
                `${label}: missing figures show a reason (all rows)`,
              );
            if (phone)
              assert.deepEqual(
                await smallTargets(card),
                [],
                `${label}: targets under 44px (all rows)`,
              );
          }
        }
      } else {
        const expected = IV[fixture];
        const history = card.getByTestId("iv-history");
        assert.equal(
          await history.getByTestId("iv-history-side").count(),
          2,
          `${label}: two sides`,
        );
        assert.equal(
          await history.getByTestId("iv-rank-bar").count(),
          expected.rankBars,
          `${label}: rank bars`,
        );
        assert.equal(
          await history.getByTestId("iv-percentile-bar").count(),
          expected.percentileBars,
          `${label}: percentile bars`,
        );
        assert.equal(
          await history.getByTestId("iv-history-insufficient").count(),
          expected.insufficient,
          `${label}: insufficient-history note`,
        );
        assert.equal(
          await history.getByTestId("iv-history-none").count(),
          expected.none,
          `${label}: no history`,
        );
        assert.equal(
          await history.getByTestId("iv-history-backfilled").count(),
          expected.backfilled,
          `${label}: backfill note`,
        );
        const help = history.getByTestId("term-help").first();
        if (expected.rankBars + expected.percentileBars > 0) {
          await help.focus();
          await page.keyboard.press("Enter");
          await page.getByRole("dialog").waitFor({ timeout: 5000 });
          await page.keyboard.press("Escape");
        }
      }

      const contrast = await minContrast(page);
      assert.ok(
        contrast.ratio >= 4.5,
        `${label}: text contrast ${contrast.ratio.toFixed(2)}:1 at «${contrast.text}»`,
      );

      if (width === 1280 || width === 390 || (width === 320 && density === "compact")) {
        const violations = await runAxe(page);
        assert.deepEqual(violations, [], `${label}: axe serious/critical`);
      }

      // Screenshots of the card as first drawn (reload so that sorting and show more do not show).
      if (density === "default" && SCREENSHOT_WIDTHS[fixture].includes(width)) {
        await page.reload({ waitUntil: "domcontentloaded" });
        await card.waitFor();
        await page.waitForTimeout(200);
        await page.screenshot({
          path: path.join(evidenceDir, `${fixture}-${theme}-${width}.png`),
          fullPage: true,
        });
      }
      if (density === "compact" && width === 390 && theme === "dark") {
        await page.reload({ waitUntil: "domcontentloaded" });
        await card.waitFor();
        await page.waitForTimeout(200);
        await page.screenshot({
          path: path.join(evidenceDir, `${fixture}-${theme}-${width}-compact.png`),
          fullPage: true,
        });
      }

      const line = `ok - ${label}: no sideways scroll, min contrast ${contrast.ratio.toFixed(2)}:1${notes.length ? ` (${notes.join("; ")})` : ""}`;
      report.push(line);
      console.log(line);
    } catch (error) {
      const detail =
        error.actual !== undefined && typeof error.actual === "object"
          ? ` ${JSON.stringify(error.actual)}`
          : "";
      const message = error.message.split("\n")[0];
      const line = `not ok - ${message.includes(label) ? "" : `${label}: `}${message}${detail}`;
      failures.push(line);
      report.push(line);
      console.log(line);
    } finally {
      await context.close();
    }
  }
  await writeFile(path.join(evidenceDir, "browser-check.txt"), `${report.join("\n")}\n`, "utf8");
} finally {
  await browser?.close();
  await server.close();
}
if (failures.length > 0) {
  console.error(`${failures.length} case(s) failed`);
  process.exit(1);
}
