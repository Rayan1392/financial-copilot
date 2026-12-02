// Change 168 «option-answer-refresh» browser check (AC-09, AC-12): the «به‌روزرسانی» control of the option comparison
// card, since step 2 of the contract analysis, volatility and screen cards and since step 3 of the scenario card, at
// desktop and phone widths, in both
// themes, in the table and the contract-card layouts. It asserts that nothing scrolls
// sideways before, during and after a refresh, that the button is reached and pressed by keyboard, has its name and a
// 44 px touch target where the layout is a phone's, that the refreshed figures and data time replace the old ones, that
// each outcome shows its line, and text contrast >= 4.5:1; it saves screenshots as evidence.
// Run: npm run test:option-answer-refresh-browser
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
const evidenceDir = path.resolve(
  frontendRoot,
  "../../specs/168-option-comparison-answers/changes/option-answer-refresh/evidence/browser",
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

const LABEL = "به‌روزرسانی";
const NOTICE = {
  same: "دادهٔ تازه‌تری ثبت نشده است.",
  failed: "به‌روزرسانی انجام نشد؛ داده‌های قبلی نمایش داده می‌شود.",
  limited: "کمی بعد دوباره امتحان کنید.",
};

const CARD_TEST_ID = {
  comparison: "option-comparison-card",
  contract: "option-contract-analysis-card",
  volatility: "option-volatility-card",
  screen: "option-screen-card",
  scenario: "option-scenario-card",
};

async function minContrast(page, testId) {
  return page.evaluate((testId) => {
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
    const targets = [...document.querySelectorAll(`[data-testid='${testId}'] *`)].filter(
      (element) =>
        [...element.childNodes].some((node) => node.nodeType === 3 && node.textContent.trim()),
    );
    let worst = { ratio: Infinity, text: "" };
    for (const element of targets) {
      const backdrop = background(element);
      const fg = lum(blend(parse(getComputedStyle(element).color), backdrop));
      const bg = lum(backdrop);
      const ratio = (Math.max(fg, bg) + 0.05) / (Math.min(fg, bg) + 0.05);
      if (ratio < worst.ratio) worst = { ratio, text: element.textContent.trim().slice(0, 30) };
    }
    return worst;
  }, testId);
}

// Elements inside the card that scroll sideways or stick out of it; empty when everything fits.
function sidewaysProblems(card) {
  return card.evaluate((section) => {
    const bounds = section.getBoundingClientRect();
    const all = [section, ...section.querySelectorAll("*")];
    return all
      .filter((element) => {
        // A line for screen readers only is clipped to one pixel on purpose; it is not on screen and cannot scroll.
        if (element.classList.contains("sr-only")) return false;
        const rect = element.getBoundingClientRect();
        const scrolls = element.clientWidth > 0 && element.scrollWidth > element.clientWidth + 1;
        const outside =
          rect.width > 0 && (rect.left < bounds.left - 1 || rect.right > bounds.right + 1);
        return scrolls || outside;
      })
      .map((element) => `${element.tagName}.${element.className}`)
      .slice(0, 3);
  });
}

await mkdir(evidenceDir, { recursive: true });
const server = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: { alias: [{ find: "@", replacement: path.join(frontendRoot, "src") }] },
  server: { host: "127.0.0.1", port: 0 },
});

const report = [];
let browser;
try {
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });

  const widths = [1440, 1366, 1024, 768, 640, 412, 390, 360, 320];
  const cases = [];
  const comparison = { card: "comparison" };
  for (const theme of ["dark", "light"])
    for (const width of widths)
      cases.push({
        ...comparison,
        fixture: "calls",
        theme,
        width,
        density: "default",
        answer: "newer",
      });
  // The widest figures of the table, and a book that was not current when the answer was saved.
  for (const theme of ["dark", "light"]) {
    cases.push({
      ...comparison,
      fixture: "wide",
      theme,
      width: 1440,
      density: "default",
      answer: "newer",
    });
    cases.push({
      ...comparison,
      fixture: "stale",
      theme,
      width: 360,
      density: "default",
      answer: "newer",
    });
    cases.push({
      ...comparison,
      fixture: "calls",
      theme,
      width: 390,
      density: "compact",
      answer: "newer",
    });
    cases.push({
      ...comparison,
      fixture: "calls",
      theme,
      width: 1280,
      density: "compact",
      answer: "newer",
    });
    for (const answer of ["same", "failed", "limited", "slow"])
      for (const width of [1440, 320])
        cases.push({ ...comparison, fixture: "calls", theme, width, density: "default", answer });
  }
  // Step 2: the three analytics cards; step 3: the scenario card.
  for (const card of ["contract", "volatility", "screen", "scenario"])
    for (const theme of ["dark", "light"]) {
      for (const width of [1440, 1024, 768, 412, 360, 320])
        cases.push({ card, fixture: "default", theme, width, density: "default", answer: "newer" });
      cases.push({
        card,
        fixture: "default",
        theme,
        width: 390,
        density: "compact",
        answer: "newer",
      });
      for (const answer of ["same", "failed"])
        for (const width of [1440, 320])
          cases.push({ card, fixture: "default", theme, width, density: "default", answer });
    }

  for (const { card: kind, fixture, theme, width, density, answer } of cases) {
    const label = `${kind}/${fixture}/${theme}/${width}px/${density}/${answer}`;
    const context = await browser.newContext({ viewport: { width, height: 900 } });
    const page = await context.newPage();
    await page.goto(
      `http://127.0.0.1:${port}/${fixtureDir}/option-answer-refresh-browser-fixture.html?card=${kind}&fixture=${fixture}&theme=${theme}&density=${density}&answer=${answer}`,
      { waitUntil: "domcontentloaded", timeout: 120000 },
    );
    const card = page.getByTestId(CARD_TEST_ID[kind]);
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    const fits = async (when) => {
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px ${when}`);
      assert.deepEqual(
        await sidewaysProblems(card),
        [],
        `${label}: something scrolls or sticks out inside the card ${when}`,
      );
      const contrast = await minContrast(page, CARD_TEST_ID[kind]);
      assert.ok(
        contrast.ratio >= 4.5,
        `${label}: text contrast ${contrast.ratio.toFixed(2)}:1 at «${contrast.text}» ${when}`,
      );
      return contrast.ratio;
    };

    const control = card.getByTestId("option-answer-refresh");
    const button = control.getByRole("button", { name: LABEL });
    const status = card.getByTestId("option-answer-refresh-status");
    // The screen names its data times in its own group; the other cards beside the button.
    const dataTime =
      kind === "screen"
        ? card.getByTestId("screen-data-times")
        : card.getByTestId("option-answer-data-time");
    await button.waitFor();
    assert.equal(
      await card.getByText("به‌روزرسانی اعتباری کم نمی‌کند.").count(),
      1,
      `${label}: free`,
    );
    // The volatility card names the underlying's price time beside the button and keeps the order book time below.
    if (kind !== "screen")
      assert.equal(
        await card.getByText(/زمان عمق سفارش/).count(),
        kind === "volatility" ? 1 : 0,
        `${label}: one order book time`,
      );
    const before = await fits("before the refresh");

    // The layout of a phone: the phone workspace at any width, and the desktop chat below its `md` breakpoint.
    const box = await button.boundingBox();
    if (density === "compact" || width < 768)
      assert.ok(box.height >= 44, `${label}: touch target ${box.height}px`);

    // Keyboard: the button takes focus, shows it, and Enter presses it.
    const timeBefore = await dataTime.textContent();
    const firstRow =
      kind !== "comparison" || fixture === "stale"
        ? null
        : await card
            .locator("tbody tr td:nth-child(3), [data-testid='option-contract'] dd")
            .filter({ visible: true })
            .first()
            .textContent();
    await button.focus();
    assert.ok(
      await button.evaluate((element) => element === document.activeElement),
      `${label}: the button takes focus`,
    );
    assert.ok(
      await button.evaluate((element) => element.matches(":focus-visible")),
      `${label}: focus is visible`,
    );
    await page.keyboard.press("Enter");

    if (answer === "slow") {
      await card.getByRole("button", { name: "در حال به‌روزرسانی…" }).waitFor();
      const busy = card.getByRole("button", { name: "در حال به‌روزرسانی…" });
      assert.ok(await busy.isDisabled(), `${label}: not pressable while loading`);
      assert.equal(await busy.getAttribute("aria-busy"), "true");
      assert.equal(
        await dataTime.textContent(),
        timeBefore,
        `${label}: figures stay while loading`,
      );
      await fits("while loading");
    } else if (answer === "newer") {
      await page.waitForFunction(
        () =>
          document
            .querySelector("[data-testid='option-answer-refresh-status']")
            ?.getAttribute("data-notice") === "refreshed",
      );
      assert.notEqual(await dataTime.textContent(), timeBefore, `${label}: the data time is new`);
      if (firstRow !== null)
        assert.notEqual(
          await card
            .locator("tbody tr td:nth-child(3), [data-testid='option-contract'] dd")
            .filter({ visible: true })
            .first()
            .textContent(),
          firstRow,
          `${label}: the first contract shows its new price`,
        );
      // A book that was not current becomes the full comparison.
      if (kind === "comparison" && fixture === "stale")
        assert.equal(await card.getByText(/عمق سفارش به‌روز نیست/).count(), 0, `${label}: current`);
      assert.ok(await button.isDisabled(), `${label}: the gap after an answer`);
      await fits("after the refresh");
    } else {
      await card.getByText(NOTICE[answer]).filter({ visible: true }).waitFor();
      assert.equal((await status.textContent()).trim(), NOTICE[answer]);
      assert.equal(await dataTime.textContent(), timeBefore, `${label}: the data time stays`);
      await fits("with the status line");
    }

    if (density === "default" && (width === 1440 || width === 360 || width === 320)) {
      await page.screenshot({
        path: path.join(
          evidenceDir,
          `${kind === "comparison" ? fixture : kind}-${answer}-${theme}-${width}.png`,
        ),
        fullPage: true,
      });
    }
    const line = `ok - ${label}: no sideways scroll, keyboard press, min contrast ${before.toFixed(2)}:1`;
    report.push(line);
    console.log(line);
    await context.close();
  }
  await writeFile(path.join(evidenceDir, "browser-check.txt"), `${report.join("\n")}\n`, "utf8");
} finally {
  await browser?.close();
  await server.close();
}
