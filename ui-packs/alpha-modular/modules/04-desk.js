'use strict';
/* ==========================================================================
   desk: ارقام زنده، دیوار ۸۴ کمد، بازرس کمد، تردد زنده، خروج گروهی
   ========================================================================== */
PAGES.desk={t:'پذیرش',
  init(){if(ui.wall.sel==null){const v=inside().sort((a,b)=>a.in-b.in)[0];ui.wall.sel=v?v.l:1}},
  html:()=>{const sf=store.get('sideFold',false);return`<h1 class="sr">پذیرش و دیوار کمدها</h1><div class="desk${sf?' side-fold':''}"><div class="desk-main">${part('figures','figures')}${part('wallbar','wallbar')}${part('wall')}${part('present')}${renderSlot('desk.after')}</div>
  <aside class="desk-side" aria-label="کمد انتخاب‌شده و تازه‌ترین ترددها">${part('inspector')}${part('feed')}</aside><button type="button" class="side-tab" data-act="side-toggle" title="باز کردن پنل سمت چپ" aria-label="باز کردن پنل سمت چپ">${ic('right')}</button></div>`}};

const figure=(v,t,s,act,d,p=0,k='')=>{const st=p!=null?` style="--pct:${Math.max(0,Math.min(100,Math.round(p)))}%"`:'';const cls=`fig${k?' '+k:''}`;return act?`<button type="button" class="${cls}"${st} data-act="${act}"${attrs(d)}><b>${v}</b><span>${t}<small>${s}</small></span></button>`:`<div class="${cls}"${st}><b>${v}</b><span>${t}<small>${s}</small></span></div>`;};
PARTS.figures=()=>{const s=stats(),tot=Math.max(1,db.members.length);return[
  figure(`${fa(s.used)}<i>از ۸۴</i>`,'در سالن',s.c.late?`${fa(s.c.late)} معوق`:`${pct(s.used/84*100)} ظرفیت`,'see',{r:'traffic',f:'in'},s.used/84*100,s.c.late?'fig-late':'fig-cap'),
  figure(num(s.today),'تردد امروز',s.last?`آخرین ورود ${tm(s.last.in)}`:'هنوز ورودی نبوده','see',{r:'traffic',f:'all'},Math.min(100,s.today/84*100),'fig-today'),
  figure(num(s.active),'عضو فعال',`از ${num(db.members.length)} پرونده`,'see',{r:'members',f:'active'},s.active/tot*100,'fig-act'),
  figure(num(s.near),'نزدیک انقضا','تا ۵ روز یا ۲ جلسه دیگر','see',{r:'members',f:'near'},s.near/Math.max(1,s.active)*100,'fig-near')
].join('')};

const segAct=(act,opts,val,label)=>`<div class="seg" role="group" aria-label="${label}">${opts.map(([v,t])=>`<button type="button" data-act="${act}" data-v="${v}" aria-pressed="${v===val}">${t}</button>`).join('')}</div>`;
PARTS.wallbar=()=>{const{c,used}=stats();return segs('wall.filter',[['all','همه','',84],['free','آزاد','free',c.free],['busy','پر','busy',used],['vip','رزرو VIP','vip',c.vip],['off','غیرفعال','off',c.off],['late','معوق','late',c.late,`بیش از ${fa(db.set.lateHours)} ساعت`]],'wallbar wall','فیلتر کمدها')
  +'<span class="grow"></span>'
  +(c.late?btn('خروج گروهی','late-dlg',{i:'out',k:'bad sm',title:`آزادسازی یکجای کمدهای بیش از ${fa(db.set.lateHours)} ساعت`}):'')
  +(used?btn('پایان روز','all-ask',{i:'out',k:'quiet sm',title:'آزادسازی همه کمدهای پر'}):'')
  +renderSlot('desk.toolbar')+btn('','sync',{i:'refresh',k:'quiet ico sm',title:'به‌روزرسانی زنده'})+btn('','side-toggle',{i:store.get('sideFold',false)?'right':'left',k:'quiet ico sm side-btn',title:store.get('sideFold',false)?'باز کردن پنل سمت چپ':'جمع کردن پنل سمت چپ'})};

function door(L){
  const st=lstate(L),v=L.visit?V(L.visit):null,m=v?M(v.m):L.vip?M(L.vip):null,f=ui.wall.filter,on=ui.wall.sel===L.no,el=v?now()-v.in:0;
  const hit=f==='all'||f===st||f==='busy'&&st==='late';
  const label=`کمد ${fa(L.no)}، ${STT[st]}${m?'، '+full(m):''}${v?'، '+durL(el):''}`;
  const stayPct=v?Math.min(100,Math.max(6,Math.round(el/(Math.max(1,db.set.lateHours)*3600000)*100))):0;
  const remMs=(ui.openUntil&&ui.open.has(L.no))?Math.max(200,ui.openUntil[L.no]-Date.now()):Math.max(1,db.set.lockSec)*1000;
  const dStyle=` style="--stay:${stayPct}%;--lock-ms:${remMs}ms"`;
  const qa=v?`<button type="button" tabindex="-1" class="d-qact q-out" data-act="door-out" data-v="${v.id}" data-no="${L.no}" title="تخلیه کمد ${fa(L.no)}" aria-label="تخلیه کمد ${fa(L.no)}">${ic('out')}</button>`
    :st==='off'?`<button type="button" tabindex="-1" class="d-qact q-on" data-act="door-on" data-no="${L.no}" title="فعال کردن کمد ${fa(L.no)}" aria-label="فعال کردن کمد ${fa(L.no)}">${ic('power')}</button>`
    :`<button type="button" tabindex="-1" class="d-qact q-off" data-act="door-off" data-no="${L.no}" title="غیرفعال کردن کمد ${fa(L.no)}" aria-label="غیرفعال کردن کمد ${fa(L.no)}">${ic('ban')}</button>`;
  return`<div role="button" class="door c-${st}${v&&L.vip?' own':''}${hit?'':' dim'}${on?' sel':''}${ui.open.has(L.no)?' is-open':''}"${dStyle} data-act="door" data-no="${L.no}" data-ctx="locker:${L.no}" tabindex="${on?0:-1}" aria-pressed="${on}" aria-label="${esc(label)}" title="${esc(label)}"><span class="door-cav" aria-hidden="true"><span class="door-bolt"></span></span><span class="leaf"><span class="d-led" aria-hidden="true"></span><button type="button" tabindex="-1" class="d-grip" data-act="door-open" data-no="${L.no}" title="باز کردن قفل کمد ${fa(L.no)}" aria-label="باز کردن قفل کمد ${fa(L.no)}"></button>${qa}<b>${fa(L.no)}</b>${m?`<span class="who">${esc(m.last||m.first||full(m))}</span>`:''}${v?`<span class="el" data-since="${v.in}">${durS(el)}</span>`:st==='vip'?'<span class="el">VIP</span>':st==='off'?'<span class="el">غیرفعال</span>':''}</span><span class="door-tl" aria-hidden="true"><i></i></span></div>`;
}
PARTS.wall=()=>`<div class="${ui.wall.dense?'dense':''}"><div class="wall">${db.boards.map(b=>{
  const bl=bmeta(b.id),ls=db.lockers.slice(bl.start-1,bl.end),u=ls.filter(L=>L.visit).length;
  return`<section class="cab paint${b.online?'':' is-down'}" aria-label="کابینت برد ${fa(b.id)}"><header><span class="led"></span><b>برد ${fa(b.id)}${bl.vip?' · VIP':''}</b><span>کمد ${fa(bl.start)} تا ${fa(bl.end)}</span><span class="grow"></span><span class="cab-meter" aria-hidden="true"><i style="width:${Math.round(u/Math.max(1,ls.length)*100)}%"></i></span><span>${fa(u)} پر</span></header><div class="doors">${ls.map(door).join('')}</div>${b.online?'':`<p class="cab-x"><span>برد ${fa(b.id)} پاسخ نمی‌دهد؛ قفل‌ها باز نمی‌شوند.</span>${btn('تلاش دوباره','board',{k:'sm',d:{b:b.id,on:1}})}</p>`}</section>`}).join('')}</div></div>`;
PARTS.present=()=>ui.wall.dense?`<div class="tw" style="max-height:max(240px,calc(100dvh - 500px))">${visitTable(inside().sort((a,b)=>a.in-b.in),false)}</div>`:'';

function selectDoor(no,peek){
  ui.wall.sel=no;ui.wall.peek=!!peek;
  $$('.wall .door').forEach(d=>{const on=+d.dataset.no===no;d.classList.toggle('sel',on);d.tabIndex=on?0:-1;d.setAttribute('aria-pressed',String(on))});
  paint('inspector');
}
const swingT={};
function swing(no){
  const ms=Math.max(1,db.set.lockSec)*1000;
  ui.openUntil=ui.openUntil||{};ui.openUntil[no]=Date.now()+ms;
  ui.open.add(no);
  const els=()=>$$(`.door[data-no="${no}"],.bigdoor[data-no="${no}"]`);
  els().forEach(e=>{e.classList.remove('is-open','just-closed');e.style.setProperty('--lock-ms',ms+'ms')});
  requestAnimationFrame(()=>requestAnimationFrame(()=>{if(ui.open.has(no))els().forEach(e=>e.classList.add('is-open'))}));
  beep(990,.06);
  clearTimeout(swingT[no]);
  swingT[no]=setTimeout(()=>{
    ui.open.delete(no);if(ui.openUntil)delete ui.openUntil[no];
    els().forEach(e=>{e.classList.remove('is-open');e.classList.add('just-closed');setTimeout(()=>e.classList.remove('just-closed'),280)});
  },ms);
}
PARTS.inspector=()=>{
  const no=ui.wall.sel;
  if(!no)return`<div class="insp insp-0"><h2>کمدی انتخاب نشده</h2></div>`;
  const L=lk(no),st=lstate(L),v=L.visit?V(L.visit):null,m=v?M(v.m):L.vip?M(L.vip):null,b=bd(no);
  const line=v?`از ${tm(v.in)}، <span data-long="${v.in}">${durL(now()-v.in)}</span>`:st==='vip'?'رزرو اختصاصی، الان خالی':st==='off'?esc(L.note||'علتی ثبت نشده'):'خالی و آماده تحویل';
  const a=st==='off'?btn('فعال کردن کمد','lk-on',{i:'check',k:'pri wide',d:{no}})
    :v?btn('باز کردن قفل','open',{i:'unlock',k:'pri',d:{no}})+btn('ثبت خروج','out',{i:'out',d:{v:v.id}})
    :btn('ثبت ورود','assign',{i:'in',k:'pri',d:{no}})+btn('باز کردن قفل','open',{i:'unlock',d:{no}});
  return`<div class="insp${ui.wall.peek?' peek':''}"><div class="insp-t"><div class="bigdoor c-${st}${ui.open.has(no)?' is-open':''}" style="--lock-ms:${(ui.openUntil&&ui.open.has(no))?Math.max(200,ui.openUntil[no]-Date.now()):Math.max(1,db.set.lockSec)*1000}ms" data-no="${no}"><span class="door-cav" aria-hidden="true"><span class="door-bolt"></span></span><span class="leaf"><span class="d-led" aria-hidden="true"></span><button type="button" tabindex="-1" class="d-grip" data-act="door-open" data-no="${no}" title="باز کردن قفل کمد ${fa(no)}" aria-label="باز کردن قفل کمد ${fa(no)}"></button><b>${fa(no)}</b></span><span class="door-tl" aria-hidden="true"><i></i></span></div>
    <div><div class="insp-h">${tag(st==='late'?`بیش از ${fa(db.set.lateHours)} ساعت`:STT[st],st)}${btn('','insp-x',{i:'x',k:'quiet ico sm insp-x',title:'بستن'})}</div>
    ${m?`<button type="button" class="link name" data-act="file" data-id="${m.id}">${esc(full(m))}</button>`:`<b class="name">کمد ${fa(no)}</b>`}<p>${line}</p></div></div>
    ${m?`<div class="insp-m">
      <div class="m-bar sm"><i style="width:${m.total?Math.max(0,Math.min(100,Math.round(left(m)/m.total*100))):0}%"></i></div>
      <div class="insp-tiles">
        <div><small>جلسه مانده</small><b>${fa(left(m))} <small>از ${fa(m.total)}</small></b></div>
        <div><small>اعتبار تا</small><b>${dShort(m.end)}</b></div>
        ${m.debt?`<div class="is-bad"><small>بدهی</small><b>${num(m.debt)}</b></div>`:`<div class="${insOk(m)?'is-ok':''}"><small>بیمه</small><b>${insOk(m)?'فعال':'ندارد'}</b></div>`}
      </div>
    </div>`:''}
    <div class="insp-a">${a}</div>
    <div class="insp-f">${m?btn('پرونده عضو','file',{i:'file',k:'quiet sm',d:{id:m.id}}):''}${!v&&st!=='off'?btn('غیرفعال کردن','lk-off-dlg',{i:'ban',k:'quiet sm',d:{no}}):''}${renderSlot('inspector.footer',{no,L,v,m,st})}</div></div>`;
};
function events(n){
  const d0=sod(now()),e=[];
  db.visits.forEach(v=>{if(v.in>=d0)e.push({ts:v.in,k:'in',m:v.m,l:v.l});if(v.out&&v.out>=d0)e.push({ts:v.out,k:'out',m:v.m,l:v.l})});
  db.denies.forEach(x=>{if(x.ts>=d0)e.push({ts:x.ts,k:'no',m:x.m,why:x.why})});
  return e.sort((a,b)=>b.ts-a.ts).slice(0,n);
}
PARTS.feed=()=>`<div class="feed"><header><h2>تازه‌ترین ترددها</h2><a class="link" href="#/traffic">همه</a></header>
  <ol>${events(Math.max(4,Math.min(7,Math.floor((innerHeight-390)/48)))).map(e=>{const m=M(e.m),mid=m?m.id:e.m;return`<li data-ctx="member:${mid}">${e.k==='no'?`<span class="no">${ic('ban')}</span>`:plate(e.l,e.k==='in'?'busy':'free')}<div><b>${esc(full(m))}</b><small>${e.k==='in'?'وارد شد':e.k==='out'?'خارج شد':'رد شد: '+esc(e.why)}</small></div><time>${tm(e.ts)}</time></li>`}).join('')}</ol></div>`;

PARTS['late-list']=()=>`<ul class="pickl" data-keep>${lateVisits().map(v=>{const m=M(v.m);return`<li><label><input type="checkbox" data-act="late-tick" data-v="${v.id}"${ui.lateSel.has(v.id)?' checked':''}>${plate(v.l,'late')}<span><b>${esc(full(m))}</b><br><small>ورود ${tm(v.in)}، ${m?fa(m.phone):''}</small></span><span>${durL(now()-v.in)}</span></label></li>`}).join('')}</ul>`;
PARTS['late-foot']=()=>{const n=ui.lateSel.size,all=lateVisits().length;return btn(n?`آزادسازی ${fa(n)} کمد`:'کمدی انتخاب نشده','late-go',{k:'pri',i:'out',off:!n})+btn(n===all?'برداشتن همه':'انتخاب همه','late-all',{k:'quiet'})+'<span class="grow"></span>'+btn('انصراف','dlg-x',{k:'quiet'})};
const lateVisits=()=>db.visits.filter(isLate);
function lateDlg(){
  const l=lateVisits();if(!l.length)return toast(`کمدی بیش از ${fa(db.set.lateHours)} ساعت پر نمانده است`);
  ui.lateSel=new Set(l.map(v=>v.id));
  dlg('خروج گروهی کمدهای معوق',`<p class="mut">این کمدها بیش از ${fa(db.set.lateHours)} ساعت پر مانده‌اند. برای انتخاب‌شده‌ها خروج ثبت و کمد آزاد می‌شود.</p>${part('late-list')}`,part('late-foot'));
}
function offDlg(no){
  ui.offNote='';
  dlg(`غیرفعال کردن کمد ${fa(no)}`,inp('علت','offNote',{ph:'مثلاً لولای در شکسته'}),btn('غیرفعال کردن کمد','lk-off',{k:'pri',d:{no}})+btn('انصراف','dlg-x',{k:'quiet'}));
}
function simulate(ok){
  const s=curSlot(),here=new Set(inside().map(v=>v.m));
  let pool=db.members.filter(m=>!here.has(m.id)&&(ok?access(m).ok&&(!s||m.g===s.g):!access(m).ok));
  if(!pool.length&&ok)pool=db.members.filter(m=>!here.has(m.id)&&access(m).ok);
  const m=pool.length?pool[Math.floor(Math.random()*pool.length)]:(ok
    ?{id:0,first:'عضو',last:'نمونه',phone:'09120000000',tariff:(db.tariffs[0]||{}).id||'',total:12,used:4,end:now()+18*DAY,debt:0,cancelled:false}
    :{id:0,first:'عضو',last:'منقضی',phone:'09120000001',tariff:(db.tariffs[0]||{}).id||'',total:12,used:12,end:now()-3*DAY,debt:0,cancelled:false});
  const freeL=ok?(pickLocker(m)||null):null;
  gate({ok,m,no:ok?freeL:null,why:ok?'':(access(m).why||'اشتراک تمام شده است'),preview:true});
}
Object.assign(ACTS,{
  door:d=>selectDoor(+d.no,true),
  'door-out':(d,t,ev)=>{if(ev)ev.stopPropagation();run('visit.out',{v:+d.v})},
  'door-on':(d,t,ev)=>{if(ev)ev.stopPropagation();run('locker.on',{no:+d.no})},
  'door-off':(d,t,ev)=>{if(ev)ev.stopPropagation();run('locker.off',{no:+d.no,note:''})},
  'door-open':(d,t,ev)=>{if(ev)ev.stopPropagation();const no=+d.no,L=lk(no);selectDoor(no,false);if(L&&L.off)return toast(`کمد ${fa(no)} غیرفعال است`,'err');run('locker.open',{no})},
  open:d=>run('locker.open',{no:+d.no}),
  out:d=>run('visit.out',{v:+d.v}),
  assign:d=>{const L=lk(+d.no);L.vip?checkIn(L.vip,L.no):cmdAssign(L.no)},
  'lk-on':d=>run('locker.on',{no:+d.no}),
  'lk-off-dlg':d=>offDlg(+d.no),
  'lk-off':d=>{closeDlg();run('locker.off',{no:+d.no,note:ui.offNote.trim()})},
  'insp-x':()=>{ui.wall.peek=false;paint('inspector')},
  density:d=>{ui.wall.dense=d.v==='dense';store.set('dense',ui.wall.dense);paint('wallbar','wall','present')},
  sync:()=>{if(Core.live)Core.pull().then(()=>{refresh();toast('وضعیت کمدها به‌روز شد')},e=>toast(e.message,'err'));else{refresh();toast('وضعیت کمدها به‌روز شد')}},
  'side-toggle':()=>{const next=!store.get('sideFold',false);store.set('sideFold',next);const d=$('.desk');if(d)d.classList.toggle('side-fold',next);paint('wallbar')},
  board:d=>run('hw.board',{b:+d.b,online:d.on==='1'}),
  sim:d=>simulate(d.v==='ok'),
  'late-dlg':()=>lateDlg(),
  'late-tick':(d,t)=>{t.checked?ui.lateSel.add(+d.v):ui.lateSel.delete(+d.v);paint('late-foot')},
  'late-all':()=>{const l=lateVisits();ui.lateSel=ui.lateSel.size===l.length?new Set():new Set(l.map(v=>v.id));paint('late-list','late-foot')},
  'late-go':()=>{const list=[...ui.lateSel];closeDlg();run('visit.outMany',{list})}
});
MENUS.locker=no=>{
  const L=lk(no),v=L.visit?V(L.visit):null,id=v?v.m:L.vip;
  return[`کمد ${fa(no)}، ${STT[lstate(L)]}`,[
    {t:'باز کردن قفل',i:'unlock',off:L.off,f:()=>run('locker.open',{no})},
    !L.visit&&!L.off&&{t:L.vip?`ثبت ورود ${esc(full(M(L.vip)))}`:'ثبت ورود روی این کمد',i:'in',f:()=>L.vip?checkIn(L.vip,no):cmdAssign(no)},
    L.visit&&{t:'ثبت خروج و آزادسازی',i:'out',f:()=>run('visit.out',{v:L.visit})},
    id&&{t:'باز کردن پرونده عضو',i:'file',f:()=>openFile(id)},'-',
    L.off?{t:'فعال کردن کمد',i:'check',f:()=>run('locker.on',{no})}:{t:'غیرفعال کردن کمد',i:'ban',bad:true,off:!!L.visit,f:()=>offDlg(no)}]];
};
/* کیبورد روی دیوار: جهت‌ها حرکت، Enter باز کردن یا ورود، Shift+Enter خروج */
document.addEventListener('keydown',ev=>{
  const d=ev.target.closest&&ev.target.closest('.wall .door');if(!d||ev.target!==d)return;
  const no=+d.dataset.no,L=lk(no);
  if(ev.key==='Enter'){
    ev.preventDefault();selectDoor(no,false);
    if(ev.shiftKey)return L.visit?run('visit.out',{v:L.visit}):toast(`کمد ${fa(no)} خالی است`,'err');
    if(L.visit||L.off)return run('locker.open',{no});
    return L.vip?checkIn(L.vip,no):cmdAssign(no);
  }
  const k={ArrowRight:[1,0],ArrowLeft:[-1,0],ArrowUp:[0,-1],ArrowDown:[0,1]}[ev.key];if(!k)return;ev.preventDefault();
  const r=d.getBoundingClientRect(),cx=r.left+r.width/2,cy=r.top+r.height/2;let best=null,min=1e9;
  $$('.wall .door').forEach(x=>{const q=x.getBoundingClientRect(),dx=q.left+q.width/2-cx,dy=q.top+q.height/2-cy,f=dx*k[0]+dy*k[1],s=f+3*(Math.abs(dx*k[1])+Math.abs(dy*k[0]));if(f>4&&s<min){min=s;best=x}});
  if(best){selectDoor(+best.dataset.no,false);best.focus()}
});

/* دابل‌کلیک روی هر کمد برای باز کردن سریع قفل */
document.addEventListener('dblclick',ev=>{
  const d=ev.target&&ev.target.closest&&ev.target.closest('.wall .door');
  if(!d||(ev.target.closest&&ev.target.closest('.d-qact,.d-grip')))return;
  const no=+d.dataset.no,L=lk(no);
  if(L&&L.off)return toast(`کمد ${fa(no)} غیرفعال است`,'err');
  selectDoor(no,false);
  run('locker.open',{no});
});
