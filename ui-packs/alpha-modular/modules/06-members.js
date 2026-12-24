'use strict';
/* ==========================================================================
   members: فهرست اعضا و پرونده کشویی (وضعیت، شهریه، کمد و اثر انگشت، رفتار)
   ========================================================================== */
const mInit=m=>{const f=(m&&m.first||'').trim(),l=(m&&m.last||'').trim();return esc((f?f[0]:'')+(l?' '+l[0]:'')||'؟')};
const mView=()=>store.get('membersView','cards');
PAGES.members={t:'اعضا',html:()=>`<div class="page"><header class="head"><div><h1>اعضا</h1>${part('members-sum')}</div><div class="row mid">${part('members-vsw')}${btn('خروجی اکسل','members-xls',{i:'down'})}</div></header>
  <div class="tools">${search('members.q','شماره عضویت، نام، کد ملی یا موبایل','members-table')}${part('members-seg')}</div>${part('members-table')}</div>`};
PARTS['members-vsw']=()=>{const v=mView();return`<div class="seg" role="group" aria-label="نحوه نمایش اعضا"><button type="button" data-act="members-view" data-v="cards" aria-pressed="${v==='cards'}">${ic('wall')}<span>کارتی</span></button><button type="button" data-act="members-view" data-v="table" aria-pressed="${v==='table'}">${ic('users')}<span>جدول</span></button></div>`};
const alive=m=>{const s=mst(m);return s==='active'||s==='near'};
const MFIL={all:()=>true,active:alive,near:m=>mst(m)==='near',expired:m=>mst(m)==='expired',debt:m=>m.debt>0,noins:m=>alive(m)&&!insOk(m)};
PARTS['members-sum']=()=>{const d=db.members.filter(m=>m.debt);return d.length?`<p>بدهی باز: <b>${toman(sum(d,m=>m.debt))}</b> (${fa(d.length)} نفر)</p>`:''};
PARTS['members-seg']=()=>{const n=k=>db.members.filter(MFIL[k]).length;return segs('members.f',[['all','همه','',n('all')],['active','فعال','free',n('active')],['near','نزدیک انقضا','vip',n('near')],['expired','منقضی','late',n('expired')],['debt','بدهکار','',n('debt')],['noins','بدون بیمه','',n('noins')]],'members-seg members-table','وضعیت اعضا')};
function memberRows(){
  const{q,f,sort}=ui.members,n=norm(q);let r=db.members.filter(MFIL[f]||MFIL.all);
  if(n)r=r.filter(m=>matchMember(m,n,true));
  const k={id:m=>m.id,name:full,plan:m=>plan(m.tariff).name,left,end:m=>m.end,debt:m=>m.debt,ins:m=>insOk(m)?m.ins:0,st:m=>['active','near','expired','cancelled'].indexOf(mst(m))}[sort.k];
  return sorted(r,k,sort.d);
}
PARTS['members-table']=()=>{
  const r=memberRows(),view=mView(),size=view==='cards'?24:50,p=ui.members.page=Math.min(ui.members.page,Math.max(0,Math.ceil(r.length/size)-1)),h=(k,t)=>th('members',k,t),here=new Map(inside().map(v=>[v.m,v]));
  if(!r.length)return empty('عضوی پیدا نشد','بخشی از نام خانوادگی یا چهار رقم آخر موبایل را امتحان کنید.',btn('ثبت عضو جدید','go',{i:'userplus',d:{r:'join'}}));
  const slice=r.slice(p*size,(p+1)*size);
  if(view==='cards'){
    return`<div class="m-grid">${slice.map(m=>{
      const st=mst(m),[t,c]=MST[st],v=here.get(m.id),n=left(m),d=dleft(m),pc=m.total?Math.max(0,Math.min(100,Math.round(n/m.total*100))):0,ok=insOk(m);
      const dayTxt=m.cancelled?'لغو شده':d>0?`${fa(d)} روز مانده`:'منقضی شده';
      const chips=[],frz=!!(m.freeze&&m.freeze.until>now());
      if(frz)chips.push(`<span class="m-chip chip-vip">${ic('clock')}<span>فریز تا ${dShort(m.freeze.until)}</span></span>`);
      if(v)chips.push(`<span class="m-chip chip-in">${ic('unlock')}<span>کمد ${fa(v.l)}</span></span>`);
      else if(m.vip)chips.push(`<span class="m-chip chip-vip">${ic('star')}<span>کمد VIP ${fa(m.vip)}</span></span>`);
      if(m.debt)chips.push(`<span class="m-chip chip-debt">${ic('alert')}<span>بدهی ${num(m.debt)}</span></span>`);
      chips.push(`<span class="m-chip ${ok?'chip-ins':'chip-noins'}">${ic('shield')}<span>${ok?'بیمه فعال':'بدون بیمه'}</span></span>`);
      return`<article class="m-card c-${c}${v?' is-here':''}" data-ctx="member:${m.id}" data-act="file" data-id="${m.id}" tabindex="0">
        <header class="m-card-h">
          <div class="m-av c-${c}" aria-hidden="true">${mInit(m)}${v?'<i class="m-live" title="الان در سالن"></i>':''}</div>
          <div class="m-id"><b>${esc(full(m))}</b><small>عضو ${fa(m.id)} · ${esc(plan(m.tariff).name)}</small></div>
          ${tag(t,c)}
        </header>
        <div class="m-gauge">
          <div class="m-g-top"><span><b>${fa(n)}</b> از ${fa(m.total)} جلسه</span><span>${dayTxt}</span></div>
          <div class="m-bar"><i style="width:${pc}%"></i></div>
        </div>
        <div class="m-chips">${chips.join('')}</div>
        <footer class="m-card-f" data-stop>
          ${v?btn(`کمد ${fa(v.l)}`,'open',{i:'unlock',k:'pri sm',d:{no:v.l},title:`باز کردن قفل کمد ${fa(v.l)}`}):btn('ثبت ورود','checkin',{i:'in',k:'pri sm',d:{id:m.id}})}
          ${btn('تمدید','file',{i:'cash',k:'sm',d:{id:m.id,tab:'fee'}})}
          <span class="grow"></span>
          ${btn('','file',{i:'file',k:'quiet ico sm',d:{id:m.id},title:'باز کردن پرونده'})}
        </footer>
      </article>`;
    }).join('')}</div>${pager('members',r.length,size)}`;
  }
  return`<div class="tw fit"><table class="tbl"><thead><tr>${h('id','شماره')}${h('name','نام و نام خانوادگی')}${h('plan','رشته')}${h('left','جلسه مانده')}${h('end','انقضا')}${h('debt','بدهی')}${h('ins','بیمه تا')}${h('st','وضعیت')}<th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${slice.map(m=>{
    const[t,c]=MST[mst(m)],v=here.get(m.id);
    return`<tr data-ctx="member:${m.id}" data-dbl="${m.id}"><td>${fa(m.id)}</td><td><button type="button" class="link" data-act="file" data-id="${m.id}">${esc(full(m))}</button></td><td>${esc(plan(m.tariff).name)}</td><td>${fa(left(m))} از ${fa(m.total)}<i class="mini" style="--p:${m.total?Math.round(left(m)/m.total*100):0}%"></i></td><td>${dShort(m.end)}</td><td>${m.debt?`<span class="neg">${num(m.debt)}</span>`:'<span class="mut">ندارد</span>'}</td><td>${insOk(m)?dShort(m.ins):'<span class="mut">ندارد</span>'}</td><td>${tag(t,c)}</td><td><div class="acts">${v?btn(`کمد ${fa(v.l)}`,'open',{i:'unlock',k:'sm',d:{no:v.l},title:`باز کردن قفل کمد ${fa(v.l)}`}):btn('ثبت ورود','checkin',{i:'in',k:'sm',d:{id:m.id}})}${btn('تمدید','file',{i:'cash',k:'sm',d:{id:m.id,tab:'fee'}})}</div></td></tr>`}).join('')}</tbody></table></div>${pager('members',r.length,size)}`;
};
ACTS['members-xls']=()=>xlsx('اعضای باشگاه',['شماره عضویت','نام','نام خانوادگی','جنسیت','موبایل','کد ملی','رشته','کل جلسات','جلسه مانده','شروع','انقضا','بدهی (تومان)','تخفیف (تومان)','بیمه تا','وضعیت'],memberRows().map(m=>[m.id,m.first,m.last,m.g==='m'?'آقا':'خانم',m.phone,m.nid,plan(m.tariff).name,m.total,left(m),dShort(m.start),dShort(m.end),m.debt,m.disc,insOk(m)?dShort(m.ins):'',MST[mst(m)][0]]));
MENUS.member=id=>{const m=M(id),v=openVisit(id);return[`${esc(full(m))}، ${fa(id)}`,[
  {t:'باز کردن پرونده عضو',i:'file',f:()=>openFile(id)},
  v?{t:`باز کردن کمد ${fa(v.l)}`,i:'unlock',f:()=>run('locker.open',{no:v.l})}:{t:'ثبت ورود',i:'in',f:()=>checkIn(id)},
  v&&{t:'ثبت خروج و آزادسازی',i:'out',f:()=>run('visit.out',{v:v.id})},'-',
  {t:'تمدید شهریه',i:'cash',f:()=>openFile(id,'fee')},
  {t:'یک روز مهلت اضطراری',i:'clock',off:!m||m.cancelled,f:()=>run('member.grace',{m:id})},
  {t:'کپی شماره موبایل',i:'copy',f:()=>ACTS.copy({v:m?m.phone:'',t:'شماره موبایل کپی شد'})}]]};
document.addEventListener('dblclick',ev=>{const t=ev.target.closest('[data-dbl]');if(t&&!ev.target.closest('button,a,input'))openFile(+t.dataset.dbl)});

/* ---------- پرونده کشویی ---------- */
function openFile(id,tab){
  const m=M(id);if(!m)return;
  closePop();closeDlg();if(!layer.file)layer.backFile=document.activeElement;layer.file=true;
  const t=plans().some(p=>p.id===m.tariff)?m.tariff:(db.tariffs[0]||{id:'daily'}).id;
  ui.file={id,tab:tab||'status',d:newPlan(t),settle:'pos',vip:''};
  const el=$('#drawer');el.hidden=false;syncLayers();paint('file');el.scrollTop=0;
  const x=$('.file-h .btn.ico',el);if(x)x.focus({preventScroll:true});
  emit('file:open',{id,tab:ui.file.tab});
}
function closeFile(){
  if(!layer.file)return;layer.file=false;
  if(ui.enroll&&ui.enroll.key==='file')ui.enroll=null;
  ui.file=null;$('#drawer').hidden=true;paint('file');syncLayers();
  const b=layer.backFile;if(b&&b.isConnected)b.focus({preventScroll:true});
  emit('file:close',{});
}
const FTAB=[['status','وضعیت'],['fee','شهریه'],['access','کمد و اثر انگشت'],['habit','رفتار و تردد']];
PARTS.file=()=>{
  const f=ui.file;if(!f)return'';const m=M(f.id);if(!m)return empty('عضو در دسترس نیست','این پرونده در آخرین همگام‌سازی پیدا نشد.',btn('بستن','file-x'));const[st,c]=MST[mst(m)],v=openVisit(m.id),n=left(m),d=dleft(m),pc=m.total?Math.max(0,Math.min(100,Math.round(n/m.total*100))):0;
  const track=m.total<=30
    ?`<div class="track" role="img" aria-label="${fa(n)} جلسه از ${fa(m.total)} مانده است">${Array.from({length:m.total},(_,i)=>`<i class="${i>=m.used?'on':''}"></i>`).join('')}</div>`
    :`<div class="track track-bar" role="img" aria-label="${fa(n)} جلسه از ${fa(m.total)} مانده است"><i class="on" style="flex:none;width:${pc}%"></i></div>`;
  return`<header class="file-h file-hero c-${c}"><div class="file-top"><div class="m-av file-av c-${c}" aria-hidden="true">${mInit(m)}${v?'<i class="m-live" title="الان در سالن"></i>':''}</div><div class="grow"><h2>${esc(full(m))}</h2><p>عضو ${fa(m.id)} · ${fa(m.phone)} · ${esc(plan(m.tariff).name)}</p></div>${tag(st,c)}${btn('','file-x',{i:'x',k:'quiet ico',title:'بستن پرونده'})}</div>
  ${track}
  <div class="row mid file-act"><span><b>${fa(n)} از ${fa(m.total)} جلسه</b> مانده · ${m.cancelled?'اشتراک لغو شده':d>0?`${fa(d)} روز اعتبار`:`${agoD(m.end)} تمام شده`}</span><span class="grow"></span>${v?btn(`باز کردن کمد ${fa(v.l)}`,'open',{i:'unlock',k:'pri sm',d:{no:v.l}})+btn('ثبت خروج','out',{i:'out',k:'sm',d:{v:v.id}}):btn('ثبت ورود','checkin',{i:'in',k:'pri sm',d:{id:m.id}})}</div>
  <div class="tabs" role="group" aria-label="بخش‌های پرونده">${FTAB.map(([k,t])=>`<button type="button" data-act="file-tab" data-v="${k}"${f.tab===k?' aria-current="true"':''}>${t}</button>`).join('')}</div></header>${part('file-'+f.tab,'file-b')}`;
};
function renderSmsTpl(tpl,m){
  const club=db.set.club||'باشگاه آلفا فیتنس';
  return String(tpl||'').replace(/\{نام\}/g,m.first||full(m)).replace(/\{باشگاه\}/g,club).replace(/\{انقضا\}/g,dMid(m.end)).replace(/\{بدهی\}/g,num(m.debt||0));
}
function reminder(m){
  const tpls=(typeof SET_PREFS!=='undefined'&&SET_PREFS.sms)||null;
  if(m.debt&&tpls&&tpls.debt)return renderSmsTpl(tpls.debt,m);
  if(tpls&&tpls.renew)return renderSmsTpl(tpls.renew,m);
  const c=db.set.club;
  if(m.debt)return`${m.first} عزیز، مانده شهریه شما در ${c} ${toman(m.debt)} است. لطفاً در مراجعه بعدی تسویه کنید.`;
  if(!alive(m))return`${m.first} عزیز، اشتراک شما در ${c} تمام شده است. برای تمدید منتظر شما هستیم.`;
  return`${m.first} عزیز، ${fa(left(m))} جلسه از اشتراک شما در ${c} مانده و تا ${dMid(m.end)} اعتبار دارد.`;
}
PARTS['file-status']=()=>{
  const m=ui.file&&M(ui.file.id);if(!m)return'';const ok=insOk(m),d=dleft(m),v=openVisit(m.id);
  const gDays=Math.max(1,+(db.set.defaultGraceDays||1));
  return`<section><div class="m-stats">
    <div class="m-stat"><i>${ic('cal')}</i><div><small>انقضای اشتراک</small><b>${dMid(m.end)}</b><span>${m.cancelled?'لغو شده':d>0?`${fa(d)} روز مانده`:'منقضی شده'}</span></div></div>
    <div class="m-stat${m.debt?' is-bad':' is-ok'}"><i>${ic('cash')}</i><div><small>وضعیت بدهی</small><b>${m.debt?toman(m.debt):'تسویه'}</b><span>${m.disc?`تخفیف: ${num(m.disc)}`:'بدون مانده'}</span></div></div>
    <div class="m-stat${ok?' is-ok':' is-mut'}"><i>${ic('shield')}</i><div><small>بیمه ورزشی</small><b>${ok?'فعال':'غیرفعال'}</b><span>${ok?`تا ${dMid(m.ins)}`:'نیاز به ثبت'}</span></div></div>
    <div class="m-stat${v||m.vip?' is-hi':''}"><i>${ic(m.vip?'star':'unlock')}</i><div><small>کمد و حضور</small><b>${v?`کمد ${fa(v.l)}`:m.vip?`VIP ${fa(m.vip)}`:'خارج سالن'}</b><span>${v?'الان در سالن':m.vip?'رزرو اختصاصی':'آماده ورود'}</span></div></div>
  </div>
  <div class="m-meta-bar"><span>کد ملی: <b>${m.nid?fa(m.nid):'ثبت نشده'}</b></span><span>عضویت از: <b>${m.joined?dMid(m.joined):'—'}</b></span></div>
  <div class="row mid">${btn(`<bdi dir="ltr">+${fa(gDays)}</bdi> روز مهلت اضطراری`,'grace',{i:'clock',d:{id:m.id,days:gDays},off:m.cancelled})}${btn('تمدید شهریه','file-tab',{i:'cash',d:{v:'fee'}})}${m.cancelled||!m.sub?'':btn('استرداد اشتراک','file-refund',{i:'undo',k:'quiet',d:{id:m.sub}})}</div></section>
  ${m.debt?`<section><h3>تسویه بدهی</h3><div class="row mid">${segs('file.settle',[['pos','کارت‌خوان'],['cash','نقد'],['c2c','کارت‌به‌کارت']],'file-status','روش تسویه')}${btn(`دریافت ${toman(m.debt)}`,'settle',{k:'pri',d:{id:m.id}})}</div></section>`:''}
  <section><h3>بیمه ورزشی یک‌ساله</h3>${swAct(ok?`فعال تا ${dMid(m.ins)}`:'غیرفعال','ins',ok,{d:{id:m.id},sub:ok?`${fa(Math.ceil((m.ins-now())/DAY))} روز مانده`:'فعال‌سازی ۳۶۵ روزه بدون ثبت در صندوق'})}</section>${renderSlot('file.status',{m})}`;
};
/* فیلدهای پرداخت: مشترک بین ثبت‌نام و تمدید */
function payFields(root,P){
  const d=gp(root),b=bill(d);
  const o=[['pos','کارت‌خوان'],['cash','پول نقد'],['c2c','کارت‌به‌کارت'],['deal','توافقی با صاحب باشگاه']].map(([v,t])=>`<button type="button" role="radio" aria-checked="${d.method===v}" class="opt pay" data-act="set" data-p="${root}.method" data-v="${v}" data-paint="${P}">${ic(PAY[v][1])}<b>${t}</b></button>`).join('');
  const over=d.paid!=null&&d.paid>b.total;
  return`<div class="pays" role="radiogroup" aria-label="روش پرداخت">${o}</div>${d.method==='deal'
    ?''
    :`<div class="row"><div style="width:218px">${inp('مبلغ پرداختی (تومان)',root+'.paid',{type:'money',ph:num(b.total),paint:P})}</div>${btn('کل مبلغ','pay-q',{d:{p:root,v:'all',paint:P}})}${btn('نصف مبلغ','pay-q',{d:{p:root,v:'half',paint:P}})}${b.rest?`<div class="fld"><span>تکلیف ${toman(b.rest)} مانده</span>${segs(root+'.rest',[['debt','بدهی عضو','late'],['disc','تخفیف','free']],P,'تکلیف مانده')}</div>`:over?'<p class="mut" style="padding-bottom:9px">بیشتر از جمع کل است؛ همان جمع کل ثبت می‌شود.</p>':''}</div>`}`;
}
ACTS['pay-q']=d=>{const r=gp(d.p),b=bill(Object.assign({},r,{paid:null}));r.paid=d.v==='all'?null:Math.round(b.total/2000)*1000;paint(...d.paint.split(' '))};
PARTS['file-sum']=()=>{
  const m=ui.file&&M(ui.file.id);if(!m)return'';const d=ui.file.d,b=bill(d),t0=now(),end=Math.max(t0,m.cancelled?0:m.end)+(b.t.days+d.extra)*DAY,keep=!m.cancelled&&m.end>t0?left(m):0;
  return`<dl class="kv note"><div><dt>جمع کل</dt><dd>${toman(b.total)}</dd></div>${b.deal?`<div><dt>توافقی</dt><dd>${toman(b.deal)}</dd></div>`:`<div><dt>دریافت می‌شود</dt><dd>${toman(b.paid)}</dd></div>`}${b.debt?`<div><dt>به بدهی اضافه می‌شود</dt><dd style="color:var(--late-t)">${toman(b.debt)}</dd></div>`:''}${b.disc?`<div><dt>تخفیف</dt><dd>${toman(b.disc)}</dd></div>`:''}<div><dt>بعد از ثبت</dt><dd>${fa(keep+d.sessions)} جلسه تا ${dMid(end)}</dd></div></dl>`;
};
PARTS['file-fee']=()=>{
  const m=ui.file&&M(ui.file.id);if(!m)return'';const ps=db.payments.filter(p=>p.m===m.id).sort((x,y)=>y.ts-x.ts);
  return`<section><h3>ثبت شهریه جدید یا تمدید</h3><div class="g3">${sel('رشته و تعرفه','file.d.tariff',plans().map(p=>[p.id,`${esc(p.name)}، ${num(p.price)}`]))}${stepper('تعداد جلسات','file.d.sessions',1,90,'file-sum','file-fee')}${stepper('روز اضافه مهلت','file.d.extra',0,60,'file-sum','file-fee')}</div>
    ${sw(`بیمه یک‌ساله، ${toman(db.set.insurance)}`,'file.d.ins',{paint:'file-fee',sub:insOk(m)?`بیمه فعلی تا ${dMid(m.ins)} اعتبار دارد`:'این عضو بیمه فعال ندارد'})}
    ${payFields('file.d','file-fee')}${part('file-sum')}
    <div>${btn('ثبت شهریه و تمدید','renew',{i:'check',k:'pri big',d:{id:m.id}})}</div></section>
  <section><h3>پرداخت‌های قبلی</h3><div class="tw"><table class="tbl"><thead><tr><th scope="col">تاریخ</th><th scope="col">نوع</th><th scope="col">روش</th><th scope="col">پرداختی</th><th scope="col">بدهی</th><th scope="col"><span class="sr">رسید</span></th></tr></thead><tbody>${ps.map(p=>`<tr><td>${dShort(p.ts)}</td><td>${KIND[p.kind]}</td><td>${PAY[p.method][0]}</td><td>${p.deal?`${num(p.deal)} توافقی`:num(p.paid)}</td><td>${p.debt?`<span class="neg">${num(p.debt)}</span>`:'ندارد'}</td><td><div class="acts">${btn('','print',{i:'print',k:'quiet ico sm',d:{id:p.id},title:'چاپ رسید'})}</div></td></tr>`).join('')}</tbody></table></div></section>`;
};
document.addEventListener('change',ev=>{if(ev.target.id==='f-file-d-tariff'&&ui.file){ui.file.d.sessions=plan(ev.target.value).sessions;paint('file-fee')}});
PARTS['file-access']=()=>{
  const m=ui.file&&M(ui.file.id);if(!m)return'';const free=db.lockers.filter(L=>lstate(L)==='free').slice(0,6);
  return`<section><h3>کمد VIP</h3>${m.vip?`<div class="row mid">${plate(m.vip,'vip')}<span>کمد ${fa(m.vip)} فقط برای این عضو نگه داشته می‌شود.</span><span class="grow"></span>${btn('باز کردن قفل','open',{i:'unlock',k:'sm',d:{no:m.vip}})}${btn('لغو رزرو','vip-off',{k:'quiet sm bad',d:{id:m.id}})}</div>`:''}
    <div class="row"><div style="width:130px">${inp(m.vip?'شماره جدید':'شماره کمد','file.vip',{type:'digits',max:2,ph:'۱ تا ۸۴'})}</div>${btn(m.vip?'تغییر کمد':'رزرو کمد','vip-set',{k:'pri',i:'star',d:{id:m.id}})}<span class="grow"></span>${m.vip?'':free.map(L=>`<button type="button" class="plate c-free" style="height:34px" data-act="vip-set" data-id="${m.id}" data-no="${L.no}" title="رزرو کمد ${fa(L.no)}">${fa(L.no)}</button>`).join('')}</div></section>
  <section><h3>اثر انگشت</h3>${fingerSlots('file',m.fingers)}</section>`;
};
PARTS['file-habit']=()=>{
  const m=ui.file&&M(ui.file.id);if(!m)return'';
  const h=Core.live?[]:hist(m),td=db.visits.filter(v=>v.m===m.id),all=[...h.map(x=>x.ts),...td.map(v=>v.in)].sort((a,b)=>a-b);
  if(!all.length)return empty('هنوز ترددی ندارد','بعد از اولین ورود، الگوی حضور این عضو اینجا دیده می‌شود.');
  const cnt=(a,b)=>all.filter(t=>t>now()-a*DAY&&t<=now()-b*DAY).length,recent=cnt(21,0)/3,before=cnt(63,21)/6,hours={},wds={};
  all.forEach(t=>{const x=new Date(t).getHours();hours[x]=(hours[x]||0)+1;wds[sat(t)]=(wds[sat(t)]||0)+1});
  const top=o=>+Object.keys(o).sort((a,b)=>o[b]-o[a])[0];
  const stays=[...h.map(x=>x.stay*MIN),...td.filter(v=>v.out&&v.out>v.in).map(v=>v.out-v.in)];
  return`<section><dl class="kv"><div><dt>حضور در ۳۰ روز گذشته</dt><dd>${fa(cnt(30,0))} جلسه</dd></div><div><dt>میانگین ماندن</dt><dd>${stays.length?durL(sum(stays)/stays.length):'هنوز ثبت نشده'}</dd></div><div><dt>ساعت و روز همیشگی</dt><dd>${SAT[top(wds)]}ها، حدود ${fa(top(hours))}</dd></div><div><dt>آخرین حضور</dt><dd>${agoD(all[all.length-1])}</dd></div></dl>
    ${before>=1&&recent<before*.6?`<p class="note c-vip"><b>حضورش کم شده است.</b> سه هفته اخیر هفته‌ای ${dec(recent)} جلسه آمده؛ قبلاً ${dec(before)} جلسه بود.</p>`:''}</section>
  <section><h3>آخرین ورودها</h3><div class="tw"><table class="tbl"><tbody>${[...td.map(v=>({ts:v.in,s:v.out?durL(v.out-v.in):`الان در سالن، کمد ${fa(v.l)}`})),...h.map(x=>({ts:x.ts,s:durL(x.stay*MIN)}))].sort((a,b)=>b.ts-a.ts).slice(0,7).map(x=>`<tr><td>${dLong(x.ts)}</td><td>${tm(x.ts)}</td><td>${x.s}</td></tr>`).join('')}</tbody></table></div></section>`;
};

/* ---------- اثر انگشت: سه لمس با بوق، مشترک بین پرونده و ثبت‌نام ---------- */
const fingerPart=k=>k==='join'?'join-finger':'file-access';
function fingerSlots(key,arr){
  const e=ui.enroll&&ui.enroll.key===key?ui.enroll:null;
  return`<div class="fingers">${FINGER.map((t,i)=>{
    const on=arr[i],act=e&&e.slot===i;
    return`<div class="finger${on?' on':''}${act?' go':''}">${ic('finger','f')}<b>${t}</b><div class="pips" aria-hidden="true">${on||act?[1,2,3].map(n=>`<i class="${on||e.step>=n?'on':''}"></i>`).join(''):''}</div>${act?`<span role="status">${e.step<3?`لمس ${fa(e.step+1)} از ۳، انگشت را بگذارید`:'کامل شد'}</span>${btn('لغو','finger-stop',{k:'quiet sm'})}`:on?btn('حذف','finger-del',{i:'trash',k:'quiet sm bad',d:{k:key,slot:i},title:`حذف اثر انگشت ${t}`}):btn('ثبت','finger-go',{k:'sm',d:{k:key,slot:i},off:!!ui.enroll,title:`ثبت اثر انگشت ${t}`})}</div>`}).join('')}</div>`;
}
async function enroll(key,slot){
  if(ui.enroll)return;const e=ui.enroll={key,slot,step:0},id=ui.file&&ui.file.id;paint(fingerPart(key));
  for(let i=1;i<=3;i++){
    try{if(Core.live)await Core.send('finger.touch',{slot,step:i,m:id});else await wait(900)}catch(x){ui.enroll=null;paint(fingerPart(key));return toast(x.message,'err')}
    if(ui.enroll!==e)return;
    e.step=i;beep(i<3?760:1040,.11);paint(fingerPart(key));
  }
  await wait(320);if(ui.enroll!==e)return;ui.enroll=null;
  if(key==='join'){ui.join.fingers[slot]=true;paint('join-finger','join-side')}else run('member.finger',{m:id,slot,on:true});
}

/* ---------- رسید و چاپ ---------- */
const rcLine=(t,v,c='')=>`<p class="${c}"><span>${t}</span><i></i><b>${v}</b></p>`;
const rcLines=b=>rcLine(esc(b.t.name),num(b.base))+rcLine('بیمه یک‌ساله',b.ins?num(b.ins):'ندارد')+rcLine('جمع کل',num(b.total),'tot')+(b.deal?rcLine('توافقی با صاحب باشگاه',num(b.deal)):rcLine('پرداختی',num(b.paid)))+rcLine('تخفیف',b.disc?num(b.disc):'ندارد')+rcLine('بدهی',b.debt?num(b.debt):'ندارد',b.debt?'debt':'');
ACTS.print=d=>{
  const p=db.payments.find(x=>x.id===+d.id);if(!p)return toast('اطلاعات این رسید در دسترس نیست','err');const m=M(p.m),l=(a,b)=>`<p><span>${a}</span><b>${b}</b></p>`;
  $('#print').innerHTML=`<h2>${esc(db.set.club)}</h2><p class="c">رسید ${KIND[p.kind]}، ${dShort(p.ts)} ساعت ${tm(p.ts)}</p>${l('عضو',esc(full(m)))}${l('شماره عضویت',fa(m?m.id:p.m))}${l('رشته',esc(plan(p.tariff).name))}${l('شهریه',num(p.base))}${p.ins?l('بیمه یک‌ساله',num(p.ins)):''}${p.disc?l('تخفیف',num(p.disc)):''}${p.deal?l('توافقی',num(p.deal)):l(`پرداختی، ${PAY[p.method][0]}`,toman(p.paid))}${p.debt?l('بدهی',toman(p.debt)):''}${l('اعتبار تا',m?dShort(m.end):'—')}<p class="c">شماره رسید ${fa(p.id)}</p>`;
  window.print();
};
Object.assign(ACTS,{
  'members-view':d=>{store.set('membersView',d.v);ui.members.page=0;paint('members-vsw','members-table')},
  file:d=>openFile(+d.id,d.tab),'file-x':()=>closeFile(),
  'file-tab':d=>{ui.file.tab=d.v;paint('file')},
  checkin:d=>checkIn(+d.id),
  grace:d=>run('member.grace',{m:+d.id,days:+(d.days||db.set.defaultGraceDays||1)}),
  settle:d=>run('member.settle',{m:+d.id,method:ui.file.settle}),
  ins:(d,t)=>run('member.ins',{m:+d.id,on:t.checked}),
  renew:async d=>{const r=await run('member.renew',{m:+d.id,d:Object.assign({},ui.file.d)});if(r&&ui.file){ui.file.d=newPlan(ui.file.d.tariff);paint('file-fee');$('#drawer').scrollTop=0}},
  'vip-set':d=>{const no=+(d.no||ui.file.vip);if(!no||no<1||no>84)return toast('شماره کمد باید بین ۱ تا ۸۴ باشد','err');run('member.vip',{m:+d.id,no}).then(r=>{if(r&&ui.file){ui.file.vip='';paint('file-access')}})},
  'vip-off':d=>run('member.vip',{m:+d.id,no:null}),
  'finger-go':d=>enroll(d.k,+d.slot),
  'finger-stop':()=>{const k=ui.enroll&&ui.enroll.key;ui.enroll=null;if(k)paint(fingerPart(k))},
  'finger-del':d=>{if(d.k==='join'){ui.join.fingers[+d.slot]=false;paint('join-finger','join-side')}else run('member.finger',{m:ui.file.id,slot:+d.slot,on:false})},
  'file-refund':d=>{Object.assign(ui.refund,{sub:d.id,amount:null});go('finance/cash')}
});
