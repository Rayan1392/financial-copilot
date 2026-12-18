// Run from src/frontend with Node, esbuild, playwright-core and installed Chrome.
const { chromium } = require("playwright-core");
const esbuild = require("esbuild");
const assert = require("node:assert/strict");
(async () => {
  const js = esbuild.buildSync({
    entryPoints: ["src/lib/chart/kline-adapter.ts"],
    nodePaths: require("node:module").globalPaths,
    bundle: true,
    format: "iife",
    globalName: "Adapter",
    write: false,
  }).outputFiles[0].text;
  const browser = await chromium.launch({
    channel: process.env.CHART_BROWSER || "chrome",
    headless: true,
  });
  try {
    for (const width of [1366, 390]) {
      const page = await browser.newPage({
        viewport: { width, height: 720 },
        hasTouch: width < 500,
        isMobile: width < 500,
      });
      const errors = [];
      page.on("pageerror", (e) => errors.push(String(e)));
      await page.setContent(
        '<meta name="viewport" content="width=device-width,initial-scale=1"><div id="chart" style="height:600px"></div>',
      );
      await page.addScriptTag({ content: js });
      await page.evaluate(() => {
        const bars = Array.from({ length: 80 }, (_, i) => ({
          date: new Date(Date.UTC(2026, 1, i + 1)).toISOString().slice(0, 10),
          shamsiDate: "1404/12/01",
          open: 100 + (i % 7),
          high: 109,
          low: 97,
          close: 102 + (i % 6),
          volume: 300 + i,
          flags: ["LimitClose"],
        }));
        const adapter = Adapter.createKLineAdapter(document.getElementById("chart"), {
          dark: false,
          background: "#fff",
          text: "#222",
          muted: "#888",
          grid: "#ddd",
          border: "#bbb",
          up: "#079452",
          down: "#e11742",
          accent: "#006aff",
          fontFamily: "Arial",
        });
        adapter.load({
          bars,
          timeframe: "D",
          hasMore: false,
          hasVolume: true,
          symbol: "TEST",
          loadOlder: async () => ({ bars: [], hasMore: false }),
        });
        window.render = (show, kinds) =>
          adapter.setMarkers(
            null,
            show,
            kinds.map((kind) => ({
              geometry: {
                kind,
                resistance: false,
                lower: 100,
                upper: 103,
                slope: kind === "Zone" ? 0 : 0.05,
                confirmed: bars[65].date,
                touches: [{ index: 63, date: bars[63].date, price: 100 }],
                events: [],
              },
            })),
          );
      });
      await page.waitForTimeout(1000);
      async function snap(show, kinds = []) {
        await page.evaluate(([s, k]) => window.render(s, k), [show, kinds]);
        await page.waitForTimeout(450);
        return page.locator("#chart").screenshot();
      }
      const clean = await snap(false);
      const flags = await snap(true);
      assert(!clean.equals(flags), "marker toggle");
      for (const kind of ["Zone", "Line", "Channel"])
        assert(!clean.equals(await snap(false, [kind])), kind);
      const line = await snap(false, ["Line"]);
      await snap(false, ["Line", "Channel", "Zone"]);
      assert(line.equals(await snap(false, ["Line"])), "old layers survived a shorter selection");
      assert(clean.equals(await snap(false)), "reset");
      assert.deepEqual(errors, []);
      console.log("PASS", width, clean.length);
      await page.close();
    }
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
