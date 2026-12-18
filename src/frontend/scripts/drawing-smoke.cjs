const { chromium } = require("playwright-core");
const esbuild = require("esbuild");
const assert = require("node:assert/strict");
(async () => {
  const code = esbuild.buildSync({
    stdin: {
      contents:
        'export {createKLineAdapter} from "./src/lib/chart/kline-adapter";export {DrawingSession} from "./src/lib/chart/drawings"',
      resolveDir: process.cwd(),
    },
    bundle: true,
    format: "iife",
    globalName: "Api",
    write: false,
  }).outputFiles[0].text;
  const browser = await chromium.launch({ channel: "chrome", headless: true });
  try {
    for (const touch of [false, true]) {
      const page = await browser.newPage({
        viewport: { width: touch ? 390 : 1200, height: 700 },
        deviceScaleFactor: touch ? 2 : 1,
        isMobile: touch,
        hasTouch: touch,
      });
      const errors = [];
      page.on("pageerror", (e) => {
        errors.push(String(e));
        console.log(String(e));
      });
      await page.setContent(
        '<meta name="viewport" content="width=device-width,initial-scale=1"><div id="chart" style="height:600px"></div>',
      );
      await page.addScriptTag({ content: code });
      await page.evaluate((touch) => {
        const bars = Array.from({ length: 110 }, (_, i) => ({
          date: new Date(Date.UTC(2026, 1, i + 1)).toISOString().slice(0, 10),
          shamsiDate: "1404/12/01",
          open: 100 + (i % 7),
          high: 109,
          low: 97,
          close: 102 + (i % 6),
          volume: 300 + i,
          flags: [],
        }));
        const a = (window.a = Api.createKLineAdapter(document.getElementById("chart"), {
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
        }));
        a.load({
          bars,
          timeframe: "D",
          hasMore: false,
          hasVolume: true,
          symbol: "TEST",
          loadOlder: async () => ({ bars: [], hasMore: false }),
        });
        window.m = new Api.DrawingSession();
        m.configure(true);
        a.bindDrawings(m, touch);
      }, touch);
      await page.waitForTimeout(500);
      const click = async (x, y) => {
        if (touch) await page.touchscreen.tap(x, y);
        else {
          await page.mouse.move(x, y);
          await page.mouse.click(x, y);
        }
      };
      let n = 0;
      for (const [tool, count] of Object.entries({
        segment: 2,
        rayLine: 2,
        horizontalStraightLine: 1,
        verticalStraightLine: 1,
        parallelStraightLine: 3,
        fibonacciLine: 2,
        rectangle: 2,
        note: 1,
        priceRange: 2,
        dateRange: 2,
        longPosition: 3,
        shortPosition: 3,
        fibExtension: 2,
      })) {
        await page.evaluate((t) => m.begin(t), tool);
        const coords = [
          [touch ? 80 : 440, 395],
          [touch ? 195 : 820, 215],
          [touch ? 175 : 700, 140],
        ];
        // A real toolbar selection separates successive clicks at the same coordinate.
        if (tool === "priceRange" && !touch) await page.waitForTimeout(550);
        if (tool.endsWith("Position")) {
          coords[0][1] = 285;
          coords[1][1] = tool === "longPosition" ? 390 : 160;
          coords[2][1] = tool === "longPosition" ? 160 : 390;
        }
        for (const [x, y] of coords.slice(0, count)) await click(x, y);
        assert.deepEqual(errors, []);
        const state = await page.evaluate(() => m.snapshot());
        console.log(touch, tool, state.items.length, state.pending?.points.length, state.notice);
        if (tool === "note")
          await page.evaluate(() => m.saveNote(m.snapshot().pending.id, "می‌خرم <b>"));
        else if (touch) {
          assert.equal(state.pending?.points.length, count);
          await page.evaluate(() => m.finish());
        }
        assert.equal(await page.evaluate(() => m.snapshot().items.length), ++n);
        if (tool === "segment") {
          const before = await page.evaluate(() => m.snapshot().items[0]);
          if (!touch) {
            await page.mouse.move(440, 395);
            await page.mouse.down();
            await page.mouse.move(490, 335, { steps: 10 });
            await page.mouse.up();
            const moved = await page.evaluate(() => m.snapshot().items[0]);
            assert.notDeepEqual(moved.points, before.points, "endpoint drag");
            await page.evaluate(() => m.travel(false));
            assert.deepEqual(
              await page.evaluate(() => m.snapshot().items[0].points),
              before.points,
            );
          }
          await page.evaluate(() => {
            const id = m.snapshot().items[0].id;
            m.edit(id, { locked: true });
            m.remove();
          });
          assert.equal(await page.evaluate(() => m.snapshot().items[0].locked), true);
          await page.evaluate(() => m.edit(m.snapshot().items[0].id, { locked: false }));
        }
        await page.evaluate(() => m.cancel());
      }
      await page.evaluate(() => {
        m.travel(false);
        m.travel(true);
        m.toggle();
      });
      await page.waitForTimeout(250);
      await page.evaluate(() => m.toggle());
      await page.waitForTimeout(250);
      assert.equal(await page.evaluate(() => m.snapshot().items.length), 13);
      assert.deepEqual(errors, []);
      await page.close();
    }
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
