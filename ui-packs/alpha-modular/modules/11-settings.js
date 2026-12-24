'use strict';
/* ==========================================================================
   settings: باشگاه و قوانین، پکیج و سانس، ظاهر و کمدها، دسترسی و پیامک،
             افزونه‌ها و بکاپ خودکار، سیستم و اتصال
   ========================================================================== */
const SET_NAV=[
  ['club','باشگاه و قوانین','sliders'],
  ['packs','پکیج و سانس','cal'],
  ['look','ظاهر و کمدها','paint'],
  ['access','دسترسی و پیامک','shield'],
  ['backup','افزونه‌ها و بکاپ','db'],
  ['system','سیستم و اتصال','server']
];
const SET_VIEW={
  club:()=>part('set-club','sheet')+part('set-rules','sheet')+part('set-tar','sheet')+part('set-save'),
  packs:()=>part('set-pack','sheet')+part('set-week','sheet'),
  look:()=>part('set-look','sheet')+part('set-anim','sheet'),
  access:()=>part('set-role','sheet')+part('set-mobile','sheet')+part('set-sms','sheet'),
  backup:()=>part('set-plugs','sheet')+part('set-bak','sheet')+part('set-bakl','sheet'),
  system:()=>part('set-up','sheet')+part('set-borna','sheet')+part('set-link','sheet')+((!SET_PREFS.locks.dev||isManager())?part('set-dev'):'')
};

/* وضعیت محلی تنظیمات تکمیلی (ذخیره در store) */
const SET_PREFS={
  animSpeed: store.get('animSpeed','normal'),
  showTl: store.get('showTl',true),
  ledGlow: store.get('ledGlow','normal'),
  autoBackup: store.get('autoBackup',true),
  pin: store.get('managerPin','1234'),
  locks: store.get('pinLocks',{refund:true,cashClose:true,tariffs:true,dev:true}),
  sms: store.get('smsTemplates',{
    renew:'سلام {نام} عزیز، اعتبار اشتراک شما در {باشگاه} تا {انقضا} است. برای تمدید بدون وقفه در خدمتیم.',
    debt:'سلام {نام} عزیز، مانده شهریه شما در {باشگاه} مبلغ {بدهی} تومان می‌باشد. با سپاس.',
    retention:'سلام {نام} عزیز، دلتنگ حضور شما در {باشگاه} هستیم! این هفته منتظر شما در سالن هستیم.'
  }),
  disabledPlugins: store.get('plugins.disabled',[])
};

function applyTactilePrefs(){
  const r=document.documentElement;
  r.dataset.tl=SET_PREFS.showTl?'on':'off';
  r.dataset.speed=SET_PREFS.animSpeed||'normal';
  r.dataset.glow=SET_PREFS.ledGlow||'normal';
  const spMap={fast:'.28s',normal:'.46s',slow:'.72s'};
  const glMap={soft:'.45',normal:'1',high:'1.5'};
  r.style.setProperty('--door-speed',spMap[SET_PREFS.animSpeed]||'.46s');
  r.style.setProperty('--led-glow',glMap[SET_PREFS.ledGlow]||'1');
}
applyTactilePrefs();

function isManager(){
  if(window.ClubOS&&window.ClubOS.getRole)return window.ClubOS.getRole()==='manager';
  return store.get('role','manager')==='manager';
}
function ensureSetDefaults(s){
  if(s.maxFreezeDays==null)s.maxFreezeDays=15;
  if(s.minFreezeDays==null)s.minFreezeDays=3;
  if(s.defaultGraceDays==null)s.defaultGraceDays=1;
  return s;
}
const makeDraft=()=>({set:ensureSetDefaults(structuredClone(db.set)),tariffs:structuredClone(db.tariffs)});
const dirty=()=>!!ui.draft&&JSON.stringify(ui.draft)!==JSON.stringify(makeDraft());

PAGES.settings={t:'تنظیمات',
  init(){
    if(ui.sub==='update'||ui.sub==='link')ui.sub='system';
    if(!SET_VIEW[ui.sub])ui.sub='club';
    if(!dirty())ui.draft=makeDraft();
    ui.base=Core.base;
    if(!ui.pinEdit)ui.pinEdit={cur:'',next:'',check:''};
    if(!ui.smsEdit)ui.smsEdit=structuredClone(SET_PREFS.sms);
    if(!ui.mob)ui.mob={loaded:false,loading:false,err:'',net:null,tokens:[],label:'گوشی پذیرش',role:'staff',creating:false,issued:null,revoking:null};
    if(ui.sub==='access'&&!ui.mob.loaded&&!ui.mob.loading)mobLoad();
  },
  html:()=>`<div class="page"><header class="head"><h1>تنظیمات</h1></header><div class="set"><nav class="set-n" aria-label="بخش‌های تنظیمات">${SET_NAV.map(([k,t,i])=>`<a href="#/settings/${k}"${ui.sub===k?' aria-current="page"':''}>${ic(i)}<span>${t}</span></a>`).join('')}</nav><div class="stack">${SET_VIEW[ui.sub]()}</div></div></div>`};

/* ---------- ۱) باشگاه، قوانین فریز/مهلت و تعرفه‌ها ---------- */
PARTS['set-club']=()=>`<header><h2>مشخصات باشگاه</h2></header><div class="stack"><div class="g2">${inp('نام باشگاه','draft.set.club',{paint:'set-save'})}${inp('تعرفه بیمه یک‌ساله (تومان)','draft.set.insurance',{type:'money',paint:'set-save'})}${stepper('قفل خودکار کمد، ثانیه','draft.set.lockSec',1,60,'set-save','set-club set-save')}${stepper('هشدار کمد معوق، ساعت','draft.set.lateHours',1,24,'set-save','set-club set-save')}</div>
  ${sw('جمعه‌ها تعطیل است','draft.set.friClosed',{paint:'set-save',sub:'ستون جمعه در برنامه هفتگی بسته نشان داده می‌شود'})}
  <label class="fld"><span>یادداشت برنامه کاری</span><textarea class="inp" id="f-draft-set-note" data-bind="draft.set.note" data-paint="set-save">${esc(ui.draft.set.note)}</textarea></label></div>`;

PARTS['set-rules']=()=>`<header><h2>قوانین فریز (مرخصی) و مهلت اشتراک</h2><p>سقف روزهای مرخصی و مهلت پیش‌فرض در پرونده اعضا از این مقادیر خوانده می‌شود.</p></header>
  <div class="g3">${stepper('سقف فریز هر اشتراک (روز)','draft.set.maxFreezeDays',1,90,'set-save','set-rules set-save')}${stepper('حداقل مدت هر فریز (روز)','draft.set.minFreezeDays',1,30,'set-save','set-rules set-save')}${stepper('مهلت پیش‌فرض تمدید (روز)','draft.set.defaultGraceDays',1,14,'set-save','set-rules set-save')}</div>`;

PARTS['set-tar']=()=>{
  const c=(i,k,t,l)=>`<input class="inp ${t?'num':''}" id="f-draft-tariffs-${i}-${k}" aria-label="${l}" data-bind="draft.tariffs.${i}.${k}" data-type="${t}"${t==='int'?' data-min="1" data-max="400"':''}${t?' inputmode="numeric"':''} data-paint="set-save" autocomplete="off" value="${esc(FMT[t]?FMT[t](ui.draft.tariffs[i][k]):ui.draft.tariffs[i][k])}">`;
  return`<header><h2>تعرفه رشته‌ها</h2>${btn('افزودن رشته','tar-add',{i:'plus',k:'sm'})}<p>ثبت‌نام و تمدید مبلغ پایه را از همین جدول می‌خوانند.</p></header><div class="tars"><div class="tar tar-h"><span>رشته</span><span>جلسه</span><span>روز</span><span>مبلغ (تومان)</span><span></span></div>${ui.draft.tariffs.map((t,i)=>`<div class="tar">${c(i,'name','','نام رشته')}${c(i,'sessions','int','تعداد جلسات')}${c(i,'days','int','تعداد روز')}${c(i,'price','money','مبلغ')}${btn('','tar-del',{i:'trash',k:'quiet ico',d:{v:i},title:'حذف '+(t.name||'رشته'),off:ui.draft.tariffs.length<2})}</div>`).join('')}</div>`;
};
PARTS['set-save']=()=>{const d=dirty();return`<div class="row mid">${btn('ذخیره در دیتابیس','set-save',{k:'pri',i:'check',off:!d})}${d?btn('برگشت به قبل','set-reset',{k:'quiet'})+'<span class="mut">تغییرهای ذخیره‌نشده دارید.</span>':'<span class="mut">همه تغییرها ذخیره شده است.</span>'}</div>`};

/* ---------- ۲) پکیج‌ها و سانس‌های هفتگی (با ویرایش مستقیم) ---------- */
PARTS['set-pack']=()=>{
  const p=ui.pkg,sp_=[...new Set(db.tariffs.map(t=>t.sport||t.name))];
  return`<header><h2>پکیج‌های چندرشته‌ای</h2><p>هر پکیج در ثبت‌نام و تمدید کنار رشته‌ها دیده می‌شود.</p></header><div class="stack">${db.packages.length?`<div class="tw"><table class="tbl"><thead><tr><th scope="col">پکیج</th><th scope="col">رشته‌ها</th><th scope="col">سقف هفتگی</th><th scope="col">مبلغ</th><th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${db.packages.map(x=>`<tr><td><b>${esc(x.title)}</b></td><td>${x.parts.map(esc).join('، ')}</td><td>${fa(x.weekly)} جلسه</td><td>${num(x.price)}</td><td><div class="acts">${btn('','pkg-del',{i:'trash',k:'quiet ico sm',d:{id:x.id},title:'حذف پکیج '+x.title})}</div></td></tr>`).join('')}</tbody></table></div>`:'<p class="mut">هنوز پکیجی ندارید. با فرم زیر اولین پکیج را بسازید.</p>'}
  <h3>پکیج تازه</h3><div class="g3">${inp('عنوان','pkg.title',{ph:'مثلاً بوکس و یوگا',paint:'pkg-go'})}${inp('مبلغ (تومان)','pkg.price',{type:'money',ph:'۰',paint:'pkg-go'})}${stepper('سقف جلسات هفتگی','pkg.weekly',1,14,'pkg-go','set-pack')}</div>
  <div class="row mid"><span class="lbl">رشته‌ها</span>${sp_.map(t=>`<label class="row mid" style="gap:7px"><input type="checkbox" data-act="pkg-part" data-v="${esc(t)}"${p.parts.includes(t)?' checked':''}>${esc(t)}</label>`).join('')}</div>${part('pkg-go')}</div>`;
};
PARTS['pkg-go']=()=>{const p=ui.pkg,w=!p.title.trim()?'عنوان پکیج را بنویسید.':!p.price?'مبلغ پکیج را بنویسید.':p.parts.length<2?'دست‌کم دو رشته انتخاب کنید.':'';return`<div class="row mid">${btn('افزودن پکیج','pkg-add',{k:'pri',i:'plus',off:!!w})}<span class="mut">${w}</span></div>`};
const hm=s=>{const[a,b]=s.split(':');return +a+b/60};
PARTS['set-week']=()=>{
  const A=6,H=18,shut=i=>i===6&&db.set.friClosed;
  return`<header><h2>سانس‌های هفتگی سالن</h2><div class="row mid"><div class="key"><span><i style="background:var(--primary)"></i>آقایان</span><span><i style="background:var(--surface);box-shadow:inset 0 0 0 1.5px var(--primary)"></i>بانوان</span></div>${btn('افزودن سانس','slot-new',{i:'plus',k:'sm'})}</div></header>
  <p class="mut" style="margin-bottom:8px;font-size:12px">روی هر سانس کلیک کنید تا ساعت، روز یا عنوان آن را مستقیم ویرایش یا حذف کنید.</p>
  <div data-keep style="overflow-x:auto"><div class="week"><div class="week-h"><span></span>${SAT.map(d=>`<b>${d}</b>`).join('')}</div><div class="week-b"><div class="week-t">${[6,8,10,12,14,16,18,20,22].map(h=>`<span style="top:${(h-A)/H*100}%">${fa(h)}</span>`).join('')}</div>
  ${SAT.map((d,i)=>`<div class="week-d${shut(i)?' shut':''}">${shut(i)?'<em>تعطیل</em>':db.slots.filter(s=>s.day===i).map(s=>`<button type="button" class="slot ${s.g}" style="top:${(hm(s.start)-A)/H*100}%;height:calc(${(hm(s.end)-hm(s.start))/H*100}% - 2px)" data-act="slot-view" data-id="${s.id}" aria-label="${esc(s.title)}، ${d} ${fa(s.start)} تا ${fa(s.end)}، ${s.g==='m'?'آقایان':'بانوان'}"><b>${esc(s.title)}</b><span>${fa(s.start)} تا ${fa(s.end)}</span></button>`).join('')}</div>`).join('')}</div></div></div>`;
};
const TIMES=Array.from({length:36},(_,i)=>{const m=360+i*30,t=p2(Math.floor(m/60))+':'+p2(m%60);return[t,fa(t)]});
PARTS['slot-form']=()=>{
  const s=ui.slot,eid=s.editId||null;
  const w=!s.title.trim()?'عنوان سانس را بنویسید.':s.start>=s.end?'پایان باید بعد از شروع باشد.':db.slots.some(x=>x.id!==eid&&x.day===+s.day&&x.start<s.end&&s.start<x.end)?'با سانس دیگری در همین روز تداخل دارد.':'';
  return`<div class="stack">${inp('عنوان','slot.title',{ph:'مثلاً تی‌آرایکس',paint:'slot-form'})}<div class="g3">${sel('روز','slot.day',SAT.map((d,i)=>[i,d]),{paint:'slot-form'})}${sel('شروع','slot.start',TIMES,{paint:'slot-form'})}${sel('پایان','slot.end',TIMES,{paint:'slot-form'})}</div>${segs('slot.g',[['m','آقایان'],['f','بانوان']],'slot-form','سانس')}<div class="row mid">${btn(eid?'ذخیره تغییرات سانس':'افزودن سانس',eid?'slot-save-edit':'slot-add',{k:'pri',i:'check',off:!!w})}${eid?btn('حذف سانس','slot-del',{k:'bad',i:'trash',d:{id:eid}}):''}<span class="mut">${w}</span></div></div>`;
};

/* ---------- ۳) ظاهر و کمدها (۵ پالت سبک لمسی + انیمیشن، تایم‌لاین و LED) ---------- */
const TACTILE_SKINS=[
  ['orange','نارنجی صنعتی','#ea580c','#26292e'],
  ['titanium','آبی تیتانیوم','#2563eb','#1e293b'],
  ['olive','سبز ارتشی','#16a34a','#1f2a24'],
  ['amber','طلایی کربن','#d97706','#27241d'],
  ['crimson','قرمز مسابقه‌ای','#dc2626','#291f22']
];
PARTS['set-look']=()=>{
  const r=document.documentElement.dataset,curSkin=TACTILE_SKINS.some(x=>x[0]===r.skin)?r.skin:'orange';
  return`<header><h2>پالت رنگی سبک لمسی</h2><p>رنگ تاکید، کلیدها، نورپردازی نمودارها و حس سخت‌افزاری کل برنامه را هماهنگ عوض می‌کند.</p></header>
  <div class="stack" style="gap:18px">
    <div class="skins tac-skins">${TACTILE_SKINS.map(([k,t,ac,ch])=>`<button type="button" class="skin tac-skin" data-act="skin" data-v="${k}" aria-pressed="${curSkin===k}"><span style="background:linear-gradient(155deg,${ch} 56%,${ac} 56%)"><i style="background:${ac};box-shadow:0 0 8px ${ac}"></i></span>${t}</button>`).join('')}</div>
    <div class="row mid" style="gap:14px;flex-wrap:wrap"><span class="lbl">حالت نمایش</span>${segAct('mode-set',[['light','روشن'],['dark','تیره']],r.mode,'تم')}<span class="lbl">تراکم دیوار کمد</span>${segAct('density-set',[['std','استاندارد'],['dense','فشرده']],ui.wall.dense?'dense':'std','تراکم دیوار کمد')}</div>
    ${swAct('بوق تایید سخت‌افزاری','sound',prefs.sound,{sub:'ورود عضو، باز شدن قفل و لمس اثر انگشت'})}
  </div>`;
};

PARTS['set-anim']=()=>`<header><h2>انیمیشن، تایم‌لاین و نور LED کمدها</h2><p>تنظیمات بصری درِ کمدها، نوار مهلت قفل و شدت نور چراغ‌های وضعیت.</p></header>
  <div class="stack" style="gap:14px">
    ${swAct('نمایش تایم‌لاین گرافیکی مهلت باز بودن کمد','set-tl-toggle',SET_PREFS.showTl,{sub:'نوار نوری سبز ← نارنجی ← قرمز در لبه پایینی کمد هنگام باز شدن'})}
    <div class="row mid" style="gap:14px;flex-wrap:wrap">
      <span class="lbl">سرعت باز شدن درِ کمد</span>
      ${segAct('set-anim-speed',[['fast','سریع'],['normal','عادی'],['slow','نرم و آرام']],SET_PREFS.animSpeed,'سرعت انیمیشن')}
      <span class="lbl">شدت نور LEDها</span>
      ${segAct('set-led-glow',[['soft','ملایم'],['normal','عادی'],['high','پررنگ']],SET_PREFS.ledGlow,'شدت LED')}
    </div>
  </div>`;

/* ---------- ۴) سطح دسترسی شیفت (PIN مدیر) و قالب پیامک‌ها ---------- */
PARTS['set-role']=()=>{
  const mgr=isManager(),lk=SET_PREFS.locks;
  return`<header><h2>سطح دسترسی شیفت و رمز مدیر (PIN)</h2>${tag(mgr?'حالت مدیر (دسترسی کامل)':'حالت پذیرش (محدود)',mgr?'free':'vip')}</header>
  <div class="stack" style="gap:14px">
    <div class="row mid" style="gap:10px;flex-wrap:wrap">
      ${mgr?btn('تغییر به حالت پذیرش (قفل مدیر)','role-staff',{i:'lock',k:'quiet'}):btn('ورود به حالت مدیر (با رمز PIN)','role-mgr-dlg',{i:'unlock',k:'pri'})}
      ${mgr?btn('تغییر رمز مدیر (PIN)','pin-change-dlg',{i:'key',k:'quiet'}):''}
      <span class="mut" style="font-size:12px">رمز پیش‌فرض اولیه: <span class="code">1234</span></span>
    </div>
    <div class="g2" style="gap:8px">
      ${swAct('قفل استرداد اشتراک','pin-lock-refund',!!lk.refund,{sub:'نیاز به حالت مدیر برای استرداد'})}
      ${swAct('قفل بستن صندوق روز','pin-lock-cash',!!lk.cashClose,{sub:'جلوگیری از بستن تصادفی صندوق'})}
      ${swAct('قفل تغییر تعرفه و قوانین','pin-lock-tar',!!lk.tariffs,{sub:'ویرایش قیمت‌ها فقط توسط مدیر'})}
      ${swAct('مخفی‌سازی ابزارهای فنی (--mock)','pin-lock-dev',!!lk.dev,{sub:'فقط در حالت مدیر دیده می‌شود'})}
    </div>
  </div>`;
};

PARTS['set-sms']=()=>{
  const s=ui.smsEdit||SET_PREFS.sms;
  return`<header><h2>قالب پیامک‌های آماده</h2><p>متغیرهای قابل استفاده: <span class="code">{نام}</span> · <span class="code">{باشگاه}</span> · <span class="code">{انقضا}</span> · <span class="code">{بدهی}</span></p></header>
  <div class="stack" style="gap:12px">
    <label class="fld"><span>یادآوری تمدید اشتراک</span><textarea class="inp" rows="2" data-bind="smsEdit.renew">${esc(s.renew)}</textarea></label>
    <label class="fld"><span>یادآوری تسویه بدهی</span><textarea class="inp" rows="2" data-bind="smsEdit.debt">${esc(s.debt)}</textarea></label>
    <label class="fld"><span>پیامک رادار ریزش (بازگشت عضو)</span><textarea class="inp" rows="2" data-bind="smsEdit.retention">${esc(s.retention)}</textarea></label>
    <div class="row mid">${btn('ذخیره قالب پیامک‌ها','sms-save',{k:'pri',i:'check'})}${btn('بازگشت به متن پیش‌فرض','sms-reset',{k:'quiet'})}</div>
  </div>`;
};

/* ---------- ۴-ب) اتصال اپلیکیشن موبایل (QR آفلاین ISO-18004 + مدیریت توکن دستگاه‌ها) ---------- */
const _QR_SPEC=[
  null,
  [19,7,1,[]],
  [34,10,1,[6,18]],
  [55,15,1,[6,22]],
  [80,20,1,[6,26]],
  [108,26,1,[6,30]],
  [136,18,2,[6,34]],
  [156,20,2,[6,22,38]],
  [194,24,2,[6,24,42]],
  [232,30,2,[6,26,46]],
  [274,18,4,[6,28,50]],
  [324,20,4,[6,30,54]],
  [370,24,4,[6,32,58]]
];
const _GF_EXP=new Uint8Array(512),_GF_LOG=new Uint8Array(256);
(()=>{let x=1;for(let i=0;i<255;i++){_GF_EXP[i]=x;_GF_LOG[x]=i;x<<=1;if(x&256)x^=285}for(let i=255;i<512;i++)_GF_EXP[i]=_GF_EXP[i-255]})();
function _qrRs(data,ecLen){
  let g=[1];
  for(let i=0;i<ecLen;i++){
    const ng=new Array(g.length+1).fill(0),f=_GF_EXP[i];
    for(let j=0;j<g.length;j++){ng[j]^=g[j];ng[j+1]^=g[j]?_GF_EXP[_GF_LOG[g[j]]+_GF_LOG[f]]:0}
    g=ng;
  }
  const rem=new Uint8Array(ecLen);
  for(const b of data){
    const factor=b^rem[0];
    for(let i=0;i<ecLen-1;i++)rem[i]=rem[i+1];
    rem[ecLen-1]=0;
    if(factor)for(let i=0;i<ecLen;i++)rem[i]^=g[i+1]?_GF_EXP[_GF_LOG[g[i+1]]+_GF_LOG[factor]]:0;
  }
  return rem;
}
function qrSvg(text){
  const bytes=new TextEncoder().encode(String(text||''));
  let ver=0;
  for(let v=1;v<_QR_SPEC.length;v++){
    const cap=_QR_SPEC[v][0],hdr=v>=10?3:2;
    if(bytes.length+hdr<=cap){ver=v;break}
  }
  if(!ver)return'<div class="mob-qr-err">کد طولانی‌تر از ظرفیت QR است؛ از دکمه کپی کد استفاده کنید.</div>';
  const[totalData,ecPerBlk,numBlk,align]=_QR_SPEC[ver];
  const size=ver*4+17;
  const bits=[];
  const push=(val,len)=>{for(let i=len-1;i>=0;i--)bits.push((val>>>i)&1)};
  push(0b0100,4);push(bytes.length,ver>=10?16:8);
  for(const b of bytes)push(b,8);
  const capBits=totalData*8;
  for(let i=0;i<4&&bits.length<capBits;i++)bits.push(0);
  while(bits.length%8)bits.push(0);
  const cw=[];
  for(let i=0;i<bits.length;i+=8){let v=0;for(let j=0;j<8;j++)v=(v<<1)|bits[i+j];cw.push(v)}
  for(let pad=0;cw.length<totalData;pad++)cw.push(pad%2===0?0xec:0x11);
  const shortCnt=numBlk-(totalData%numBlk),shortLen=Math.floor(totalData/numBlk);
  const dBlks=[],eBlks=[];let off=0;
  for(let b=0;b<numBlk;b++){
    const len=shortLen+(b>=shortCnt?1:0),slice=cw.slice(off,off+len);off+=len;
    dBlks.push(slice);eBlks.push(_qrRs(slice,ecPerBlk));
  }
  const stream=[];
  for(let i=0;i<shortLen+1;i++)for(let b=0;b<numBlk;b++)if(i<dBlks[b].length)stream.push(dBlks[b][i]);
  for(let i=0;i<ecPerBlk;i++)for(let b=0;b<numBlk;b++)stream.push(eBlks[b][i]);
  const m=Array.from({length:size},()=>new Int8Array(size).fill(-1));
  const f=Array.from({length:size},()=>new Uint8Array(size));
  const setF=(r,c,v)=>{if(r>=0&&r<size&&c>=0&&c<size){m[r][c]=v?1:0;f[r][c]=1}};
  const finder=(r0,c0)=>{for(let dr=-1;dr<=7;dr++)for(let dc=-1;dc<=7;dc++){const r=r0+dr,c=c0+dc;if(r<0||r>=size||c<0||c>=size)continue;const d=Math.max(Math.abs(dr-3),Math.abs(dc-3));setF(r,c,d!==2&&d!==4)}};
  finder(0,0);finder(0,size-7);finder(size-7,0);
  for(let i=8;i<size-8;i++){setF(6,i,i%2===0);setF(i,6,i%2===0)}
  for(const ar of align)for(const ac of align){
    if((ar<9&&ac<9)||(ar<9&&ac>size-10)||(ar>size-10&&ac<9))continue;
    for(let dr=-2;dr<=2;dr++)for(let dc=-2;dc<=2;dc++)setF(ar+dr,ac+dc,Math.max(Math.abs(dr),Math.abs(dc))!==1);
  }
  for(let i=0;i<=8;i++){if(i!==6){setF(8,i,0);setF(i,8,0)}}
  for(let i=0;i<8;i++){setF(8,size-1-i,0);setF(size-1-i,8,0)}
  setF(size-8,8,1);
  if(ver>=7){
    let vBits=ver<<12,rem=vBits;
    for(let i=17;i>=12;i--)if((rem>>>i)&1)rem^=0x1f25<<(i-12);
    vBits|=rem;
    for(let i=0;i<18;i++){const bit=(vBits>>>i)&1,r=Math.floor(i/3),c=size-11+(i%3);setF(r,c,bit);setF(c,r,bit)}
  }
  let bi=0,up=true;
  for(let col=size-1;col>0;col-=2){
    if(col===6)col--;
    for(let step=0;step<size;step++){
      const r=up?size-1-step:step;
      for(let dc=0;dc<2;dc++){
        const c=col-dc;
        if(f[r][c])continue;
        const bit=bi<stream.length*8?(stream[bi>>>3]>>>(7-(bi&7)))&1:0;
        bi++;
        m[r][c]=bit^(((r+c)%2===0)?1:0);
      }
    }
    up=!up;
  }
  // Format info for ECC Level L (01) + Mask 0 (000) => 5-bit 01000 => 15-bit BCH XOR 0x5412 = 0x77c4
  const fmt=0x77c4;
  for(let i=0;i<=5;i++)m[8][i]=(fmt>>>(14-i))&1;
  m[8][7]=(fmt>>>8)&1;m[8][8]=(fmt>>>7)&1;m[7][8]=(fmt>>>6)&1;
  for(let i=0;i<=5;i++)m[i][8]=(fmt>>>i)&1;
  for(let i=0;i<8;i++)m[8][size-8+i]=(fmt>>>(7-i))&1;
  for(let i=0;i<7;i++)m[size-1-i][8]=(fmt>>>(14-i))&1;
  const q=4,vb=size+q*2;
  let d='';
  for(let r=0;r<size;r++)for(let c=0;c<size;c++)if(m[r][c]===1)d+=`M${c+q},${r+q}h1v1h-1z`;
  return`<svg class="mob-qr-svg" viewBox="0 0 ${vb} ${vb}" role="img" aria-label="کد QR اتصال موبایل" shape-rendering="crispEdges"><rect width="${vb}" height="${vb}" fill="#ffffff"/><path d="${d}" fill="#0f172a"/></svg>`;
}
function encodePairCode(obj){
  const bytes=new TextEncoder().encode(JSON.stringify(obj));
  let bin='';for(const b of bytes)bin+=String.fromCharCode(b);
  return'CLUBOS1:'+btoa(bin);
}
async function mobLoad(){
  const st=ui.mob||(ui.mob={loaded:false,loading:false,err:'',net:null,tokens:[],label:'گوشی پذیرش',role:'staff',creating:false,issued:null,revoking:null});
  st.loading=true;st.err='';paint('set-mobile');
  if(!Core.live){
    st.net={ok:true,port:43880,lanListening:false,lanIps:['192.168.1.100'],tailscaleIps:[],suggestedLanUrl:'http://192.168.1.100:43880',suggestedTailscaleUrl:'',mobilePreviewUrl:'http://192.168.1.100:43880/mobile/',activeSseSubscribers:0};
    st.tokens=[];st.loaded=true;st.loading=false;paint('set-mobile');return;
  }
  try{
    const[nr,tr]=await Promise.all([
      fetch(Core.base+'/api/mobile/admin/network-info',{cache:'no-store'}),
      fetch(Core.base+'/api/mobile/admin/tokens',{cache:'no-store'})
    ]);
    if(!nr.ok||!tr.ok)throw new Error('خطا در دریافت اطلاعات سرور موبایل ('+nr.status+'/'+tr.status+')');
    st.net=await nr.json();
    const tj=await tr.json();
    st.tokens=Array.isArray(tj.tokens)?tj.tokens:[];
    st.loaded=true;
  }catch(e){
    st.err=(e&&e.message)||'خطا در ارتباط با هسته موبایل';
  }finally{
    st.loading=false;paint('set-mobile');
  }
}
PARTS['set-mobile']=()=>{
  const st=ui.mob||(ui.mob={loaded:false,loading:false,err:'',net:null,tokens:[],label:'گوشی پذیرش',role:'staff',creating:false,issued:null,revoking:null});
  const mgr=isManager(),net=st.net||{};
  const lanOk=!!net.lanListening;
  const activeCount=(st.tokens||[]).filter(t=>!(t.isRevoked||t.revoked)).length;
  const statusTag=!Core.live?tag('پیش‌نمایش آفلاین','vip'):lanOk?tag('شبکه LAN آماده اتصال','free'):tag('فقط لوپ‌بک (نیاز به تنظیم فایروال)','busy');
  const pairPayload=st.issued?encodePairCode({l:net.suggestedLanUrl||Core.base,t:net.suggestedTailscaleUrl||'',k:st.issued.token,r:st.issued.role,n:st.issued.label}):'';
  return`<header><h2>اتصال اپلیکیشن موبایل (اندروید / وب)</h2><div class="row mid" style="gap:8px">${statusTag}${btn(st.loading?'در حال دریافت...':'بروزرسانی','mob-refresh',{i:'refresh',k:'sm quiet',off:st.loading})}</div><p>کد QR یا متن جفت‌سازی بسازید و گوشی مدیر یا پرسنل را به هسته ClubOS روی Wi-Fi باشگاه یا Tailscale وصل کنید.</p></header>
  <div class="stack" style="gap:14px">
    <div class="mob-net">
      <div class="mob-net-row">
        <div><small>نشانی Wi-Fi باشگاه (LAN)</small><code class="ltr">${esc(net.suggestedLanUrl||'—')}</code></div>
        ${net.suggestedLanUrl?btn('کپی','mob-copy-val',{i:'copy',k:'sm quiet',d:{v:net.suggestedLanUrl}}):''}
      </div>
      <div class="mob-net-row">
        <div><small>نشانی Tailscale (از راه دور)</small><code class="ltr">${esc(net.suggestedTailscaleUrl||'نصب یا فعال نشده')}</code></div>
        ${net.suggestedTailscaleUrl?btn('کپی','mob-copy-val',{i:'copy',k:'sm quiet',d:{v:net.suggestedTailscaleUrl}}):''}
      </div>
      <div class="mob-net-row">
        <div><small>نسخه وب موبایل (تست در مرورگر گوشی)</small><code class="ltr">${esc(net.mobilePreviewUrl||'—')}</code></div>
        ${net.mobilePreviewUrl?btn('کپی','mob-copy-val',{i:'copy',k:'sm quiet',d:{v:net.mobilePreviewUrl}}):''}
      </div>
      <div class="mob-net-foot">
        <span><i class="hw-led ${lanOk?'on':'off'}"></i> دستگاه‌های فعال: <b>${fa(activeCount)}</b> · اتصال زنده SSE: <b>${fa(net.activeSseSubscribers||0)}</b></span>
        ${!lanOk&&Core.live?'<span class="mob-net-warn">برای باز شدن دسترسی از Wi-Fi/Tailscale، فایل <code class="ltr">scripts\\Setup-MobileNetwork.ps1</code> را یک‌بار با دسترسی Administrator اجرا کنید.</span>':''}
      </div>
    </div>
    ${st.err?`<p class="note c-late">${esc(st.err)}</p>`:''}
    ${mgr?`<div class="mob-form">
      <div class="g2" style="gap:10px;align-items:end">
        ${inp('نام دستگاه (مثلاً گوشی مدیر)','mob.label',{ph:'گوشی پذیرش',paint:'set-mobile'})}
        <div class="fld"><span>سطح دسترسی گوشی</span>${segs('mob.role',[['staff','پرسنل پذیرش (کمد و تردد)'],['manager','مدیر باشگاه (کامل)']],'set-mobile','نقش موبایل')}</div>
      </div>
      <div class="row mid" style="gap:10px">
        ${btn(st.creating?'در حال ساخت توکن...':'ساخت کد جفت‌سازی و QR','mob-create',{k:'pri',i:'scan',off:st.creating||!Core.live})}
        ${!Core.live?'<span class="mut">برای صدور توکن واقعی باید به هسته محلی متصل باشید.</span>':''}
      </div>
    </div>`:`<p class="mut">صدور یا لغو دسترسی گوشی‌های جدید فقط در <b>حالت مدیر</b> مجاز است.</p>`}
    ${st.issued?`<div class="mob-pair">
      <div class="mob-qr-box">${qrSvg(pairPayload)}</div>
      <div class="mob-pair-info">
        <div class="row mid" style="justify-content:space-between">
          <b>کد جفت‌سازی آماده است — ${esc(st.issued.label)}</b>
          ${tag(st.issued.role==='manager'?'مدیر':'پذیرش',st.issued.role==='manager'?'vip':'free')}
        </div>
        <p class="mut" style="font-size:12.5px">این توکن فقط همین یک‌بار نمایش داده می‌شود. در اپلیکیشن موبایل QR را اسکن کنید یا کد جفت‌سازی زیر را جای‌گذاری (Paste) کنید.</p>
        <div class="mob-code-box ltr">${esc(pairPayload)}</div>
        <div class="row mid" style="gap:8px;flex-wrap:wrap">
          ${btn('کپی کد جفت‌سازی (CLUBOS1)','mob-copy-val',{k:'pri sm',i:'copy',d:{v:pairPayload}})}
          ${btn('کپی توکن خام','mob-copy-val',{k:'sm',i:'key',d:{v:st.issued.token}})}
          ${btn('بستن کارت QR','mob-clear-issued',{k:'sm quiet',i:'x'})}
        </div>
      </div>
    </div>`:''}
    ${(st.tokens&&st.tokens.length)?`<div class="tw"><table class="tbl"><thead><tr><th scope="col">دستگاه</th><th scope="col">نقش</th><th scope="col">شناسه</th><th scope="col">آخرین اتصال</th><th scope="col">وضعیت</th><th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${st.tokens.map(t=>{
      const tid=t.tokenId||t.id||'';
      const isMgr=t.role===1||String(t.role||'').toLowerCase()==='manager';
      const rev=!!(t.isRevoked||t.revoked);
      const seen=t.lastSeenAtUtc||t.lastUsedAtUtc;
      const lu=seen?dShort(Date.parse(seen))+' '+tm(Date.parse(seen)):'هنوز متصل نشده';
      return`<tr><td><b>${esc(t.deviceLabel||'گوشی')}</b></td><td>${tag(isMgr?'مدیر':'پذیرش',isMgr?'vip':'free')}</td><td><span class="code ltr">${esc(tid.slice(0,10)||'—')}</span></td><td>${lu}</td><td>${rev?tag('باطل‌شده','off'):tag('فعال','free')}</td><td><div class="acts">${!rev&&mgr?btn('لغو دسترسی','mob-revoke',{k:'sm bad',i:'ban',d:{id:tid},off:st.revoking===tid}):''}</div></td></tr>`;
    }).join('')}</tbody></table></div>`:'<p class="mut">هنوز هیچ دستگاه موبایلی ثبت نشده است.</p>'}
  </div>`;
};

/* ---------- ۵) مدیریت افزونه‌ها و پشتیبان‌گیری (همراه با بکاپ خودکار پس از هر تغییر) ---------- */
const KNOWN_PLUGINS=[
  {id:'retention-radar',title:'رادار ریزش اعضا',desc:'شناسایی اعضای در معرض ریزش و پیگیری پیامکی در صفحه مالی'},
  {id:'freeze-membership',title:'فریز / مرخصی اشتراک',desc:'توقف موقت اشتراک با تمدید خودکار تاریخ انقضا و مسدودسازی ورود'},
  {id:'esp-watchdog',title:'دیده‌بان برد ESP8266',desc:'پایش سلامت ۶ برد کمد با نمودار پینگ و هشدار قطع ارتباط'},
  {id:'export-reports',title:'گزارش‌های مدیریتی و خروجی‌ها',desc:'خروجی یک‌کلیکی ۶ گزارش به فرمت Excel، CSV و چاپ PDF'},
  {id:'assistant-actions',title:'دستیار عملیاتی هوشمند',desc:'اجرای فرمان‌های فارسی مستقیم روی داده‌ها با تایید قبل از اجرا'}
];
PARTS['set-plugs']=()=>{
  const off=new Set(SET_PREFS.disabledPlugins||[]);
  return`<header><h2>مدیریت افزونه‌ها (پلاگین‌ها)</h2><span class="mut">${fa(KNOWN_PLUGINS.length-off.size)} از ${fa(KNOWN_PLUGINS.length)} فعال</span></header>
  <div class="plug-list">${KNOWN_PLUGINS.map(p=>{
    const on=!off.has(p.id);
    return`<div class="plug-row">
      <i class="ring c-${on?'free':'off'}"></i>
      <div><b>${esc(p.title)}</b><small>${esc(p.desc)}</small></div>
      <label class="sw"><input type="checkbox" role="switch" data-act="plug-toggle" data-id="${p.id}"${on?' checked':''} aria-label="${esc(p.title)}"></label>
    </div>`;
  }).join('')}</div>`;
};

const bakName=b=>{const[y,m,d]=J(b.ts),t=new Date(b.ts);return`clubos_${y}${p2(m)}${p2(d)}_${p2(t.getHours())}${p2(t.getMinutes())}.db`};
async function makeBackup(silent=false){
  if(ui.bakBusy)return;ui.bakBusy=true;if(!silent)paint('set-bak');
  try{
    if(Core.live){await run('backup.make',{path:ui.backup2.trim()},{quiet:silent});return}
    const data=new TextEncoder().encode(JSON.stringify(db));let s;
    try{s=[...new Uint8Array(await crypto.subtle.digest('SHA-256',data))].map(b=>b.toString(16).padStart(2,'0')).join('')}catch{s='crc32-'+crc32(data).toString(16)}
    if(!silent)await wait(500);
    await run('backup.make',{sum:s,mb:+(((db.backups[0]&&db.backups[0].mb)||0)+.1).toFixed(1),path:ui.backup2.trim()},{quiet:silent});
    ui.lastAutoBak=Date.now();
  }finally{ui.bakBusy=false;paint('set-bak','set-bakl')}
}

/* بکاپ خودکار بعد از تغییرات مالی/اشتراکی مهم (ضد تکرار و بدون فشار به SQL هنگام ترددها) */
const AUTO_BAK_OPS=new Set(['member.add','member.renew','member.settle','member.freeze','member.unfreeze','pay.mix','pay.refund','cash.close','set.save']);
let autoBakTimer=null;
on('op:after',ev=>{
  if(!SET_PREFS.autoBackup||!ev||!ev.result||!AUTO_BAK_OPS.has(ev.name))return;
  clearTimeout(autoBakTimer);
  autoBakTimer=setTimeout(()=>makeBackup(true),ev.live?15000:1800);
});

PARTS['set-bak']=()=>{
  const b=db.backups[0]||{ts:now(),mb:0,sum:'—',ok:false,copy:false};
  return`<header><h2>پشتیبان دیتابیس</h2>${tag(SET_PREFS.autoBackup?'بکاپ خودکار پس از هر تغییر: فعال':'دستی',SET_PREFS.autoBackup?'free':'off')}</header>
  <div class="stack">
    ${swAct('بکاپ خودکار بعد از ثبت هر تغییر','set-autobak',SET_PREFS.autoBackup,{sub:'پس از هر ثبت‌نام، تمدید، پرداخت، فریز یا تغییر تنظیمات به‌صورت خودکار بکاپ گرفته می‌شود'})}
    <p>آخرین بکاپ: <b>${agoD(b.ts)} ساعت ${tm(b.ts)}</b>، ${dec(b.mb)} مگابایت، ${b.ok?'امضا تایید شده':'امضا بررسی نشده'}.</p>
    <div class="row"><div style="flex:0 1 380px;min-width:220px">${inp('مسیر دوم','backup2',{type:'ltr',ph:'D:\\ClubOS-Backup'})}</div>${btn(ui.bakBusy?'در حال تهیه بکاپ':'تهیه بکاپ فوری','backup-now',{k:'pri',i:'db',off:ui.bakBusy})}</div>
  </div>`;
};
PARTS['set-bakl']=()=>`<header><h2>تاریخچه بکاپ‌ها</h2></header><div class="tw"><table class="tbl"><thead><tr><th scope="col">فایل</th><th scope="col">تاریخ و ساعت</th><th scope="col">حجم</th><th scope="col">مسیر دوم</th><th scope="col">امضا</th><th scope="col">سلامت</th><th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${db.backups.slice(0,14).map(b=>{const s=String(b.sum||'');return`<tr><td><span class="code">${esc(bakName(b))}</span></td><td>${dLong(b.ts)}، ${tm(b.ts)}</td><td>${dec(b.mb)} مگابایت</td><td>${b.copy?'کپی شد':'<span class="neg">کپی نشد</span>'}</td><td><span class="code" title="${esc(s)}">${esc(s.slice(0,10)||'—')}</span></td><td>${ui.testing===b.id?tag('در حال آزمون','busy'):b.ok?tag('سالم','free'):tag('آزمون نشده','vip')}</td><td><div class="acts">${btn('تست سلامت','backup-test',{k:'sm',d:{id:b.id},off:!!ui.testing})}</div></td></tr>`}).join('')}</tbody></table></div>`;

/* ---------- ۶) سیستم و اتصال (ادغام بروزرسانی + برنا + هسته محلی + ابزار فنی مدیر) ---------- */
PARTS['set-up']=()=>{
  const a=db.app,p=ui.up.p;
  return`<header><h2>بروزرسانی از گیت‌هاب</h2>${a.behind?tag(`${fa(a.behind)} تغییر جدید`,'vip'):tag('آخرین نسخه نصب است','free')}</header><div class="stack"><div class="row mid"><span class="huge" style="font-size:40px">${esc(fa(a.ver).replace(/\./g,'٫'))}</span><span>نسخه نصب‌شده<br><span class="code">${esc(a.commit)}</span></span></div>
  ${p>=0?`<div class="prog" role="progressbar" aria-valuenow="${p}" aria-valuemin="0" aria-valuemax="100"><i style="--p:${p}%"></i></div><p class="mut">${p<45?'دریافت فایل‌ها':p<80?'جایگزینی فایل‌ها':'راه‌اندازی دوباره سرویس'}، ${pct(p)}</p>`:`<div class="row mid">${a.behind?btn('بروزرسانی با یک کلیک','up-go',{k:'pri',i:'down'}):''}${btn('بررسی نسخه تازه','up-check',{i:'refresh'})}</div>`}
  ${a.news.length?`<ul class="commit">${a.news.map(([h,t],i)=>`<li><code>${esc(h)}</code><span>${esc(t)}</span><small>${i<3?'دیروز':fa(i)+' روز پیش'}</small></li>`).join('')}</ul>`:''}${Core.live?'':'<small>در پیش‌نمایش، بروزرسانی فقط شبیه‌سازی می‌شود.</small>'}</div>`;
};

PARTS['set-borna']=()=>{
  const bs=db.bornaSync||{enabled:true,running:false,dir:'D:\\BackUp',intervalSec:30,lastFile:'',lastSyncTs:null,lastSummary:'',lastError:''};
  const running=Boolean(bs.running||ui.bornaBusy);
  const st=running?tag('در حال همگام‌سازی','busy'):bs.enabled?tag('خودکار فعال','free'):tag('متوقف','off');
  return`<header><h2>همگام‌سازی خودکار با برنا</h2>${st}<p>هر فایل بکاپ جدید در <span class="code">${esc(bs.dir||'D:\\BackUp')}</span> به‌صورت خودکار شناسایی و همگام می‌شود.</p></header>
  <div class="stack">${swAct('همگام‌سازی خودکار بکاپ‌های برنا','borna-toggle',!!bs.enabled,{sub:`پایش زنده پوشه و بررسی دوره‌ای هر ${fa(bs.intervalSec||30)} ثانیه`})}
  ${bs.lastFile?`<p class="mut">آخرین فایل: <span class="code">${esc(bs.lastFile)}</span>${bs.lastSyncTs?` · ${agoD(bs.lastSyncTs)} ساعت ${tm(bs.lastSyncTs)}`:''}${bs.lastSummary?` · ${esc(bs.lastSummary)}`:''}${bs.totalFingerprints!=null?` · <b>${fa(bs.totalFingerprints)}</b> اثر انگشت منتقل‌شده`:''}</p>`:`<p class="mut">هنوز فایلی در این اجرا همگام نشده است.${bs.totalFingerprints!=null?` (<b>${fa(bs.totalFingerprints)}</b> اثر انگشت ثبت‌شده)`:''}</p>`}
  ${bs.lastError?`<p class="note c-late">${esc(bs.lastError)}</p>`:''}
  <div class="row mid">${btn(running?'در حال سینک...':'همگام‌سازی فوری با برنا','borna-now',{k:'pri',i:'refresh',off:running})}</div></div>`;
};
PARTS['set-link']=()=>`<header><h2>هسته محلی</h2>${tag(Core.live?'وصل':'پیش‌نمایش',Core.live?'free':'vip')}</header><div class="row"><div style="flex:0 1 340px;min-width:220px">${inp('نشانی هسته','base',{type:'ltr',ph:'http://127.0.0.1:43880'})}</div>${btn(Core.busy?'در حال اتصال':'ذخیره و اتصال','link-save',{k:'pri',i:'refresh',off:Core.busy})}</div>`;
PARTS['set-dev']=()=>`<details class="fold"><summary>ابزارهای فنی و آزمایشی (فقط مدیر)</summary><div class="stack">
  <div class="row mid"><span>آزمایش پنجره ورود:</span>${btn('مجاز','sim',{k:'sm',d:{v:'ok'}})}${btn('منقضی','sim',{k:'sm',d:{v:'no'}})}</div>
  ${swAct('حالت شبیه‌ساز','mock',db.mock,{sub:'<span class="ltr">--mock</span>'})}
  <p class="mut" style="font-size:12.5px">محافظت در برابر هنگ: <span class="ltr">1500ms · 60ms · Loopback Guard</span> (${db.mock?'روشن':'خاموش'})</p>
  <div>${btn('آزمایش خطای ایزوله','crash',{k:'quiet sm',i:'alert',title:'دیوار کمد عمداً خطا می‌دهد تا ببینید بقیه برنامه کار می‌کند'})}</div>
</div></details>`;

ACTS['borna-toggle']=(d,t)=>run('borna.cfg',{enabled:t.checked});
ACTS['borna-now']=async()=>{if(ui.bornaBusy)return;ui.bornaBusy=true;paint('set-borna');try{await run('borna.sync',{})}finally{ui.bornaBusy=false;paint('set-borna')}};

Object.assign(ACTS,{
  'tar-add':()=>{ui.draft.tariffs.push({id:'t'+Date.now().toString(36),name:'',sport:'',sessions:12,days:30,price:null});paint('set-tar','set-save');const e=$(`#f-draft-tariffs-${ui.draft.tariffs.length-1}-name`);if(e)e.focus()},
  'tar-del':d=>{ui.draft.tariffs.splice(+d.v,1);paint('set-tar','set-save')},
  'set-save':()=>{
    if(!isManager()&&SET_PREFS.locks.tariffs)return toast('تغییر تعرفه و تنظیمات فقط در حالت مدیر مجاز است','err');
    const x=ui.draft;if(!x.set.club.trim())return toast('نام باشگاه خالی است','err');
    if(x.tariffs.some(t=>!t.name.trim()||!t.price))return toast('نام و مبلغ همه رشته‌ها را بنویسید','err');
    x.tariffs.forEach(t=>{if(!t.sport)t.sport=t.name});x.set.insurance=x.set.insurance||0;
    run('set.save',{set:structuredClone(x.set),tariffs:structuredClone(x.tariffs)}).then(r=>{if(r){ui.draft=makeDraft();refresh()}});
  },
  'set-reset':()=>{ui.draft=makeDraft();paint('set-club','set-rules','set-tar','set-save')},
  'pkg-part':(d,t)=>{const a=ui.pkg.parts,i=a.indexOf(d.v);if(t.checked&&i<0)a.push(d.v);else if(!t.checked&&i>=0)a.splice(i,1);paint('pkg-go')},
  'pkg-add':()=>{const p=ui.pkg;run('pkg.add',{title:p.title.trim(),price:p.price,weekly:p.weekly,parts:p.parts}).then(r=>{if(r){ui.pkg={title:'',price:null,weekly:3,parts:[]};paint('set-pack')}})},
  'pkg-del':d=>run('pkg.del',{id:d.id}),
  'slot-new':()=>{ui.slot={day:0,start:'08:00',end:'10:00',title:'',g:'m',editId:null};dlg('افزودن سانس',part('slot-form'))},
  'slot-add':()=>{const s=ui.slot;closeDlg();run('slot.add',{day:+s.day,start:s.start,end:s.end,title:s.title.trim(),g:s.g}).then(r=>{if(r)ui.slot.title=''})},
  'slot-view':d=>{
    const s=db.slots.find(x=>x.id===+d.id);if(!s)return;
    ui.slot={day:s.day,start:s.start,end:s.end,title:s.title,g:s.g,editId:s.id};
    dlg('ویرایش سانس',part('slot-form'));
  },
  'slot-save-edit':async()=>{
    const s=ui.slot,eid=s.editId;closeDlg();
    if(eid)await run('slot.del',{id:eid});
    await run('slot.add',{day:+s.day,start:s.start,end:s.end,title:s.title.trim(),g:s.g});
    ui.slot.editId=null;paint('set-week');toast('سانس با موفقیت ویرایش شد');
  },
  'slot-del':d=>{closeDlg();run('slot.del',{id:+d.id})},
  skin:d=>setSkin(d.v),'mode-set':d=>setMode(d.v),
  'density-set':d=>{ui.wall.dense=d.v==='dense';store.set('dense',ui.wall.dense);paint('set-look')},
  sound:(d,t)=>{prefs.sound=t.checked;store.set('sound',prefs.sound);beep(880,.1)},
  'set-tl-toggle':(d,t)=>{SET_PREFS.showTl=t.checked;store.set('showTl',SET_PREFS.showTl);applyTactilePrefs();paint('set-anim')},
  'set-anim-speed':d=>{SET_PREFS.animSpeed=d.v;store.set('animSpeed',d.v);applyTactilePrefs();paint('set-anim')},
  'set-led-glow':d=>{SET_PREFS.ledGlow=d.v;store.set('ledGlow',d.v);applyTactilePrefs();paint('set-anim')},
  'role-staff':()=>{if(window.ClubOS&&ClubOS.setRole)ClubOS.setRole('staff');else store.set('role','staff');toast('حالت پذیرش فعال شد');mount('settings/'+ui.sub)},
  'role-mgr-dlg':()=>{ui.pinEdit.check='';dlg('ورود به حالت مدیر',`<div class="stack">${inp('رمز ۴ رقمی مدیر (PIN)','pinEdit.check',{type:'ltr',pass:true,ph:'••••'})}</div>`,btn('تایید و ورود','role-mgr-go',{k:'pri',i:'unlock'})+btn('انصراف','dlg-x',{k:'quiet'}))},
  'role-mgr-go':()=>{
    if(en(ui.pinEdit.check||'').trim()!==String(SET_PREFS.pin))return toast('رمز مدیر اشتباه است','err');
    closeDlg();if(window.ClubOS&&ClubOS.setRole)ClubOS.setRole('manager');else store.set('role','manager');
    toast('حالت مدیر فعال شد');mount('settings/'+ui.sub);
  },
  'pin-change-dlg':()=>{ui.pinEdit.cur='';ui.pinEdit.next='';dlg('تغییر رمز مدیر (PIN)',`<div class="stack">${inp('رمز فعلی','pinEdit.cur',{type:'ltr',pass:true,ph:'••••'})}${inp('رمز جدید (۴ تا ۶ رقم)','pinEdit.next',{type:'ltr',pass:true,ph:'••••'})}</div>`,btn('ذخیره رمز جدید','pin-change-go',{k:'pri',i:'check'})+btn('انصراف','dlg-x',{k:'quiet'}))},
  'pin-change-go':()=>{
    if(!isManager())return toast('تغییر رمز فقط در حالت مدیر مجاز است','err');
    const cur=en(ui.pinEdit.cur||'').trim(),nxt=en(ui.pinEdit.next||'').trim();
    if(cur!==String(SET_PREFS.pin))return toast('رمز فعلی اشتباه است','err');
    if(!/^\d{4,6}$/.test(nxt))return toast('رمز جدید باید ۴ تا ۶ رقم عددی باشد','err');
    SET_PREFS.pin=nxt;store.set('managerPin',nxt);closeDlg();toast('رمز مدیر با موفقیت تغییر کرد');
  },
  'pin-lock-refund':(d,t)=>{if(!isManager()){paint('set-role');return toast('تغییر قفل‌های امنیتی فقط در حالت مدیر مجاز است','err')}SET_PREFS.locks.refund=t.checked;store.set('pinLocks',SET_PREFS.locks)},
  'pin-lock-cash':(d,t)=>{if(!isManager()){paint('set-role');return toast('تغییر قفل‌های امنیتی فقط در حالت مدیر مجاز است','err')}SET_PREFS.locks.cashClose=t.checked;store.set('pinLocks',SET_PREFS.locks)},
  'pin-lock-tar':(d,t)=>{if(!isManager()){paint('set-role');return toast('تغییر قفل‌های امنیتی فقط در حالت مدیر مجاز است','err')}SET_PREFS.locks.tariffs=t.checked;store.set('pinLocks',SET_PREFS.locks)},
  'pin-lock-dev':(d,t)=>{if(!isManager()){paint('set-role');return toast('تغییر قفل‌های امنیتی فقط در حالت مدیر مجاز است','err')}SET_PREFS.locks.dev=t.checked;store.set('pinLocks',SET_PREFS.locks)},
  'sms-save':()=>{SET_PREFS.sms=structuredClone(ui.smsEdit);store.set('smsTemplates',SET_PREFS.sms);toast('قالب پیامک‌ها ذخیره شد')},
  'mob-refresh':()=>mobLoad(),
  'mob-copy-val':async d=>{try{await navigator.clipboard.writeText(d.v||'');toast('در کلیپ‌بورد کپی شد')}catch{toast('کپی ناموفق بود','err')}},
  'mob-clear-issued':()=>{if(ui.mob){ui.mob.issued=null;paint('set-mobile')}},
  'mob-create':async()=>{
    if(!isManager())return toast('صدور توکن فقط در حالت مدیر مجاز است','err');
    if(!Core.live)return toast('ابتدا به هسته محلی متصل شوید','err');
    const st=ui.mob;if(!st||st.creating)return;
    const label=(st.label||'').trim()||(st.role==='manager'?'گوشی مدیر':'گوشی پذیرش');
    st.creating=true;paint('set-mobile');
    try{
      const r=await fetch(Core.base+'/api/mobile/admin/tokens',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({deviceLabel:label,role:st.role||'staff'})});
      const j=await r.json();
      if(!r.ok||!j.ok)throw new Error(j.message||'خطا در ساخت توکن موبایل');
      st.issued={token:j.token,label,role:st.role||'staff',id:j.summary&&(j.summary.tokenId||j.summary.id)};
      toast('کد جفت‌سازی و QR ساخته شد');
      await mobLoad();
    }catch(e){toast((e&&e.message)||'خطا در صدور توکن','err')}
    finally{st.creating=false;paint('set-mobile')}
  },
  'mob-revoke':async d=>{
    if(!isManager())return toast('لغو دسترسی فقط در حالت مدیر مجاز است','err');
    const st=ui.mob;if(!st||!d.id)return;
    st.revoking=d.id;paint('set-mobile');
    try{
      const r=await fetch(Core.base+'/api/mobile/admin/tokens/'+encodeURIComponent(d.id)+'/revoke',{method:'POST'});
      const j=await r.json();
      if(!r.ok||!j.ok)throw new Error(j.message||'خطا در لغو دسترسی');
      if(st.issued&&st.issued.id===d.id)st.issued=null;
      toast('دسترسی دستگاه باطل شد');
      await mobLoad();
    }catch(e){toast((e&&e.message)||'خطا در لغو توکن','err')}
    finally{st.revoking=null;paint('set-mobile')}
  },
  'sms-reset':()=>{
    SET_PREFS.sms={renew:'سلام {نام} عزیز، اعتبار اشتراک شما در {باشگاه} تا {انقضا} است. برای تمدید بدون وقفه در خدمتیم.',debt:'سلام {نام} عزیز، مانده شهریه شما در {باشگاه} مبلغ {بدهی} تومان می‌باشد. با سپاس.',retention:'سلام {نام} عزیز، دلتنگ حضور شما در {باشگاه} هستیم! این هفته منتظر شما در سالن هستیم.'};
    ui.smsEdit=structuredClone(SET_PREFS.sms);store.set('smsTemplates',SET_PREFS.sms);paint('set-sms');toast('قالب‌ها به پیش‌فرض برگشت');
  },
  'plug-toggle':(d,t)=>{
    const off=new Set(SET_PREFS.disabledPlugins||[]);
    if(t.checked)off.delete(d.id);else off.add(d.id);
    SET_PREFS.disabledPlugins=[...off];store.set('plugins.disabled',SET_PREFS.disabledPlugins);
    paint('set-plugs');toast(t.checked?'افزونه فعال شد (در بارگذاری بعدی اعمال می‌شود)':'افزونه غیرفعال شد (در بارگذاری بعدی اعمال می‌شود)');
  },
  'set-autobak':(d,t)=>{SET_PREFS.autoBackup=t.checked;store.set('autoBackup',t.checked);paint('set-bak');toast(t.checked?'بکاپ خودکار پس از هر تغییر فعال شد':'بکاپ خودکار متوقف شد')},
  'backup-now':()=>{store.set('backup2',ui.backup2);makeBackup(false)},
  'backup-test':async d=>{if(ui.testing)return;ui.testing=+d.id;paint('set-bakl');try{if(!Core.live)await wait(800);await run('backup.verify',{id:+d.id})}finally{ui.testing=null;paint('set-bakl')}},
  'up-check':()=>toast(db.app.behind?`${fa(db.app.behind)} تغییر جدید آماده نصب است`:'آخرین نسخه نصب است'),
  'up-go':async()=>{if(ui.up.p>=0)return;try{if(Core.live){ui.up.p=35;paint('set-up');await run('app.update',{});return}for(let p=0;p<=100;p+=5){ui.up.p=p;paint('set-up');await wait(90)}await run('app.update',{})}finally{ui.up.p=-1;paint('set-up')}},
  'link-save':()=>{const b=safeLocalBase(ui.base);if(!b)return toast('نشانی باید محلی Loopback باشد، مثل http://127.0.0.1:43880','err');Core.base=b;ui.base=b;store.set('base',b);if(Core.live)Core.drop('اتصال قبلی بسته شد',true);Core.connect()},
  crash:()=>{ui.crash='wall';go('desk')}
});
