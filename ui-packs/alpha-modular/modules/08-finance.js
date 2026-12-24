'use strict';
/* ==========================================================================
   finance: گزارش بازه‌ای و نمودارها، شهریه‌ها (شامل توافقی‌ها)، صندوق روز
   ========================================================================== */
const FIN_TABS=[['overview','نمای کلی'],['fees','شهریه‌ها'],['cash','صندوق روز']];
const FIN_VIEW={
  overview:()=>`${part('fin-bar','tools')}${part('fin-fig','figures')}${part('fin-body','stack')}${renderSlot('finance.overview.after')}`,
  fees:()=>part('fees-bar')+part('fees-table'),
  cash:()=>`<div class="duo">${part('cash-today','sheet')}${part('cash-mix','sheet')}${part('cash-refund','sheet')}${part('cash-old','sheet')}</div>`
};
PAGES.finance={t:'مالی',
  init(){
    const d=sod(now());
    if(!ui.fees.to){ui.fees.to=ui.fin.to=d;ui.fees.from=sod(d-30*DAY);ui.fin.from=sod(d-90*DAY)}
    if(!ui.fin.view)ui.fin.view='money';
    if(ui.sub==='deals'){ui.sub='fees';ui.fees.method='deal'}
    if(!FIN_VIEW[ui.sub])ui.sub='overview';
  },
  html:()=>`<div class="page"><header class="head"><h1>مالی</h1></header><nav class="tabs" aria-label="بخش‌های مالی">${FIN_TABS.map(([k,t])=>`<a href="#/finance/${k}"${ui.sub===k?' aria-current="page"':''}>${t}</a>`).join('')}</nav>${FIN_VIEW[ui.sub]()}</div>`};

const kvRow=(a,b,c='')=>`<div><dt>${a}</dt><dd${c?` style="color:var(--${c}-t)"`:''}>${b}</dd></div>`;
const RANGES=[['today','امروز'],['week','این هفته'],['month','این ماه'],['year','امسال'],['custom','بازه دلخواه']];
function finRange(){
  const n=now(),d0=sod(n),f=ui.fin,[y,m]=J(n);
  if(f.range==='today')return[d0,n];
  if(f.range==='week')return[sod(d0-sat(n)*DAY+12*HOUR),n];
  if(f.range==='month')return[jTs(y,m,1),n];
  if(f.range==='year')return[jTs(y,1,1),n];
  return[Math.min(f.from,f.to),Math.max(f.from,f.to)+DAY-1];
}
function prevRange(a,b){
  const span=Math.max(DAY,b-a);
  return[a-span,a-1];
}
const paysIn=(a,b)=>db.payments.filter(p=>p.ts>=a&&p.ts<=b);
const dateChip=(label,bind,P)=>`<button type="button" class="btn" data-act="date" data-p="${bind}" data-paint="${P}">${ic('cal')}<span>${label} ${dShort(gp(bind))}</span></button>`;
function rangeBar(P){const[a,b]=finRange();return segs('fin.range',RANGES,P,'بازه گزارش')+(ui.fin.range==='custom'?dateChip('از','fin.from',P)+dateChip('تا','fin.to',P):`<span class="mut">${ui.fin.range==='today'?dLong(b):`از ${dMid(a)} تا ${dMid(b)}`}</span>`)}

function deltaTag(cur,prev,invertGood=false){
  if(!cur&&!prev)return`<span class="kpi-delta flat">۰٪</span>`;
  let p=prev?Math.round((cur-prev)/prev*100):100;
  if(p===0)return`<span class="kpi-delta flat">۰٪</span>`;
  const up=p>0,good=invertGood?!up:up;
  return`<span class="kpi-delta ${good?'up':'dn'}" title="مقایسه با دوره قبل">${up?'▲':'▼'} ${fa(Math.abs(p))}٪</span>`;
}
const finFig=(v,t,s,delta,k='',pctVal=0)=>`<div class="fig ${k}" style="--pct:${Math.max(0,Math.min(100,Math.round(pctVal)))}%"><b>${v}</b><span><span class="fig-trow">${t}${delta}</span><small>${s}</small></span></div>`;

PARTS['fin-bar']=()=>rangeBar('fin-bar fin-fig fin-body fin-board')
  +`<span class="grow"></span>`
  +segs('fin.view',[['money','گزارش مالی'],['traffic','تردد و شلوغی']],'fin-bar fin-body','نمای گزارش')
  +renderSlot('finance.bar');

PARTS['fin-fig']=()=>{
  const[a,b]=finRange(),[pa,pb]=prevRange(a,b);
  const p=paysIn(a,b),pp=paysIn(pa,pb);
  const paidCur=sum(p,x=>x.paid),paidPrev=sum(pp,x=>x.paid);
  const d=p.filter(x=>x.debt),debtCur=sum(d,x=>x.debt),debtPrev=sum(pp,x=>x.debt);
  const c=p.filter(x=>x.disc),discCur=sum(c,x=>x.disc),discPrev=sum(pp,x=>x.disc);
  const g=p.filter(x=>x.deal),dealCur=sum(g,x=>x.deal),dealPrev=sum(pp,x=>x.deal);
  const totBilled=Math.max(1,paidCur+debtCur);
  return finFig(`${num(paidCur)}<i>تومان</i>`,'دریافتی کل',`${num(p.length)} پرداخت`,deltaTag(paidCur,paidPrev),'fig-cap',paidCur/totBilled*100)
    +finFig(`${short(debtCur)}`,'مانده بدهی',`${fa(d.length)} مورد`,deltaTag(debtCur,debtPrev,true),'fig-late',debtCur/totBilled*100)
    +finFig(`${short(discCur)}`,'تخفیف',`${fa(c.length)} مورد`,deltaTag(discCur,discPrev,true),'fig-near',discCur/totBilled*100)
    +finFig(`${short(dealCur)}`,'توافقی',`${fa(g.length)} مورد، جدا از صندوق`,deltaTag(dealCur,dealPrev),'fig-today',dealCur/Math.max(1,paidCur+dealCur)*100);
};

PARTS['fin-body']=()=>{
  if(ui.fin.view==='traffic'){
    return`${part('fin-heat','sheet fin-cab')}${part('fin-today','sheet')}`;
  }
  return`${part('fin-trend','sheet fin-cab')}
    <div class="fin-grid-2">${part('fin-pkg','sheet fin-cab')}${part('fin-renew','sheet fin-cab')}</div>
    ${part('fin-pay','sheet fin-cab')}`;
};

PARTS['fin-today']=()=>`<header><h2>رفت‌وآمدهای امروز</h2><a class="link" href="#/traffic">جدول کامل</a></header><div class="tw" style="max-height:318px"><table class="tbl"><thead><tr><th scope="col">نام</th><th scope="col">کمد</th><th scope="col">ورود</th><th scope="col">خروج</th></tr></thead><tbody>${dayVisits().slice().reverse().map(v=>`<tr data-ctx="visit:${v.id}" data-dbl="${v.m}"><td>${esc(full(M(v.m)))}</td><td>${plate(v.l,v.out?'free':isLate(v)?'late':'busy')}</td><td>${tm(v.in)}</td><td>${v.out?tm(v.out):'<span class="mut">در سالن</span>'}</td></tr>`).join('')}</tbody></table></div>`;

/* روند دریافتی: ستون‌های لمسی + خط نورانی میانگین متحرک */
function buckets(a,b){
  const days=(b-a)/DAY,o=[],add=(s,e,l,f)=>o.push({s,e,l,f,v:0});
  if(ui.fin.range==='week'){for(let i=0;i<7;i++){const s=sod(a+i*DAY+12*HOUR),e=sod(s+36*HOUR);add(s,e,SAT[i],dLong(s))}}
  else if(days<=1.05){const d=sod(a);for(let h=6;h<24;h++)add(d+h*HOUR,d+(h+1)*HOUR,fa(h),`ساعت ${fa(h)} تا ${fa(h+1)}`)}
  else if(days<=46)for(let s=sod(a);s<=b;){const e=sod(s+36*HOUR);add(s,e,fa(J(s)[2]),dLong(s));s=e}
  else if(days<=112)for(let s=sod(a);s<=b;){const e=sod(s+7*DAY+12*HOUR);add(s,e,`${fa(J(s)[2])} ${JM[J(s)[1]-1]}`,`هفته ${dMid(s)}`);s=e}
  else{let[y,m]=J(a);for(;;){const s=jTs(y,m,1);if(s>b)break;const ny=m===12?y+1:y,nm=m===12?1:m+1;add(s,jTs(ny,nm,1),JM[m-1],`${JM[m-1]} ${fa(y)}`);y=ny;m=nm}}
  paysIn(a,b).forEach(p=>{const x=o.find(q=>p.ts>=q.s&&p.ts<q.e);if(x)x.v+=p.paid});
  return o;
}
const niceMax=v=>{if(v<=0)return 1e6;const p=10**Math.floor(Math.log10(v));return([1,1.2,1.6,2,2.4,3.2,4,6,8,10].find(k=>k*p>=v)||10)*p};
PARTS['fin-trend']=()=>{
  const[a,b]=finRange(),o=buckets(a,b),n=o.length;if(!n)return`<header><h2>روند دریافتی</h2></header>${empty('داده‌ای در این بازه نیست','بازه تاریخ دیگری انتخاب کنید.')}`;
  const max=niceMax(Math.max(0,...o.map(x=>x.v))),hi=o.reduce((k,x,i)=>x.v>o[k].v?i:k,0),w=n>20?7:3;
  const past=o.filter(x=>x.s<=now()),pts=past.map((_,i)=>{const s=past.slice(Math.max(0,i-w+1),i+1),v=sum(s,x=>x.v)/s.length;return`${(100-(i+.5)/n*100).toFixed(2)},${(100-v/max*100).toFixed(2)}`}).join(' ');
  const cur=sum(o,x=>x.v);
  return`<header><h2>روند دریافتی</h2><div class="key"><span><i></i>دریافتی</span><span><i class="l"></i>میانگین متحرک</span></div></header>
  <div class="chart" role="img" aria-label="نمودار روند دریافتی، جمع ${toman(cur)}"><div class="chart-y">${[1,.75,.5,.25,0].map(f=>`<span>${f?short(max*f):'۰'}</span>`).join('')}</div><div><div class="bars" style="--n:${n}">${o.map((x,i)=>`<div class="bar${i===hi&&x.v?' hi':''}" style="--v:${(x.v/max*100).toFixed(1)}%"><i></i><em>${x.f}<b>${toman(x.v)}</b></em></div>`).join('')}<svg class="trend" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true"><polyline points="${pts}"/></svg></div><div class="bars-x${n>14?' many':''}" style="--n:${n}">${o.map(x=>`<span>${x.l}</span>`).join('')}</div></div></div>`;
};

/* سهم درآمد به تفکیک رشته / پکیج */
const PKG_COLORS=['#f97316','#38bdf8','#22c55e','#fbbf24','#a78bfa','#f43f5e'];
PARTS['fin-pkg']=()=>{
  const p=paysIn(...finRange()).filter(x=>x.paid>0);
  const by={};
  p.forEach(x=>{
    const name=plan(x.tariff).name||'سایر';
    if(!by[name])by[name]={name,val:0,cnt:0};
    by[name].val+=x.paid;by[name].cnt++;
  });
  const rows=Object.values(by).sort((a,b)=>b.val-a.val);
  const tot=sum(rows,r=>r.val);
  return`<header><h2>سهم درآمد به تفکیک رشته / پکیج</h2>${tot?`<span class="fin-sub">${fa(rows.length)} رشته فعال</span>`:''}</header>`
    +(tot?`<div class="led-list">${rows.slice(0,6).map((r,i)=>{
      const share=r.val/tot*100,col=PKG_COLORS[i%PKG_COLORS.length];
      return`<div class="led-row">
        <div class="led-row-top"><b>${esc(r.name)}</b><span class="led-meta">${fa(r.cnt)} ثبت · <strong>${toman(r.val)}</strong> <em>${pct(share)}</em></span></div>
        <div class="led-track"><i style="width:${share.toFixed(1)}%;--led-c:${col}"></i></div>
      </div>`;
    }).join('')}</div>`:empty('درآمدی در این بازه ثبت نشده','بازه تاریخ بزرگ‌تری انتخاب کنید.'));
};

/* نسبت درآمد «تمدید» در برابر «ثبت‌نام جدید» */
PARTS['fin-renew']=()=>{
  const p=paysIn(...finRange()).filter(x=>x.paid>0);
  const grp={renew:{t:'تمدید اشتراک',c:'#22c55e',v:0,n:0},new:{t:'ثبت‌نام جدید',c:'#38bdf8',v:0,n:0},other:{t:'تسویه بدهی و ترکیبی',c:'#fbbf24',v:0,n:0}};
  p.forEach(x=>{
    const k=x.kind==='renew'?'renew':x.kind==='new'?'new':'other';
    grp[k].v+=x.paid;grp[k].n++;
  });
  const tot=grp.renew.v+grp.new.v+grp.other.v;
  const rnBase=Math.max(1,grp.renew.v+grp.new.v);
  const loyalty=Math.round(grp.renew.v/rnBase*100);
  const items=[grp.renew,grp.new,grp.other].filter(x=>x.v>0||x===grp.renew||x===grp.new);
  return`<header><h2>نسبت تمدید در برابر ثبت‌نام جدید</h2>${tot?`<span class="fin-badge-ok">وفاداری ${fa(loyalty)}٪</span>`:''}</header>`
    +(tot?`<div class="split-led" role="img" aria-label="تمدید ${pct(grp.renew.v/tot*100)}، جدید ${pct(grp.new.v/tot*100)}">${items.map(x=>x.v?`<i style="flex:${x.v};--led-c:${x.c}" title="${x.t}: ${toman(x.v)}"></i>`:'').join('')}</div>
    <div class="led-list" style="margin-top:12px">${items.map(x=>{
      const sh=x.v/tot*100;
      return`<div class="led-row">
        <div class="led-row-top"><span><i class="dot-c" style="background:${x.c}"></i><b>${x.t}</b></span><span class="led-meta">${fa(x.n)} مورد · <strong>${toman(x.v)}</strong> <em>${pct(sh)}</em></span></div>
        <div class="led-track sm"><i style="width:${sh.toFixed(1)}%;--led-c:${x.c}"></i></div>
      </div>`;
    }).join('')}</div>`:empty('داده‌ای برای مقایسه نیست','بازه تاریخ بزرگ‌تری انتخاب کنید.'));
};

const PAY_COLORS=['#f97316','#38bdf8','#22c55e','#fbbf24','#a78bfa','#94a3b8'];
PARTS['fin-pay']=()=>{
  const by=byMethod(paysIn(...finRange())),t=sum(Object.values(by)),l=Object.entries(by).sort((a,b)=>b[1]-a[1]);
  return`<header><h2>سهم روش‌های پرداخت</h2>${t?`<span class="fin-sub">${toman(t)}</span>`:''}</header>${t?`<div class="split-led" role="img" aria-label="${l.map(([k,v])=>`${PAY[k][0]} ${pct(v/t*100)}`).join('، ')}">${l.map(([k,v],i)=>v?`<i style="--led-c:${PAY_COLORS[i%PAY_COLORS.length]};flex:${v}"></i>`:'').join('')}</div>
  <ul class="share fin-share-grid" style="margin-top:12px">${l.map(([k,v],i)=>`<li><i style="background:${PAY_COLORS[i%PAY_COLORS.length]};box-shadow:0 0 8px ${PAY_COLORS[i%PAY_COLORS.length]}88"></i><b>${PAY[k][0]}</b><span>${toman(v)}</span><span>${pct(v/t*100)}</span></li>`).join('')}</ul>`:empty('پرداختی نیست','بازه بزرگ‌تری انتخاب کنید.')}`;
};

function heatGrid(){
  const g=SAT.map(()=>Array(17).fill(0)),one=ui.fin.range==='today';
  if(one||Core.live){const[a,b]=finRange(),w=one?1:Math.max(1,(b-a)/DAY/7);db.visits.forEach(v=>{const h=new Date(v.in).getHours()-6;if(v.in>=a&&v.in<=b&&h>=0&&h<17)g[sat(v.in)][h]+=1/w});return g}
  const k={week:1.04,month:1,year:.93,custom:.96}[ui.fin.range];
  return g.map((r,d)=>r.map((_,i)=>{const h=i+6.5,x=.5*Math.exp(-((h-7)**2)/1.4)+.8*Math.exp(-((h-10)**2)/4)+1.1*Math.exp(-((h-18.8)**2)/5);return d===6&&db.set.friClosed?0:Math.max(0,x*[13,15,14,16,13,9,5][d]*k+Math.sin(d*7+i*3)*.7)}));
}
PARTS['fin-heat']=()=>{
  const g=heatGrid(),one=ui.fin.range==='today',rows=one?[sat(now())]:SAT.map((_,i)=>i);let t=[0,0,0];
  rows.forEach(d=>g[d].forEach((v,i)=>{if(v>t[2])t=[d,i,v]}));
  return`<header><h2>ساعات اوج شلوغی</h2>${t[2]?`<span class="fin-sub">اوج: ${one?'امروز':SAT[t[0]]} ساعت ${fa(t[1]+6)}–${fa(t[1]+7)}</span>`:''}</header>
  <div class="heat"><b></b>${Array.from({length:17},(_,i)=>`<span>${fa(i+6)}</span>`).join('')}${rows.map(d=>`<b>${SAT[d]}</b>${g[d].map((v,i)=>{const lv=t[2]?Math.round(v/t[2]*100):0;return`<i style="--hl:${lv}%" title="${SAT[d]} ساعت ${fa(i+6)}: ${fa(Math.round(v))} ورود"></i>`}).join('')}`).join('')}</div>`;
};

/* بهره‌وری بردهای کمد (نمایش در صفحه دستگاه‌ها/سخت‌افزار) */
PARTS['fin-board']=()=>{
  const[a,b]=finRange(),live=Core.live||ui.fin.range==='today',from=ui.fin.range==='today'?a+6*HOUR:a;
  const u=db.boards.map((x,i)=>{const bl=bmeta(x.id);return live?Math.max(0,Math.min(100,sum(db.visits.filter(v=>bno(v.l)===x.id&&v.in<b&&(v.out||now())>from),v=>Math.max(0,Math.min(v.out||now(),b)-Math.max(v.in,from)))/(bl.count*Math.max(HOUR,b-from))*100)):[61,57,64,52,46,38][i]+{week:3,month:0,year:-4,custom:-2}[ui.fin.range]});
  return`<header><h2>بهره‌وری بردهای کمد</h2><p>درصد زمانی که کمدهای هر برد پر بوده‌اند (۱۶+۱۶+۱۲+۱۶+۱۶+۸).</p></header>${db.boards.map((x,i)=>{const bl=bmeta(x.id);return`<div class="meter"><b>برد ${fa(x.id)}، ${fa(bl.start)} تا ${fa(bl.end)}</b><span class="led-track sm"><i style="width:${u[i].toFixed(1)}%;--led-c:${bl.vip?'#fbbf24':'#f97316'}"></i></span><b>${pct(u[i])}</b></div>`}).join('')}`;
};

const payRow=p=>{const m=M(p.m);return[dShort(p.ts),tm(p.ts),m?m.id:p.m,full(m),m?m.phone:'',plan(p.tariff).name,KIND[p.kind],PAY[p.method][0],p.total,p.ins,p.paid,p.debt,p.disc,p.deal,p.sub]};
const PAY_HEAD=['تاریخ','ساعت','شماره عضویت','نام','موبایل','رشته','نوع ثبت','روش پرداخت','جمع کل (تومان)','بیمه','پرداختی','بدهی','تخفیف','توافقی','شناسه اشتراک'];

/* ---------- شهریه‌ها (شامل فیلتر سریع توافقی‌ها؛ بدون دکمه اکسل تکراری) ---------- */
function feeRows(){
  const f=ui.fees,q=norm(f.q),a=Math.min(f.from,f.to),b=Math.max(f.from,f.to)+DAY-1;
  const r=paysIn(a,b).filter(p=>(!q||matchMember(M(p.m),q,true))&&(!f.method||(f.method==='deal'?p.deal>0||p.method==='deal':p.method===f.method))&&(!f.kind||p.kind===f.kind)&&(!f.ins||(f.ins==='y')===p.ins>0)&&(!f.settle||(f.settle==='debt'?p.debt>0:f.settle==='disc'?p.disc>0:!p.debt)));
  const k={ts:p=>p.ts,id:p=>p.m,name:p=>full(M(p.m)),plan:p=>plan(p.tariff).name,kind:p=>KIND[p.kind],method:p=>PAY[p.method][0],total:p=>p.total,ins:p=>p.ins,paid:p=>p.paid,debt:p=>p.debt,disc:p=>p.disc}[f.sort.k];
  return sorted(r,k,f.sort.d);
}
PARTS['fees-bar']=()=>{
  const f=ui.fees,a=Math.min(f.from,f.to),b=Math.max(f.from,f.to)+DAY-1;
  const deals=paysIn(a,b).filter(p=>p.deal>0||p.method==='deal'),onlyDeals=f.method==='deal';
  return`<div class="sheet"><div class="tools">${search('fees.q','نام، شماره عضویت یا موبایل','fees-table')}${dateChip('از','fees.from','fees-bar fees-table')}${dateChip('تا','fees.to','fees-bar fees-table')}<span class="grow"></span>${btn(`فقط توافقی‌ها (${fa(deals.length)})`,'fees-deals',{k:onlyDeals?'pri':'quiet'})}${btn('پاک کردن فیلترها','fees-clear',{k:'quiet'})}</div>
  <div class="g4" style="margin-top:12px">${sel('روش پرداخت','fees.method',[['','همه روش‌ها'],['pos','کارت‌خوان'],['cash','نقد'],['c2c','کارت‌به‌کارت'],['online','آنلاین'],['deal','توافقی'],['mix','ترکیبی']],{paint:'fees-bar fees-table'})}${sel('نوع ثبت','fees.kind',[['','همه'],['new','ثبت‌نام جدید'],['renew','تمدید'],['settle','تسویه بدهی'],['mix','پرداخت ترکیبی']],{paint:'fees-table'})}${sel('بیمه','fees.ins',[['','با و بدون بیمه'],['y','با بیمه'],['n','بدون بیمه']],{paint:'fees-table'})}${sel('وضعیت تسویه','fees.settle',[['','همه'],['debt','بدهکار'],['ok','تسویه‌شده'],['disc','دارای تخفیف']],{paint:'fees-table'})}</div>
  ${onlyDeals?`<p class="note c-vip" style="margin-top:12px"><b>جمع توافقی با صاحب باشگاه: ${toman(sum(deals,p=>p.deal))}</b> از ${fa(deals.length)} ثبت در این بازه. این مبلغ در صندوق روز و دریافتی کل حساب نشده است.</p>`:''}</div>`;
};
PARTS['fees-table']=()=>{
  const r=feeRows(),size=60,p=ui.fees.page=Math.min(ui.fees.page,Math.max(0,Math.ceil(r.length/size)-1)),h=(k,t)=>th('fees',k,t),n=(v,c='')=>`<td>${v?`<span class="${c}">${num(v)}</span>`:'<span class="mut">۰</span>'}</td>`;
  if(!r.length)return empty('پرداختی با این فیلترها نیست','بازه تاریخ را بزرگ‌تر کنید یا فیلترها را پاک کنید.',btn('پاک کردن فیلترها','fees-clear'));
  return`<div class="tw fit"><table class="tbl"><thead><tr>${h('ts','تاریخ')}${h('id','شماره')}${h('name','نام')}${h('plan','رشته')}${h('kind','نوع')}${h('method','روش')}${h('total','جمع کل')}${h('ins','بیمه')}${h('paid','پرداختی')}${h('debt','بدهی')}${h('disc','تخفیف')}</tr></thead><tbody>${r.slice(p*size,(p+1)*size).map(x=>{const m=M(x.m),mid=m?m.id:x.m;return`<tr data-dbl="${mid}" data-ctx="member:${mid}"><td>${dShort(x.ts)}</td><td>${fa(mid)}</td><td>${esc(full(m))}</td><td>${esc(plan(x.tariff).name)}</td><td>${KIND[x.kind]}</td><td>${PAY[x.method][0]}</td><td>${num(x.total)}</td>${n(x.ins)}${x.deal?`<td><span class="mut">توافقی (${num(x.deal)})</span></td>`:n(x.paid)}${n(x.debt,'neg')}${n(x.disc)}</tr>`}).join('')}</tbody>
  <tfoot><tr><td colspan="6">جمع ${num(r.length)} ردیف</td>${['total','ins','paid','debt','disc'].map(k=>`<td>${num(sum(r,x=>x[k]))}</td>`).join('')}</tr></tfoot></table></div>${pager('fees',r.length,size)}`;
};
ACTS['fees-clear']=()=>{const d=sod(now());Object.assign(ui.fees,{q:'',method:'',kind:'',ins:'',settle:'',from:sod(d-30*DAY),to:d,page:0});paint('fees-bar','fees-table')};
ACTS['fees-deals']=()=>{ui.fees.method=ui.fees.method==='deal'?'':'deal';ui.fees.page=0;paint('fees-bar','fees-table')};

/* ---------- صندوق روز ---------- */
const diffText=d=>d===0?'بدون مغایرت':d>0?`${toman(d)} اضافه`:`${toman(-d)} کسری`;
PARTS['cash-today']=()=>{
  const d0=sod(now()),c=dayCash(d0),x=db.closings.find(k=>k.day!=null&&sod(k.day)===d0),v=ui.count.v,d=v==null?null:v-c.drawer;
  return`<header><h2>صندوق امروز</h2><span class="mut">${dLong(now())}</span></header>
  <div class="row mid" style="margin-bottom:12px"><span class="huge" style="font-size:44px">${num(c.net)}</span><span>خالص گردش، تومان<br><small>${fa(c.n)} پرداخت ثبت شده</small></span></div>
  <dl class="kv">${kvRow('دریافتی کل',num(c.received))}${kvRow('استردادها',c.refunds?num(-c.refunds):'۰',c.refunds?'late':'')}${Object.entries(c.by).map(([k,a])=>kvRow(PAY[k][0],num(a))).join('')}${c.deal?kvRow('توافقی، جدا از صندوق',num(c.deal)):''}</dl>
  ${x?`<p class="note c-free" style="margin-top:14px"><b>صندوق ساعت ${tm(x.ts)} بسته شد.</b> نقد شمرده‌شده ${toman(x.counted)}، ${diffText(x.diff)}.</p>`:`<div class="row" style="margin-top:16px"><div style="flex:1;min-width:190px">${inp('نقد شمرده‌شده (تومان)','count.v',{type:'money',ph:`رقم سیستم ${num(c.drawer)}`,paint:'cash-today'})}</div>${btn('بستن صندوق امروز','cash-close',{k:'pri',i:'lock',off:d==null})}</div>${d==null?'':`<p class="${d?'neg':'mut'}" style="margin-top:6px;${d?'color:var(--late-t);font-weight:600':''}">${diffText(d)}</p>`}`}`;
};
PARTS['cash-mix']=()=>`<header><h2>پرداخت ترکیبی</h2></header><div class="stack">
  <div class="g2">${memberBtn('عضو','mix.m','cash-mix')}${inp('مبلغ پایه (تومان)','mix.base',{type:'money',ph:'۰',paint:'mix-out'})}${stepper('تخفیف، درصد','mix.disc',0,100,'mix-out','cash-mix')}${stepper('مالیات، درصد','mix.tax',0,30,'mix-out','cash-mix')}</div>
  <div class="fld"><label for="f-mix-pos">تقسیم کارت‌خوان و نقد</label><input type="range" class="range" id="f-mix-pos" data-bind="mix.pos" data-type="range" data-paint="mix-out" min="0" max="100" step="5" value="${ui.mix.pos}" style="--p:${ui.mix.pos}%"></div>${part('mix-out','stack')}</div>`;
PARTS['mix-out']=()=>{const x=ui.mix,c=mixCalc(x);return`<dl class="kv note">${kvRow(`کارت‌خوان، ${pct(x.pos)}`,toman(c.pos))}${kvRow(`نقد، ${pct(100-x.pos)}`,toman(c.cash))}${c.off?kvRow('تخفیف',num(-c.off)):''}${c.tax?kvRow('مالیات',num(c.tax)):''}${kvRow('جمع نهایی',toman(c.final))}</dl><div>${btn('ثبت پرداخت ترکیبی','mix-save',{k:'pri',i:'check',off:!x.m||!c.final})}</div>`};
const refundOf=()=>{const raw=en(ui.refund.sub).trim().toLowerCase(),k=raw.replace(/^s-?/,'');return k?db.members.find(m=>{if(!m.sub)return false;const s=en(m.sub).trim().toLowerCase();return s===raw||s.replace(/^s-?/,'')===k}):null};
PARTS['cash-refund']=()=>{
  const r=ui.refund,m=refundOf(),p=m&&db.payments.filter(x=>x.sub===m.sub&&x.kind!=='settle').pop(),paid=p?p.paid:0,fair=m&&p?Math.round(paid*left(m)/m.total/1e4)*1e4:0,over=r.amount>paid;
  return`<header><h2>استرداد اشتراک</h2></header><div class="stack"><div class="g2">${inp('شناسه اشتراک','refund.sub',{type:'ltr',ph:'S-48210',paint:'cash-refund'})}${inp('مبلغ استرداد (تومان)','refund.amount',{type:'money',ph:'۰',paint:'cash-refund',err:over&&m?'از پرداختی این اشتراک بیشتر است':''})}${sel('علت','refund.why',['انصراف عضو','مشکل پزشکی','جابه‌جایی محل زندگی','اشتباه در ثبت','سایر'].map(x=>[x,x]))}${inp('توضیح','refund.note',{ph:'اختیاری'})}</div>
  ${m?`<p class="note ${m.cancelled?'c-late':''}"><b>${esc(full(m))}</b>، ${esc(plan(m.tariff).name)}. ${m.cancelled?'این اشتراک قبلاً لغو شده است.':`${fa(m.used)} از ${fa(m.total)} جلسه استفاده شده و ${toman(paid)} پرداخت شده است.${fair?` سهم جلسات مانده ${toman(fair)} می‌شود.`:''}`}</p>`:r.sub?'<p class="note c-late">اشتراکی با این شناسه پیدا نشد.</p>':''}
  <div class="row mid">${btn('ثبت استرداد','refund-ask',{k:'bad',i:'undo',off:!m||m.cancelled||!r.amount||over})}${m&&fair&&!m.cancelled?btn('استفاده از سهم جلسات مانده','refund-fair',{k:'quiet',d:{v:fair}}):''}</div>
  ${db.refunds.length?`<div class="tw"><table class="tbl"><thead><tr><th scope="col">سند</th><th scope="col">عضو</th><th scope="col">مبلغ</th><th scope="col">علت</th></tr></thead><tbody>${db.refunds.slice(-4).reverse().map(x=>`<tr data-dbl="${x.m}"><td><span class="code">${esc(x.doc)}</span></td><td>${esc(full(M(x.m)))}</td><td>${num(x.amount)}</td><td>${esc(x.why)}</td></tr>`).join('')}</tbody></table></div>`:''}</div>`;
};
PARTS['cash-old']=()=>`<header><h2>بستن‌های قبلی</h2></header><div class="tw"><table class="tbl"><thead><tr><th scope="col">روز</th><th scope="col">دریافتی</th><th scope="col">نقد شمرده‌شده</th><th scope="col">مغایرت</th></tr></thead><tbody>${db.closings.slice(0,8).map(x=>`<tr><td>${dLong(x.day)}</td><td>${num(x.received)}</td><td>${num(x.counted)}</td><td><span class="${x.diff?'neg':'pos'}">${diffText(x.diff)}</span></td></tr>`).join('')}</tbody></table></div>`;
Object.assign(ACTS,{
  'cash-close':()=>{if(typeof isManager==='function'&&!isManager()&&typeof SET_PREFS!=='undefined'&&SET_PREFS.locks&&SET_PREFS.locks.cashClose)return toast('بستن صندوق روز فقط در حالت مدیر مجاز است','err');run('cash.close',{counted:ui.count.v}).then(r=>{if(r){ui.count.v=null;paint('cash-today')}})},
  'mix-save':()=>{const x=ui.mix;run('pay.mix',{m:x.m,base:x.base,pos:x.pos,disc:x.disc,tax:x.tax}).then(r=>{if(r){Object.assign(ui.mix,{m:null,base:null,disc:0,tax:0});paint('cash-mix')}})},
  'refund-fair':d=>{ui.refund.amount=+d.v;paint('cash-refund')},
  'refund-ask':()=>{if(typeof isManager==='function'&&!isManager()&&typeof SET_PREFS!=='undefined'&&SET_PREFS.locks&&SET_PREFS.locks.refund)return toast('ثبت استرداد فقط در حالت مدیر مجاز است','err');const m=refundOf(),r=ui.refund;if(m)confirmDlg('ثبت استرداد',`${toman(r.amount)} به ${esc(full(m))} برگردانده و اشتراک <span class="code">${esc(m.sub)}</span> غیرفعال می‌شود. علت: ${esc(r.why)}.`,'استرداد و غیرفعال‌سازی','refund-go',{},true)},
  'refund-go':()=>{if(typeof isManager==='function'&&!isManager()&&typeof SET_PREFS!=='undefined'&&SET_PREFS.locks&&SET_PREFS.locks.refund)return toast('ثبت استرداد فقط در حالت مدیر مجاز است','err');const m=refundOf(),r=ui.refund;closeDlg();run('pay.refund',{sub:m.sub,amount:r.amount,why:r.why,note:r.note}).then(x=>{if(x){ui.refund={sub:'',amount:null,why:'انصراف عضو',note:''};paint('cash-refund')}})}
});
