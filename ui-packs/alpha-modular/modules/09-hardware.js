'use strict';
/* ==========================================================================
   hardware: تشخیص دستگاه‌ها، ۶ برد ESP8266، محافظ هنگ، LCD زنده و ترمینال لاگ
   ========================================================================== */
const HW_TABS=[['bus','دستگاه‌ها'],['boards','بردهای کمد'],['bio','بیومتریک و ترمینال']];
const LCD_PRESETS=[
  ['خوش آمدید','باشگاه آلفا خوش آمدید','تمرین خوبی داشته باشید'],
  ['مراجعه به پذیرش','لطفاً به میز پذیرش','مراجعه فرمایید'],
  ['پایان سانس','پایان سانس تمرین','لطفاً کمد را تحویل دهید'],
  ['تلاش مجدد','احراز هویت ناموفق','لطفاً دوباره امتحان کنید']
];
const hwPort=(b)=>((ui.hw.ports&&ui.hw.ports[b])||1);

const HW_VIEW={
  bus:()=>part('hw-bus'),
  boards:()=>part('hw-time')+part('hw-boards')+renderSlot('hardware.boards.after')+part('fin-board','sheet fin-cab'),
  bio:()=>part('bio-form','sheet')+part('bio-queue','sheet')+part('lcd-form','sheet')
};

PAGES.hardware={t:'دستگاه‌ها',
  init(){if(!HW_VIEW[ui.sub])ui.sub='bus';if(!ui.hw.logF)ui.hw.logF='all';if(!ui.hw.ports)ui.hw.ports={}},
  html:()=>{const lf=store.get('hwLogFold',false);return`<div class="page">
    <header class="head"><div><h1>دستگاه‌ها و سخت‌افزار</h1>${part('hw-sum')}</div>${part('hw-ctl','row mid')}</header>
    <nav class="tabs" aria-label="بخش‌های دستگاه‌ها">${HW_TABS.map(([k,t])=>`<a href="#/hardware/${k}"${ui.sub===k?' aria-current="page"':''}>${t}</a>`).join('')}</nav>
    <div class="hw${lf?' log-fold':''}">
      <div class="stack">${HW_VIEW[ui.sub]()}</div>
      ${part('hw-log','log hw-term')}
      <button type="button" class="hw-log-tab" data-act="hw-log-toggle" title="باز کردن لاگ زنده" aria-label="باز کردن لاگ زنده">${ic('right')}</button>
    </div>
  </div>`}};

PARTS['hw-sum']=()=>{const b=db.boards.filter(x=>x.online&&x.ms!=null).length;return`<p><b>${fa(b)}</b> برد از ۶ پاسخ داده و <b>${fa(db.devices.filter(d=>d.on).length)}</b> دستگاه شناسایی شده.${ui.hw.last?` آخرین اسکن ${tm(ui.hw.last)}.`:''}</p>`};

PARTS['hw-ctl']=()=>btn('باز کردن گیت','hw-gate',{i:'unlock',k:'sm'})
  +btn(ui.hw.busy?'در حال اسکن...':'اسکن دوباره','hw-scan',{i:'scan',k:'pri sm',off:ui.hw.busy});

PARTS['hw-bus']=()=>{
  const busMeta=[['usb','USB','پورت‌های USB','usb'],['com','COM','پورت‌های سریال','chip'],['lan','LAN','شبکه داخلی','wifi']];
  return`<div class="hw-buses${ui.hw.busy?' scanning':''}">${busMeta.map(([k,a,t,ico])=>{
    const devs=db.devices.filter(d=>d.bus===k);
    const cards=devs.map(d=>`<div class="hw-dev${d.on?' is-on':' is-off'}">
      <div class="hw-dev-top"><span class="hw-led ${d.on?'on':'off'}"></span><span class="hw-ico">${ic(ico)}</span><b class="grow">${esc(d.name)}</b><span class="hw-st">${d.on?'متصل':'قطع'}</span></div>
      <div class="hw-dev-spec"><span class="code ltr">${esc(d.spec)}</span></div>
      <small class="hw-dev-info">${esc(d.info)}</small>
    </div>`);
    if(k==='lan'){
      const onCnt=db.boards.filter(b=>b.online).length,allOk=onCnt===db.boards.length;
      cards.push(`<div class="hw-dev${allOk?' is-on':' is-off'}">
        <div class="hw-dev-top"><span class="hw-led ${allOk?'on':'off'}"></span><span class="hw-ico">${ic('server')}</span><b class="grow">۶ برد کمد ESP8266</b><span class="hw-st">${fa(onCnt)} از ۶ آنلاین</span></div>
        <div class="hw-dev-spec"><span class="code ltr">192.168.1.201 ... 192.168.1.206</span></div>
        <div class="hw-dev-act"><a class="link" href="#/hardware/boards">مدیریت و تست بردها ←</a></div>
      </div>`);
    }
    return`<section class="sheet hw-bus-sec"><header><h2><span class="ltr">${a}</span> · ${t}</h2><span class="mut">${fa(cards.length)} دستگاه</span></header><div class="hw-dev-grid">${cards.join('')}</div></section>`;
  }).join('')}</div>`;
};

PARTS['hw-time']=()=>`<div class="hw-guard" role="region" aria-label="محافظت در برابر هنگ سخت‌افزار">
  <span class="hw-gchip"><i class="g-dot on"></i>Timeout <b class="ltr">1500ms</b></span>
  <span class="hw-gchip"><i class="g-dot on"></i>Spacing <b class="ltr">60ms</b></span>
  <span class="hw-gchip"><i class="g-dot on"></i>کش وضعیت <b>روشن</b></span>
  <span class="hw-gchip ${db.mock?'is-safe':'is-live'}"><i class="g-dot ${db.mock?'on':'warn'}"></i>Loopback Guard <b>${db.mock?'روشن (امن)':'خاموش (واقعی)'}</b></span>
</div>`;

PARTS['hw-boards']=()=>`<div class="hw-pcb-grid">${db.boards.map(b=>{
  const bl=bmeta(b.id),u=db.lockers.slice(bl.start-1,bl.end).filter(L=>L.visit).length,pc=Math.round(u/Math.max(1,bl.count)*100);
  const selP=hwPort(b.id);
  const pingTxt=!b.online?'آفلاین':b.ms==null?'نامشخص':`${fa(b.ms)}ms`;
  const pingCls=!b.online?'bad':b.ms==null?'mut':b.ms>180?'warn':'ok';
  const ports=Array.from({length:bl.count},(_,i)=>`<option value="${i+1}"${selP===i+1?' selected':''}>پورت ${fa(i+1)} (کمد ${fa(bl.start+i)})</option>`).join('');
  return`<article class="hw-pcb${b.online?'':' is-down'}${bl.vip?' is-vip':''}">
    <header class="hw-pcb-h">
      <div class="hw-pcb-id"><span class="hw-led ${b.online?'on':'off'}"></span><b>برد ${fa(b.id)}${bl.vip?' · VIP':''}</b></div>
      <span class="hw-ping ${pingCls} ltr">${pingTxt}</span>
    </header>
    <div class="hw-pcb-meta">
      <span class="code ltr">${esc(b.ip)}</span>
      <span>کمد ${fa(bl.start)} تا ${fa(bl.end)}</span>
    </div>
    <div class="hw-pcb-occ">
      <div class="hw-occ-t"><span>اشغال کمدها</span><b>${fa(u)} از ${fa(bl.count)}</b></div>
      <div class="led-track sm"><i style="width:${Math.max(4,pc)}%;--led-c:${!b.online?'#ef4444':bl.vip?'#f59e0b':'#38bdf8'}"></i></div>
    </div>
    <footer class="hw-pcb-f">
      <select class="hw-port" data-act="hw-port" data-b="${b.id}" aria-label="پورت رله برد ${fa(b.id)}">${ports}</select>
      ${btn('تست رله','relay',{k:'sm pri',i:'play',d:{b:b.id}})}
      ${!b.online?btn('وصل','board',{k:'sm',d:{b:b.id,on:1}}):''}
    </footer>
  </article>`;
}).join('')}</div>`;

PARTS['hw-log']=()=>{
  const f=ui.hw.logF||'all';
  const list=f==='err'?db.log.filter(l=>l.lvl==='err'):db.log;
  const errCnt=db.log.filter(l=>l.lvl==='err').length;
  return`<header class="hw-term-h">
    <div class="hw-term-t"><span class="hw-led on"></span><h2>لاگ زنده درایور</h2></div>
    <div class="hw-term-ctl">
      <button type="button" class="hw-tf${f==='all'?' on':''}" data-act="hw-log-f" data-v="all">همه</button>
      <button type="button" class="hw-tf${f==='err'?' on':''}" data-act="hw-log-f" data-v="err">خطا${errCnt?` (${fa(errCnt)})`:''}</button>
      <button type="button" class="hw-tf" data-act="hw-log-clear" title="پاک کردن لاگ">پاک</button>
      <button type="button" class="hw-tf" data-act="hw-log-toggle" title="جمع کردن لاگ">▾</button>
    </div>
  </header>
  <ol data-keep tabindex="0" aria-label="رویدادهای سخت‌افزار">${list.length?list.slice(0,70).map(l=>`<li class="${esc(l.lvl)}"><time>${tm(l.ts)}:${fa(p2(new Date(l.ts).getSeconds()))}</time><span><b>${esc(l.src)}</b> · ${esc(l.msg)}</span></li>`).join(''):'<li class="mut"><span>رویدادی در این فیلتر ثبت نشده است.</span></li>'}</ol>`;
};

const DEV_OPT=[['term','ترمینال ورودی'],['usb','اسکنر پذیرش']];
PARTS['bio-form']=()=>{
  const b=ui.bio,need=b.op!=='purge',bad=need&&!b.m||b.op==='copy'&&b.dev===b.to;
  return`<header><h2>پل بیومتریک ZKTeco</h2><p>کاربران دستگاه‌ها را از همین جا همگام کنید. هر فرمان وارد صف می‌شود.</p></header><div class="stack">${segs('bio.op',[['push','ارسال کاربر'],['finger','ثبت اثر انگشت'],['face','ثبت چهره'],['copy','کپی بین دستگاه‌ها'],['del','حذف کاربر'],['purge','پاک‌سازی منقضی‌ها']],'bio-form','عملیات بیومتریک')}
  <div class="g3">${need?memberBtn('عضو','bio.m','bio-form'):`<p class="note">${fa(stats().expired)} کاربر منقضی از دستگاه پاک می‌شوند.</p>`}${sel(b.op==='copy'?'از دستگاه':'دستگاه','bio.dev',DEV_OPT,{paint:'bio-form'})}${b.op==='copy'?sel('به دستگاه','bio.to',DEV_OPT,{paint:'bio-form'}):''}</div>
  <div class="row mid">${btn(BIO[b.op],'bio-go',{k:b.op==='del'||b.op==='purge'?'bad':'pri',i:'send',off:bad})}${need&&!b.m?'<span class="mut">اول عضو را انتخاب کنید.</span>':b.op==='copy'&&b.dev===b.to?'<span class="mut">مبدا و مقصد باید فرق کنند.</span>':''}</div></div>`;
};
const QST={wait:['در صف','off'],run:['در حال اجرا','busy'],ok:['موفق','free'],err:['خطا','late']};
PARTS['bio-queue']=()=>{const n=k=>db.queue.filter(q=>q.st===k).length;return`<header><h2>صف همگام‌سازی</h2><div class="row mid" style="gap:6px">${Object.entries(QST).map(([k,[t,c]])=>tag(`${t} ${fa(n(k))}`,c)).join('')}</div></header><div class="tw" style="max-height:300px"><table class="tbl"><thead><tr><th scope="col">عملیات</th><th scope="col">کاربر</th><th scope="col">دستگاه</th><th scope="col">ساعت</th><th scope="col">وضعیت</th><th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${db.queue.slice(0,30).map(q=>{const st=QST[q.st]||QST.wait;return`<tr><td>${esc(BIO[q.op]||q.op)}</td><td>${esc(q.who)}</td><td>${esc(q.dev)}</td><td>${tm(q.ts)}</td><td>${tag(st[0]+(q.note?`، ${esc(q.note)}`:''),st[1])}</td><td><div class="acts">${q.st==='err'?btn('تلاش دوباره','bio-retry',{k:'sm',i:'refresh',d:{id:q.id}}):''}</div></td></tr>`}).join('')}</tbody></table></div>`};

PARTS['lcd-view']=()=>{
  const a=[...(ui.lcd.a||'')],b=[...(ui.lcd.b||'')];
  return`<div class="lcd-bezel">
    <div class="lcd-screen" aria-label="پیش‌نمایش نمایشگر ترمینال">
      <p>${esc(a.slice(0,24).join(''))||'&nbsp;'}</p>
      <p>${esc(b.slice(0,24).join(''))||'&nbsp;'}</p>
    </div>
    <div class="lcd-meta"><span>نمایشگر ۲×۲۴ ترمینال ورودی</span><span>${fa(a.length)}/۲۴ · ${fa(b.length)}/۲۴</span></div>
  </div>${a.length>24||b.length>24?'<small class="neg">هر خط تا ۲۴ نویسه نمایش داده می‌شود.</small>':''}`;
};

PARTS['lcd-form']=()=>`<header><h2>پیام روی نمایشگر LCD ترمینال</h2></header>
  ${part('lcd-view')}
  <div class="row">${inp('خط اول','lcd.a',{cls:'grow',paint:'lcd-view'})}${inp('خط دوم','lcd.b',{cls:'grow',paint:'lcd-view'})}<div style="width:120px">${stepper('ثانیه','lcd.sec',2,60,'lcd-form','lcd-form')}</div>${btn('ارسال به LCD','lcd-go',{k:'pri',i:'send'})}</div>
  <div class="lcd-presets"><span>پیام آماده:</span>${LCD_PRESETS.map(([t],i)=>`<button type="button" class="lcd-pbtn" data-act="lcd-preset" data-v="${i}">${t}</button>`).join('')}</div>`;

PARTS['bio-all']=()=>{const n=inside().length;return`<header><h2>پایان روز</h2></header><div class="stack"><p>${n?`${fa(n)} کمد هنوز پر است. با آزادسازی، برای همه خروج ثبت می‌شود و کمدها برای فردا آماده می‌شوند.`:'همه کمدها خالی‌اند.'}</p><div>${btn('آزادسازی همه کمدها','all-ask',{k:'bad',i:'out',off:!n})}</div></div>`};

let pumping=false;
async function pump(){
  if(pumping||Core.live)return;pumping=true;
  for(;;){
    const w=db.queue.filter(q=>q.st==='wait'),j=w[w.length-1];if(!j)break;
    const set=st=>{const x=db.queue.find(q=>q.id===j.id);if(x)x.st=st;paint('bio-queue')};
    await wait(600);set('run');await wait(1300);set('ok');hwlog('ok','پل بیومتریک',`${BIO[j.op]}، ${j.who}، انجام شد`);paint('hw-log');
  }
  pumping=false;
}

document.addEventListener('change',ev=>{
  const sel=ev.target&&ev.target.closest&&ev.target.closest('select.hw-port');
  if(!sel)return;
  ui.hw.ports=ui.hw.ports||{};
  ui.hw.ports[+sel.dataset.b]=+sel.value||1;
});

Object.assign(ACTS,{
  mock:(d,t)=>run('hw.mock',{on:t.checked}),
  'hw-scan':async()=>{if(ui.hw.busy)return;ui.hw.busy=true;paint('hw-ctl','hw-bus');try{if(!Core.live)await wait(1300);await run('hw.scan',{})}finally{ui.hw.busy=false;paint('hw-ctl','hw-bus')}},
  'hw-gate':()=>run('hw.gate',{}),
  relay:d=>run('hw.relay',{b:+d.b,port:hwPort(+d.b)}),
  'hw-log-f':d=>{ui.hw.logF=d.v;paint('hw-log')},
  'hw-log-clear':()=>{db.log=[];paint('hw-log');toast('لاگ پاک شد')},
  'hw-log-toggle':()=>{const next=!store.get('hwLogFold',false);store.set('hwLogFold',next);const hw=$('.hw');if(hw)hw.classList.toggle('log-fold',next)},
  'lcd-preset':d=>{const p=LCD_PRESETS[+d.v];if(!p)return;ui.lcd.a=p[1];ui.lcd.b=p[2];paint('lcd-form')},
  'bio-go':()=>{const b=ui.bio;run('bio.job',{op:b.op,m:b.op==='purge'?null:b.m,dev:b.dev,to:b.to})},
  'bio-retry':d=>run('bio.retry',{id:+d.id}),
  'lcd-go':()=>run('lcd.send',{a:ui.lcd.a.slice(0,24),b:ui.lcd.b.slice(0,24),sec:ui.lcd.sec}),
  'all-ask':()=>confirmDlg('آزادسازی همه کمدها',`${fa(inside().length)} کمد آزاد و برای همه خروج ثبت می‌شود. اگر کسی هنوز در سالن است، کمدش دیگر به نام او نیست.`,'آزادسازی همه','all-go',{},true),
  'all-go':()=>{closeDlg();run('visit.outMany',{list:inside().map(v=>v.id)})}
});
