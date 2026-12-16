const {chromium}=require('playwright');
(async()=>{const b=await chromium.launch();
for (const theme of ['light','dark']) {
 const p=await b.newPage({deviceScaleFactor:2,viewport:{width:1100,height:900}});
 await p.goto('file:///tmp/mock/index.html');
 if(theme==='dark') await p.evaluate(()=>document.querySelectorAll('.frame').forEach(f=>f.classList.add('dark')));
 await p.evaluate(()=>document.fonts.ready);
 const names={s1:'phone-company-products',s2:'desktop-company-products',s3:'phone-entry-points',s4:'phone-market-movers',s5:'telegram-digest-alert'};
 for (const [id,n] of Object.entries(names)) await (await p.$('#'+id+' .frame')).screenshot({path:`/tmp/mock/out/${n}-${theme}.png`});
 await p.close();}
await b.close();})();
