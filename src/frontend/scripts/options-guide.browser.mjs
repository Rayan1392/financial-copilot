// Feature 173 browser check: the options learning guide in the real app (TanStack Start dev server and the mobile
// workspace's mock API) and the guide link of the option cards (their 170/171/172 fixtures).
// Guide page at the ten widths of UX section 9 (320–1920 px) in both themes: no API call, no sideways scroll, text
// contrast >= 4.5:1, 44 px targets at phone widths, the sticky (desktop) or collapsible (phone) index by keyboard and
// touch, address anchors that focus their heading, the glossary search, and no serious or critical axe-core finding.
// Flows: copy a sample question, open it as a draft for a guest (sign in, back at the section) and for signed-in desktop
// and phone users (no query sent, nothing in the address), «بازگشت به ساپیو» through history and by `source`, and the
// market guide's options entry. Cards: the link is the last footer line, maps to its section, is 44 px on phones, has
// enough contrast, and opens that section with focus on its heading.
// Run: npm run test:options-guide-browser   (ONLY=<text> runs the cases whose label contains it)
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
import { createViteServer, startMockApi } from "./market-guide-browser-server.mjs";

const require = createRequire(import.meta.url);
const frontendRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const evidenceDir = path.resolve(
  frontendRoot,
  "../../specs/173-options-learning-guide/evidence/browser",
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

const TITLE = "راهنما و آموزش اختیار معامله";
const BACK = "بازگشت به ساپیو";
const INDEX = "فهرست مطالب";
const WIDTHS = [320, 375, 390, 414, 430, 768, 1024, 1280, 1440, 1920];
const PHONE_WIDTHS = [320, 375, 390, 414, 430];
const DESKTOP_INDEX_WIDTH = 1024; // Tailwind `lg`: the sticky index replaces the collapsible one.
const THEME_KEY = "financial-copilot-theme";
const TOKEN_KEY = "financial_copilot_access_token";

const CARDS = [
  {
    fixture: "option-comparison",
    query: "",
    card: "option-comparison-card",
    anchor: "buying-through-options",
  },
  {
    fixture: "option-analytics",
    query: "",
    card: "option-contract-analysis-card",
    anchor: "black-scholes",
  },
  {
    fixture: "option-analytics",
    query: "fixture=volatility",
    card: "option-volatility-card",
    anchor: "implied-volatility",
  },
  { fixture: "option-scenario", query: "", card: "option-scenario-card", anchor: "scenarios" },
  {
    fixture: "option-scenario",
    query: "fixture=v3",
    card: "option-scenario-card",
    anchor: "scenarios",
  },
  {
    fixture: "option-screen",
    query: "fixture=full",
    card: "option-screen-card",
    anchor: "screening",
  },
];

/** Lowest text contrast among visible text inside `selector`, blending translucent colors over their backdrop. */
async function minContrast(page, selector) {
  return page.evaluate((root) => {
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
        const style = getComputedStyle(node);
        const color = parse(style.backgroundColor);
        if (color[3] > 0) layers.push(color);
        if (color[3] >= 0.99) break;
        // A gradient backdrop (the hero) is checked against its lightest/darkest stop by the theme surface below it.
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
    const targets = [...document.querySelectorAll(`${root} *`)].filter(
      (element) =>
        element.getClientRects().length > 0 &&
        !element.closest(".sr-only, svg, [hidden]") &&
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
  }, selector);
}

/** Elements that scroll sideways or stick out of `root`; empty when everything fits. */
function sidewaysProblems(page, root) {
  return page.evaluate((selector) => {
    const section = document.querySelector(selector);
    const bounds = section.getBoundingClientRect();
    return [section, ...section.querySelectorAll("*")]
      .filter(
        (element) => !element.closest(".sr-only, [hidden]") && element.getClientRects().length > 0,
      )
      .filter((element) => {
        const rect = element.getBoundingClientRect();
        const scrolls = element.clientWidth > 0 && element.scrollWidth > element.clientWidth + 1;
        const outside =
          rect.width > 0 && (rect.left < bounds.left - 1 || rect.right > bounds.right + 1);
        return scrolls || outside;
      })
      .map((element) => `${element.tagName}.${String(element.className).slice(0, 60)}`)
      .slice(0, 3);
  }, root);
}

/** Visible controls inside `root` smaller than 44 x 44 px. */
function smallTargets(page, root) {
  return page.evaluate(
    (selector) =>
      [...document.querySelectorAll(`${selector} :is(button, select, a[href], input, summary)`)]
        .filter((element) => element.getClientRects().length > 0 && !element.closest("[hidden]"))
        .map((element) => ({
          rect: element.getBoundingClientRect(),
          text: (element.getAttribute("aria-label") ?? element.textContent).trim(),
        }))
        .filter(({ rect }) => rect.width < 43.5 || rect.height < 43.5)
        .map(
          ({ rect, text }) =>
            `${text.slice(0, 24)} ${Math.round(rect.width)}x${Math.round(rect.height)}`,
        )
        .slice(0, 5),
    root,
  );
}

async function runAxe(page, selector) {
  await page.addScriptTag({ path: require.resolve("axe-core/axe.min.js") });
  return page.evaluate(async (root) => {
    const result = await window.axe.run(
      { include: [...document.querySelectorAll(root)].map((element) => [element]) },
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
  }, selector);
}

/** The anchor's heading has focus and sits near the top of the viewport. */
async function assertAtSection(page, anchor, label) {
  await page
    .waitForFunction(
      (id) =>
        document.activeElement ===
        document.getElementById(id)?.querySelector("[data-guide-heading]"),
      anchor,
      { timeout: 15_000 },
    )
    .catch(async () => {
      const state = await page.evaluate(() => ({
        hash: location.hash,
        active: `${document.activeElement?.tagName}#${document.activeElement?.id} ${document.activeElement?.textContent?.slice(0, 30)}`,
      }));
      throw new Error(
        `${label}: focus is not on the #${anchor} heading (${JSON.stringify(state)})`,
      );
    });
  // The last sections cannot reach the top: the page ends first. Then the page must be scrolled to its end.
  const { top, atEnd, height } = await page.evaluate(
    (id) => ({
      height: window.innerHeight,
      top: document.getElementById(id).getBoundingClientRect().top,
      atEnd: window.scrollY + window.innerHeight >= document.documentElement.scrollHeight - 2,
    }),
    anchor,
  );
  assert.ok(
    top > -2 && (top < 120 || (atEnd && top < height)),
    `${label}: section #${anchor} starts at ${Math.round(top)}px, not at the top`,
  );
  assert.equal(new URL(page.url()).hash, `#${anchor}`, `${label}: address anchor`);
}

const report = [];
const failures = [];
const record = (line) => {
  report.push(line);
  console.log(line);
};
const fail = (label, error) => {
  const detail =
    error.actual !== undefined && typeof error.actual === "object"
      ? ` ${JSON.stringify(error.actual)}`
      : "";
  const message = error.message.split("\n")[0];
  const line = `not ok - ${message.includes(label) ? "" : `${label}: `}${message}${detail}`;
  failures.push(line);
  record(line);
};

await mkdir(evidenceDir, { recursive: true });
const { mock, requests, token } = await startMockApi();
const app = await createViteServer();
const appUrl = `http://127.0.0.1:${app.httpServer.address().port}`;
const fixtures = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: { alias: [{ find: "@", replacement: path.join(frontendRoot, "src") }] },
  server: { host: "127.0.0.1", port: 0 },
});
await fixtures.listen();
const fixtureUrl = `http://127.0.0.1:${fixtures.httpServer.address().port}`;
const browser = await chromium.launch({ executablePath, headless: true, args: ["--no-sandbox"] });

const countQueries = () =>
  requests.filter(({ method, path: url }) => method === "POST" && url === "/api/ai/v1/query")
    .length;
const appCalls = (from) =>
  requests.slice(from).filter(({ path: url }) => !url.startsWith("/api/auth/"));

async function newPage({ width, theme, signedIn = false, phone = false, height = 900 }) {
  const context = await browser.newContext({
    viewport: { width, height },
    hasTouch: phone,
    isMobile: phone,
    deviceScaleFactor: 1,
  });
  await context.grantPermissions(["clipboard-read", "clipboard-write"], { origin: appUrl });
  await context.addInitScript(
    ([key, color, tokenKey, accessToken]) => {
      localStorage.setItem(key, color);
      if (accessToken) sessionStorage.setItem(tokenKey, accessToken);
    },
    [THEME_KEY, theme, TOKEN_KEY, signedIn ? token : null],
  );
  const page = await context.newPage();
  page.setDefaultTimeout(60_000);
  return { context, page };
}

async function openGuide(page, address, theme) {
  await page.goto(`${appUrl}${address}`, { waitUntil: "commit", timeout: 180_000 });
  await page.getByRole("heading", { level: 1, name: TITLE }).waitFor({ timeout: 180_000 });
  await page.waitForFunction((color) => document.documentElement.classList.contains(color), theme);
  // The page is server-rendered: wait until React has hydrated it (its elements carry React's fiber key), otherwise a
  // click lands on inert markup (the link jumps natively and the index button does nothing).
  await page.waitForFunction(
    () => {
      const button = document.querySelector("[aria-controls='options-guide-index-mobile']");
      return button && Object.keys(button).some((key) => key.startsWith("__reactFiber"));
    },
    undefined,
    { timeout: 180_000 },
  );
  await page.waitForTimeout(300);
}

try {
  // Warm the dev server: the first request compiles the app.
  // A cold dev server may re-optimize dependencies and reload the page midway; try a few times, and report console
  // errors so that a real hydration fault is not mistaken for slowness.
  for (let attempt = 1; ; attempt++) {
    const { context, page } = await newPage({ width: 1280, theme: "dark" });
    const errors = [];
    page.on("console", (message) => {
      if (message.type() === "error") errors.push(message.text().slice(0, 200));
    });
    page.on("pageerror", (error) => errors.push(error.message.slice(0, 200)));
    try {
      await openGuide(page, "/options-guide", "dark");
      if (errors.length) console.log(`warm-up console errors: ${errors.join(" | ")}`);
      break;
    } catch (error) {
      console.log(`warm-up attempt ${attempt} failed: ${error.message.split("\n")[0]}`);
      if (errors.length) console.log(`warm-up console errors: ${errors.join(" | ")}`);
      if (attempt === 3) throw error;
    } finally {
      await context.close();
    }
  }

  // 1. Layout, contrast, targets, index, anchors, search and axe at every width and theme.
  const only = process.env.ONLY;
  for (const theme of ["dark", "light"])
    for (const width of WIDTHS) {
      const label = `guide/${theme}/${width}px`;
      if (only && !label.includes(only)) continue;
      const phone = PHONE_WIDTHS.includes(width);
      const source = phone ? "mobile" : "desktop";
      const { context, page } = await newPage({ width, theme, phone });
      try {
        const before = requests.length;
        await openGuide(page, `/options-guide?source=${source}`, theme);
        assert.equal(
          await page.getByTestId("options-guide-section").count(),
          21,
          `${label}: 21 sections`,
        );
        assert.deepEqual(
          await page.getByRole("heading", { level: 2 }).allInnerTexts(),
          ["مبتدی", "متوسط", "پیشرفته", "واژه‌نامه", "پرسش‌های رایج"],
          `${label}: level, glossary and questions headings`,
        );
        await page
          .getByText("این صفحه آموزشی است و توصیهٔ سرمایه‌گذاری نیست", { exact: false })
          .waitFor();

        const overflow = await page.evaluate(
          () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
        );
        assert.ok(overflow <= 1, `${label}: the page overflows by ${overflow}px`);
        assert.deepEqual(
          await sidewaysProblems(page, "main"),
          [],
          `${label}: something scrolls or sticks out`,
        );

        const contrast = await minContrast(page, "main");
        assert.ok(
          contrast.ratio >= 4.5,
          `${label}: text contrast ${contrast.ratio.toFixed(2)}:1 at «${contrast.text}»`,
        );

        // Diagrams: an image with a name and a description that is visible text.
        const diagrams = page.locator("[data-testid^='options-guide-diagram-'] svg[role='img']");
        assert.equal(await diagrams.count(), 10, `${label}: diagrams`);
        for (const svg of await diagrams.all()) {
          const described = await svg.evaluate(
            (element) =>
              document.getElementById(element.getAttribute("aria-describedby"))?.textContent ?? "",
          );
          assert.ok(described.length > 60, `${label}: diagram without a description`);
        }

        // Index: the sticky one on wide screens, the collapsible one on narrow ones.
        const length = await page.evaluate(() => history.length);
        if (width >= DESKTOP_INDEX_WIDTH) {
          const aside = page.locator("aside");
          assert.ok(await aside.isVisible(), `${label}: sticky index`);
          assert.equal(await page.getByRole("button", { name: INDEX }).isVisible(), false);
          const link = aside.getByRole("link", { name: /یونانی‌ها/ });
          await link.focus();
          await page.keyboard.press("Enter");
          await assertAtSection(page, "greeks", `${label} index`);
          const asideTop = (await aside.boundingBox()).y;
          assert.ok(
            asideTop >= 0 && asideTop < 40,
            `${label}: the index stays in view (${Math.round(asideTop)}px)`,
          );
        } else {
          assert.equal(await page.locator("aside").isVisible(), false, `${label}: no sticky index`);
          const toggle = page.getByRole("button", { name: INDEX });
          const panel = page.locator("#options-guide-index-mobile");
          if (phone) await toggle.tap();
          else {
            await toggle.focus();
            await page.keyboard.press("Enter");
          }
          assert.equal(await toggle.getAttribute("aria-expanded"), "true", `${label}: index opens`);
          const link = panel.getByRole("link", { name: /یونانی‌ها/ });
          if (phone) await link.tap();
          else {
            await link.focus();
            await page.keyboard.press("Enter");
          }
          await assertAtSection(page, "greeks", `${label} index`);
          assert.equal(await panel.isHidden(), true, `${label}: index closes after a choice`);
        }
        assert.equal(
          await page.evaluate(() => history.length),
          length,
          `${label}: index adds no history entry`,
        );

        // Glossary search with Arabic letters, then its section link.
        const search = page.getByLabel("جست‌وجو در واژه‌نامه");
        await search.focus();
        await page.keyboard.type("يونانيها");
        const glossary = page.getByTestId("options-guide-glossary");
        await page
          .waitForFunction(
            () =>
              document.querySelectorAll("[data-testid='options-guide-glossary'] dt").length < 10,
            undefined,
            { timeout: 10_000 },
          )
          .catch(async () => {
            throw new Error(
              `${label}: search did not filter (value «${await search.inputValue()}»)`,
            );
          });
        assert.match(
          await glossary.locator("dt").first().innerText(),
          /یونانی‌ها/u,
          `${label}: search result`,
        );
        const sectionLink = glossary.getByRole("link").first();
        if (phone) await sectionLink.tap();
        else {
          await sectionLink.focus();
          await page.keyboard.press("Enter");
        }
        await assertAtSection(page, "greeks", `${label} glossary`);
        await search.fill("");

        if (phone)
          assert.deepEqual(await smallTargets(page, "main"), [], `${label}: targets under 44px`);
        if (width === 1280 || width === 390 || width === 320)
          assert.deepEqual(await runAxe(page, "main"), [], `${label}: axe serious/critical`);
        assert.deepEqual(appCalls(before), [], `${label}: the page called the API`);

        // Evidence: the top of the page, then three sections and the end of the page.
        await page.evaluate(() => window.scrollTo(0, 0));
        await page.waitForTimeout(150);
        await page.screenshot({ path: path.join(evidenceDir, `guide-${theme}-${width}-top.png`) });
        if ([320, 390, 768, 1280, 1920].includes(width))
          for (const id of ["break-even-and-payoff", "greeks", "glossary"]) {
            await page.locator(`#${id}`).screenshot({
              path: path.join(evidenceDir, `guide-${theme}-${width}-${id}.png`),
            });
          }
        if (phone && width === 390) {
          await page.evaluate(() => window.scrollTo(0, 0));
          await page.getByRole("button", { name: INDEX }).tap();
          await page.screenshot({
            path: path.join(evidenceDir, `guide-${theme}-${width}-index-open.png`),
          });
        }
        record(`ok - ${label}: no sideways scroll, min contrast ${contrast.ratio.toFixed(2)}:1`);
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }

  {
    // 2. Address anchors open at their section with focus on the heading.
    for (const anchor of ["black-scholes", "glossary", "faq", "writer-risks"]) {
      const label = `anchor/#${anchor}`;
      if (only && !label.includes(only)) continue;
      const { context, page } = await newPage({ width: 390, theme: "light", phone: true });
      try {
        await openGuide(page, `/options-guide?source=mobile#${anchor}`, "light");
        await assertAtSection(page, anchor, label);
        record(`ok - ${label}: opens at the section and focuses its heading`);
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }

    // 3. Copy and open as a draft: guest (sign in, then back at the section), desktop and phone.
    for (const label of ["flow/guest-copy-and-sign-in"]) {
      if (only && !label.includes(only)) continue;
      const { context, page } = await newPage({ width: 1280, theme: "dark" });
      try {
        await openGuide(page, "/options-guide?source=desktop#scenarios", "dark");
        const section = page.locator("#scenarios");
        const question = await section.getByTestId("options-guide-question").innerText();
        await section.getByRole("button", { name: "کپی پرسش" }).click();
        await section.getByRole("status").filter({ hasText: "پرسش کپی شد" }).waitFor();
        assert.equal(
          await page.evaluate(() => navigator.clipboard.readText()),
          question,
          `${label}: copied text`,
        );
        await section.getByRole("button", { name: "باز کردن در گفتگو" }).click();
        await page.waitForURL((target) => target.pathname === "/auth");
        assert.equal(
          new URL(page.url()).searchParams.get("redirect"),
          "/options-guide?source=desktop#scenarios",
          `${label}: sign-in returns to the section`,
        );
        await page.getByLabel("ایمیل").fill("tester@example.com");
        await page.getByLabel("گذرواژه", { exact: true }).fill("mock-password");
        await page.getByRole("button", { name: "ورود", exact: true }).click();
        await page.waitForURL((target) => target.pathname === "/options-guide");
        await assertAtSection(page, "scenarios", label);
        const queries = countQueries();
        await page.locator("#scenarios").getByRole("button", { name: "باز کردن در گفتگو" }).click();
        await page.waitForURL((target) => target.pathname === "/chat");
        await page.waitForFunction(
          (text) => document.querySelector("textarea")?.value === text,
          question,
        );
        assert.equal(countQueries(), queries, `${label}: nothing is sent`);
        assert.ok(
          !decodeURIComponent(page.url()).includes(question),
          `${label}: question in the address`,
        );
        await page.screenshot({ path: path.join(evidenceDir, "flow-desktop-draft.png") });
        record(
          `ok - ${label}: copied, signed in, returned to #scenarios, opened as a draft in /chat`,
        );
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }
    for (const label of ["flow/phone-draft"]) {
      if (only && !label.includes(only)) continue;
      const { context, page } = await newPage({
        width: 390,
        height: 844,
        theme: "light",
        signedIn: true,
        phone: true,
      });
      try {
        await openGuide(page, "/options-guide?source=mobile#greeks", "light");
        const section = page.locator("#greeks");
        const question = await section.getByTestId("options-guide-question").innerText();
        const queries = countQueries();
        await section.getByRole("button", { name: "باز کردن در گفتگو" }).tap();
        await page.waitForURL((target) => target.pathname === "/m");
        await page.waitForFunction(
          (text) => document.querySelector("textarea")?.value === text,
          question,
        );
        assert.equal(countQueries(), queries, `${label}: nothing is sent`);
        assert.equal(new URL(page.url()).search, "", `${label}: nothing in the address`);
        await page.screenshot({ path: path.join(evidenceDir, "flow-phone-draft.png") });
        record(`ok - ${label}: opened as a draft in /m`);
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }

    // 4. «بازگشت به ساپیو»: by `source` when opened directly, through history from the market guide.
    for (const [source, target] of [
      ["mobile", "/m"],
      ["desktop", "/chat"],
    ]) {
      const label = `flow/back-direct-${source}`;
      if (only && !label.includes(only)) continue;
      const { context, page } = await newPage({
        width: source === "mobile" ? 390 : 1280,
        theme: "dark",
        signedIn: true,
        phone: source === "mobile",
      });
      try {
        await openGuide(page, `/options-guide?source=${source}`, "dark");
        await page.getByRole("link", { name: BACK }).click();
        await page.waitForURL((url) => url.pathname === target);
        record(`ok - ${label}: went to ${target}`);
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }
    for (const [source, width] of [
      ["desktop", 1280],
      ["mobile", 390],
    ]) {
      const label = `flow/market-guide-${source}`;
      if (only && !label.includes(only)) continue;
      const phone = source === "mobile";
      const { context, page } = await newPage({ width, theme: "light", signedIn: true, phone });
      try {
        await page.goto(`${appUrl}/market-guide?source=${source}`, {
          waitUntil: "commit",
          timeout: 180_000,
        });
        await page.getByRole("heading", { level: 1, name: "راهنمای تحلیل و رصد بازار" }).waitFor();
        await page.waitForFunction(
          () => {
            const button = document.querySelector("[role='group'] button");
            return button && Object.keys(button).some((key) => key.startsWith("__reactFiber"));
          },
          undefined,
          { timeout: 180_000 },
        );
        await page
          .getByRole("group", { name: "موضوع‌ها" })
          .getByText("اختیار معامله", { exact: true })
          .click();
        await page
          .getByRole("button", { name: "باز کردن راهنمای اختیار معامله", exact: true })
          .click();
        await page.getByRole("heading", { level: 1, name: TITLE }).waitFor();
        assert.equal(
          new URL(page.url()).searchParams.get("source"),
          source,
          `${label}: keeps source`,
        );
        await page.getByRole("link", { name: BACK }).click();
        await page.waitForURL((url) => url.pathname === "/market-guide");
        record(
          `ok - ${label}: opened the guide with source=${source} and came back through history`,
        );
      } catch (error) {
        fail(label, error);
      } finally {
        await context.close();
      }
    }

    // 5. The guide link on every option card, both densities and themes, then the section it opens.
    for (const { fixture, query, card, anchor } of CARDS)
      for (const theme of ["dark", "light"])
        for (const density of ["default", "compact"]) {
          const width = density === "compact" ? 390 : 1280;
          const label = `card/${fixture}${query ? `?${query}` : ""}/${theme}/${density}`;
          if (only && !label.includes(only)) continue;
          const { context, page } = await newPage({ width, theme, phone: density === "compact" });
          try {
            await page.goto(
              `${fixtureUrl}/${fixtureDir}/${fixture}-browser-fixture.html?${query}&theme=${theme}&density=${density}`,
              { waitUntil: "domcontentloaded", timeout: 120_000 },
            );
            const cardLocator = page.getByTestId(card);
            await cardLocator.waitFor({ timeout: 120_000 });
            const link = cardLocator.getByTestId("option-guide-link");
            assert.equal(await link.count(), 1, `${label}: one guide link`);
            assert.equal(await link.innerText(), TITLE, `${label}: link text`);
            const source = density === "compact" ? "mobile" : "desktop";
            assert.equal(
              await link.getAttribute("href"),
              `/options-guide?source=${source}#${anchor}`,
              `${label}: href`,
            );
            assert.ok(
              await link.evaluate((element) =>
                element.closest("footer")?.lastElementChild?.contains(element),
              ),
              `${label}: not the last footer line`,
            );
            const box = await link.boundingBox();
            if (density === "compact")
              assert.ok(box.height >= 43.5, `${label}: link ${Math.round(box.height)}px high`);
            const contrast = await minContrast(page, `[data-testid='${card}'] footer`);
            assert.ok(
              contrast.ratio >= 4.5,
              `${label}: footer contrast ${contrast.ratio.toFixed(2)}:1`,
            );
            if (theme === "dark") {
              await link.scrollIntoViewIfNeeded();
              const footer = cardLocator.locator("footer");
              await footer.screenshot({
                path: path.join(
                  evidenceDir,
                  `card-${card}${query.includes("v3") ? "-v3" : ""}-${density}.png`,
                ),
              });
            }
            // The link's address in the app opens that section.
            if (theme === "light") {
              await openGuide(page, (await link.getAttribute("href")) ?? "", "light");
              await assertAtSection(page, anchor, label);
            }
            record(
              `ok - ${label}: last footer line, #${anchor}, contrast ${contrast.ratio.toFixed(2)}:1`,
            );
          } catch (error) {
            fail(label, error);
          } finally {
            await context.close();
          }
        }
  }

  await writeFile(
    path.join(evidenceDir, only ? "browser-check-partial.txt" : "browser-check.txt"),
    `${report.join("\n")}\n`,
    "utf8",
  );
} finally {
  await browser.close();
  await app.close();
  await fixtures.close();
  mock.server.closeAllConnections();
  await new Promise((resolve, reject) =>
    mock.server.close((err) => (err ? reject(err) : resolve())),
  );
}
if (failures.length > 0) {
  console.error(`${failures.length} case(s) failed`);
  process.exit(1);
}
console.log(`${report.length} case(s) passed`);
