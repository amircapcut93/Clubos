'use strict';
/* ==========================================================================
   core: ابزارهای پایه، تاریخ شمسی، اجزای رابط، رسم ایزوله بخش‌ها، هسته محلی
   ========================================================================== */
const $=(s,r=document)=>r.querySelector(s),$$=(s,r=document)=>[...r.querySelectorAll(s)];
const MIN=6e4,HOUR=36e5,DAY=864e5,wait=ms=>new Promise(r=>setTimeout(r,ms));
const MANIFEST=JSON.parse($('#clubos-ui-manifest').textContent);
const store={
  get(k,d){try{const v=localStorage.getItem('clubos.'+k);return v===null?d:JSON.parse(v)}catch{return d}},
  set(k,v){try{localStorage.setItem('clubos.'+k,JSON.stringify(v))}catch{}}
};

/* ---------- متن و عدد ---------- */
const FA='۰۱۲۳۴۵۶۷۸۹',AR='٠١٢٣٤٥٦٧٨٩';
const esc=s=>String(s==null?'':s).replace(/[&<>"']/g,c=>'&#'+c.charCodeAt(0)+';');
const fa=v=>String(v).replace(/\d/g,d=>FA[+d]);
const en=v=>String(v==null?'':v).replace(/[۰-۹]/g,d=>FA.indexOf(d)).replace(/[٠-٩]/g,d=>AR.indexOf(d));
const p2=n=>String(n).padStart(2,'0');
const num=n=>{const r=Math.round(+n||0),s=fa(String(Math.abs(r)).replace(/\B(?=(\d{3})+$)/g,'٬'));return r<0?'\u200e\u2212'+s:s};
const toman=n=>num(n)+' تومان';
const dec=(n,d=1)=>fa(String(+(+n).toFixed(d)).replace('.','٫'));
const short=n=>{const a=Math.abs(n);return a>=1e9?dec(n/1e9,2)+' میلیارد':a>=1e6?dec(n/1e6,1)+' میلیون':a>=1e3?dec(n/1e3,0)+' هزار':num(n)};
const pct=n=>fa(Math.round(n||0))+'٪';
const sum=(a,f)=>a.reduce((s,x)=>s+(f?f(x):x),0);
const norm=s=>en(s).replace(/ي/g,'ی').replace(/ك/g,'ک').replace(/[أإآ]/g,'ا').replace(/[\u200b-\u200f]/g,'').replace(/\s+/g,' ').trim().toLowerCase();
const sorted=(a,k,d)=>a.slice().sort((x,y)=>{const p=k(x),q=k(y);return(typeof p==='string'?p.localeCompare(q,'fa'):p<q?-1:p>q?1:0)*d});
const nidOk=v=>{if(!/^\d{10}$/.test(v)||/^(\d)\1{9}$/.test(v))return false;const r=[...v.slice(0,9)].reduce((a,x,i)=>a+x*(10-i),0)%11;return +v[9]===(r<2?r:11-r)};

/* ---------- تاریخ شمسی ---------- */
const WD=['یکشنبه','دوشنبه','سه‌شنبه','چهارشنبه','پنجشنبه','جمعه','شنبه'];
const SAT=['شنبه','یکشنبه','دوشنبه','سه‌شنبه','چهارشنبه','پنجشنبه','جمعه'];
const JM=['فروردین','اردیبهشت','خرداد','تیر','مرداد','شهریور','مهر','آبان','آذر','دی','بهمن','اسفند'];
function g2j(gy,gm,gd){
  const c=[0,31,59,90,120,151,181,212,243,273,304,334],y=gm>2?gy+1:gy;
  let d=355666+365*gy+~~((y+3)/4)-~~((y+99)/100)+~~((y+399)/400)+gd+c[gm-1];
  let jy=-1595+33*~~(d/12053);d%=12053;jy+=4*~~(d/1461);d%=1461;
  if(d>365){jy+=~~((d-1)/365);d=(d-1)%365}
  return d<186?[jy,1+~~(d/31),1+d%31]:[jy,7+~~((d-186)/30),1+(d-186)%30];
}
function j2g(jy,jm,jd){
  jy+=1595;
  let d=-355668+365*jy+~~(jy/33)*8+~~((jy%33+3)/4)+jd+(jm<7?(jm-1)*31:(jm-7)*30+186);
  let gy=400*~~(d/146097);d%=146097;
  if(d>36524){gy+=100*~~(--d/36524);d%=36524;if(d>=365)d++}
  gy+=4*~~(d/1461);d%=1461;
  if(d>365){gy+=~~((d-1)/365);d=(d-1)%365}
  let gd=d+1,gm=0;
  const m=[0,31,(gy%4===0&&gy%100!==0)||gy%400===0?29:28,31,30,31,30,31,31,30,31,30,31];
  for(;gm<13&&gd>m[gm];gm++)gd-=m[gm];
  return[gy,gm,gd];
}
const J=ts=>{const d=new Date(ts);return g2j(d.getFullYear(),d.getMonth()+1,d.getDate())};
const jTs=(y,m,d,h=0,mi=0)=>{const[a,b,c]=j2g(y,m,d);return new Date(a,b-1,c,h,mi).getTime()};
const jLen=(y,m)=>m<7?31:m<12?30:Math.round((jTs(y+1,1,1)-jTs(y,12,1))/DAY);
const sod=ts=>new Date(ts).setHours(0,0,0,0);
const sat=ts=>(new Date(ts).getDay()+1)%7;
const tm=ts=>{if(!ts||!Number.isFinite(+ts))return'—';const d=new Date(ts);return fa(p2(d.getHours())+':'+p2(d.getMinutes()))};
const dShort=ts=>{if(!ts||!Number.isFinite(+ts))return'—';const[y,m,d]=J(ts);return fa(`${y}/${p2(m)}/${p2(d)}`)};
const dMid=ts=>{if(!ts||!Number.isFinite(+ts))return'—';const[y,m,d]=J(ts);return fa(d)+' '+JM[m-1]+(y!==J(now())[0]?' '+fa(y):'')};
const dLong=ts=>{if(!ts||!Number.isFinite(+ts))return'—';const[y,m,d]=J(ts);return`${WD[new Date(ts).getDay()]} ${fa(d)} ${JM[m-1]} ${fa(y)}`};
const durL=ms=>{const m=Math.max(0,Math.floor(ms/MIN)),h=Math.floor(m/60);return h?`${fa(h)} ساعت${m%60?` و ${fa(m%60)} دقیقه`:''}`:`${fa(m)} دقیقه`};
const durS=ms=>{const m=Math.max(0,Math.floor(ms/MIN));return fa(Math.floor(m/60)+':'+p2(m%60))};
const agoD=ts=>{const d=Math.round((sod(now())-sod(ts))/DAY);return d<=0?'امروز':d===1?'دیروز':fa(d)+' روز پیش'};

/* ---------- آیکن‌ها ---------- */
const IC={
  wall:'<rect x="3" y="3" width="18" height="18" rx="1.5"/><path d="M9 3v18M15 3v18M5.300 6.500h1.400M11.300 6.500h1.400M17.300 6.500h1.400M6.800 12.500v2.500M12.800 12.500v2.500M18.800 12.500v2.500"/>',
  traffic:'<path d="M4 8h14M14 4l4 4-4 4M20 16H6M10 12l-4 4 4 4"/>',
  users:'<circle cx="9" cy="8" r="3.500"/><path d="M2.500 20c.5-3.800 3.200-6 6.500-6s6 2.200 6.500 6M16 4.800a3.500 3.500 0 0 1 0 6.400M18 14.400c2 .8 3.200 2.700 3.500 5.600"/>',
  cash:'<rect x="2.500" y="6" width="19" height="12" rx="2"/><circle cx="12" cy="12" r="2.600"/><path d="M6 12h.01M18 12h.01"/>',
  chip:'<rect x="6" y="6" width="12" height="12" rx="2"/><path d="M9 2.500V6M15 2.500V6M9 18v3.500M15 18v3.500M2.500 9H6M2.500 15H6M18 9h3.500M18 15h3.500"/>',
  chat:'<path d="M4 5h16v11h-9l-5 4v-4H4z"/><path d="M8 9h8M8 12h5"/>',
  sliders:'<path d="M4 7h9M17 7h3M4 17h3M11 17h9"/><circle cx="15" cy="7" r="2"/><circle cx="9" cy="17" r="2"/>',
  search:'<circle cx="11" cy="11" r="6.500"/><path d="M20 20l-4.200-4.200"/>',
  plus:'<path d="M12 5v14M5 12h14"/>',minus:'<path d="M5 12h14"/>',
  userplus:'<circle cx="10" cy="8" r="3.500"/><path d="M3.500 20c.5-3.800 3.200-6 6.500-6 1.800 0 3.400.7 4.600 1.800M18 14v6M15 17h6"/>',
  unlock:'<rect x="5" y="11" width="14" height="9.500" rx="2"/><path d="M8 11V7.500a4 4 0 0 1 7.600-1.700"/>',
  lock:'<rect x="5" y="11" width="14" height="9.500" rx="2"/><path d="M8 11V7.500a4 4 0 0 1 8 0V11"/>',
  in:'<path d="M14 4h4.500A1.500 1.500 0 0 1 20 5.500v13a1.500 1.500 0 0 1-1.500 1.500H14M3.500 12H14M10 8l4 4-4 4"/>',
  out:'<path d="M10 4H5.500A1.500 1.500 0 0 0 4 5.500v13A1.500 1.500 0 0 0 5.500 20H10M9.500 12H20M16 8l4 4-4 4"/>',
  file:'<rect x="4" y="4" width="16" height="16" rx="2"/><circle cx="12" cy="10" r="2.400"/><path d="M7.500 17c.6-2.200 2.300-3.400 4.500-3.400s3.900 1.200 4.500 3.400"/>',
  ban:'<circle cx="12" cy="12" r="8.500"/><path d="M6 6l12 12"/>',
  check:'<path d="M4.500 12.500l5 5 10-11"/>',x:'<path d="M6 6l12 12M18 6L6 18"/>',
  refresh:'<path d="M20 11a8 8 0 0 0-14-4.500L3.500 9M3.500 4.500V9H8M4 13a8 8 0 0 0 14 4.500l2.500-2.500M20.500 19.500V15H16"/>',
  sun:'<circle cx="12" cy="12" r="4"/><path d="M12 2.500v2M12 19.500v2M2.500 12h2M19.500 12h2M5.300 5.300l1.400 1.400M17.300 17.300l1.400 1.400M5.300 18.700l1.400-1.400M17.300 6.700l1.400-1.400"/>',
  moon:'<path d="M20 14.200A8.300 8.300 0 0 1 9.800 4a8.300 8.300 0 1 0 10.200 10.200z"/>',
  down:'<path d="M12 4v11M7.500 11l4.500 4.500 4.500-4.500M4.500 20h15"/>',
  finger:'<path d="M6.200 18.400c.9-2 1.300-4 1.300-6.400a4.500 4.500 0 0 1 9 0c0 1.200-.1 2.400-.3 3.600M12 12c0 3.200-.6 6-1.900 8.600M15.400 19.400c-.2.600-.4 1.100-.7 1.600M3.800 15.200c.3-1 .4-2 .4-3.200a7.800 7.800 0 0 1 12.400-6.300M19.300 9.200c.3.900.5 1.800.5 2.800 0 1.700-.1 3.300-.4 4.900"/>',
  shield:'<path d="M12 3l7.500 2.600v5.600c0 4.600-3 7.900-7.500 9.800-4.500-1.900-7.500-5.200-7.500-9.800V5.600z"/><path d="M9 12l2.200 2.200 4-4.200"/>',
  star:'<path d="M12 3.500l2.600 5.400 5.900.8-4.300 4.100 1 5.900-5.200-2.800-5.200 2.800 1-5.900-4.300-4.100 5.900-.8z"/>',
  clock:'<circle cx="12" cy="12" r="8.500"/><path d="M12 7v5.200l3.400 2"/>',
  alert:'<path d="M12 4l9 16H3z"/><path d="M12 10v4.500M12 17.300v.01"/>',
  undo:'<path d="M9 14L4 9l5-5"/><path d="M4 9h10a6 6 0 0 1 0 12h-3"/>',
  cal:'<rect x="3.500" y="5" width="17" height="15.500" rx="2"/><path d="M3.500 10h17M8 3v4M16 3v4"/>',
  trash:'<path d="M4 7h16M9 7V4.500h6V7M6.500 7l.8 13h9.400l.8-13M10 11v5.500M14 11v5.500"/>',
  copy:'<rect x="8.500" y="8.500" width="12" height="12" rx="2"/><path d="M15.500 8.500v-3a2 2 0 0 0-2-2h-8a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h3"/>',
  play:'<path d="M7 4.500v15l12-7.500z"/>',
  usb:'<path d="M12 21V4M12 3l-2.500 3.500h5zM12 17l-5-3v-3M12 14.500l5-3V9"/><circle cx="7" cy="9.500" r="1.500"/><rect x="15.500" y="6" width="3" height="3"/>',
  wifi:'<path d="M3 9.500a13 13 0 0 1 18 0M6.200 13a8.300 8.300 0 0 1 11.600 0M9.300 16.300a4 4 0 0 1 5.400 0M12 19.500v.01"/>',
  db:'<ellipse cx="12" cy="6" rx="7.500" ry="3"/><path d="M4.500 6v12c0 1.700 3.400 3 7.500 3s7.500-1.300 7.500-3V6M4.500 12c0 1.700 3.400 3 7.500 3s7.500-1.300 7.500-3"/>',
  branch:'<circle cx="6.500" cy="5.500" r="2"/><circle cx="6.500" cy="18.500" r="2"/><circle cx="17.500" cy="8.500" r="2"/><path d="M6.500 7.500v9M17.500 10.500c0 4-5 4-8.700 6"/>',
  key:'<circle cx="8" cy="15.500" r="4"/><path d="M11 12.500L20 3.500M16.500 7l3 3M14 9.500l2 2"/>',
  server:'<rect x="3.500" y="4" width="17" height="7" rx="1.500"/><rect x="3.500" y="13" width="17" height="7" rx="1.500"/><path d="M7 7.500h.01M7 16.500h.01M11 7.500h6M11 16.500h6"/>',
  send:'<path d="M20.500 3.500l-17 7 7 3 3 7z"/><path d="M10.500 13.500l4.500-4.500"/>',
  card:'<rect x="3" y="5.500" width="18" height="13" rx="2"/><path d="M3 10h18M6.500 15h4"/>',
  transfer:'<path d="M4 9h14M14 5l4 4M20 15H6M10 19l-4-4"/>',
  deal:'<path d="M3 8.500l4-2 5 1.800 5-1.800 4 2v7l-3 1.200M3 15.500l4 1.200 4 2.300 7-2.300M12 8.300l-3.300 3.200c1 1.300 2.500 1.300 3.800.3l1.500-1.200 4 6"/>',
  msg:'<rect x="3.500" y="6" width="17" height="12" rx="1.500"/><path d="M4 7l8 6 8-6"/>',
  power:'<path d="M12 3v9M7 6.500a7.500 7.500 0 1 0 10 0"/>',
  scan:'<path d="M4 8V5.500A1.500 1.500 0 0 1 5.500 4H8M16 4h2.500A1.500 1.500 0 0 1 20 5.500V8M20 16v2.500a1.500 1.500 0 0 1-1.500 1.500H16M8 20H5.500A1.500 1.500 0 0 1 4 18.500V16M4 12h16"/>',
  paint:'<rect x="4" y="4" width="13" height="5.500" rx="1"/><path d="M17 6.500h3V12h-8v3M10.500 15h3v6h-3z"/>',
  print:'<path d="M7 9V3.500h10V9M7 17H4.500v-7h15v7H17M7 14h10v6.500H7z"/>'
};
const ic=(n,c='')=>`<svg class="i ${c}" viewBox="0 0 24 24" aria-hidden="true">${IC[n]||''}</svg>`;

/* ---------- وضعیت رابط ---------- */
const ui={
  route:'desk',sub:'',crash:null,
  wall:{filter:'all',dense:store.get('dense',false),sel:null,peek:false},open:new Set(),lateSel:new Set(),
  traffic:{q:'',f:'all',sort:{k:'in',d:-1}},
  members:{q:'',f:'all',sort:{k:'id',d:-1},page:0},
  join:null,file:null,enroll:null,
  fin:{range:'month',from:0,to:0},
  fees:{q:'',from:0,to:0,method:'',kind:'',ins:'',settle:'',sort:{k:'ts',d:-1},page:0},
  mix:{m:null,base:null,pos:60,disc:0,tax:0},refund:{sub:'',amount:null,why:'انصراف عضو',note:''},count:{v:null},
  hw:{busy:false,last:0},bio:{m:null,dev:'term',to:'usb',op:'push'},lcd:{a:'به آلفا فیتنس خوش آمدید',b:'سانس آقایان تا ۲۳',sec:8},
  ai:{q:'',busy:false,msgs:[]},key:{provider:'openai',model:'',value:''},mcp:{open:null,out:{}},
  draft:null,pkg:{title:'',price:null,weekly:3,parts:[]},slot:{day:0,start:'15:00',end:'16:30',title:'',g:'m'},
  up:{p:-1},backup2:store.get('backup2','D:\\ClubOS-Backup')
};
const prefs={sound:store.get('sound',true)};

/* ---------- اجزای تکراری ---------- */
const gp=p=>p.split('.').reduce((o,k)=>o==null?o:o[k],ui);
const sp=(p,v)=>{const a=p.split('.'),l=a.pop(),o=a.reduce((x,k)=>x[k],ui);o[l]=v;if(l!=='page'&&'page' in o)o.page=0};
const attrs=d=>Object.entries(d).map(([k,v])=>v==null?'':` data-${k}="${esc(v)}"`).join('');
const part=(id,cls='')=>`<div data-part="${id}"${cls?` class="${cls}"`:''}></div>`;
const btn=(t,act,o={})=>`<button type="${o.submit?'submit':'button'}" class="btn ${o.k||''}" data-act="${act}"${attrs(o.d||{})}${o.off?' disabled':''}${o.title?` title="${esc(o.title)}"${t?'':` aria-label="${esc(o.title)}"`}`:''}>${o.i?ic(o.i):''}${t?`<span>${t}</span>`:''}${o.h?`<kbd>${o.h}</kbd>`:''}</button>`;
const tag=(t,c)=>`<span class="tag c-${c}"><i class="ring"></i>${t}</span>`;
const plate=(no,st)=>`<span class="plate c-${st}">${fa(no)}</span>`;
const segs=(path,opts,paintIds,label)=>`<div class="seg" role="group" aria-label="${label}">${opts.map(([v,t,c,n,h])=>`<button type="button" data-act="set" data-p="${path}" data-v="${v}" data-paint="${paintIds}" aria-pressed="${String(gp(path))===String(v)}"${h?` title="${h}"`:''}>${c?`<i class="ring c-${c}"></i>`:''}${t}${n!=null?`<b>${fa(n)}</b>`:''}</button>`).join('')}</div>`;
const FMT={digits:v=>fa(v||''),money:v=>v==null||v===''?'':num(v),int:v=>fa(v==null?'':v)};
const fid=b=>'f-'+b.replace(/\./g,'-');
const inp=(label,bind,o={})=>{
  const t=o.type||'',v=gp(bind);
  return`<label class="fld ${o.err?'err':''} ${o.cls||''}"><span>${label}</span><input class="inp ${t?'num':''}" id="${fid(bind)}" type="${o.pass?'password':'text'}" data-bind="${bind}" data-type="${t}"${o.paint?` data-paint="${o.paint}"`:''}${o.max!=null?` data-max="${o.max}"`:''}${o.min!=null?` data-min="${o.min}"`:''} value="${esc(FMT[t]?FMT[t](v):v)}" placeholder="${esc(o.ph||'')}" autocomplete="off"${FMT[t]?' inputmode="numeric"':''}${o.err?' aria-invalid="true"':''}${o.off?' disabled':''}>${o.err?`<em>${o.err}</em>`:o.hint?`<small>${o.hint}</small>`:''}</label>`;
};
const sel=(label,bind,opts,o={})=>{const v=String(gp(bind)==null?'':gp(bind));return`<label class="fld ${o.cls||''}"><span>${label}</span><select class="inp" id="${fid(bind)}" data-bind="${bind}"${o.paint?` data-paint="${o.paint}"`:''}>${opts.map(([a,b])=>`<option value="${esc(a)}"${String(a)===v?' selected':''}>${b}</option>`).join('')}</select></label>`};
const sw=(label,bind,o={})=>`<label class="sw"><input type="checkbox" role="switch" id="${fid(bind)}" data-bind="${bind}" data-type="bool"${o.paint?` data-paint="${o.paint}"`:''}${gp(bind)?' checked':''}><span>${label}${o.sub?`<small>${o.sub}</small>`:''}</span></label>`;
const swAct=(label,act,on,o={})=>`<label class="sw"><input type="checkbox" role="switch" data-act="${act}"${attrs(o.d||{})}${on?' checked':''}><span>${label}${o.sub?`<small>${o.sub}</small>`:''}</span></label>`;
const stepper=(label,bind,min,max,paintIn,paintAll)=>{
  const b=(d,i,t)=>`<button type="button" data-act="step" data-p="${bind}" data-d="${d}" data-min="${min}" data-max="${max}" data-paint="${paintAll}" aria-label="${label}، ${t}">${ic(i)}</button>`;
  return`<div class="fld"><label for="${fid(bind)}">${label}</label><div class="step">${b(1,'plus','بیشتر')}<input class="inp num" id="${fid(bind)}" data-bind="${bind}" data-type="int" data-min="${min}" data-max="${max}" data-paint="${paintIn}" inputmode="numeric" autocomplete="off" value="${fa(gp(bind))}">${b(-1,'minus','کمتر')}</div></div>`;
};
const search=(bind,ph,paintIds)=>`<label class="find">${ic('search')}<span class="sr">${ph}</span><input class="inp" id="${fid(bind)}" type="search" data-bind="${bind}" data-paint="${paintIds}" value="${esc(gp(bind))}" placeholder="${ph}" autocomplete="off" spellcheck="false"></label>`;
const TABLE_PART={members:'members-table',traffic:'traffic-table',fees:'fees-table'};
const th=(root,k,label)=>{const s=ui[root].sort,on=s.k===k;return`<th scope="col" aria-sort="${on?(s.d>0?'ascending':'descending'):'none'}"><button type="button" data-act="sort" data-t="${root}" data-k="${k}">${label}<i class="ar ${on?(s.d>0?'up':'dn'):''}"></i></button></th>`};
const pager=(root,total,size)=>{const p=ui[root].page,last=Math.max(0,Math.ceil(total/size)-1);return total>size?`<div class="pager">${btn('قبلی','page',{k:'sm',d:{r:root,v:p-1},off:p<=0})}<span>${fa(p*size+1)} تا ${fa(Math.min(total,(p+1)*size))} از ${num(total)}</span>${btn('بعدی','page',{k:'sm',d:{r:root,v:p+1},off:p>=last})}</div>`:''};
const empty=(t,p,b='')=>`<div class="empty"><b>${t}</b><p>${p}</p>${b}</div>`;

/* ---------- موتور رسم: هر بخش جدا خطا می‌گیرد و جدا دوباره بار می‌شود ---------- */
const PAGES={},PARTS={};
const broken=(id,e)=>`<div class="broken" role="alert">${ic('alert')}<div><b>این بخش باز نشد</b><p>بقیه برنامه کار می‌کند. ${esc(e.message)}</p></div>${btn('بارگذاری دوباره این بخش','retry',{i:'refresh',k:'sm',d:{id}})}</div>`;
const sig=a=>a.id?'#'+CSS.escape(a.id):a.dataset&&a.dataset.act?`[data-act="${a.dataset.act}"]`+['p','v','no','id','k','d','m','r','slot'].filter(k=>a.dataset[k]!=null).map(k=>`[data-${k}="${CSS.escape(a.dataset[k])}"]`).join(''):null;
const errLog={n:0,t:0};
function reportErr(part,err){
  if(!Core.live)return;
  const nowMs=Date.now();if(nowMs-errLog.t>60000){errLog.t=nowMs;errLog.n=0}
  if(errLog.n>=10)return;errLog.n++;
  try{fetch(Core.base+'/api/ui/client-error',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({part:String(part||'ui'),route:ui.route+(ui.sub?'/'+ui.sub:''),message:String((err&&err.message)||err||'unknown'),stack:String((err&&err.stack)||'').slice(0,1500)})}).catch(()=>{})}catch{}
}
addEventListener('error',ev=>reportErr('window',ev.error||ev.message));
addEventListener('unhandledrejection',ev=>reportErr('promise',ev.reason));
function paintEl(el){
  const id=el.dataset.part,fn=PARTS[id];if(!fn)return;
  const a=document.activeElement;let keep=null;
  if(a&&a!==el&&el.contains(a)){const q=sig(a);if(q){keep={q};try{keep.s=a.selectionStart;keep.e=a.selectionEnd}catch{}}}
  const sc=$$('.tw,[data-keep]',el).map(x=>[x.scrollTop,x.scrollLeft]);
  try{
    if(ui.crash===id){ui.crash=null;throw Error('این خطا آزمایشی است.')}
    el.innerHTML=fn();
  }catch(e){console.error('[ClubOS] '+id,e);reportErr(id,e);el.innerHTML=broken(id,e);return}
  $$('[data-part]',el).forEach(c=>{if(c.parentElement.closest('[data-part]')===el)paintEl(c)});
  $$('.tw,[data-keep]',el).forEach((x,i)=>{if(sc[i]){x.scrollTop=sc[i][0];x.scrollLeft=sc[i][1]}});
  if(keep){const n=$(keep.q,el);if(n&&n!==document.activeElement){n.focus({preventScroll:true});if(keep.s!=null)try{n.setSelectionRange(keep.s,keep.e)}catch{}}}
}
const paint=(...ids)=>ids.forEach(id=>$$(`[data-part="${id}"]`).forEach(paintEl));
const refresh=()=>$$('[data-part]').forEach(el=>{if(el.isConnected&&!el.parentElement.closest('[data-part]'))paintEl(el)});

/* ---------- رویدادها: data-act برای کلیک، data-bind برای ورودی ---------- */
/* رسم دوباره بعد از تغییر فیلتر؛ جدول‌ها از بالا شروع می‌شوند */
const repaint=list=>{const ids=list.split(' ');paint(...ids);ids.forEach(id=>$$(`[data-part="${id}"] .tw.fit`).forEach(w=>{w.scrollTop=0}))};
const ACTS={
  set(d){sp(d.p,d.v);d.paint?repaint(d.paint):refresh()},
  step(d){sp(d.p,Math.min(+d.max,Math.max(+d.min,(+gp(d.p)||0)+(+d.d))));paint(...d.paint.split(' '))},
  sort(d){const s=ui[d.t].sort;if(s.k===d.k)s.d*=-1;else{s.k=d.k;s.d=1}repaint(TABLE_PART[d.t])},
  page(d){ui[d.r].page=+d.v;paint(TABLE_PART[d.r]);const w=$(`[data-part="${TABLE_PART[d.r]}"] .tw`);if(w)w.scrollTop=0},
  retry(d){if(d.id)paint(d.id);else mount();toast('بخش دوباره بارگذاری شد')},
  date(d,t){pickDate(t,gp(d.p),v=>{sp(d.p,v);paint(...d.paint.split(' '))})}
};
const setCaret=(el,val)=>{if(el.value===val)return;const tail=el.value.length-(el.selectionStart==null?el.value.length:el.selectionStart);el.value=val;const p=Math.max(0,val.length-tail);try{el.setSelectionRange(p,p)}catch{}};
function bindInput(el){
  const t=el.dataset.type;let v;
  if(t==='money'){const raw=en(el.value).replace(/\D/g,'').slice(0,12);v=raw===''?null:+raw;setCaret(el,v===null?'':num(v))}
  else if(t==='digits'){v=en(el.value).replace(/\D/g,'').slice(0,+(el.dataset.max||24));setCaret(el,fa(v))}
  else if(t==='int'){const raw=en(el.value).replace(/\D/g,'').slice(0,6);setCaret(el,fa(raw));v=Math.min(+(el.dataset.max||1e6),Math.max(+(el.dataset.min||0),+raw||0))}
  else if(t==='range'){v=+el.value;el.style.setProperty('--p',v+'%')}
  else if(t==='bool')v=el.checked;
  else v=el.value;
  sp(el.dataset.bind,v);
  if(el.dataset.paint)repaint(el.dataset.paint);
}
document.addEventListener('input',ev=>{const el=ev.target.closest&&ev.target.closest('[data-bind]');if(el)bindInput(el)});
document.addEventListener('change',ev=>{const d=ev.target.dataset;if(d&&d.type==='int'&&d.bind)ev.target.value=fa(gp(d.bind))});
document.addEventListener('click',ev=>{const t=ev.target.closest('[data-act]');if(!t||t.disabled)return;const f=ACTS[t.dataset.act];if(f)f(t.dataset,t,ev)});
document.addEventListener('submit',ev=>{ev.preventDefault();const f=ACTS[ev.target.dataset.submit];if(f)f(ev.target.dataset,ev.target,ev)});

/* ---------- گذرگاه رویداد (Event Bus) و نقاط تزریق رابط (Slots) ---------- */
const _ev=Object.create(null),_slots=Object.create(null);
function on(ev,fn){if(!ev||typeof fn!=='function')return()=>{};(_ev[ev]=_ev[ev]||[]).push(fn);return()=>off(ev,fn)}
function once(ev,fn){const w=d=>{off(ev,w);fn(d)};return on(ev,w)}
function off(ev,fn){const l=_ev[ev];if(!l)return;const i=l.indexOf(fn);if(i>=0)l.splice(i,1)}
function emit(ev,data){
  const runList=list=>{if(!list)return;list.slice().forEach(fn=>{try{fn(data,ev)}catch(e){console.error('[ClubOS:event:'+ev+']',e);reportErr('event:'+ev,e)}})};
  runList(_ev[ev]);if(ev!=='*')runList(_ev['*']);
}
function registerSlot(slot,idOrFn,fnOrOpts,opts){
  const id=typeof idOrFn==='string'?idOrFn:'slot-'+Math.random().toString(36).slice(2,8);
  const fn=typeof idOrFn==='function'?idOrFn:fnOrOpts;
  const o=(typeof idOrFn==='function'?fnOrOpts:opts)||{};
  if(!slot||typeof fn!=='function')return()=>{};
  const list=_slots[slot]=_slots[slot]||[];
  const item={id,fn,order:typeof o.order==='number'?o.order:100,roles:Array.isArray(o.roles)?o.roles:null};
  const idx=list.findIndex(x=>x.id===id);
  if(idx>=0)list[idx]=item;else list.push(item);
  list.sort((a,b)=>a.order-b.order);
  return()=>unregisterSlot(slot,id);
}
function unregisterSlot(slot,id){const l=_slots[slot];if(!l)return;const i=l.findIndex(x=>x.id===id);if(i>=0)l.splice(i,1)}
function renderSlot(slot,ctx){
  const l=_slots[slot];if(!l||!l.length)return'';
  const role=(typeof getRole==='function'?getRole():'manager');
  return l.map(item=>{
    if(item.roles&&!item.roles.includes(role))return'';
    try{return String(item.fn(ctx)||'')}
    catch(e){console.error('[ClubOS:slot:'+slot+':'+item.id+']',e);reportErr('slot:'+slot+':'+item.id,e);return''}
  }).join('');
}

/* ---------- هسته محلی: اگر پاسخ بدهد زنده، وگرنه پیش‌نمایش با داده آزمایشی ---------- */
const opTimeout=name=>name==='borna.sync'||name==='backup.make'||name==='backup.verify'?180000:name==='app.update'||name==='hw.scan'||name==='finger.touch'?15000:name==='locker.open'||name==='hw.relay'||name==='hw.gate'?12000:8000;
function safeLocalBase(raw){
  try{
    const u=new URL(String(raw||'').trim().replace(/\/+$/,''));
    if((u.protocol==='http:'||u.protocol==='https:')&&(u.hostname==='127.0.0.1'||u.hostname==='localhost'))return u.origin;
  }catch{}
  return null;
}
const Core={
  live:false,busy:false,wantLive:false,down:false,miss:0,pulling:null,retryTimer:0,esDelay:1000,rev:'',base:safeLocalBase(store.get('base',''))||safeLocalBase(location.origin)||MANIFEST.api.base,last:0,hash:'',es:null,esTimer:0,
  async req(method,path,body,ms){
    const c=new AbortController(),t=setTimeout(()=>c.abort(),ms||8000);
    try{
      const r=await fetch(this.base+path,{method,signal:c.signal,cache:'no-store',headers:body?{'Content-Type':'application/json'}:{},body:body?JSON.stringify(body):undefined});
      const tx=await r.text().catch(()=>'');
      if(!r.ok){
        let msg='';try{const j=JSON.parse(tx);msg=j.message||j.error||''}catch{}
        const err=Error(msg||`هسته محلی خطای ${fa(r.status)} برگرداند`);err.status=r.status;throw err;
      }
      return tx;
    }catch(e){throw e.name==='AbortError'?Error('هسته محلی در زمان مقرر پاسخ نداد'):e instanceof TypeError?Error('هسته محلی در دسترس نیست'):e}
    finally{clearTimeout(t)}
  },
  json(tx){try{return tx?JSON.parse(tx):{}}catch{throw Error('پاسخ هسته محلی قابل خواندن نیست')}},
  async send(name,p={}){
    const spec=MANIFEST.api.ops[name];if(!spec)throw Error(`مسیر «${name}» در مانیفست تعریف نشده است`);
    const[method,path]=spec.split(' ');
    const url=path.replace(/\{(\w+)\}/g,(_,k)=>{if(p[k]==null||p[k]==='')throw Error(`پارامتر «${k}» برای عملیات ${name} مشخص نیست`);return encodeURIComponent(p[k])});
    return this.json(await this.req(method,url,method==='GET'?null:p,opTimeout(name)));
  },
  pull(){
    if(this.pulling)return this.pulling;
    const p=(async()=>{
      const qs=this.rev?'?rev='+encodeURIComponent(this.rev):'';
      let tx;
      try{tx=await this.req('GET',MANIFEST.api.snapshot+qs,null,8000)}
      catch(e){if(e.status===404||e.status===405||e.status===501)tx=await this.req('GET',MANIFEST.api.fallbackSnapshot||'/api/bootstrap',null,8000);else throw e}
      this.last=Date.now();this.miss=0;
      if(this.down){this.down=false;this.listen();paint('status');toast('ارتباط با هسته دوباره برقرار شد')}
      if(tx===this.hash)return false;
      const j=this.json(tx);
      if(j&&j.same===true)return false;
      this.hash=tx;
      if(j&&j.rev!=null)this.rev=String(j.rev);
      Object.keys(db).forEach(k=>{if(k in j)db[k]=j[k]});
      if(Array.isArray(db.lockers))db.lockers.sort((a,b)=>a.no-b.no);
      emit('snapshot:updated',{live:true,rev:this.rev});
      return true;
    })().finally(()=>{if(this.pulling===p)this.pulling=null});
    return this.pulling=p;
  },
  async connect(quiet){
    if(this.busy)return;this.busy=true;paint('status');
    try{
      try{await this.req('GET',MANIFEST.api.health,null,1500)}
      catch(e){if(e.status===404||e.status===405||e.status===501)await this.req('GET',MANIFEST.api.fallbackHealth||'/api/v1/health',null,1500);else throw e}
      await this.pull();
      this.live=true;this.wantLive=true;this.down=false;this.miss=0;this.esDelay=1000;
      clearTimeout(this.retryTimer);this.retryTimer=0;
      this.listen();toast('به هسته محلی وصل شد');
    }catch(e){
      this.live=false;
      if(!quiet)toast(e.message+'؛ پیش‌نمایش ادامه دارد','err');
      if(this.wantLive)this.scheduleReconnect();
    }
    this.busy=false;refresh();
  },
  scheduleReconnect(){
    if(this.retryTimer||this.live||!this.wantLive)return;
    this.retryTimer=setTimeout(()=>{this.retryTimer=0;if(!this.live&&this.wantLive&&!document.hidden)this.connect(true);else if(this.wantLive)this.scheduleReconnect()},5000);
  },
  lost(){
    if(++this.miss===3){this.down=true;paint('status')}
    if(this.miss===3||this.miss%15===0)toast('ارتباط با هسته قطع است؛ تا وصل شدن دوباره هیچ عملیاتی ثبت نمی‌شود','err');
  },
  drop(why,manual=false){
    this.live=false;this.hash='';this.rev='';clearTimeout(this.esTimer);this.esTimer=0;
    if(manual){this.wantLive=false;this.down=false;this.miss=0;clearTimeout(this.retryTimer);this.retryTimer=0}
    if(this.es){this.es.close();this.es=null}
    toast(why,'err');
    if(!manual&&this.wantLive)this.scheduleReconnect();
    refresh();
  },
  listen(){
    clearTimeout(this.esTimer);this.esTimer=0;
    if(this.es){this.es.close();this.es=null}
    const sched=()=>{
      if(!this.live)return;
      clearTimeout(this.esTimer);
      const d=this.esDelay||1000;this.esDelay=Math.min(15000,d*2);
      this.esTimer=setTimeout(()=>{if(this.live)this.listen()},d);
    };
    try{
      this.es=new EventSource(this.base+MANIFEST.api.events);
      this.es.onopen=()=>{this.esDelay=1000};
      this.es.addEventListener('checkin',e=>{
        let x;try{x=this.json(e.data)}catch{return}
        if(x.source==='ui')return;
        const m=x.m?M(x.m):null;
        const member=m
          ?Object.assign({},m,x.total!=null?{total:x.total}:{},x.remaining!=null?{used:Math.max(0,(x.total??m.total)-x.remaining)}:{},x.debt!=null?{debt:x.debt}:{})
          :{id:x.m||0,first:x.memberName||'کارت/اثرانگشت ناشناس',last:'',phone:x.phone||'',tariff:'',total:x.total||0,used:Math.max(0,(x.total||0)-(x.remaining||0)),end:0,debt:x.debt||0,cancelled:Boolean(x.cancelled)};
        const opened=!/باز نشد/.test(x.headline||'');
        if(x.ok&&x.l>0){if(opened&&x.actionType!=='checkout')swing(x.l);if(ui.route==='desk')selectDoor(x.l,false)}
        gate({ok:x.ok,m:member,no:x.l,opened,why:x.why,headline:x.headline,actionType:x.actionType});
        this.pull().then(ch=>{if(ch)refresh()}).catch(()=>{});
      });
      this.es.onerror=()=>{
        if(this.es){this.es.close();this.es=null}
        sched();
      };
    }catch{sched()}
  }
};
window.__clubosCore=Core;
/* ساعت پیش‌نمایش: اگر خارج از ساعت کار باز شود از ۱۸:۴۲ شروع می‌کند تا سالن خالی نباشد */
const T0=Date.now(),H0=new Date(T0).getHours(),SHIFTED=H0<11||H0>21;
const TBASE=SHIFTED?new Date(T0).setHours(18,42,0,0):T0;
const now=()=>Core.live?Date.now():TBASE+(Date.now()-T0);

/* ---------- صدا ---------- */
let audio=null;
function beep(f=880,d=.12,at=0){
  if(!prefs.sound)return;
  try{
    audio=audio||new(window.AudioContext||window.webkitAudioContext)();
    if(audio.state==='suspended'){audio.resume().catch(()=>{});return}
    const o=audio.createOscillator(),g=audio.createGain(),t=audio.currentTime+at;
    o.type='square';o.frequency.value=f;
    g.gain.setValueAtTime(.0001,t);g.gain.exponentialRampToValueAtTime(.07,t+.012);g.gain.exponentialRampToValueAtTime(.0001,t+d);
    o.connect(g);g.connect(audio.destination);o.start(t);o.stop(t+d+.03);
  }catch{}
}

/* ---------- خروجی اکسل واقعی (xlsx) با برگه راست‌به‌چپ، بدون کتابخانه ---------- */
const CRC=(()=>{const t=new Uint32Array(256);for(let n=0;n<256;n++){let c=n;for(let k=0;k<8;k++)c=c&1?0xEDB88320^(c>>>1):c>>>1;t[n]=c>>>0}return t})();
const crc32=b=>{let c=0xFFFFFFFF;for(let i=0;i<b.length;i++)c=CRC[(c^b[i])&255]^(c>>>8);return(c^0xFFFFFFFF)>>>0};
function zip(files,type){
  const te=new TextEncoder(),out=[],dir=[];let off=0;
  for(const[name,text]of files){
    const n=te.encode(name),d=te.encode(text),crc=crc32(d),h=new DataView(new ArrayBuffer(30)),c=new DataView(new ArrayBuffer(46));
    h.setUint32(0,0x04034b50,true);h.setUint16(4,20,true);h.setUint16(6,0x0800,true);h.setUint16(12,0x21,true);
    h.setUint32(14,crc,true);h.setUint32(18,d.length,true);h.setUint32(22,d.length,true);h.setUint16(26,n.length,true);
    c.setUint32(0,0x02014b50,true);c.setUint16(4,20,true);c.setUint16(6,20,true);c.setUint16(8,0x0800,true);c.setUint16(14,0x21,true);
    c.setUint32(16,crc,true);c.setUint32(20,d.length,true);c.setUint32(24,d.length,true);c.setUint16(28,n.length,true);c.setUint32(42,off,true);
    out.push(new Uint8Array(h.buffer),n,d);dir.push(new Uint8Array(c.buffer),n);off+=30+n.length+d.length;
  }
  const e=new DataView(new ArrayBuffer(22)),size=sum(dir,x=>x.length);
  e.setUint32(0,0x06054b50,true);e.setUint16(8,files.length,true);e.setUint16(10,files.length,true);e.setUint32(12,size,true);e.setUint32(16,off,true);
  return new Blob([...out,...dir,new Uint8Array(e.buffer)],{type});
}
function saveBlob(blob,name){const a=document.createElement('a');a.href=URL.createObjectURL(blob);a.download=name;document.body.append(a);a.click();a.remove();setTimeout(()=>URL.revokeObjectURL(a.href),4000)}
function xlsx(title,head,rows){
  const X='<?xml version="1.0" encoding="UTF-8" standalone="yes"?>',NS='http://schemas.openxmlformats.org/',M0=NS+'spreadsheetml/2006/main';
  const t=s=>String(s==null?'':s).replace(/[\x00-\x08\x0B\x0C\x0E-\x1F]/g,'').replace(/[<>&"]/g,c=>'&#'+c.charCodeAt(0)+';');
  const col=i=>{let s='';for(i++;i>0;i=Math.floor((i-1)/26))s=String.fromCharCode(65+(i-1)%26)+s;return s};
  const cell=(v,r,c,h)=>typeof v==='number'&&isFinite(v)?`<c r="${col(c)}${r}" s="${Math.abs(v)<10000?0:2}"><v>${v}</v></c>`:`<c r="${col(c)}${r}" t="inlineStr" s="${h?1:0}"><is><t xml:space="preserve">${t(v)}</t></is></c>`;
  const all=[head,...rows],last=col(head.length-1);
  const cols=head.map((_,c)=>`<col min="${c+1}" max="${c+1}" width="${Math.min(36,Math.max(10,...all.slice(0,300).map(r=>String(r[c]==null?'':r[c]).length+4)))}" customWidth="1"/>`).join('');
  const sheet=`${X}<worksheet xmlns="${M0}"><sheetViews><sheetView rightToLeft="1" workbookViewId="0"><pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews><sheetFormatPr defaultRowHeight="18"/><cols>${cols}</cols><sheetData>${all.map((r,i)=>`<row r="${i+1}">${r.map((v,c)=>cell(v,i+1,c,!i)).join('')}</row>`).join('')}</sheetData><autoFilter ref="A1:${last}${all.length}"/></worksheet>`;
  const xf='numFmtId="0" fontId="0" fillId="0" borderId="0"';
  const styles=`${X}<styleSheet xmlns="${M0}"><fonts count="2"><font><sz val="11"/><name val="Tahoma"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Tahoma"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF204B3F"/><bgColor indexed="64"/></patternFill></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf ${xf}/></cellStyleXfs><cellXfs count="3"><xf ${xf} xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs></styleSheet>`;
  const mime='application/vnd.openxmlformats-officedocument.spreadsheetml.';
  const blob=zip([
    ['[Content_Types].xml',`${X}<Types xmlns="${NS}package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="${mime}sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="${mime}worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="${mime}styles+xml"/></Types>`],
    ['_rels/.rels',`${X}<Relationships xmlns="${NS}package/2006/relationships"><Relationship Id="rId1" Type="${NS}officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>`],
    ['xl/workbook.xml',`${X}<workbook xmlns="${M0}" xmlns:r="${NS}officeDocument/2006/relationships"><sheets><sheet name="${t(title.slice(0,28))}" sheetId="1" r:id="rId1"/></sheets></workbook>`],
    ['xl/_rels/workbook.xml.rels',`${X}<Relationships xmlns="${NS}package/2006/relationships"><Relationship Id="rId1" Type="${NS}officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="${NS}officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>`],
    ['xl/styles.xml',styles],['xl/worksheets/sheet1.xml',sheet]
  ],mime+'sheet');
  saveBlob(blob,`${title} ${J(now()).map(p2).join('-')}.xlsx`);
  toast(`فایل اکسل «${title}» با ${num(rows.length)} ردیف ذخیره شد`);
}
