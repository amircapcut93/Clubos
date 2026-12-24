'use strict';
/* ==========================================================================
   assistant: گفت‌وگو با داده‌های باشگاه، سرویس و کلید، سرور MCP (سبک لمسی)
   ========================================================================== */
const AI_TABS=[['chat','گفت‌وگو'],['key','سرویس و کلید'],['mcp','سرور MCP']];
const ASKS=['خلاصه امروز و وضعیت کمدها','فهرست بدهکاران و منقضی‌ها','تحلیل درآمد و بیمه ۳۰ روز گذشته','وضعیت آخرین بکاپ','شلوغ‌ترین ساعت باشگاه','کمد ۱۲ دست کیست؟'];
const AI_QUICK=[
  ['خلاصه امروز','خلاصه امروز'],
  ['بدهکاران','بدهکاران'],
  ['صندوق امروز','صندوق امروز'],
  ['سلامت بردها','سلامت بردها']
];
const AI_WELCOME='<p>درباره کمدها، اعضا، بدهی‌ها، درآمد، بیمه یا بکاپ بپرسید. جواب‌ها از همین داده‌های باشگاه حساب می‌شود.</p>';
const AI_PROV={offline:'آفلاین داخلی',openai:'OpenAI',anthropic:'Anthropic',gemini:'Google Gemini',openrouter:'OpenRouter',custom:'سازگار با OpenAI'};
const AI_PROV_META={
  offline:['محلی بدون کلید','پاسخ فوری از داده‌های باشگاه'],
  openai:['GPT-4o / o3','نیازمند کلید API'],
  anthropic:['Claude','نیازمند کلید API'],
  gemini:['Gemini 2.5','پیشنهادی برای سرعت'],
  openrouter:['چندمدلی','دسترسی به مدل‌های متنوع'],
  custom:['Endpoint دلخواه','سرور محلی یا سازگار با OpenAI']
};

const AI_VIEW={
  chat:()=>{
    const fold=store.get('aiSideFold',false);
    return`<div class="asst${fold?' side-fold':''}">
      <section class="sheet chat ai-chat">
        ${part('ai-head')}
        ${part('ai-log','chat-l')}
        <div class="ai-quick" role="group" aria-label="میانبرهای سریع">${AI_QUICK.map(([label,q])=>`<button type="button" class="ai-chip" data-act="ask" data-v="${esc(q)}">${label}</button>`).join('')}</div>
        <form data-submit="ai-send"><label class="sr" for="ai-q">پرسش شما</label><input class="inp" id="ai-q" autocomplete="off" placeholder="مثلاً: کمد ۲۴ دست کیست؟">${btn('پرسیدن','',{k:'pri',i:'send',submit:true})}</form>
      </section>
      <aside class="ai-side" aria-label="پرسش‌های آماده و فرمان‌های عملیاتی">
        <header class="ai-side-h">
          <div class="ai-side-t"><span class="hw-led on"></span><h2>پرسش‌های آماده</h2></div>
          <button type="button" class="ai-side-btn" data-act="ai-side-toggle" title="جمع کردن پنل کناری" aria-label="جمع کردن پنل کناری">${ic('left')}</button>
        </header>
        <div class="ai-side-b">
          <div class="asks">${ASKS.map(q=>`<button type="button" data-act="ask" data-v="${esc(q)}">${esc(q)}</button>`).join('')}</div>
          ${renderSlot('assistant.sidebar')}
          ${part('ai-mode')}
        </div>
      </aside>
      <button type="button" class="ai-side-tab" data-act="ai-side-toggle" title="باز کردن پنل پرسش‌های آماده" aria-label="باز کردن پنل پرسش‌های آماده">${ic('right')}</button>
    </div>`;
  },
  key:()=>part('ai-key','sheet ai-key-sheet'),
  mcp:()=>part('mcp','ai-mcp-wrap')
};

PAGES.assistant={t:'دستیار',
  init(){
    if(!AI_VIEW[ui.sub])ui.sub='chat';
    if(!ui.ai.msgs.length)ui.ai.msgs.push({r:'ai',h:AI_WELCOME});
    if(ui.key&&!ui.key._synced){
      ui.key.provider=(db.ai&&db.ai.provider)||'offline';
      ui.key.model=(db.ai&&db.ai.model)||'';
      ui.key._synced=true;
    }
  },
  html:()=>`<div class="page"><header class="head"><h1>دستیار</h1></header><nav class="tabs" aria-label="بخش‌های دستیار">${AI_TABS.map(([k,t])=>`<a href="#/assistant/${k}"${ui.sub===k?' aria-current="page"':''}>${t}</a>`).join('')}</nav>${AI_VIEW[ui.sub]()}</div>`};

PARTS['ai-head']=()=>{
  const a=db.ai||{},off=!a.provider||a.provider==='offline';
  const label=off?'حالت آفلاین داخلی':(AI_PROV[a.provider]||a.provider)+(a.model?` · ${a.model}`:'');
  return`<header class="ai-chat-h">
    <div class="ai-chat-st"><span class="hw-led on"></span><b>دستیار هوشمند آلفا</b><span class="ai-pill">${esc(label)}</span></div>
    <div class="ai-chat-acts">
      ${btn('چت جدید','ai-clear',{i:'refresh',k:'sm ai-hbtn',title:'شروع گفت‌وگوی تازه'})}
    </div>
  </header>`;
};

PARTS['ai-log']=()=>ui.ai.msgs.map((m,idx)=>m.r==='ai'
  ?`<div class="msg ai"><div class="msg-body">${m.h}</div><div class="msg-f"><button type="button" class="msg-copy" data-act="ai-copy" data-idx="${idx}" title="کپی متن پاسخ">${ic('copy')}<span>کپی</span></button></div></div>`
  :`<div class="msg me"><div class="msg-body">${m.h}</div></div>`).join('')
  +(ui.ai.busy?'<div class="msg ai"><span class="dots" role="status" aria-label="در حال آماده کردن جواب"><i></i><i></i><i></i></span></div>':'');

PARTS['ai-mode']=()=>`<p class="ai-mode-line"><span class="hw-led on"></span><span>${db.ai.provider==='offline'?'حالت آفلاین داخلی':'سرویس: '+esc(AI_PROV[db.ai.provider]||db.ai.provider)}</span></p>`;

const mTable=(h,r)=>`<div class="tw"><table class="tbl"><thead><tr>${h.map(x=>`<th scope="col">${x}</th>`).join('')}</tr></thead><tbody>${r.map(x=>`<tr>${x.map(c=>`<td>${c}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`;
const mLink=m=>m?`<button type="button" class="link" data-act="file" data-id="${m.id}">${esc(full(m))}</button>`:'عضو ناشناس';
const _aiHandlers=[];

function answer(q){
  const n=norm(q),has=(...w)=>w.some(x=>n.includes(norm(x))),s=stats(),L=n.match(/کمد (?:شماره )?(\d{1,2})(?!\d)/);
  for(const fn of _aiHandlers){try{const r=fn(q,n,{has,s,mTable,mLink});if(r)return r}catch(e){console.error('[ClubOS:ai-handler]',e)}}
  if(L&&+L[1]>0&&+L[1]<85){
    const k=lk(+L[1]),st=lstate(k),v=k.visit?V(k.visit):null,m=v?M(v.m):k.vip?M(k.vip):null;
    return`<p>کمد ${fa(k.no)} ${v?`دست ${mLink(m)} است، از ساعت ${tm(v.in)} یعنی ${durL(now()-v.in)}.`:st==='vip'?`برای ${mLink(m)} رزرو است و الان خالی است.`:st==='off'?`از سرویس خارج است${k.note?`: ${esc(k.note)}`:''}.`:'آزاد است.'}</p>${v?`<div class="row mid">${btn('باز کردن قفل','open',{k:'sm',i:'unlock',d:{no:k.no}})}${btn('ثبت خروج','out',{k:'sm',i:'out',d:{v:v.id}})}</div>`:''}`;
  }
  if(has('بکاپ','پشتیبان')){const b=db.backups[0],bad=db.backups.filter(x=>!x.ok).length;if(!b)return`<p>هنوز بکاپی ثبت نشده است.</p><div class="row mid">${btn('تهیه بکاپ فوری','backup-now',{k:'sm',i:'db'})}<a class="btn sm quiet" href="#/settings/backup">تاریخچه بکاپ‌ها</a></div>`;return`<p>آخرین بکاپ ${agoD(b.ts)} ساعت ${tm(b.ts)} گرفته شده، ${dec(b.mb)} مگابایت است و امضای آن ${b.ok?'تایید شده':'هنوز بررسی نشده'}.${bad?` ${fa(bad)} بکاپ قدیمی‌تر هنوز آزمون سلامت نشده است.`:''}</p><div class="row mid">${btn('تهیه بکاپ فوری','backup-now',{k:'sm',i:'db'})}<a class="btn sm quiet" href="#/settings/backup">تاریخچه بکاپ‌ها</a></div>`}
  if(has('بدهکار','بدهی','منقضی')){
    const d=db.members.filter(m=>m.debt).sort((a,b)=>b.debt-a.debt),x=db.members.filter(m=>mst(m)==='expired'&&now()-m.end<14*DAY).sort((a,b)=>b.end-a.end);
    return`<p>${fa(d.length)} نفر در مجموع ${toman(sum(d,m=>m.debt))} بدهی دارند. بیشترین‌ها:</p>${mTable(['نام','موبایل','بدهی'],d.slice(0,6).map(m=>[mLink(m),fa(m.phone),num(m.debt)]))}<p>اشتراک ${fa(x.length)} نفر در دو هفته گذشته تمام شده و هنوز تمدید نکرده‌اند.</p>${x.length?mTable(['نام','پایان اشتراک'],x.slice(0,5).map(m=>[mLink(m),dLong(m.end)])):''}<div class="row mid">${btn('همه بدهکاران','see',{k:'sm',d:{r:'members',f:'debt'}})}${btn('همه منقضی‌ها','see',{k:'sm',d:{r:'members',f:'expired'}})}</div>`;
  }
  if(has('اوج','شلوغ')){const h={};db.visits.forEach(v=>{const k=new Date(v.in).getHours();h[k]=(h[k]||0)+1});const t=Object.entries(h).sort((a,b)=>b[1]-a[1]);if(!t.length)return'<p>هنوز ورودی ثبت نشده است تا ساعت شلوغی محاسبه شود.</p>';return`<p>امروز شلوغ‌ترین ساعت ${fa(t[0][0])} تا ${fa(+t[0][0]+1)} با ${fa(t[0][1])} ورود بوده${t[1]?` و بعد از آن ساعت ${fa(t[1][0])} با ${fa(t[1][1])} ورود`:''}.</p><div><a class="btn sm" href="#/finance">نقشه هفتگی ساعات اوج</a></div>`}
  if(has('درآمد','بیمه','دریافتی','فروش','30 روز')){
    const a=sod(now()-30*DAY),p=paysIn(a,now()),pr=paysIn(sod(a-30*DAY),a-1),t=sum(p,x=>x.paid),t0=sum(pr,x=>x.paid),by=byMethod(p),top=Object.entries(by).sort((x,y)=>y[1]-x[1])[0],al=db.members.filter(alive),i=al.filter(insOk).length,ins=sum(p,x=>x.ins),ch=t0?Math.round((t-t0)/t0*100):0;
    return`<p>در ۳۰ روز گذشته ${toman(t)} از ${fa(p.length)} پرداخت دریافت شده؛ ${ch?`${pct(Math.abs(ch))} ${ch>0?'بیشتر':'کمتر'} از ۳۰ روز قبل از آن`:'برابر ۳۰ روز قبل'}.${t?` بیشترین سهم با ${PAY[top[0]][0]} است، ${pct(top[1]/t*100)}.`:''}</p><p>${toman(ins)} از این مبلغ بابت بیمه بوده است. ${pct(al.length?i/al.length*100:0)} اعضای فعال بیمه معتبر دارند و ${fa(al.length-i)} نفر ندارند.</p><div class="row mid"><a class="btn sm" href="#/finance">نمودار درآمد</a>${btn('اعضای بدون بیمه','see',{k:'sm',d:{r:'members',f:'noins'}})}</div>`;
  }
  const f=db.members.filter(m=>n.includes(norm(full(m)))),w=f.length?f:db.members.filter(m=>n.split(' ').includes(norm(m.last)));
  if(w.length)return`<p>${w.length>1?`${fa(w.length)} عضو با این نام هست:`:'این عضو پیدا شد:'}</p>${mTable(['نام','وضعیت','جلسه مانده','بدهی'],w.slice(0,6).map(m=>[mLink(m),MST[mst(m)][0]+(openVisit(m.id)?'، در سالن':''),fa(left(m)),m.debt?num(m.debt):'ندارد']))}`;
  if(has('خلاصه','امروز','کمد','سالن','حاضر','تردد')){
    const c=dayCash(sod(now())),l=lateVisits();
    return`<p>امروز ${fa(s.today)} ورود ثبت شده و ${fa(s.inside)} نفر هنوز در سالن‌اند. ${fa(s.used)} کمد از ۸۴ پر است، ${fa(s.c.free)} کمد آزاد، ${fa(s.c.vip)} رزرو VIP و ${fa(s.c.off)} کمد خارج از سرویس است.</p><p>دریافتی امروز ${toman(c.received)} است${c.refunds?` و ${toman(c.refunds)} استرداد شده`:''}.</p>${l.length?`<p>${fa(l.length)} کمد بیش از ${fa(db.set.lateHours)} ساعت پر مانده:</p>${mTable(['کمد','نام','مدت'],l.map(v=>[plate(v.l,'late'),mLink(M(v.m)),durL(now()-v.in)]))}<div>${btn('خروج گروهی','late-dlg',{k:'sm',i:'out'})}</div>`:''}`;
  }
  return'<p>این را از داده‌های باشگاه نتوانستم جواب بدهم. درباره یک کمد (مثلاً «کمد ۱۲»)، نام یک عضو، بدهکاران، درآمد ۳۰ روزه، ساعات شلوغی یا آخرین بکاپ بپرسید.</p>';
}

const aiPaint=()=>{paint('ai-log');const l=$('.chat-l');if(l)l.scrollTop=l.scrollHeight};
async function ask(q){
  q=q.trim();if(!q||ui.ai.busy)return;
  ui.ai.msgs.push({r:'me',h:esc(q)});ui.ai.busy=true;aiPaint();let h;
  if(Core.live&&db.ai.provider!=='offline'){
    try{const r=await Core.send('ai.ask',{q});h=`<p>${esc(r.text||'جوابی از سرویس نرسید.')}</p>`}
    catch(e){h=`<p class="note c-late">${esc(e.message)}. سرویس و کلید را در زبانه «سرویس و کلید» بررسی کنید.</p>`}
  }else{await wait(380);try{h=answer(q)}catch(e){console.error(e);h='<p class="note c-late">حساب کردن این جواب با خطا روبه‌رو شد. پرسش را ساده‌تر بنویسید.</p>'}}
  ui.ai.busy=false;ui.ai.msgs.push({r:'ai',h});aiPaint();
}

function htmlToCleanText(html){
  const tmp=document.createElement('div');
  tmp.innerHTML=String(html||'');
  tmp.querySelectorAll('button').forEach(b=>b.remove());
  return (tmp.innerText||tmp.textContent||'').replace(/\n{3,}/g,'\n\n').trim();
}

/* ---------- سرویس و کلید API: کارت‌های لمسی + تست اتصال ---------- */
PARTS['ai-key']=()=>{
  const k=ui.key,a=db.ai,on=a.provider!=='offline',ts=ui.ai.test||null;
  const provOrder=['offline','openai','anthropic','gemini','openrouter','custom'];
  const cards=provOrder.filter(p=>p in AI_PROV).map(p=>{
    const selOn=k.provider===p,[badge,desc]=AI_PROV_META[p]||['',''];
    return`<button type="button" role="radio" aria-checked="${selOn}" class="ai-pcard${selOn?' is-sel':''}" data-act="ai-prov" data-v="${p}">
      <span class="ai-pled" aria-hidden="true"></span>
      <div class="ai-ptop"><b>${esc(AI_PROV[p])}</b><span class="ai-pbadge">${esc(badge)}</span></div>
      <small>${esc(desc)}</small>
    </button>`;
  }).join('');

  const statusHtml=ts
    ?`<div class="ai-test-res ${ts.busy?'is-busy':ts.ok?'is-ok':'is-err'}" role="status">
        <span class="hw-led ${ts.busy?'on':ts.ok?'on':'off'}"></span>
        <span>${esc(ts.msg)}</span>
        ${ts.ms!=null?`<b class="ltr">${fa(ts.ms)} ms</b>`:''}
      </div>`
    :'';

  return`<header><h2>سرویس و کلید API</h2>${tag(on?AI_PROV[a.provider]||a.provider:'آفلاین داخلی',on?'free':'vip')}</header>
  <div class="stack" style="gap:16px">
    <p class="note ${on?'c-free':''}">${on?`سرویس فعال: <b>${esc(AI_PROV[a.provider]||a.provider)}</b> · مدل <span class="code">${esc(a.model||'پیش‌فرض')}</span>${a.mask?` · کلید <span class="code">${esc(a.mask)}</span>`:' · بدون کلید ذخیره‌شده'}`:'الان حالت آفلاین داخلی فعال است و بدون نیاز به اینترنت و کلید کار می‌کند.'}</p>
    <div class="ai-pgrid" role="radiogroup" aria-label="انتخاب سرویس هوش مصنوعی">${cards}</div>
    ${k.provider==='offline'?'':`<div class="g2">${inp('نام مدل','key.model',{type:'ltr',ph:'مثلاً gemini-2.5-flash یا gpt-4o-mini'})}${inp('کلید API','key.value',{type:'ltr',pass:true,ph:'sk-...'})}</div>`}
    <div class="row mid" style="flex-wrap:wrap;gap:8px">
      ${btn(k.provider==='offline'?'استفاده از حالت آفلاین':'ذخیره امن کلید','key-save',{k:'pri',i:'key'})}
      ${btn(ts&&ts.busy?'در حال تست...':'تست اتصال سرویس','ai-test',{k:'sm',i:'play',off:!!(ts&&ts.busy)})}
      ${on?btn('حذف کلید','key-drop',{k:'quiet bad',i:'trash'}):''}
    </div>
    ${statusHtml}
  </div>`;
};

/* ---------- MCP: ۱۲ ابزار، در حالت زنده با JSON-RPC و در پیش‌نمایش با همین داده‌ها ---------- */
const memJ=m=>({id:m.id,name:full(m),phone:m.phone,status:mst(m),sessions_left:left(m),expires:J(m.end).map(p2).join('-'),debt:m.debt});
const lockJ=L=>{const v=L&&L.visit?V(L.visit):null;return{no:L.no,state:lstate(L),member:v?full(M(v.m)):L.vip?full(M(L.vip)):null,board:bno(L.no),port:port(L.no)}};
const TOOLS=[
  ['get_today_summary','خلاصه امروز: تردد، حاضران، کمدها و دریافتی',()=>{const s=stats(),c=dayCash(sod(now()));return{date:J(now()).map(p2).join('-'),visits:s.today,inside:s.inside,lockers:s.c,received:c.received,refunds:c.refunds}}],
  ['list_lockers','وضعیت ۸۴ کمد؛ اینجا شش کمد اول',()=>({total:84,items:db.lockers.slice(0,6).map(lockJ)})],
  ['get_locker','وضعیت یک کمد؛ کمد انتخاب‌شده روی دیوار',()=>lockJ(lk(ui.wall.sel||1))],
  ['open_locker','باز کردن قفل کمد انتخاب‌شده روی دیوار',()=>{const no=ui.wall.sel||1;run('locker.open',{no});return{requested:no,board:bno(no),port:port(no)}}],
  ['release_locker','آزادسازی کمد؛ آزمون فقط بررسی می‌کند و خروج نمی‌زند',()=>{const L=lk(ui.wall.sel||1);return{dry_run:true,no:L.no,can_release:!!L.visit}}],
  ['search_members','جست‌وجوی عضو؛ نمونه با «رضایی»',()=>({query:'رضایی',items:db.members.filter(m=>m.last==='رضایی').slice(0,4).map(memJ)})],
  ['get_member','پرونده یک عضو؛ آخرین عضو ثبت‌شده',()=>memJ(db.members[db.members.length-1])],
  ['list_debtors','بدهکاران به ترتیب مبلغ',()=>{const d=db.members.filter(m=>m.debt).sort((a,b)=>b.debt-a.debt);return{count:d.length,total:sum(d,m=>m.debt),items:d.slice(0,4).map(memJ)}}],
  ['list_expired','اشتراک‌های تمام‌شده',()=>{const d=db.members.filter(m=>mst(m)==='expired');return{count:d.length,items:d.slice(0,4).map(memJ)}}],
  ['revenue_report','دریافتی ۳۰ روز گذشته به تفکیک روش',()=>{const p=paysIn(sod(now()-30*DAY),now());return{days:30,count:p.length,received:sum(p,x=>x.paid),by_method:byMethod(p),agreements:sum(p,x=>x.deal)}}],
  ['hardware_status','وضعیت بردها و دستگاه‌ها',()=>({mock:db.mock,boards:db.boards.map(b=>({ip:b.ip,online:b.online,ms:b.ms})),devices:db.devices.length})],
  ['backup_status','آخرین بکاپ و امضای آن',()=>{const b=db.backups[0];return b?{file:bakName(b),size_mb:b.mb,verified:!!b.ok,sha256:b.sum}:{file:null,size_mb:0,verified:false,sha256:''}}]
];

async function mcpCall(method,params){
  const c=new AbortController(),tmr=setTimeout(()=>c.abort(),8000);
  try{
    const r=await fetch(Core.base+MANIFEST.api.mcp,{method:'POST',signal:c.signal,headers:{'Content-Type':'application/json',Accept:'application/json, text/event-stream'},body:JSON.stringify({jsonrpc:'2.0',id:Date.now(),method,params})});
    if(!r.ok)throw Error(`سرور MCP خطای ${fa(r.status)} برگرداند`);
    const t=(await r.text()).trim(),raw=t.startsWith('{')?t:(t.split('\n').find(l=>l.startsWith('data:'))||'data:{}').slice(5);
    let j;try{j=JSON.parse(raw)}catch{throw Error('پاسخ سرور MCP قابل خواندن نیست')}
    if(j.error)throw Error(j.error.message);return j.result;
  }catch(e){throw e.name==='AbortError'?Error('سرور MCP در زمان مقرر پاسخ نداد'):e}
  finally{clearTimeout(tmr)}
}

PARTS.mcp=()=>{
  const url=Core.base+MANIFEST.api.mcp,cfg=JSON.stringify({mcpServers:{clubos:{url}}},null,2);
  const activeTool=ui.mcp.open,activeOut=activeTool?ui.mcp.out[activeTool]:null;
  return`<section class="sheet fin-cab mcp-cab">
    <header>
      <div class="mcp-cab-t"><span class="hw-led ${Core.live?'on':'off'}"></span><h2>سرور محلی MCP</h2></div>
      <span class="mcp-st ${Core.live?'is-on':'is-sim'}">${Core.live?'آنلاین · آماده اتصال':'پیش‌نمایش آفلاین'}</span>
    </header>
    <div class="mcp-url-row">
      <span class="mcp-lbl">نشانی سرور</span>
      <code class="mcp-url ltr">${esc(url)}</code>
      ${btn('کپی نشانی','copy',{i:'copy',k:'sm mcp-cbtn',d:{v:url,t:'نشانی سرور کپی شد'}})}
    </div>
    <div class="mcp-cfg-box">
      <div class="mcp-cfg-h"><span>کد اتصال JSON</span>${btn('کپی کد اتصال','copy',{i:'copy',k:'sm mcp-cbtn',d:{v:cfg,t:'کد اتصال کپی شد'}})}</div>
      <pre class="mcp-pre ltr">${esc(cfg)}</pre>
    </div>
  </section>
  ${activeOut?`<section class="mcp-term" aria-label="خروجی ابزار MCP">
    <header class="mcp-term-h">
      <div class="mcp-term-t"><span class="hw-led on"></span><span>خروجی ابزار</span><code class="ltr">${esc(activeTool)}</code></div>
      <div class="row mid" style="gap:6px">
        ${btn('کپی خروجی','mcp-copy',{i:'copy',k:'sm mcp-cbtn'})}
        <button type="button" class="hw-tf" data-act="mcp-close" title="بستن خروجی">✕</button>
      </div>
    </header>
    <pre class="mcp-term-pre ltr" tabindex="0">${esc(activeOut)}</pre>
  </section>`:''}
  <section class="sheet mcp-tools-sheet">
    <header><h2>ابزارهای آماده MCP</h2><span class="mut">${fa(TOOLS.length)} ابزار</span></header>
    <div class="mcp-grid">${TOOLS.map(([n,t])=>{
      const isCur=activeTool===n;
      return`<article class="mcp-card${isCur?' is-active':''}">
        <div class="mcp-card-top"><code class="code ltr">${esc(n)}</code><button type="button" class="btn sm ${isCur?'pri':''} mcp-run" data-act="tool" data-id="${esc(n)}">▶ اجرا</button></div>
        <p>${esc(t)}</p>
      </article>`;
    }).join('')}</div>
  </section>`;
};

Object.assign(ACTS,{
  ask:d=>ask(d.v),
  'ai-send':()=>{const e=$('#ai-q'),q=e.value;e.value='';ask(q)},
  'ai-clear':()=>{ui.ai.msgs=[{r:'ai',h:AI_WELCOME}];ui.ai.busy=false;aiPaint();toast('گفت‌وگوی جدید شروع شد')},
  'ai-copy':async d=>{
    const m=ui.ai.msgs[+d.idx];if(!m)return;
    const txt=htmlToCleanText(m.h);
    try{await navigator.clipboard.writeText(txt);toast('پاسخ کپی شد')}
    catch{toast('مرورگر اجازه کپی نداد','err')}
  },
  'ai-side-toggle':()=>{
    const next=!store.get('aiSideFold',false);
    store.set('aiSideFold',next);
    const wrap=$('.asst');if(wrap)wrap.classList.toggle('side-fold',next);
    paint('ai-head');
  },
  'ai-prov':d=>{ui.key.provider=d.v;ui.ai.test=null;paint('ai-key')},
  'ai-test':async()=>{
    const prov=ui.key.provider||'offline';
    if(prov==='offline'){
      ui.ai.test={ok:true,busy:false,ms:0,msg:'موتور آفلاین داخلی آماده پاسخ‌گویی است'};
      paint('ai-key');
      return;
    }
    if(!Core.live){
      ui.ai.test={ok:false,busy:false,ms:null,msg:'هسته محلی متصل نیست؛ برای تست سرویس آنلاین ابتدا برنامه را روی هسته محلی اجرا کنید'};
      paint('ai-key');
      return;
    }
    ui.ai.test={ok:true,busy:true,ms:null,msg:'در حال ارسال درخواست تست به سرویس...'};
    paint('ai-key');
    const t0=performance.now();
    try{
      const r=await Core.send('ai.ask',{q:'ping'});
      const ms=Math.max(1,Math.round(performance.now()-t0));
      if(r&&r.ok===false)throw Error(r.message||r.error||'پاسخ نامعتبر از سرویس');
      ui.ai.test={ok:true,busy:false,ms,msg:`اتصال به ${AI_PROV[prov]||prov} موفق بود`};
    }catch(e){
      const ms=Math.max(1,Math.round(performance.now()-t0));
      ui.ai.test={ok:false,busy:false,ms,msg:e&&e.message?e.message:'خطا در برقراری ارتباط با سرویس'};
    }
    paint('ai-key');
  },
  'key-save':()=>{const k=ui.key;if(k.provider==='offline'){k.value='';ui.ai.test=null;return run('ai.drop',{}).then(()=>paint('ai-key','ai-head','ai-mode'))}if(k.value.trim().length<8)return toast('کلید API را کامل وارد کنید','err');const v=k.value.trim();run('ai.save',{provider:k.provider,model:k.model.trim(),mask:v.slice(0,3)+'...'+v.slice(-4),key:Core.live?v:undefined}).then(r=>{if(r){k.value='';ui.ai.test=null;paint('ai-key','ai-head','ai-mode')}})},
  'key-drop':()=>run('ai.drop',{}).then(()=>{ui.key.provider='offline';ui.ai.test=null;paint('ai-key','ai-head','ai-mode')}),
  tool:async d=>{
    const t=TOOLS.find(x=>x[0]===d.id);if(!t)return;
    const args=(d.id==='get_locker'||d.id==='open_locker'||d.id==='release_locker')?{no:ui.wall.sel||1}:{};
    let o;try{
      o=Core.live?await mcpCall('tools/call',{name:d.id,arguments:args}):t[2]();
      if(o&&Array.isArray(o.content)&&o.content[0]&&typeof o.content[0].text==='string'){
        try{o=JSON.parse(o.content[0].text)}catch{}
      }
    }catch(e){o={error:e.message}}
    ui.mcp.out[d.id]=JSON.stringify(o,null,2);ui.mcp.open=d.id;paint('mcp');
    const term=$('.mcp-term');if(term)term.scrollIntoView({behavior:'smooth',block:'nearest'});
  },
  'mcp-copy':async()=>{
    const out=ui.mcp.open&&ui.mcp.out[ui.mcp.open];if(!out)return;
    try{await navigator.clipboard.writeText(out);toast('خروجی ابزار کپی شد')}
    catch{toast('مرورگر اجازه کپی نداد','err')}
  },
  'mcp-close':()=>{ui.mcp.open=null;paint('mcp')}
});
