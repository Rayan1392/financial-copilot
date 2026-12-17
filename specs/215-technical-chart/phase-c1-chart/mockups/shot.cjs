const {chromium}=require('playwright');const path=require('path');
(async()=>{const b=await chromium.launch();const out=process.argv[2];
const shots=[['desktop-light','web','light',{width:1440,height:860}],['desktop-dark','web','dark',{width:1440,height:860}],
['phone-light','phone','light',{width:390,height:800}],['phone-sheet-dark','phone','dark',{width:390,height:800},1],['miniapp-telegram-light','miniapp','light',{width:390,height:800}]];
for(const [n,l,t,vp,sheet] of shots){const p=await b.newPage({viewport:vp,deviceScaleFactor:2});
await p.goto('http://127.0.0.1:8765/index.html?layout='+l+'&theme='+t+(sheet?'&sheet=1':''));await p.waitForFunction(()=>document.title==='ready');await p.waitForTimeout(800);
await p.screenshot({path:path.join(out,n+'.png')});await p.close();}
await b.close();})();
