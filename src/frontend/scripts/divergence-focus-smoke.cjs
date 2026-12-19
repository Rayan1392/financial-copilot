const { chromium } = require("playwright-core");
const esbuild = require("esbuild"),
  assert = require("node:assert/strict"),
  fs = require("node:fs");
(async () => {
  const code = await esbuild.build({
    entryPoints: ["src/lib/chart/kline-adapter.ts"],
    bundle: true,
    format: "iife",
    globalName: "Api",
    write: false,
    plugins: [
      {
        name: "inspect",
        setup(b) {
          b.onLoad({ filter: /kline-adapter\.ts$/ }, ({ path }) => ({
            loader: "ts",
            contents: fs
              .readFileSync(path, "utf8")
              .replace("if (!chart) throw", "window.testChart=chart; if (!chart) throw"),
          }));
        },
      },
    ],
  });
  const browser = await chromium.launch({ channel: "chrome", headless: true });
  try {
    for (const width of [1280, 390]) {
      const page = await browser.newPage({
        viewport: { width, height: 700 },
        isMobile: width === 390,
        hasTouch: width === 390,
      });
      const errors = [];
      page.on("pageerror", (e) => {
        errors.push(String(e));
        console.log(String(e));
      });
      await page.setContent(
        '<meta name="viewport" content="width=device-width"><div id="chart" style="height:600px"></div>',
      );
      await page.addScriptTag({ content: code.outputFiles[0].text });
      const run = page.evaluate(async () => {
        const wait = () => new Promise((r) => setTimeout(r, 450));
        const bars = Array.from({ length: 600 }, (_, i) => ({
          date: new Date(Date.UTC(2023, 1, i + 1)).toISOString().slice(0, 10),
          shamsiDate: "1402/01/01",
          open: 100,
          close: 104,
          high: 109,
          low: 97,
          volume: 300,
          flags: [],
        }));
        const a = Api.createKLineAdapter(document.getElementById("chart"), {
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
        let older = 0,
          failed = 0;
        a.load({
          bars: bars.slice(300),
          timeframe: "D",
          hasMore: true,
          hasVolume: true,
          symbol: "TEST",
          loadOlder: async () => {
            older++;
            return { bars: bars.slice(0, 300), hasMore: false };
          },
        });
        await wait();
        const chart = window.testChart;
        const viewport = () => [
          chart.getBarSpace().bar,
          chart.getDataList().length - chart.getVisibleRange().realTo,
        ];
        const before = viewport();
        const values = bars.map((_, i) => 20 + (i % 35));
        const point = (i) => ({ date: bars[i].date, price: 97, value: values[i] });
        const payload = {
          event: { first: point(102), second: point(127), kind: "HD+", indicator: "RSI" },
          result: {
            data: { dates: bars.map((b) => b.date), values: { RSI: values } },
            close: bars.map((b) => b.close),
            high: bars.map((b) => b.high),
            low: bars.map((b) => b.low),
          },
        };
        const exit = a.focusDivergence(
          payload,
          () => {
            window.lineClicked = true;
          },
          () => failed++,
        );
        await wait();
        const native = chart.getIndicators().find((i) => i.name === "sapioEvidence");
        const overlays = () => chart.getOverlays({ groupId: "sapio_divergence" });
        const panes = overlays().map((o) => o.paneId);
        const range = chart.getVisibleRange();
        const value = native?.result?.[102]?.value;
        window.hit = (() => {
          const dom = chart.getDom("candle_pane", "main").getBoundingClientRect();
          const pixel = chart.convertToPixel(
            [{ timestamp: Date.parse(bars[115].date), value: 97 }],
            { paneId: "candle_pane" },
          )[0];
          return { x: dom.left + pixel.x, y: dom.top + pixel.y };
        })();
        await new Promise((resolve) => {
          window.finishHit = resolve;
        });
        exit();
        await wait();
        payload.result.high[102] += 1;
        let rejected = false;
        const cancel = a.focusDivergence(
          payload,
          () => {},
          () => {
            rejected = true;
          },
        );
        await wait();
        cancel();
        if (!rejected) throw new Error("revision mismatch accepted");
        payload.result.high[102] -= 1;
        const data = { ...payload.result, dates: payload.result.data.dates };
        const pattern = {
          kind: "Bottom",
          first: point(102),
          neck: { date: bars[114].date, price: 106 },
          second: point(127),
          invalidation: 94.09,
          breakout: { date: bars[155].date, price: 107 },
          changes: [],
        };
        const dismiss = a.focusDivergence(
          { pattern, data },
          () => {},
          () => failed++,
        );
        await wait();
        const drawings = chart.getOverlays({ groupId: "sapio_pattern" });
        if (
          drawings.length !== 1 ||
          drawings[0].paneId !== "candle_pane" ||
          drawings[0].points.length !== 5
        )
          throw new Error("pattern geometry missing");
        if (chart.getIndicators().some((i) => i.name === "sapioEvidence"))
          throw new Error("temporary oscillator leaked");
        if (chart.getVisibleRange().from > 102 || chart.getVisibleRange().to <= 155)
          throw new Error("breakout outside viewport");
        dismiss();
        if (chart.getOverlays({ groupId: "sapio_pattern" }).length)
          throw new Error("pattern leaked");
        await wait();
        return {
          older,
          failed,
          before,
          after: viewport(),
          panes,
          range,
          value,
          expected: values[102],
          left: overlays().length,
        };
      });
      await page.waitForFunction(() => window.hit, undefined, { timeout: 10000 });
      const { x, y } = await page.evaluate(() => window.hit);
      if (width === 390) await page.touchscreen.tap(x, y);
      else await page.mouse.click(x, y);
      await page.waitForFunction(() => window.lineClicked, undefined, { timeout: 3000 });
      await page.evaluate(() => window.finishHit());
      const result = await run;
      console.log(width, result);
      assert.deepEqual(errors, []);
      assert.equal(result.failed, 0);
      assert.equal(result.older, 1);
      assert.equal(new Set(result.panes).size, 2);
      assert.equal(result.value, result.expected);
      assert.ok(result.range.from <= 102 && result.range.to > 127);
      assert.equal(result.left, 0);
      assert.deepEqual(result.after, result.before);
      await page.close();
    }
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
