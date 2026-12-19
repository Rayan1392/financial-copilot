const { chromium } = require("playwright-core");
const esbuild = require("esbuild"),
  assert = require("node:assert/strict");
(async () => {
  const code = await esbuild.build({
    stdin: {
      loader: "tsx",
      contents: `
import {createRoot} from "react-dom/client";
import {DivergencePanel} from "./src/components/chart/divergence-panel";
import {PatternPanel} from "./src/components/chart/pattern-panel";
import {ChartCanvas} from "./src/components/chart/chart-canvas";
import {useDivergenceFocus} from "./src/components/chart/use-divergence-focus";
const bars=Array.from({length:15},(_,i)=>({date:new Date(Date.UTC(2026,1,i+1)).toISOString().slice(0,10),shamsiDate:"1404/11/01",open:100-i,high:101-i,low:99-i,close:100-i,volume:300,flags:[]}))
const page={basis:"Adjusted",instrument:{symbol:"فولاد"},timeframe:"Daily",version:"1234567890abcdef",bars,hasMore:false}
const sessions=new Map(),indicators=[]
function Main(){
 const viewer=useDivergenceFocus(page,indicators,5)
 return <><DivergencePanel page={page} viewer={viewer}/><PatternPanel page={page} viewer={viewer}/><ChartCanvas drawingSessions={sessions} touch={innerWidth<500} page={page} timeframe="D" loadOlder={async()=>({bars:[],hasMore:false})} indicators={indicators} latestBar={null} livePrice={null} showLimits={false} layers={[]} className="fixture" focus={viewer.focus} onExitFocus={viewer.close}/></>
}
createRoot(document.querySelector("#root")).render(<Main/>)
`,
      resolveDir: process.cwd(),
    },
    bundle: true,
    write: false,
    jsx: "automatic",
    plugins: [
      {
        name: "fixture",
        setup(build) {
          build.onResolve({ filter: /chart\.functions$/ }, () => ({
            path: "api",
            namespace: "fixture",
          }));
          build.onLoad({ filter: /.*/, namespace: "fixture" }, () => ({
            contents: `
window.scans=0
window.patternScans=0
export async function getPatternStatus(){return {enabled:true,credits:1}}
export async function scanPatterns(){
 window.patternScans++
 const dates=Array.from({length:15},(_,i)=>new Date(Date.UTC(2026,1,i+1)).toISOString().slice(0,10))
 const close=dates.map((_,i)=>100-i)
 const point=i=>({date:dates[i],price:close[i]})
 return {version:"1234567890abcdef",status:"Ready",data:{dates,asOf:dates[14],high:close.map(x=>x+1),low:close.map(x=>x-1),close,events:[{kind:"Top",id:"t",first:point(0),neck:point(6),second:point(10),invalidation:103,available:dates[13],breakout:point(14),state:"Confirmed",changes:[{date:dates[14],state:"Confirmed"}]}]}}
}
export async function getChartStatus(){return {enabled:true,advancedDrawings:false}}
export async function getDivergenceStatus(){return {enabled:true,credits:1}}
export async function scanDivergences(){
window.scans++
const dates=Array.from({length:15},(_,i)=>new Date(Date.UTC(2026,1,i+1)).toISOString().slice(0,10))
const close=dates.map((_,i)=>100-i)
return {version:"1234567890abcdef",open:close,high:close.map(x=>x+1),low:close.map(x=>x-1),close,status:"Ready",data:{available:["RSI"],dates,asOf:dates[14],values:{RSI:dates.map((_,i)=>20+i)},events:[{id:"one",indicator:"RSI",kind:"RD+",first:{date:dates[2],price:97,value:22},second:{date:dates[10],price:89,value:30},confirmed:dates[13],status:"Active"}]}}
}
`,
          }));
        },
      },
    ],
  });
  const browser = await chromium.launch({ channel: "chrome", headless: true });
  try {
    for (const width of [1280, 390]) {
      const page = await browser.newPage({
        viewport: { width, height: 760 },
        hasTouch: width === 390,
        isMobile: width === 390,
      });
      const errors = [];
      page.on("pageerror", (e) => errors.push(String(e)));
      await page.setContent(
        '<meta name="viewport" content="width=device-width"><style>.fixture{display:flex;height:480px;position:relative}.fixture [data-testid]{flex:1;min-width:0}.fixture>div:not([data-testid]){max-width:85px}</style><main id="root" dir="rtl"></main>',
      );
      await page.addScriptTag({ content: code.outputFiles[0].text });
      page.setDefaultTimeout(5000);
      const click = async (locator) => (width === 390 ? locator.tap() : locator.click());
      await page.locator("section button").first().waitFor();
      assert.equal(await page.evaluate(() => window.scans), 0);
      await click(page.locator("section button").first());
      const row = page.locator("button").filter({ hasText: "RD+" });
      await page.locator('[data-testid="sapio-chart"] canvas').first().waitFor();
      await click(row);
      const detail = page.getByRole("button", { name: /جزئیات/ });
      await detail.waitFor();
      await page.waitForTimeout(600);
      assert.equal(await page.locator('[role="alert"]').count(), 0);
      await click(detail);
      await page.locator("dialog[open]").waitFor();
      assert.equal(await page.locator("dialog svg circle").count(), 4);
      await click(page.locator("dialog button").first());
      await click(page.getByRole("button", { name: "بازگشت به نمودار" }));
      const filter = page.getByRole("button", { name: "RSI", exact: true });
      await click(filter);
      assert.equal(await row.count(), 0);
      await click(filter);
      await row.waitFor();
      assert.equal(await page.evaluate(() => window.scans), 1);
      assert.equal(await page.evaluate(() => window.patternScans), 0);
      await click(page.getByRole("button", { name: "بررسی سقف و کف دوقلو" }));
      await click(page.getByRole("button", { name: /^سقف دوقلو/ }));
      await page.waitForTimeout(600);
      assert.equal(await page.locator('[role="alert"]').count(), 0);
      await click(page.getByRole("button", { name: /جزئیات/ }));
      assert.equal(await page.locator("dialog[open] tbody tr").count(), 4);
      await click(page.locator("dialog button").first());
      await click(page.getByRole("button", { name: "بازگشت به نمودار" }));
      await click(page.getByRole("button", { name: "تاریخچه", exact: true }));
      assert.equal(await page.evaluate(() => window.patternScans), 1);
      assert.deepEqual(errors, []);
      console.log("PASS", width);
      await page.close();
    }
  } finally {
    await browser.close();
  }
})().catch((e) => {
  console.error(e);
  process.exitCode = 1;
});
