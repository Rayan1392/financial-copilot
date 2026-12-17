// Feature 156 browser check: the card at desktop and phone widths, with no horizontal scroll.
// Run: npm run test:symbol-snapshot-browser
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
  "../../specs/156-symbol-snapshot-default-card/evidence/browser",
);
// Change «card-v2»: the fixtures now carry the equilibrium line and the «ارزش‌گذاری» section; new pictures go here.
const cardV2EvidenceDir = path.resolve(
  frontendRoot,
  "../../specs/156-symbol-snapshot-default-card/changes/card-v2/evidence",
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

await mkdir(evidenceDir, { recursive: true });
await mkdir(cardV2EvidenceDir, { recursive: true });
const server = await createServer({
  configFile: false,
  root: frontendRoot,
  appType: "mpa",
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: [
      {
        find: "@/components/app/follow-symbol-button",
        replacement: path.join(frontendRoot, fixtureDir, "symbol-snapshot-browser-follow-stub.tsx"),
      },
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

  const runs = [
    ...["full", "partial", "bank"].flatMap((fixture) =>
      [1280, 390, 360, 320].map((width) => ({ fixture, width, theme: "dark" })),
    ),
    // Change «symbol-card-enrich»: the technical gauges in both themes, and the 560 px share picture.
    ...["dark", "light"].flatMap((theme) =>
      [1000, 360, 320].map((width) => ({ fixture: "technical", width, theme })),
    ),
    { fixture: "picture", width: 560, theme: "light" },
  ];
  for (const { fixture, width, theme } of runs) {
    {
      const context = await browser.newContext({ viewport: { width, height: 900 } });
      const page = await context.newPage();
      await page.goto(
        `http://127.0.0.1:${port}/${fixtureDir}/symbol-snapshot-browser-fixture.html?fixture=${fixture}&theme=${theme}`,
        {
          waitUntil: "domcontentloaded",
          timeout: 120000,
        },
      );
      const card = page.getByTestId("symbol-snapshot-card");
      await card.waitFor({ timeout: 120000 });
      await page.waitForTimeout(300);

      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      assert.ok(overflow <= 1, `${fixture} at ${width}px overflows by ${overflow}px`);

      const box = await card.boundingBox();
      assert.ok(
        box.x >= 0 && box.x + box.width <= width + 1,
        `${fixture} at ${width}px leaves the viewport`,
      );

      const clipped = await card.evaluate((element) =>
        [...element.querySelectorAll("*")]
          .filter(
            (node) =>
              !node.classList.contains("sr-only") &&
              node.scrollWidth > node.clientWidth + 1 &&
              getComputedStyle(node).display !== "inline",
          )
          .map((node) => node.textContent?.slice(0, 40)),
      );
      assert.deepEqual(clipped, [], `${fixture} at ${width}px has clipped content`);

      const technical = fixture === "technical" || fixture === "picture";
      assert.equal(
        await page.locator("[data-testid='symbol-snapshot-card'] h3").count(),
        // Change «card-v2»: every fixture has the valuation section.
        technical ? 5 : 4,
      );
      // Without a price the price section shows its notice only, so the range under it is hidden too.
      assert.equal(await page.getByTestId("symbol-snapshot-equilibrium").count(), fixture === "partial" ? 0 : 1);
      if (technical) {
        const gauges = await page
          .getByTestId("snapshot-gauge-label")
          .evaluateAll((nodes) =>
            nodes.map((node) => Math.round(node.getBoundingClientRect().top)),
          );
        assert.equal(gauges.length, 3);
        assert.ok(
          Math.max(...gauges) - Math.min(...gauges) <= 2,
          `${fixture} at ${width}px: the three gauges are not in one row`,
        );
      }
      assert.equal(
        await card.getAttribute("aria-label"),
        `خلاصهٔ نماد ${fixture === "bank" ? "وبملت" : "اخابر"}`,
      );

      if (technical || fixture === "full") {
        await page.screenshot({
          path: path.join(cardV2EvidenceDir, `${fixture}-${width}-${theme}.png`),
          fullPage: true,
        });
      }
      console.log(`ok - ${fixture} at ${width}px (${theme})`);
      await context.close();
    }
  }
} finally {
  await browser?.close();
  await server.close();
}
