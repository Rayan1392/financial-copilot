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
createRoot(document.querySelector("#root")).render(<DivergencePanel page={{basis:"Adjusted",instrument:{symbol:"فولاد"},timeframe:"Daily",version:"1234567890abcdef"}}/>)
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
        '<meta name="viewport" content="width=device-width"><main id="root" dir="rtl"></main>',
      );
      await page.addScriptTag({ content: code.outputFiles[0].text });
      page.setDefaultTimeout(5000);
      const click = async (locator) => (width === 390 ? locator.tap() : locator.click());
      await page.locator("section button").first().waitFor();
      assert.equal(await page.evaluate(() => window.scans), 0);
      await click(page.locator("section button").first());
      const row = page.locator("button").filter({ hasText: "RD+" });
      await click(row);
      await page.locator("dialog[open]").waitFor();
      assert.equal(await page.locator("dialog svg circle").count(), 4);
      await click(page.locator("dialog button").first());
      const filter = page.getByRole("button", { name: "RSI", exact: true });
      await click(filter);
      assert.equal(await row.count(), 0);
      await click(filter);
      await row.waitFor();
      assert.equal(await page.evaluate(() => window.scans), 1);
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
