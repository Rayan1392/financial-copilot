// Feature 170 browser check: the contract analysis card and the volatility card at desktop and phone widths, in both
// themes and in the phone workspace. It asserts that nothing scrolls sideways (neither the page nor anything inside
// the card, the Greeks table included at 320 px), that every data-quality flag is listed as text, that figures the
// server left out show their reason, that the volatility chart has its text alternative, and text contrast >= 4.5:1;
// it saves screenshots as evidence.
// Run: npm run test:option-analytics-browser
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
  "../../specs/170-option-contract-analytics/evidence/browser",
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
    const targets = [
      ...document.querySelectorAll(
        "[data-testid='option-contract-analysis-card'] *, [data-testid='option-volatility-card'] *",
      ),
    ].filter((element) =>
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
  });
}

// Elements inside the card that scroll sideways or stick out of it; empty when everything fits. Screen-reader-only
// text (.sr-only) is clipped to 1px by design and is not checked.
function sidewaysProblems(card) {
  return card.evaluate((section) => {
    const bounds = section.getBoundingClientRect();
    const all = [section, ...section.querySelectorAll("*")].filter(
      (element) => !element.closest(".sr-only"),
    );
    return all
      .filter((element) => {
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

const expectations = {
  contract: { testId: "option-contract-analysis-card", flags: 1, reasons: 0, greeks: true },
  missing: { testId: "option-contract-analysis-card", flags: 6, reasons: 7, greeks: false },
  volatility: { testId: "option-volatility-card", flags: 1, reasons: 1, greeks: false },
};

const report = [];
let browser;
try {
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });

  const cases = [];
  for (const fixture of Object.keys(expectations))
    for (const theme of ["dark", "light"]) {
      for (const width of [1280, 700, 390, 360, 320])
        cases.push({ fixture, theme, width, density: "default" });
      for (const width of [390, 320]) cases.push({ fixture, theme, width, density: "compact" });
    }

  for (const { fixture, theme, width, density } of cases) {
    const label = `${fixture}/${theme}/${width}px/${density}`;
    const expected = expectations[fixture];
    const context = await browser.newContext({ viewport: { width, height: 900 } });
    const page = await context.newPage();
    await page.goto(
      `http://127.0.0.1:${port}/${fixtureDir}/option-analytics-browser-fixture.html?fixture=${fixture}&theme=${theme}&density=${density}`,
      { waitUntil: "domcontentloaded", timeout: 120000 },
    );
    const card = page.getByTestId(expected.testId);
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    const overflow = await page.evaluate(
      () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
    );
    assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
    const box = await card.boundingBox();
    assert.ok(
      box.x >= 0 && box.x + box.width <= width + 1,
      `${label}: the card leaves the viewport`,
    );
    assert.deepEqual(
      await sidewaysProblems(card),
      [],
      `${label}: something scrolls or sticks out inside the card`,
    );

    assert.equal(
      await card.getByTestId("option-analytics-flags").locator("li").count(),
      expected.flags,
      `${label}: flags listed as text`,
    );
    assert.equal(
      await card.getByTestId("figure-reason").count(),
      expected.reasons,
      `${label}: reasons of missing figures`,
    );
    assert.equal(
      await card.getByTestId("greeks").count(),
      expected.greeks ? 1 : 0,
      `${label}: Greeks table`,
    );
    if (fixture === "volatility") {
      const chart = card.getByTestId("volatility-chart");
      assert.equal(
        await chart.locator("ul[aria-hidden='true'] > li").count(),
        7,
        `${label}: chart bars`,
      );
      assert.match(await chart.locator(".sr-only").innerText(), /تاریخی ۳۰ روز: ۳۵٫۰٪/u);
      assert.equal(
        await card.getByTestId("atm-volatility").locator("li").count(),
        5,
        `${label}: ATM rows`,
      );
    }
    if (fixture === "contract") {
      const columns = density === "compact" || width < 600 ? 2 : 4;
      const tiles = card.getByTestId("contract-main-figures").locator(":scope > div");
      const tops = await tiles.evaluateAll((items) =>
        items.map((item) => Math.round(item.getBoundingClientRect().top)),
      );
      assert.equal(new Set(tops).size, 4 / columns, `${label}: ${columns} figures per row`);
    }

    const contrast = await minContrast(page);
    assert.ok(
      contrast.ratio >= 4.5,
      `${label}: text contrast ${contrast.ratio.toFixed(2)}:1 at «${contrast.text}»`,
    );

    if (density === "default" && (width === 1280 || width === 360)) {
      await page.screenshot({
        path: path.join(evidenceDir, `${fixture}-${theme}-${width}.png`),
        fullPage: true,
      });
    }
    const line = `ok - ${label}: no sideways scroll, ${expected.flags} flags, ${expected.reasons} reasons, min contrast ${contrast.ratio.toFixed(2)}:1`;
    report.push(line);
    console.log(line);
    await context.close();
  }
  await writeFile(path.join(evidenceDir, "browser-check.txt"), `${report.join("\n")}\n`, "utf8");
} finally {
  await browser?.close();
  await server.close();
}
