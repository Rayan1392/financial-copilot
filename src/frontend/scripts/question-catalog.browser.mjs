// Browser verification of the askable question catalog (Feature 183) on the empty `/chat` page and the `/m` home, in
// both themes. It checks horizontal scroll, clipped text, text contrast >= 4.5:1, touch target sizes, the column
// layout, focus handling, and what a row sends (direct, symbol picker, composer prefill), and saves screenshots as
// evidence. It drives a local Chrome or Edge against a Vite server of the fixture
// `src/components/app/__tests__/question-catalog-browser-fixture.html`; no API is needed.
//
//   node scripts/question-catalog.browser.mjs [--evidence <dir relative to the repository root>]
//
// It is deliberately not named *.test.mjs, so Vitest does not collect it.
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
  evidenceArgument > 0
    ? process.argv[evidenceArgument + 1]
    : "specs/183-askable-question-catalog/evidence/browser",
);
const fixturePath = "src/components/app/__tests__/question-catalog-browser-fixture.html";
const stubsPath = path.join(
  frontendRoot,
  "src/components/app/__tests__/question-catalog-browser-stubs.ts",
);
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

const HEADLINE = "الان به چه پرسش‌هایی پاسخ می‌دهم؟";
const TITLE = "پرسش‌هایی که الان پاسخ می‌دهم";
const QUESTIONS = 19;
const TOPICS = 6;

const log = [];
const record = (line) => {
  log.push(line);
  console.log(`ok - ${line}`);
};

// Every text node's element against its own resolved background (oklch resolved through a 1-pixel canvas).
async function minContrast(page) {
  return page.evaluate(() => {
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
    const ratio = (a, b) => (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    const visible = (element) => {
      const box = element.getBoundingClientRect();
      return box.width > 0 && box.height > 0 && !element.closest(".sr-only, [hidden]");
    };
    const targets = [
      ...document.querySelectorAll("[data-testid='catalog-root'] *, [role='dialog'] *"),
    ].filter(
      (element) =>
        !element.closest("svg") &&
        visible(element) &&
        // A placeholder is a hint, not content; the field's own text is checked when typed.
        !(element instanceof HTMLTextAreaElement) &&
        !(element instanceof HTMLInputElement) &&
        [...element.childNodes].some((node) => node.nodeType === 3 && node.textContent.trim()),
    );
    return targets
      .map((element) => {
        const bg = background(element);
        const color = getComputedStyle(element).color;
        const fg = parse(color);
        return {
          value: ratio(lum(blend(fg, bg)), lum(bg)),
          text: element.textContent.trim().slice(0, 40),
          color,
          background: String(bg),
        };
      })
      .reduce((worst, item) => (item.value < worst.value ? item : worst), { value: Infinity });
  });
}

async function settle(page, theme) {
  await page.evaluate(
    (light) => document.documentElement.classList.toggle("light", light),
    theme === "light",
  );
  await page.evaluate(async () => {
    await new Promise((resolve) => requestAnimationFrame(resolve));
    await Promise.allSettled(document.getAnimations().map((animation) => animation.finished));
    await document.fonts.ready;
  });
}

async function assertNoOverflow(page, label) {
  const overflow = await page.evaluate(
    () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
  );
  assert.ok(overflow <= 1, `${label}: horizontal scroll of ${overflow}px`);
}

async function assertContrast(page, label) {
  const worst = await minContrast(page);
  assert.ok(
    worst.value >= 4.5,
    `${label}: text contrast ${worst.value.toFixed(2)} ${JSON.stringify(worst)}`,
  );
  return worst.value;
}

const sent = (page) => page.getByTestId("sent").textContent();

await mkdir(evidenceDir, { recursive: true });
const server = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: [
      // The fixture has no server and no router: these are stand-ins.
      { find: "@tanstack/react-start", replacement: stubsPath },
      { find: "@/lib/metadata.functions", replacement: stubsPath },
      { find: "@/components/app/assisted-query-dialog", replacement: stubsPath },
      { find: "@/components/release-notes/release-version-link", replacement: stubsPath },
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
  const url = (view, state = "ready", watch = "0") =>
    `http://127.0.0.1:${port}/${fixturePath}?view=${view}&state=${state}&watch=${watch}`;
  const open = async (context, view, state, watch) => {
    const page = await context.newPage();
    await page.goto(url(view, state, watch), { waitUntil: "domcontentloaded", timeout: 120000 });
    await page.getByTestId("catalog-root").waitFor({ timeout: 120000 });
    return page;
  };

  // ---- Desktop: the empty `/chat` page, closed and open ----
  for (const width of [1440, 1024, 768, 375]) {
    for (const theme of ["dark", "light"]) {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      const page = await open(context, "desktop");
      await settle(page, theme);
      const label = `desktop ${width} ${theme}`;
      const root = page.getByTestId("catalog-root");

      // Closed: headline, summary, composer, one chip per topic; no row.
      const headline = page.getByRole("button", { name: HEADLINE });
      assert.equal(await headline.getAttribute("aria-expanded"), "false", `${label}: headline`);
      assert.equal(
        await page.getByRole("navigation", { name: "موضوع‌ها" }).getByRole("button").count(),
        TOPICS,
        `${label}: topic chips`,
      );
      assert.equal(
        await page.getByTestId("question-topic").count(),
        0,
        `${label}: rows while closed`,
      );
      await assertNoOverflow(page, `${label} closed`);
      const closedContrast = await assertContrast(page, `${label} closed`);
      const chipHeights = await page
        .getByRole("navigation", { name: "موضوع‌ها" })
        .getByRole("button")
        .evaluateAll((chips) => chips.map((chip) => chip.getBoundingClientRect().height));
      assert.ok(
        Math.min(...chipHeights) >= 44,
        `${label}: a chip is ${Math.min(...chipHeights)}px`,
      );
      // Change funds-experimental-mark: the «آزمایشی» tag sits on the funds chip's top edge, inside the chip's width
      // and within the row gap above it, so it never covers the chip's text or a chip of the row above.
      const tag = await page
        .getByRole("navigation", { name: "موضوع‌ها" })
        .getByTestId("topic-experimental-mark")
        .evaluate((mark) => {
          const chip = mark.closest("button").getBoundingClientRect();
          const box = mark.getBoundingClientRect();
          return {
            above: chip.top - box.top,
            inside: box.left >= chip.left && box.right <= chip.right,
          };
        });
      assert.ok(
        tag.inside && tag.above > 0 && tag.above <= 10,
        `${label}: experimental tag ${JSON.stringify(tag)}`,
      );
      await page.screenshot({
        path: path.join(evidenceDir, `desktop-closed-${width}-${theme}.png`),
      });

      // Open: every topic and question, rows of at least 44 px, two columns on a wide column.
      await headline.click();
      await page.getByRole("heading", { level: 1, name: TITLE }).waitFor();
      await settle(page, theme);
      assert.equal(await page.getByTestId("question-topic").count(), TOPICS, `${label}: topics`);
      const rows = page.getByTestId("question-topic").getByRole("button");
      assert.equal(await rows.count(), QUESTIONS, `${label}: rows`);
      const rowHeights = await rows.evaluateAll((items) =>
        items.map((item) => item.getBoundingClientRect().height),
      );
      assert.ok(Math.min(...rowHeights) >= 44, `${label}: a row is ${Math.min(...rowHeights)}px`);
      const columns = await page
        .getByTestId("question-topic")
        .evaluateAll(
          (sections) =>
            new Set(sections.map((section) => Math.round(section.getBoundingClientRect().left)))
              .size,
        );
      // The catalog follows the width of its own column (a container query at 42rem), not the viewport.
      assert.equal(columns, width >= 768 ? 2 : 1, `${label}: ${columns} column(s)`);
      const clipped = await root.evaluate((element) =>
        [...element.querySelectorAll("button, h1, h2, p")]
          .filter((node) => node.scrollWidth > node.clientWidth + 1)
          .map((node) => node.textContent?.slice(0, 40)),
      );
      assert.deepEqual(clipped, [], `${label}: clipped content`);
      await assertNoOverflow(page, `${label} open`);
      const openContrast = await assertContrast(page, `${label} open`);
      record(
        `${label}: closed and open, ${columns} column(s), rows >= ${Math.min(...rowHeights).toFixed(0)}px, no scroll, nothing clipped, contrast >= ${Math.min(closedContrast, openContrast).toFixed(2)}`,
      );
      await page.screenshot({
        path: path.join(evidenceDir, `desktop-open-${width}-${theme}.png`),
        fullPage: true,
      });
      await context.close();
    }
  }

  // ---- Desktop: focus, Escape, and what a row sends ----
  {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
    const page = await open(context, "desktop", "ready", "1");
    const headline = page.getByRole("button", { name: HEADLINE });

    await headline.focus();
    await page.keyboard.press("Enter");
    const title = page.getByRole("heading", { level: 1, name: TITLE });
    await title.waitFor();
    assert.ok(
      await title.evaluate((node) => node === document.activeElement),
      "focus on the title",
    );
    await page.keyboard.press("Escape");
    await headline.waitFor();
    assert.ok(
      await headline.evaluate((node) => node === document.activeElement),
      "focus back on the headline",
    );
    record(
      "desktop keyboard: Enter opens with the focus on the title, Escape closes and returns it",
    );

    // A chip opens on its topic.
    await page
      .getByRole("navigation", { name: "موضوع‌ها" })
      .getByRole("button", { name: "اختیار معامله" })
      .click();
    const topicTitle = page.getByRole("heading", { level: 2, name: "اختیار معامله" });
    await topicTitle.waitFor();
    assert.ok(
      await topicTitle.evaluate((node) => node === document.activeElement),
      "focus on the chosen topic",
    );
    record("desktop chip: opens the catalog with the focus on the chosen topic");

    // A question without a slot is sent as it is.
    await page.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }).click();
    assert.equal(await sent(page), "رتبه‌بندی گزارش‌های ماهانه را نشان بده");

    // A symbol question opens the picker; the picked symbol sends the question.
    await page.getByRole("button", { name: /کدام صندوق‌ها نماد دارند؟/ }).click();
    const dialog = page.getByRole("dialog");
    await dialog.waitFor();
    assert.match(await page.getByTestId("question-picker-preview").textContent(), /کدام صندوق‌ها/);
    await dialog.getByRole("option", { name: "فملی" }).click();
    await dialog.waitFor({ state: "hidden" });
    assert.equal(
      await sent(page),
      "رتبه‌بندی گزارش‌های ماهانه را نشان بده|کدام صندوق‌ها فملی دارند؟",
    );

    // Closing the picker sends nothing and returns the focus to the row.
    const gaugeRow = page.getByRole("button", { name: /گیج‌های ارزش‌گذاری نماد/ });
    await gaugeRow.click();
    await dialog.waitFor();
    await page.keyboard.press("Escape");
    await dialog.waitFor({ state: "hidden" });
    assert.ok(
      await gaugeRow.evaluate((node) => node === document.activeElement),
      "focus on the row",
    );
    assert.equal((await sent(page)).split("|").length, 2, "closing the picker sent a question");
    // The catalog is still open: Escape in the dialog did not close it.
    assert.equal(await page.getByTestId("question-topic").count(), TOPICS);

    // A fund question fills the composer with its example selected, and sends nothing.
    await page.getByRole("button", { name: /پرتفوی صندوق/ }).click();
    const field = page.getByRole("textbox");
    assert.equal(await field.inputValue(), "پرتفوی اهرم");
    assert.equal(
      await field.evaluate((node) => node.value.slice(node.selectionStart, node.selectionEnd)),
      "اهرم",
    );
    assert.ok(
      await field.evaluate((node) => node === document.activeElement),
      "focus on the composer",
    );
    await page.keyboard.type("موج");
    await page.keyboard.press("Enter");
    assert.equal((await sent(page)).split("|").at(-1), "پرتفوی موج");
    record(
      "desktop rows: direct question sent, symbol picked, picker closed without sending, fund question prefilled",
    );
    await context.close();
  }

  // ---- Desktop: loading and failed catalog ----
  for (const state of ["loading", "failed"]) {
    const context = await browser.newContext({ viewport: { width: 1280, height: 900 } });
    const page = await open(context, "desktop", state);
    assert.equal(await page.getByRole("navigation", { name: "موضوع‌ها" }).count(), 0);
    await page.getByRole("button", { name: HEADLINE }).click();
    if (state === "failed") {
      await page.getByRole("alert").waitFor();
      await page.getByRole("button", { name: "تلاش دوباره" }).waitFor();
    } else {
      await page.getByText("در حال بارگذاری فهرست پرسش‌ها…").waitFor();
    }
    // The composer still sends.
    await page.getByRole("textbox").fill("روند فروش فولاد");
    await page.getByRole("button", { name: "ارسال" }).click();
    assert.equal(await sent(page), "روند فروش فولاد");
    record(`desktop ${state} catalog: message shown, the composer still sends`);
    await context.close();
  }

  // ---- Phone: the `/m` home and the catalog sheet ----
  for (const width of [430, 375, 360, 320]) {
    for (const theme of ["dark", "light"]) {
      const context = await browser.newContext({
        viewport: { width, height: width === 320 ? 640 : 812 },
        hasTouch: true,
        isMobile: true,
      });
      const page = await open(context, "mobile");
      await settle(page, theme);
      const label = `mobile ${width} ${theme}`;

      await page.getByRole("heading", { level: 1, name: HEADLINE }).waitFor();
      const openButton = page.getByRole("button", { name: "دیدن پرسش‌ها" });
      const askButton = page.getByRole("button", { name: "چه بپرسم؟" });
      const openBox = await openButton.boundingBox();
      const askBox = await askButton.boundingBox();
      assert.ok(openBox.height >= 48, `${label}: the catalog button is ${openBox.height}px high`);
      assert.ok(
        askBox.width >= 48 && askBox.height >= 48,
        `${label}: the composer button is ${askBox.width}x${askBox.height}`,
      );
      // The headline block sits in the lower half of the screen, near the thumb.
      const viewportHeight = page.viewportSize().height;
      assert.ok(
        openBox.y > viewportHeight * 0.35,
        `${label}: the catalog button is at ${openBox.y}px of ${viewportHeight}px`,
      );
      await assertNoOverflow(page, `${label} home`);
      const homeContrast = await assertContrast(page, `${label} home`);
      await page.screenshot({ path: path.join(evidenceDir, `mobile-home-${width}-${theme}.png`) });

      await openButton.click();
      const sheet = page.getByRole("dialog");
      await sheet.waitFor();
      await page.waitForTimeout(600); // the sheet slides in
      const rows = sheet.getByTestId("question-topic").getByRole("button");
      assert.equal(await rows.count(), QUESTIONS, `${label}: rows`);
      const rowHeights = await rows.evaluateAll((items) =>
        items.map((item) => item.getBoundingClientRect().height),
      );
      assert.ok(Math.min(...rowHeights) >= 56, `${label}: a row is ${Math.min(...rowHeights)}px`);
      const chipHeights = await sheet
        .getByRole("navigation", { name: "پرش به موضوع" })
        .getByRole("button")
        .evaluateAll((chips) => chips.map((chip) => chip.getBoundingClientRect().height));
      assert.ok(
        Math.min(...chipHeights) >= 44,
        `${label}: a chip is ${Math.min(...chipHeights)}px`,
      );
      const clipped = await sheet
        .getByTestId("question-topic")
        .getByRole("button")
        .evaluateAll((items) =>
          items
            .filter((item) => item.scrollWidth > item.clientWidth + 1)
            .map((item) => item.textContent?.slice(0, 40)),
        );
      assert.deepEqual(clipped, [], `${label}: clipped rows`);
      await assertNoOverflow(page, `${label} sheet`);
      const sheetContrast = await assertContrast(page, `${label} sheet`);
      record(
        `${label}: home and sheet, rows >= ${Math.min(...rowHeights).toFixed(0)}px, no scroll, nothing clipped, contrast >= ${Math.min(homeContrast, sheetContrast).toFixed(2)}`,
      );
      await page.screenshot({ path: path.join(evidenceDir, `mobile-sheet-${width}-${theme}.png`) });
      await context.close();
    }
  }

  // ---- Phone: what a row sends ----
  {
    const context = await browser.newContext({
      viewport: { width: 375, height: 812 },
      hasTouch: true,
      isMobile: true,
    });
    const page = await open(context, "mobile", "ready", "1");
    const sheet = page.getByRole("dialog");

    // The composer button opens the same sheet.
    await page.getByRole("button", { name: "چه بپرسم؟" }).click();
    await sheet.waitFor();
    await sheet.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }).click();
    await sheet.waitFor({ state: "hidden" });
    assert.equal(await sent(page), "رتبه‌بندی گزارش‌های ماهانه را نشان بده");

    // A symbol question opens the picker in the same sheet, with a way back.
    await page.getByRole("button", { name: "دیدن پرسش‌ها" }).click();
    await sheet.waitFor();
    await sheet.getByRole("button", { name: /روند فروش ماهانه نماد/ }).click();
    await sheet.getByRole("button", { name: "بازگشت به فهرست" }).click();
    assert.equal(await sheet.getByTestId("question-topic").count(), TOPICS, "back to the list");
    await sheet.getByRole("button", { name: /روند فروش ماهانه نماد/ }).click();
    await sheet.getByRole("option", { name: "شپنا" }).click();
    await sheet.waitFor({ state: "hidden" });
    assert.equal((await sent(page)).split("|").at(-1), "روند فروش ماهانه شپنا را نشان بده");

    // A contract question fills the composer with its example selected.
    await page.getByRole("button", { name: "دیدن پرسش‌ها" }).click();
    await sheet.waitFor();
    await sheet.getByRole("button", { name: /سود و زیان قرارداد در سررسید/ }).click();
    await sheet.waitFor({ state: "hidden" });
    const field = page.getByRole("textbox");
    assert.equal(await field.inputValue(), "سود و زیان ضمخا۹۰۲۱ در سررسید");
    await page.waitForTimeout(400);
    assert.equal(
      await field.evaluate((node) => node.value.slice(node.selectionStart, node.selectionEnd)),
      "ضمخا۹۰۲۱",
    );
    assert.equal((await sent(page)).split("|").length, 2, "the contract question was sent");
    record(
      "mobile rows: composer button opens the sheet, direct question sent, symbol picked after going back, contract question prefilled",
    );
    await context.close();
  }

  await writeFile(path.join(evidenceDir, "question-catalog-browser.log"), `${log.join("\n")}\n`);
  console.log(`\n${log.length} checks passed; evidence in ${evidenceDir}`);
} finally {
  await browser?.close();
  await server.close();
}
