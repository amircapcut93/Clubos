'use strict';
/* ==========================================================================
   shell: ریل، نوار بالا، فرمان سریع، منو، گفتگو، اعلان، پنجره ورود، مسیرها
   ========================================================================== */
Object.assign(IC,{right:'<path d="M9 5l7 7-7 7"/>',left:'<path d="M15 5l-7 7 7 7"/>'});
const NAV=[['desk','پذیرش','wall'],['traffic','ترددها','traffic'],['members','اعضا','users'],['finance','مالی','cash'],['hardware','دستگاه‌ها','chip'],['assistant','دستیار','chat'],['settings','تنظیمات','sliders']];
const MENUS={};

if(store.get('railFold',false))document.documentElement.dataset.rail='mini';
PARTS.rail=()=>{
  const late=stats().c.late,down=db.boards.filter(b=>!b.online).length,mini=document.documentElement.dataset.rail==='mini';
  return`<a class="brand" href="#/desk" aria-label="${esc(db.set.club)}، صفحه پذیرش"><b>${esc(db.set.club.split(' ')[0])}</b><span class="ltr">ClubOS</span></a>`+NAV.map(([id,t,i])=>{
    const n=id==='desk'?late:id==='hardware'?down:0;
    return`<a class="nav" href="#/${id}" title="${esc(t)}"${ui.route===id?' aria-current="page"':''}>${ic(i)}<span>${t}</span>${n?`<i title="${id==='desk'?'کمد معوق':'برد قطع'}">${fa(n)}</i>`:''}</a>`;
  }).join('')+`<span class="grow"></span><button type="button" class="nav rail-toggle" data-act="rail-toggle" title="${mini?'باز کردن منو':'جمع کردن منو'}" aria-label="${mini?'باز کردن منو':'جمع کردن منو'}">${ic(mini?'left':'right')}<span>${mini?'':'جمع کردن'}</span></button>`;
};
ACTS['rail-toggle']=()=>{const next=document.documentElement.dataset.rail!=='mini';document.documentElement.dataset.rail=next?'mini':'full';store.set('railFold',next);paint('rail')};
PARTS.status=()=>{
  const dark=document.documentElement.dataset.mode==='dark',n=now(),[y,m,d]=J(n);
  const c=Core.busy?'در حال اتصال':Core.down?'ارتباط قطع؛ در حال تلاش دوباره':Core.live?'هسته محلی وصل':'پیش‌نمایش آفلاین';
  return`<div class="now"><b id="clock">${tm(n)}</b><span>${WD[new Date(n).getDay()]}<small>${fa(d)} ${JM[m-1]} ${fa(y)}</small></span></div>
  ${renderSlot('topbar.badges')}<button type="button" class="btn quiet ico conn" data-act="conn" aria-label="وضعیت اتصال: ${c}" title="${c}"><i class="ring c-${Core.down?'late':Core.live?'free':'vip'}"></i></button>
  ${btn('','mode',{i:dark?'sun':'moon',k:'quiet ico',title:dark?'تم روشن':'تم تیره'})}`;
};
function setMode(m){document.documentElement.dataset.mode=m;store.set('mode',m);paint('status','set-look');emit('mode:change',{mode:m})}
function setSkin(s){document.documentElement.dataset.skin=s;store.set('skin',s);paint('set-look');emit('skin:change',{skin:s})}
ACTS.mode=()=>setMode(document.documentElement.dataset.mode==='dark'?'light':'dark');
ACTS.conn=(d,t)=>showPop(t.getBoundingClientRect(),`<div class="pop-p"><h3>${Core.live?'هسته محلی وصل است':'پیش‌نمایش با داده آزمایشی'}</h3>
  <p class="mut">${Core.live?`آخرین همگام‌سازی ${tm(Core.last)}. همه عملیات در دیتابیس باشگاه ثبت می‌شود.`:'هیچ عملیاتی به دستگاه‌ها یا دیتابیس واقعی نمی‌رسد و با بستن صفحه پاک می‌شود.'}${!Core.live&&SHIFTED?' ساعت از ۱۸:۴۲ شروع شده تا سالن شلوغ دیده شود.':''}</p>
  <p class="code">${esc(Core.base)}</p>
  <div class="row mid">${btn(Core.live?'همگام‌سازی':'اتصال به هسته','connect',{i:'refresh',k:'pri sm'})}<a class="btn quiet sm" href="#/settings/link">تغییر نشانی</a></div></div>`,{anchor:t});
ACTS.connect=()=>{closePop();Core.live?Core.pull().then(refresh,e=>toast(e.message,'err')):Core.connect()};

/* ---------- نوار فرمان: جست‌وجوی سراسری و فرمان کمد در یک جا ---------- */
const cmd={q:'',i:0,list:[],assign:null,open:false};
const QUICK=[
  {t:'ثبت عضو جدید',i:'userplus',h:'F2',w:'ثبت نام',f:()=>go('join')},
  {t:'خروج گروهی کمدهای معوق',i:'out',w:'آزادسازی',f:()=>lateDlg()},
  {t:'صندوق امروز',i:'cash',w:'بستن مالی استرداد',f:()=>go('finance/cash')},
  {t:'تهیه بکاپ فوری',i:'db',w:'پشتیبان دیتابیس',f:()=>makeBackup()},
  {t:'تغییر تم تیره و روشن',i:'moon',w:'شب روز پوسته',f:()=>ACTS.mode()},
  {t:'راهنمای میانبرها',i:'key',h:'?',w:'کلید کیبورد',f:()=>helpDlg()}
];
function cmdSearch(){
  const q=norm(cmd.q),here=new Map(inside().map(v=>[v.m,v]));
  if(cmd.assign)return q?db.members.filter(m=>!here.has(m.id)&&matchMember(m,q,true)).slice(0,7).map(m=>({k:'member',m})):[];
  if(!q)return QUICK.map(c=>({k:'do',c}));
  const out=[];
  if(/^\d{1,2}$/.test(q)&&+q>0&&+q<85)out.push({k:'locker',no:+q});
  db.members.filter(m=>matchMember(m,q)).sort((a,b)=>here.has(b.id)-here.has(a.id)).slice(0,6).forEach(m=>out.push({k:'member',m,v:here.get(m.id)}));
  QUICK.filter(c=>norm(c.t+' '+c.w).includes(q)).slice(0,3).forEach(c=>out.push({k:'do',c}));
  return out;
}
function cmdRow(it,i){
  const b=(t,mode,h,pri)=>`<button type="button" tabindex="-1" class="btn sm ${pri?'pri':''}" data-act="cmd-run" data-i="${i}" data-m="${mode}">${t}<kbd>${h}</kbd></button>`;
  let n,t,s='',a;
  if(it.k==='do'){n=ic(it.c.i);t=it.c.t;a=b('اجرا','main','Enter',1)}
  else if(it.k==='locker'){
    const L=lk(it.no),st=lstate(L),v=L.visit?V(L.visit):null,m=v?M(v.m):L.vip?M(L.vip):null;
    n=plate(it.no,st);t=`کمد ${fa(it.no)}`;s=STT[st]+(m?`، ${esc(full(m))}`:'')+(v?`، ${durL(now()-v.in)}`:L.note?`، ${esc(L.note)}`:'');
    a=tag(STT[st],st)+(v?b('باز کردن','main','Enter',1)+b('خروج','out','Shift Enter')+b('پرونده','file','Ctrl Enter'):L.off?'':b('ثبت ورود','main','Enter',1));
  }else{
    const m=it.m,[st,c]=MST[mst(m)];
    n=it.v?plate(it.v.l,isLate(it.v)?'late':'busy'):`<span>${fa(m.id)}</span>`;t=esc(full(m));s=`${fa(m.phone)}، ${esc(plan(m.tariff).name)}، ${fa(left(m))} جلسه مانده`;
    a=tag(it.v?'در سالن':st,it.v?'busy':c)+(it.v?b('باز کردن کمد','main','Enter',1)+b('خروج','out','Shift Enter'):b(cmd.assign?`ورود روی ${fa(cmd.assign)}`:'ثبت ورود','main','Enter',1))+(cmd.assign?'':b('پرونده','file','Ctrl Enter'));
  }
  return`<div class="cr" id="cr-${i}" role="option" aria-selected="${i===cmd.i}" data-act="cmd-row" data-i="${i}"><div class="cr-n">${n}</div><div class="cr-t"><b>${t}</b>${s?`<small>${s}</small>`:''}</div><div class="cr-a">${a}</div></div>`;
}
function cmdPaint(){
  const box=$('#cmd-list'),el=$('#cmd'),chip=$('#cmd-chip');
  cmd.list=cmd.open?cmdSearch():[];cmd.i=Math.max(0,Math.min(cmd.i,cmd.list.length-1));
  chip.hidden=!cmd.assign;
  if(cmd.assign){chip.innerHTML=`کمد ${fa(cmd.assign)}${ic('x')}`;chip.setAttribute('aria-label',`لغو انتخاب کمد ${fa(cmd.assign)}`)}
  el.placeholder=cmd.assign?'نام یا شماره عضوی که این کمد را می‌گیرد':'شماره کمد، نام، موبایل یا شماره عضویت';
  el.setAttribute('aria-expanded',String(cmd.open));box.hidden=!cmd.open;
  if(!cmd.open){el.removeAttribute('aria-activedescendant');return}
  box.innerHTML=cmd.list.length?cmd.list.map(cmdRow).join(''):`<p class="cmd-0">${cmd.q?'چیزی پیدا نشد. نام خانوادگی یا چهار رقم آخر موبایل را امتحان کنید.':'نام، موبایل یا شماره عضویت را بنویسید و Enter بزنید.'}</p>`;
  if(cmd.list.length)el.setAttribute('aria-activedescendant','cr-'+cmd.i);
}
function cmdPick(i,scroll){
  cmd.i=i;$$('#cmd-list .cr').forEach((r,k)=>r.setAttribute('aria-selected',String(k===i)));
  $('#cmd').setAttribute('aria-activedescendant','cr-'+i);
  if(scroll){const r=$('#cr-'+i);if(r)r.scrollIntoView({block:'nearest'})}
}
function cmdClose(blur=true){Object.assign(cmd,{q:'',i:0,assign:null,open:false});const e=$('#cmd');e.value='';if(blur)e.blur();cmdPaint()}
function cmdFocus(){closePop();closeDlg();closeFile();const e=$('#cmd');e.focus();e.select()}
function cmdAssign(no){closePop();closeDlg();closeFile();Object.assign(cmd,{q:'',i:0,assign:no,open:true});const e=$('#cmd');e.value='';e.focus();cmdPaint()}
function cmdRun(it,mode){
  if(!it)return;
  if(it.k==='do'){cmdClose();return it.c.f()}
  if(it.k==='locker'){
    const no=it.no,L=lk(no),v=L.visit?V(L.visit):null,id=v?v.m:L.vip;
    if(mode==='out'){if(!L.visit)return toast(`کمد ${fa(no)} خالی است`,'err');cmdClose();return run('visit.out',{v:L.visit})}
    if(mode==='file'){if(!id)return toast(`کمد ${fa(no)} دست کسی نیست`,'err');cmdClose();return openFile(id)}
    if(!L.visit&&!L.off)return L.vip?(cmdClose(),checkIn(L.vip,no)):cmdAssign(no);
    cmdClose();selectDoor(no,false);return run('locker.open',{no});
  }
  const m=it.m,v=openVisit(m.id);
  if(mode==='file'){cmdClose();return openFile(m.id)}
  if(mode==='out'){if(!v)return toast(`${full(m)} در سالن نیست`,'err');cmdClose();return run('visit.out',{v:v.id})}
  const no=cmd.assign;cmdClose();return checkIn(m.id,no);
}
ACTS['cmd-run']=d=>cmdRun(cmd.list[+d.i],d.m);
ACTS['cmd-row']=d=>{const it=cmd.list[+d.i];if(!it)return;if(it.k==='member')return cmdRun(it,cmd.assign?'main':'file');if(it.k==='locker'){const no=it.no;cmdClose();if(ui.route!=='desk')go('desk');return selectDoor(no,true)}cmdRun(it,'main')};
ACTS['cmd-unassign']=()=>{cmd.assign=null;cmdPaint();$('#cmd').focus()};
(()=>{
  const el=$('#cmd'),box=$('#cmd-list');
  el.addEventListener('focus',()=>{if(!cmd.open){cmd.open=true;cmdPaint()}});
  el.addEventListener('input',()=>{cmd.q=el.value;cmd.i=0;cmd.open=true;cmdPaint()});
  el.addEventListener('keydown',ev=>{
    const n=cmd.list.length;
    if(ev.key==='ArrowDown'||ev.key==='ArrowUp'){ev.preventDefault();if(!cmd.open){cmd.open=true;cmdPaint()}else if(n)cmdPick((cmd.i+(ev.key==='ArrowDown'?1:n-1))%n,true)}
    else if(ev.key==='Enter'){ev.preventDefault();cmdRun(cmd.list[cmd.i],ev.shiftKey?'out':ev.ctrlKey||ev.metaKey?'file':'main')}
    else if(ev.key==='Escape'){ev.preventDefault();ev.stopPropagation();if(cmd.q){cmd.q='';el.value='';cmdPaint()}else if(cmd.assign){cmd.assign=null;cmdPaint()}else cmdClose()}
    else if(ev.key==='Backspace'&&!el.value&&cmd.assign){cmd.assign=null;cmdPaint()}
  });
  box.addEventListener('mousedown',ev=>ev.preventDefault());
  box.addEventListener('pointermove',ev=>{const r=ev.target.closest('.cr');if(r&&+r.dataset.i!==cmd.i)cmdPick(+r.dataset.i)});
  $('#cmdbox').addEventListener('focusout',ev=>{if(cmd.open&&!$('#cmdbox').contains(ev.relatedTarget))cmdClose(false)});
})();

/* ---------- لایه‌ها: پاپ‌اور، منو، گفتگو ---------- */
const layer={dlg:false,file:false,backDlg:null,backFile:null};
function syncLayers(){const any=layer.dlg||layer.file,s=$('#scrim');$('#app').inert=any;$('#drawer').inert=layer.dlg;s.hidden=!any;s.classList.toggle('top',layer.dlg)}
let popOff=null,popAnchor=null;
const closePop=()=>{if(popOff)popOff()};
function placePop(at){
  const el=$('#pop'),w=el.offsetWidth,h=el.offsetHeight;let x,y;
  if(at.width!=null){x=at.right-w;y=at.bottom+6;if(y+h>innerHeight-8)y=at.top-h-6}
  else{x=at.x-w;if(x<8)x=at.x;y=at.y}
  el.style.left=Math.max(8,Math.min(innerWidth-w-8,x))+'px';el.style.top=Math.max(8,Math.min(innerHeight-h-8,y))+'px';
}
function showPop(at,html,o={}){
  if(popOff&&o.anchor&&popAnchor===o.anchor)return closePop();
  closePop();const el=$('#pop'),back=document.activeElement;popAnchor=o.anchor||null;
  el.innerHTML=html;el.hidden=false;el.setAttribute('role',o.role||'dialog');el.onclick=o.click||null;placePop(at);
  popOff=()=>{popOff=null;popAnchor=null;el.hidden=true;el.innerHTML='';el.onclick=null;if(back&&back.isConnected)back.focus({preventScroll:true})};
  const f=$(o.focus||'button:not(:disabled),input,a',el);if(f)f.focus({preventScroll:true});
}
document.addEventListener('pointerdown',ev=>{if(popOff&&!$('#pop').contains(ev.target)&&!(popAnchor&&popAnchor.contains(ev.target)))closePop()},true);
$('#pop').addEventListener('keydown',ev=>{
  if(ev.key!=='ArrowDown'&&ev.key!=='ArrowUp')return;
  const f=$$('button:not(:disabled),input,a',$('#pop')),i=f.indexOf(document.activeElement);if(!f.length)return;
  ev.preventDefault();f[(i+(ev.key==='ArrowDown'?1:f.length-1))%f.length].focus();
});
function menu(at,title,items,anchor){
  const l=items.filter(Boolean);
  showPop(at,`<p class="menu-h">${title}</p>`+l.map((m,i)=>m==='-'?'<hr>':`<button type="button" role="menuitem" class="mi ${m.bad?'bad':''}" data-mi="${i}"${m.off?' disabled':''}>${ic(m.i)}<span>${m.t}</span>${m.h?`<kbd>${m.h}</kbd>`:''}</button>`).join(''),
    {role:'menu',anchor,click:e=>{const b=e.target.closest('[data-mi]');if(!b)return;const f=l[+b.dataset.mi].f;closePop();f()}});
}
document.addEventListener('contextmenu',ev=>{
  const t=ev.target.closest('[data-ctx]');if(!t)return;
  const[k,id]=t.dataset.ctx.split(':');if(!MENUS[k])return;ev.preventDefault();
  const[title,items]=MENUS[k](+id),r=t.getBoundingClientRect();
  menu(ev.clientX||ev.clientY?{x:ev.clientX,y:ev.clientY}:{x:r.right-10,y:r.top+18},title,items);
});
function dlg(title,body,foot='',cls=''){
  closePop();const el=$('#dialog');if(!layer.dlg)layer.backDlg=document.activeElement;layer.dlg=true;
  el.innerHTML=`<div class="dlg ${cls}" role="dialog" aria-modal="true" aria-labelledby="dlg-t"><header><h2 id="dlg-t">${title}</h2>${btn('','dlg-x',{i:'x',k:'quiet ico',title:'بستن'})}</header><div class="dlg-b" data-keep>${body}</div>${foot?`<footer>${foot}</footer>`:''}</div>`;
  el.hidden=false;syncLayers();
  $$('[data-part]',el).forEach(x=>{if(!x.parentElement.closest('[data-part]'))paintEl(x)});
  const f=$('.dlg-b input:not([type=checkbox]),.dlg-b textarea,.dlg-b select',el)||$('footer .btn.pri',el)||$('button',el);if(f)f.focus();
}
function closeDlg(){if(!layer.dlg)return false;layer.dlg=false;const el=$('#dialog');el.hidden=true;el.innerHTML='';syncLayers();const b=layer.backDlg;if(b&&b.isConnected)b.focus({preventScroll:true});return true}
$('#dialog').addEventListener('pointerdown',ev=>{if(ev.target===ev.currentTarget)closeDlg()});
ACTS['dlg-x']=()=>closeDlg();
ACTS.scrim=()=>layer.dlg?closeDlg():closeFile();
const confirmDlg=(title,text,label,act,d={},bad)=>dlg(title,`<p>${text}</p>`,btn(label,act,{k:bad?'bad':'pri',d})+btn('انصراف','dlg-x',{k:'quiet'}));

/* تقویم شمسی */
function pickDate(t,ts,cb){
  let[y,m]=J(ts);const cur=sod(ts);
  const draw=()=>{
    const off=sat(jTs(y,m,1)),n=jLen(y,m),d0=sod(now());let g='';
    for(let d=1;d<=n;d++){const x=jTs(y,m,d);g+=`<button type="button" data-cal="${d}" class="${x===d0?'now-d':''}" aria-pressed="${x===cur}">${fa(d)}</button>`}
    return`<div class="cal"><div class="cal-h"><button type="button" class="btn quiet ico sm" data-cal="p" aria-label="ماه قبل">${ic('right')}</button><b>${JM[m-1]} ${fa(y)}</b><button type="button" class="btn quiet ico sm" data-cal="n" aria-label="ماه بعد">${ic('left')}</button></div><div class="cal-g">${['ش','ی','د','س','چ','پ','ج'].map(x=>`<span>${x}</span>`).join('')}${'<i></i>'.repeat(off)}${g}</div><button type="button" class="btn quiet sm wide" data-cal="t">امروز</button></div>`;
  };
  showPop(t.getBoundingClientRect(),draw(),{anchor:t,focus:'[aria-pressed=true]',click:e=>{
    const b=e.target.closest('[data-cal]');if(!b)return;const v=b.dataset.cal;
    if(v==='p'||v==='n'){if(v==='p'){if(m===1){y--;m=12}else m--}else if(m===12){y++;m=1}else m++;$('#pop').innerHTML=draw();$(`#pop [data-cal="${v}"]`).focus();return}
    closePop();cb(v==='t'?sod(now()):jTs(y,m,+v));
  }});
}
/* انتخاب عضو در فرم‌ها */
function pickMember(t,cb){
  const rows=q=>{const n=norm(q),r=db.members.filter(m=>!n||matchMember(m,n,true)).slice(0,7);return r.length?r.map(m=>`<button type="button" class="mi" data-mid="${m.id}"><span>${esc(full(m))}</span><small>${fa(m.id)}</small></button>`).join(''):'<p class="menu-h">عضوی با این مشخصات نیست</p>'};
  showPop(t.getBoundingClientRect(),`<div class="pop-p"><label class="fld"><span>نام، موبایل یا شماره عضویت</span><input class="inp" id="pm-q" autocomplete="off"></label><div id="pm-r">${rows('')}</div></div>`,{anchor:t,focus:'input',click:e=>{const b=e.target.closest('[data-mid]');if(b){closePop();cb(+b.dataset.mid)}}});
  const q=$('#pm-q');
  q.addEventListener('input',()=>{$('#pm-r').innerHTML=rows(q.value)});
  q.addEventListener('keydown',e=>{if(e.key==='Enter'){e.preventDefault();const b=$('#pm-r [data-mid]');if(b)b.click()}});
}
ACTS['pick-m']=(d,t)=>pickMember(t,id=>{sp(d.p,id);paint(...d.paint.split(' '))});
const memberBtn=(label,bind,paintIds)=>{const id=gp(bind);return`<div class="fld"><span>${label}</span><button type="button" class="inp datebtn" data-act="pick-m" data-p="${bind}" data-paint="${paintIds}">${ic('file')}<span>${id&&M(id)?`${esc(full(M(id)))}، ${fa(id)}`:'انتخاب عضو'}</span></button></div>`};

/* ---------- اعلان ---------- */
function toast(msg,kind='ok',undoable=false){
  const host=$('#toasts'),el=document.createElement('div');el.className='toast '+kind;
  el.innerHTML=`${ic(kind==='err'?'alert':'check')}<span>${esc(msg)}</span>${undoable?'<button type="button" class="link" data-act="undo" title="Ctrl+Z">برگرداندن</button>':''}<button type="button" class="tx" aria-label="بستن اعلان">${ic('x')}</button>`;
  const bye=()=>{clearTimeout(t);el.classList.add('bye');setTimeout(()=>el.remove(),200)},t=setTimeout(bye,3000);
  el.querySelector('.tx').onclick=bye;
  while(host.children.length>2)host.firstElementChild.remove();
  host.append(el);
}
ACTS.undo=async(d,t)=>{const x=t.closest('.toast');if(x)x.remove();const fromGate=!!t.closest('#gate');t.disabled=true;const ok=await undo();if(t.isConnected)t.disabled=false;if(fromGate&&ok)gateClose()};

/* ---------- پنجره ورود عضو: ۵ ثانیه، با توقف هنگام قرار گرفتن ماوس ---------- */
let gateT=0,gateDoorT=0,gateAC=null;
function gateClose(){clearInterval(gateT);gateT=0;clearTimeout(gateDoorT);gateDoorT=0;if(gateAC){gateAC.abort();gateAC=null}const g=$('#gate');g.onmouseenter=g.onmouseleave=null;if(g.hidden)return false;g.hidden=true;g.innerHTML='';emit('gate:close',{});return true}
function gate({ok,m,no,why,headline,actionType,preview,opened=true}){
  if(!m)return;
  const g=$('#gate');clearInterval(gateT);gateT=0;clearTimeout(gateDoorT);gateDoorT=0;if(gateAC){gateAC.abort();gateAC=null}
  const hasLocker=Number(no)>0,lkNo=hasLocker?Number(no):0;
  const d=Math.max(0,dleft(m)),n=left(m),tot=Math.max(0,m.total||0);
  const isReopen=actionType==='reopen'||actionType==='checkout';
  const w=[];
  if(ok){if(m.debt)w.push(`بدهی ${toman(m.debt)}`);if(m.end&&d<=5)w.push(`${fa(d)} روز تا انقضا`);if(tot&&n<=2)w.push(n?`${fa(n)} جلسه تا پایان`:'این آخرین جلسه بود')}
  const cls=!ok?'g-no':!opened?'g-warn':isReopen?'g-reopen':(m.debt||m.grace)?'g-warn':'g-ok';
  const kTitle=headline||(!ok?'ورود مسدود':actionType==='checkout'?'خروج ثبت شد':isReopen?'بازگشایی مجدد کمد':'ورود مجاز');
  const mLine=ok?(hasLocker?`کمد ${fa(lkNo)} ${actionType==='checkout'?'آزاد شد':opened?'باز شد':'باز نشد؛ دوباره «باز کردن کمد» را بزنید'}`:'بدون کمد'):esc(why||'ورود مجاز نیست');
  let acts='';
  if(preview){
    acts=m.id>0?btn('پرونده','gate-file',{k:'sm quiet',i:'file',d:{id:m.id}}):'';
  }else if(ok){
    if(hasLocker)acts+=btn('باز کردن کمد','gate-open',{k:'sm pri',i:'unlock',d:{no:lkNo}});
    if(m.id>0)acts+=btn('پرونده','gate-file',{k:'sm',i:'file',d:{id:m.id}});
    if(!isReopen)acts+=btn('برگرداندن','undo',{k:'sm quiet',i:'undo'});
    acts+=btn('','gate-relay',{k:'sm quiet ico',i:'key',title:'باز کردن گیت'});
  }else if(m.id>0){
    acts+=btn('تمدید شهریه','gate-file',{k:'sm pri',i:'cash',d:{id:m.id,tab:'fee'}});
    if(!m.cancelled)acts+=btn('+۱ روز مهلت','gate-grace',{k:'sm',i:'clock',d:{id:m.id,days:1}});
    acts+=btn('پرونده','gate-file',{k:'sm quiet',i:'file',d:{id:m.id}});
  }
  const metaParts=[];
  if(tot>0){metaParts.push(`<span><b>${fa(n)}</b> از ${fa(tot)} جلسه</span>`);if(m.end)metaParts.push(`<span>· تا <b>${dMid(m.end)}</b></span>`)}
  else if(m.end)metaParts.push(`<span>تا <b>${dMid(m.end)}</b></span>`);
  if(w.length)metaParts.push(`<span class="gate-w">· ${w.join('، ')}</span>`);
  const TOTAL_MS=5000;
  g.className=cls;
  g.dataset.preview=preview?'1':'';
  g.innerHTML=`<div class="gate-g"><div class="bigdoor c-${ok?(hasLocker?'busy':'free'):'off'}"><span class="leaf"><b>${ok&&hasLocker?fa(lkNo):ic(actionType==='checkout'?'out':'lock')}</b></span></div>
    <div><p class="gate-k"><i class="ring"></i><span>${esc(kTitle)}</span>${preview?'<span class="gate-pv">· آزمایشی</span>':''}</p>
    <h2>${esc(full(m))}</h2>
    <p class="gate-m">${mLine}</p>
    ${metaParts.length?`<p class="gate-f">${metaParts.join('')}</p>`:''}
    ${renderSlot('gate.meta',{ok,m,no:lkNo,why,headline,actionType,preview,opened})}
    ${acts?`<div class="gate-a">${acts}</div>`:''}</div>
    ${btn('','gate-x',{i:'x',k:'quiet ico sm gate-x',title:'بستن'})}</div><i class="gate-bar"></i>`;
  g.hidden=false;
  const bar=$('.gate-bar',g);let ms=TOTAL_MS,last=performance.now(),hold=g.matches(':hover');
  gateAC=new AbortController();
  g.addEventListener('mouseenter',()=>{hold=true},{signal:gateAC.signal});
  g.addEventListener('mouseleave',()=>{hold=false;last=performance.now()},{signal:gateAC.signal});
  gateT=setInterval(()=>{
    const t=performance.now();
    if(!hold&&!document.hidden&&!g.matches(':focus-within'))ms-=t-last;
    last=t;
    bar.style.transform=`scaleX(${Math.max(0,ms/TOTAL_MS)})`;
    if(ms<=0)gateClose();
  },40);
  if(ok){beep(880,.09);beep(1175,.12,.1);if(hasLocker&&opened)gateDoorT=setTimeout(()=>{const b=$('.bigdoor',g);if(b)b.classList.add('ajar')},120)}else{beep(240,.16);beep(200,.22,.2)}
  emit('gate:show',{ok,m,no:lkNo,why,headline,actionType,preview,opened});
}
ACTS['gate-x']=()=>gateClose();
ACTS['gate-file']=d=>{gateClose();openFile(+d.id,d.tab)};
ACTS['gate-open']=d=>run('locker.open',{no:+d.no});
ACTS['gate-relay']=()=>run('hw.gate',{});
ACTS['gate-grace']=async d=>{gateClose();if(await run('member.grace',{m:+d.id,days:+(d.days||1)}))await checkIn(+d.id)};

/* ---------- مسیرها ---------- */
function mount(forcedPath){
  const raw=(typeof forcedPath==='string'?forcedPath:(location.hash||ui._path||'')).replace(/^#?\/?/,'');
  let[r,s='']=raw.split('/');
  if(!NAV.some(n=>n[0]===r)&&r!=='join'){r='desk';s=''}
  ui.route=r;ui.sub=s;ui._path=s?`${r}/${s}`:r;closePop();
  const P=PAGES[r]||{t:'خطا',html(){throw Error('ماژول این صفحه بارگذاری نشد.')}},v=$('#view');
  document.title=`${P.t} | ${db.set.club}`;
  try{if(P.init)P.init();v.innerHTML=P.html()}catch(e){console.error(e);v.innerHTML=broken('',e)}
  $$('[data-part]',v).forEach(el=>{if(!el.parentElement.closest('[data-part]'))paintEl(el)});
  paint('rail');v.scrollTop=0;if(innerWidth<=760)scrollTo(0,0);
  emit('route:change',{route:ui.route,sub:ui.sub});
}
function go(path){
  closeDlg();closeFile();
  const clean=String(path||'desk').replace(/^#?\/?/,'');
  ui._path=clean;
  try{if(location.hash!=='#/'+clean)history.replaceState(null,'','#/'+clean)}catch{}
  mount(clean);
  const v=$('#view');if(v&&v.focus)v.focus({preventScroll:true});
}
document.addEventListener('click',ev=>{
  const a=ev.target&&ev.target.closest&&ev.target.closest('a[href^="#/"]');
  if(!a||ev.metaKey||ev.ctrlKey||ev.shiftKey||ev.altKey||ev.button)return;
  ev.preventDefault();
  go(a.getAttribute('href').slice(2));
});
addEventListener('hashchange',()=>{if(location.hash.startsWith('#/')||!location.hash){closeDlg();closeFile();mount(location.hash);$('#view').focus({preventScroll:true})}});
ACTS.go=d=>go(d.r);
ACTS.see=d=>{const o=ui[d.r];o.f=d.f;o.q='';if('page' in o)o.page=0;go(d.r)};
ACTS.copy=async d=>{try{await navigator.clipboard.writeText(d.v);toast(d.t||'کپی شد')}catch{toast('مرورگر اجازه کپی نداد','err')}};

/* ---------- میانبرها (بر اساس جای کلید، پس با کیبورد فارسی هم کار می‌کنند) ---------- */
const helpDlg=()=>dlg('میانبرهای کیبورد',`<dl class="kv">${[
  ['نوار فرمان','Ctrl K'],['باز کردن کمد یا ثبت ورود','Enter'],['خروج و آزادسازی فوری','Shift Enter'],['پرونده عضو','Ctrl Enter'],['ثبت عضو جدید','F2'],['برگرداندن آخرین عملیات','Ctrl Z'],['حرکت روی دیوار کمد','← ↑ ↓ →'],['منوی کمد یا ردیف','Shift F10'],['بستن پنجره باز','Esc']
].map(([a,b])=>`<div><dt>${a}</dt><dd><kbd>${b}</kbd></dd></div>`).join('')}</dl>`);
const closeTop=()=>popOff?(closePop(),true):closeDlg()||(layer.file?(closeFile(),true):false)||gateClose();
document.addEventListener('keydown',ev=>{
  const t=ev.target,typing=(/^(TEXTAREA|SELECT)$/.test(t.tagName)||t.tagName==='INPUT'&&!/^(checkbox|radio|range)$/.test(t.type))&&!(t.id==='cmd'&&!t.value),mod=ev.ctrlKey||ev.metaKey;
  if(mod&&ev.code==='KeyK'){ev.preventDefault();return cmdFocus()}
  if(mod&&ev.code==='KeyZ'&&!ev.shiftKey&&!typing){ev.preventDefault();return undo()}
  if(ev.key==='F2'){ev.preventDefault();return go('join')}
  if(ev.key==='Enter'&&layer.dlg&&t.tagName==='INPUT'&&t.type==='text'){const b=$('#dialog .btn.pri:not(:disabled)');if(b){ev.preventDefault();b.click()}return}
  if(ev.key==='Escape'&&closeTop()){ev.preventDefault();return}
  if((ev.key==='?'||ev.key==='؟')&&!typing&&!layer.dlg){ev.preventDefault();helpDlg()}
});
