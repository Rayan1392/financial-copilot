// Change 077 «production-sales-quantity-chart» browser check: both views at desktop and phone widths, in both themes:
// no sideways scroll, text contrast >= 4.5:1, the joint tooltip or the tapped month, the number table, and the shared
// picture. Screenshots are saved as evidence.
// Run: npm run test:production-sales-browser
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
  "../../specs/077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart/evidence/browser",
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
      ...document.querySelectorAll("[data-testid='production-sales-trend-card'] *"),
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

// Elements inside the card that scroll sideways or stick out of it; empty when everything fits.
function sidewaysProblems(card) {
  return card.evaluate((section) => {
    const bounds = section.getBoundingClientRect();
    const all = [section, ...section.querySelectorAll("*:not(.sr-only)")];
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

const report = [];
let browser;
try {
  await server.listen();
  const { port } = server.httpServer.address();
  browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });

  const url = (query) =>
    `http://127.0.0.1:${port}/${fixtureDir}/production-sales-trend-browser-fixture.html?${new URLSearchParams(query)}`;
  const cases = [];
  for (const fixture of ["bakabl", "large", "gaps"])
    for (const theme of ["light", "dark"])
      for (const [width, density] of [
        [1280, "default"],
        [360, "default"],
        [390, "compact"],
        [360, "compact"],
      ])
        cases.push({ fixture, theme, width, density });

  for (const { fixture, theme, width, density } of cases) {
    const context = await browser.newContext({
      viewport: { width, height: 900 },
      hasTouch: width < 640,
    });
    const page = await context.newPage();
    await page.goto(url({ fixture, theme, density }), {
      waitUntil: "domcontentloaded",
      timeout: 120000,
    });
    const card = page.getByTestId("production-sales-trend-card");
    await card.waitFor({ timeout: 120000 });
    await page.waitForTimeout(300);

    for (const view of ["مقایسه با سال قبل", "تولید در برابر فروش"]) {
      const label = `${fixture}/${theme}/${width}px/${density}/${view}`;
      const button = card.getByRole("button", { name: view });
      await button.click();
      await page.mouse.move(0, 0);
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
      assert.deepEqual(await sidewaysProblems(card), [], `${label}: something sticks out`);
      const contrast = await minContrast(page);
      assert.ok(
        contrast.ratio >= 4.5,
        `${label}: text contrast ${contrast.ratio.toFixed(2)}:1 at «${contrast.text}»`,
      );
      const box = await button.boundingBox();
      assert.ok(box.height >= 40, `${label}: the view button is ${box.height}px high`);

      const isYearView = view === "مقایسه با سال قبل";
      const phone = density === "compact" || width < 640;
      const columns = await card.locator("[data-panel]").first().locator("[data-bar]").count();
      if (fixture === "bakabl")
        assert.equal(columns, isYearView ? 19 : phone ? 24 : 38, `${label}: bars`);

      if (phone) {
        const target = card.locator("[data-month-index='1']").first();
        await target.tap();
        assert.match(
          await card.getByTestId("production-sales-detail").innerText(),
          isYearView ? /اردیبهشت/ : /آذر ۱۴۰۴/,
          `${label}: tap selects the month`,
        );
      } else {
        for (const index of [0, 11]) {
          await card.locator(`[data-month-index='${index}']`).first().hover();
          const tooltip = card.getByTestId("production-sales-tooltip");
          await tooltip.waitFor();
          const inside = await tooltip.evaluate((element) => {
            const rect = element.getBoundingClientRect();
            const bounds = element.closest("section").getBoundingClientRect();
            return rect.left >= bounds.left && rect.right <= bounds.right;
          });
          assert.ok(inside, `${label}: the tooltip stays inside the card`);
          if (index === 11 && fixture === "bakabl")
            await page.screenshot({
              path: path.join(
                evidenceDir,
                `tooltip-${theme}-${isYearView ? "years" : "series"}.png`,
              ),
              fullPage: true,
            });
        }
        await page.mouse.move(0, 0);
      }
      await page.screenshot({
        path: path.join(
          evidenceDir,
          `${fixture}-${theme}-${width}-${density}-${isYearView ? "years" : "series"}.png`,
        ),
        fullPage: true,
      });
      const line = `ok - ${label}: no sideways scroll, min contrast ${contrast.ratio.toFixed(2)}:1`;
      report.push(line);
      console.log(line);
    }
    await card.getByText("جدول اعداد").click();
    assert.equal(await card.getByRole("row").count(), 20, "the table lists every month");
    assert.deepEqual(await sidewaysProblems(card), [], "the open table fits");
    await context.close();
  }

  // The shared picture: the same 800 px drawing from a phone and from a desktop, for each view.
  for (const theme of ["light", "dark"])
    for (const view of ["year-comparison", "production-vs-sales"]) {
      const pictures = [];
      for (const width of [1280, 390]) {
        const page = await browser.newPage({ viewport: { width, height: 900 } });
        await page.goto(url({ theme, view, picture: "1" }), {
          waitUntil: "domcontentloaded",
          timeout: 120000,
        });
        await page.getByTestId("production-sales-trend-card").waitFor({ timeout: 120000 });
        await page.waitForTimeout(300);
        pictures.push(Buffer.from(await page.evaluate(() => window.sharePicture()), "base64"));
        await page.close();
      }
      const size = (png) => [png.readUInt32BE(16), png.readUInt32BE(20)];
      assert.deepEqual(size(pictures[0]), size(pictures[1]), `${theme}/${view}: picture size`);
      assert.equal(size(pictures[0])[0], 1600, `${theme}/${view}: picture width`);
      await writeFile(path.join(evidenceDir, `share-${theme}-${view}.png`), pictures[0]);
      const line = `ok - share picture ${theme}/${view}: ${size(pictures[0]).join("×")}`;
      report.push(line);
      console.log(line);
    }
  await writeFile(path.join(evidenceDir, "browser-check.txt"), `${report.join("\n")}\n`, "utf8");
} finally {
  await browser?.close();
  await server.close();
}
