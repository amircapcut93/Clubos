'use strict';
/* ==========================================================================
   traffic: ترددها — KPI زنده سخت‌افزاری، نمودار LED ساعتی، بازه زمانی و ردشده‌ها
   ========================================================================== */
const TRF_RANGES=[['today','امروز'],['yesterday','دیروز'],['7d','۷ روز اخیر']];
const trfRange=()=>ui.traffic.range||'today';

PAGES.traffic={t:'ترددها',
  init(){if(!ui.traffic.range)ui.traffic.range='today'},
  html:()=>`<div class="page">
    <header class="head">
      <div><h1>ترددها</h1><p class="mut">ورود، خروج و کنترل زنده حضور در سالن</p></div>
      <div class="row mid">${part('traffic-range')}${part('traffic-actions')}</div>
    </header>
    ${part('traffic-sum')}
    ${part('traffic-hourly')}
    <div class="tools">${search('traffic.q','نام عضو، شماره عضویت یا شماره کمد','traffic-table')}${part('traffic-seg')}</div>
    ${part('traffic-table')}
  </div>`};

function rangeBounds(rng){
  const d0=sod(now());
  if(rng==='yesterday')return[d0-DAY,d0];
  if(rng==='7d')return[d0-6*DAY,now()+DAY];
  return[d0,now()+DAY];
}

function rangeVisits(rng=trfRange()){
  const[a,b]=rangeBounds(rng);
  let rows=db.visits.filter(v=>rng==='today'?(v.in>=a||!v.out):(v.in>=a&&v.in<b));
  /* در حالت دمو برای دیروز و ۷ روز، تاریخچه شبیه‌سازی‌شده اعضا هم لحاظ می‌شود */
  if(!Core.live&&rng!=='today'){
    const seen=new Set(rows.map(v=>`${v.m}:${Math.floor(v.in/60000)}`));
    const extra=[];
    db.members.forEach(m=>{
      hist(m).forEach((x,idx)=>{
        if(x.ts>=a&&x.ts<b){
          const key=`${m.id}:${Math.floor(x.ts/60000)}`;
          if(!seen.has(key)){
            seen.add(key);
            extra.push({id:-(m.id*100+idx+1),m:m.id,l:m.vip||((m.id*7+idx)%76)+1,in:x.ts,out:x.ts+x.stay*MIN,hist:true});
          }
        }
      });
    });
    rows=rows.concat(extra);
  }
  return rows;
}

function rangeDenies(rng=trfRange()){
  const[a,b]=rangeBounds(rng);
  return db.denies.filter(d=>d.ts>=a&&d.ts<b).sort((x,y)=>y.ts-x.ts);
}

const dayVisits=()=>rangeVisits('today');

PARTS['traffic-range']=()=>{
  const rng=trfRange();
  return`<div class="seg" role="group" aria-label="بازه زمانی ترددها">${TRF_RANGES.map(([k,t])=>`<button type="button" data-act="trf-range" data-v="${k}" aria-pressed="${rng===k}">${t}</button>`).join('')}</div>`;
};

PARTS['traffic-actions']=()=>{
  const late=inside().filter(isLate).length,used=inside().length;
  return btn('ثبت ورود سریع','trf-checkin',{i:'in',k:'pri sm'})
    +(late?btn(`خروج معوق‌ها (${fa(late)})`,'late-dlg',{i:'out',k:'bad sm'}):'')
    +(used?btn('پایان روز','all-ask',{i:'out',k:'quiet sm'}):'');
};

PARTS['traffic-sum']=()=>{
  const rng=trfRange(),rows=rangeVisits(rng),den=rangeDenies(rng);
  const here=inside().length,capPct=Math.min(100,Math.round(here/84*100));
  const lateNow=inside().filter(isLate).length;
  const total=rows.length,outCnt=rows.filter(v=>v.out).length;
  const stays=rows.map(v=>(v.out||now())-v.in).filter(x=>x>0);
  const avgMs=stays.length?sum(stays)/stays.length:0;
  const maxMs=Math.max(1,db.set.lateHours)*3600000;
  const avgPct=Math.min(100,Math.round(avgMs/maxMs*100));
  const issueCnt=lateNow+den.length;
  const issuePct=Math.min(100,Math.round(issueCnt/Math.max(1,total+den.length)*100));
  const rngLabel=(TRF_RANGES.find(x=>x[0]===rng)||TRF_RANGES[0])[1];
  const lastIn=rows.length?rows.reduce((a,b)=>a.in>b.in?a:b):null;
  const kpi=(label,val,sub,pctVal,color,cls='')=>`<div class="trf-kpi${cls?' '+cls:''}">
    <div class="trf-kpi-top"><span class="trf-dot" style="background:${color};box-shadow:0 0 8px ${color}"></span><span>${label}</span></div>
    <b>${val}</b>
    <small>${sub}</small>
    <div class="led-track sm"><i style="width:${Math.max(4,pctVal)}%;--led-c:${color}"></i></div>
  </div>`;
  return`<div class="trf-kpis">
    ${kpi('در سالن الان',`${fa(here)} <i>از ۸۴</i>`,`${pct(capPct)} ظرفیت سالن`,capPct,lateNow?'#ef4444':'#38bdf8')}
    ${kpi(`کل تردد (${rngLabel})`,num(total),lastIn?`آخرین ورود ${tm(lastIn.in)} · ${fa(outCnt)} خارج‌شده`:'ورودی ثبت نشده',Math.min(100,Math.round(total/Math.max(24,84*(rng==='7d'?5:1))*100)),'#f97316')}
    ${kpi('میانگین مدت تمرین',avgMs?durL(avgMs):'—',`سقف مجاز کمد: ${fa(db.set.lateHours)} ساعت`,avgPct,avgPct>80?'#f59e0b':'#22c55e')}
    ${kpi('معوق و ردشده',`${fa(lateNow)} <small>معوق</small> · ${fa(den.length)} <small>ردشده</small>`,den.length?'نیاز به بررسی یا تمدید':'وضعیت تردد بدون خطا',issueCnt?Math.max(18,issuePct):4,issueCnt?'#ef4444':'#22c55e',issueCnt?'is-alert':'')}
  </div>`;
};

PARTS['traffic-hourly']=()=>{
  const rng=trfRange(),rows=rangeVisits(rng);
  const startH=6,endH=23,buckets=[];
  for(let h=startH;h<=endH;h++)buckets.push({h,n:0});
  rows.forEach(v=>{const h=new Date(v.in).getHours();if(h>=startH&&h<=endH)buckets[h-startH].n++});
  const mx=Math.max(1,...buckets.map(b=>b.n));
  const peak=buckets.reduce((a,b)=>b.n>a.n?b:a,buckets[0]);
  const curH=new Date(now()).getHours();
  return`<section class="sheet fin-cab trf-hr">
    <header>
      <h2>تردد ساعتی (${(TRF_RANGES.find(x=>x[0]===rng)||TRF_RANGES[0])[1]})</h2>
      <span class="fin-sub">${peak.n?`شلوغ‌ترین ساعت: <b>${fa(peak.h)}:۰۰</b> (${fa(peak.n)} ورود)`:'هنوز ورودی ثبت نشده'}</span>
    </header>
    <div class="trf-bars" role="img" aria-label="نمودار تردد ساعتی">${buckets.map(b=>{
      const p=b.n?Math.max(10,Math.round(b.n/mx*100)):3;
      const isPeak=b.n>0&&b.n===mx,isNow=rng==='today'&&b.h===curH;
      return`<div class="trf-b${isPeak?' is-peak':''}${isNow?' is-now':''}${b.n?'':' is-z'}" title="ساعت ${fa(b.h)}:۰۰ — ${fa(b.n)} ورود">
        <em>${fa(b.n)}</em>
        <span class="trf-col"><i style="height:${p}%"></i></span>
        <small>${fa(b.h)}</small>
      </div>`;
    }).join('')}</div>
  </section>`;
};

PARTS['traffic-seg']=()=>{
  const r=rangeVisits(),inCnt=r.filter(v=>!v.out).length,denCnt=rangeDenies().length;
  return segs('traffic.f',[
    ['all','همه','',r.length],
    ['in','در سالن','busy',inCnt],
    ['out','خارج‌شده','off',r.length-inCnt],
    ['denied','ورودهای ردشده','late',denCnt]
  ],'traffic-seg traffic-table','وضعیت تردد');
};

function trafficRows(){
  const{q,f,sort}=ui.traffic,n=norm(q);let r=rangeVisits();
  if(f==='in')r=r.filter(v=>!v.out);
  else if(f==='out')r=r.filter(v=>!!v.out);
  if(n)r=r.filter(v=>/^\d{1,2}$/.test(n)?v.l===+n:matchMember(M(v.m),n,true));
  const k={name:v=>full(M(v.m)),l:v=>v.l,in:v=>v.in,out:v=>v.out||1e15,dur:v=>(v.out||now())-v.in,st:v=>v.out?2:isLate(v)?0:1}[sort.k];
  return sorted(r,k,sort.d);
}

function durBarHtml(ms,isOut,late){
  const maxMs=Math.max(1,db.set.lateHours)*3600000;
  const pc=Math.min(100,Math.max(5,Math.round(ms/maxMs*100)));
  const col=late||pc>=90?'#ef4444':pc>=60?'#f59e0b':'#22c55e';
  return`<div class="trf-dur"><span>${durL(ms)}</span><span class="led-track sm trf-dur-bar"><i style="width:${pc}%;--led-c:${isOut?'#64748b':col}"></i></span></div>`;
}

function visitTable(rows,sortable=true){
  const h=(k,t)=>sortable?th('traffic',k,t):`<th scope="col">${t}</th>`,showDate=trfRange()==='7d';
  return`<table class="tbl"><thead><tr>${h('name','نام عضو')}${h('l','کمد')}${h('in','ورود')}${h('out','خروج')}${h('dur','مدت حضور')}${h('st','وضعیت')}<th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${rows.map(v=>{
    const m=M(v.m),mid=m?m.id:v.m,late=!v.out&&isLate(v),st=v.out?'off':late?'late':'busy',ms=(v.out||now())-v.in;
    return`<tr${v.hist?'':` data-ctx="visit:${v.id}"`} class="${late?'row-late':''}">
      <td><button type="button" class="link" data-act="file" data-id="${mid}">${esc(full(m))}</button></td>
      <td>${plate(v.l,v.out?'free':st)}</td>
      <td>${showDate?`<span class="mut">${dShort(v.in)}</span> `:''}${tm(v.in)}</td>
      <td>${v.out?tm(v.out):'<span class="mut">در سالن</span>'}</td>
      <td>${durBarHtml(ms,!!v.out,late)}</td>
      <td>${tag(v.out?'خارج‌شده':late?'معوق':'حاضر',st)}</td>
      <td><div class="acts">${v.out?'':btn('باز کردن قفل','open',{i:'unlock',k:'sm',d:{no:v.l}})+btn('ثبت خروج','out',{i:'out',k:'sm',d:{v:v.id}})}${m?btn('','file',{i:'file',k:'quiet ico sm',d:{id:mid},title:'پرونده '+full(m)}):''}</div></td>
    </tr>`}).join('')}</tbody></table>`;
}

function denyTable(){
  const n=norm(ui.traffic.q);
  let rows=rangeDenies();
  if(n)rows=rows.filter(x=>matchMember(M(x.m),n,true)||norm(x.why).includes(n));
  if(!rows.length)return empty('ورود ردشده‌ای ثبت نشده','در این بازه همه ورودها مجاز بوده‌اند.',btn('نمایش همه ترددها','see',{d:{r:'traffic',f:'all'}}));
  const showDate=trfRange()==='7d';
  return`<div class="tw fit"><table class="tbl"><thead><tr><th scope="col">نام عضو</th><th scope="col">زمان</th><th scope="col">علت رد شدن</th><th scope="col">وضعیت اشتراک</th><th scope="col"><span class="sr">عملیات</span></th></tr></thead><tbody>${rows.map(x=>{
    const m=M(x.m),mid=m?m.id:x.m,[st,c]=m?MST[mst(m)]:['نامشخص','off'];
    return`<tr data-ctx="member:${mid}">
      <td><button type="button" class="link" data-act="file" data-id="${mid}">${esc(full(m))}</button></td>
      <td>${showDate?`<span class="mut">${dShort(x.ts)}</span> `:''}${tm(x.ts)}</td>
      <td><span class="neg">${esc(x.why||'مجاز نیست')}</span></td>
      <td>${tag(st,c)}${m&&m.debt?` <span class="neg" style="font-size:12px">(${num(m.debt)})</span>`:''}</td>
      <td><div class="acts">${m?btn('تمدید','file',{i:'cash',k:'pri sm',d:{id:mid,tab:'fee'}})+btn('+۱ روز مهلت','grace',{i:'clock',k:'sm',d:{id:mid,days:1},off:m.cancelled})+btn('','file',{i:'file',k:'quiet ico sm',d:{id:mid},title:'پرونده'}):''}</div></td>
    </tr>`;
  }).join('')}</tbody></table></div>`;
}

PARTS['traffic-table']=()=>{
  if(ui.traffic.f==='denied')return denyTable();
  const r=trafficRows();
  return r.length?`<div class="tw fit">${visitTable(r)}</div>`:empty('ترددی پیدا نشد','بازه زمانی دیگری را امتحان کنید یا فیلتر را روی «همه» بگذارید.',btn('پاک کردن فیلتر','see',{d:{r:'traffic',f:'all'}}));
};

Object.assign(ACTS,{
  'trf-range':d=>{ui.traffic.range=d.v;paint('traffic-range','traffic-sum','traffic-hourly','traffic-seg','traffic-table')},
  'trf-checkin':()=>{closePop();closeDlg();closeFile();Object.assign(cmd,{q:'',i:0,assign:null,open:true});const e=$('#cmd');if(e){e.value='';e.focus()}cmdPaint()}
});

MENUS.visit=id=>{const v=V(id);if(!v)return['تردد یافت نشد',[]];const m=M(v.m);return[esc(full(m)),[
  !v.out&&{t:`باز کردن کمد ${fa(v.l)}`,i:'unlock',f:()=>run('locker.open',{no:v.l})},
  !v.out&&{t:'ثبت خروج و آزادسازی',i:'out',f:()=>run('visit.out',{v:id})},
  m&&{t:'باز کردن پرونده عضو',i:'file',f:()=>openFile(m.id)}]]};
