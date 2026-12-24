'use strict';
/* ==========================================================================
   boot: شروع برنامه، تیک ساعت، همگام‌سازی دوره‌ای
   ========================================================================== */
paint('status');mount();emit('clubos:ready',window.ClubOS);
let lateSeen=stats().c.late;
setInterval(()=>{
  const c=$('#clock'),t=tm(now());if(!c||c.textContent===t)return;
  c.textContent=t;
  $$('[data-since]').forEach(e=>{e.textContent=durS(now()-e.dataset.since)});
  $$('[data-long]').forEach(e=>{e.textContent=durL(now()-e.dataset.long)});
  const l=stats().c.late;if(l!==lateSeen){lateSeen=l;paint('rail','figures','wallbar','wall','inspector')}
  if(/:(00|30)$/.test(en(t)))paint('status');
},1000);
/* نبض آزمایشی بردها، فقط وقتی صفحه دستگاه‌ها باز است */
setInterval(()=>{
  if(Core.live||ui.route!=='hardware'||document.hidden)return;
  const b=db.boards[Math.floor(Math.random()*6)];if(!b.online)return;
  b.ms=15+Math.floor(Math.random()*18);hwlog('ok','برد '+fa(b.id),`وضعیت ${fa(bmeta(b.id).count)} کمد خوانده شد، ${fa(b.ms)} میلی‌ثانیه`);paint('hw-log');
},7000);
setInterval(()=>{if(Core.live&&!document.hidden&&!Core.pulling)Core.pull().then(x=>{if(x)refresh()},()=>Core.lost())},MANIFEST.api.pollMs);
document.addEventListener('visibilitychange',()=>{
  if(document.hidden)return;
  if(Core.live)Core.pull().then(x=>{if(x)refresh()}).catch(()=>{});
  else if(Core.wantLive&&!Core.busy)Core.connect(true);
});
if(location.protocol==='file:')Core.connect(true);
else if(HOSTED)(async function start(){await Core.connect(true);if(!Core.live)setTimeout(start,3000)})();
