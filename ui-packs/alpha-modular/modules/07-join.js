'use strict';
/* ==========================================================================
   join: ثبت عضو جدید — کارت عضویت زنده، نوار پیشرفت ۴ مرحله‌ای، اثر انگشت تاشو
   ========================================================================== */
const freshJoin=()=>Object.assign(newPlan((db.tariffs[0]||{id:'daily'}).id),{first:'',last:'',phone:'',nid:'',g:(curSlot()||{g:'m'}).g,ins:true,fingers:[false,false,false],fingerOpen:false,err:{},tried:false,done:null});
const nextMemberId=()=>db.members.reduce((mx,m)=>Math.max(mx,+m.id||0),100)+1;
const joinDup=j=>j&&j.phone&&j.phone.length>=10?db.members.find(m=>m.phone===j.phone):null;

PAGES.join={t:'ثبت عضو جدید',init(){if(!ui.join||ui.join.done)ui.join=freshJoin()},html:()=>`<div class="join">${part('join-main')}${part('join-side','join-s')}</div>`};

PARTS['join-steps']=()=>{
  const j=ui.join;if(!j||j.done)return'';
  const idOk=!!(j.first.trim()&&j.last.trim()&&/^09\d{9}$/.test(j.phone)&&!joinDup(j)&&(j.nid?nidOk(j.nid):!j.ins));
  const planOk=!!(j.tariff&&j.sessions>0);
  const payOk=!!j.method;
  const fCnt=j.fingers.filter(Boolean).length;
  const steps=[
    ['j-sec-id','۱. مشخصات',idOk,true],
    ['j-sec-plan','۲. رشته و اشتراک',planOk,idOk],
    ['j-sec-pay','۳. پرداخت',payOk,idOk&&planOk],
    ['j-sec-finger',fCnt?`۴. اثر انگشت (${fa(fCnt)})`:'۴. اثر انگشت (اختیاری)',fCnt>0,false]
  ];
  return`<div class="j-steps" role="navigation" aria-label="پیشرفت فرم ثبت‌نام">${steps.map(([id,t,done,cur],idx)=>{
    const cls=done?'is-done':(idx===0&&!idOk)||(cur&&!done)?'is-cur':'';
    return`<button type="button" class="j-step ${cls}" data-act="join-jump" data-v="${id}"><i class="j-sdot"></i><span>${t}</span>${done?'<b>✓</b>':''}</button>`;
  }).join('')}</div>`;
};

PARTS['join-main']=()=>{
  const j=ui.join;
  if(j.done){const m=M(j.done.id);if(!m)return`<section class="sheet done">${tag('اشتراک فعال شد','free')}<div><h1>عضویت ثبت شد</h1><p class="mut">شماره عضویت ${fa(j.done.id)}</p></div><div class="row mid">${btn('ثبت عضو بعدی','join-new',{i:'userplus',k:'pri big'})}</div></section>`;return`<section class="sheet done">${tag('اشتراک فعال شد','free')}<div><h1>${esc(full(m))} عضو شد</h1><p class="mut">شماره عضویت ${fa(m.id)}، ${fa(m.total)} جلسه تا ${dLong(m.end)}</p></div>
    <div class="row mid">${openVisit(m.id)?'':btn('ثبت ورود همین حالا','checkin',{i:'in',k:'pri big',d:{id:m.id}})}${j.done.pay?btn('چاپ رسید','print',{i:'print',k:'big',d:{id:j.done.pay}}):''}${btn('پرونده عضو','file',{i:'file',k:'big',d:{id:m.id}})}${btn('ثبت عضو بعدی','join-new',{i:'userplus',k:'quiet big'})}</div></section>`}
  return`<form class="sheet j-form" data-submit="join-save" novalidate>
    <header><h1>ثبت عضو جدید</h1>${btn('پاک کردن فرم','join-new',{k:'quiet sm'})}</header>
    ${part('join-steps')}
    <div id="j-sec-id">${part('join-id','block')}</div>
    <div id="j-sec-plan">${part('join-plan','block')}</div>
    <div id="j-sec-pay">${part('join-pay','block')}</div>
    <div id="j-sec-finger">${part('join-finger','block')}</div>
    <button type="submit" class="sr" tabindex="-1">ثبت</button>
  </form>`;
};

PARTS['join-dup']=()=>{
  const dup=joinDup(ui.join);if(!dup)return'';
  const[st,c]=MST[mst(dup)];
  return`<div class="j-dup" role="alert">
    <div>
      <b>این شماره موبایل قبلاً ثبت شده است!</b>
      <small>${esc(full(dup))} · عضو ${fa(dup.id)} · ${esc(plan(dup.tariff).name)} ${tag(st,c)}</small>
    </div>
    <div class="row mid">${btn('باز کردن پرونده و تمدید','file',{i:'file',k:'pri sm',d:{id:dup.id,tab:'fee'}})}</div>
  </div>`;
};

PARTS['join-id']=()=>{const e=ui.join.err;return`<header><h2>مشخصات</h2></header><div class="g4">${inp('نام','join.first',{paint:'join-side join-steps',err:e.first})}${inp('نام خانوادگی','join.last',{paint:'join-side join-steps',err:e.last})}${inp('شماره موبایل','join.phone',{type:'digits',max:11,ph:'۰۹۱۲۳۴۵۶۷۸۹',paint:'join-dup join-steps',err:e.phone})}${inp('کد ملی','join.nid',{type:'digits',max:10,ph:'۱۰ رقم',paint:'join-steps',err:e.nid})}</div>
  ${part('join-dup')}
  <div class="row mid"><span class="lbl">جنسیت</span>${segs('join.g',[['m','آقا'],['f','خانم']],'join-id join-side','جنسیت')}</div>`};

PARTS['join-plan']=()=>{
  const j=ui.join,P='join-plan join-pay join-side join-steps';
  return`<header><h2>رشته و اشتراک</h2></header>
  <div class="opts j-plans" role="radiogroup" aria-label="رشته و تعرفه">${plans().map(t=>`<button type="button" role="radio" aria-checked="${t.id===j.tariff}" class="opt j-plan${t.pack?' is-pack':''}" data-act="join-plan" data-v="${t.id}"><span class="j-pled" aria-hidden="true"></span><div class="j-ptop"><b>${esc(t.name)}</b>${t.pack?'<span class="j-pbadge">پکیج</span>':''}</div><small>${fa(t.sessions)} جلسه · ${fa(t.days)} روز</small><strong>${num(t.price)} <small>تومان</small></strong></button>`).join('')}</div>
  <div class="row"><div style="width:152px">${stepper('تعداد جلسات','join.sessions',1,90,'join-side',P)}</div><div style="width:152px">${stepper('روز اضافه مهلت','join.extra',0,60,'join-side',P)}</div>${sw('بیمه ورزشی یک‌ساله','join.ins',{paint:P,sub:`${toman(db.set.insurance)}، ۳۶۵ روز از امروز`})}</div>`;
};

PARTS['join-pay']=()=>`<header><h2>پرداخت شهریه</h2></header>${payFields('join','join-pay join-side join-steps')}`;

PARTS['join-finger']=()=>{
  const j=ui.join,cnt=j.fingers.filter(Boolean).length,open=!!j.fingerOpen||!!(ui.enroll&&ui.enroll.key==='join');
  return`<div class="j-fold${open?' is-open':''}">
    <button type="button" class="j-fold-h" data-act="join-finger-toggle" aria-expanded="${open}">
      <span class="j-fold-t">${ic('finger')}<b>اثر انگشت</b><small>(اختیاری)</small></span>
      <span class="grow"></span>
      <span class="j-fled${cnt?' is-on':''}"><i></i>${fa(cnt)} از ۳ ثبت شده</span>
      <span class="j-fchev">${open?'▴':'▾'}</span>
    </button>
    ${open?`<div class="j-fold-b">${fingerSlots('join',j.fingers)}</div>`:''}
  </div>`;
};

const mcard=o=>`<div class="mcard mcard-tac">
  <header>
    <span class="mc-club"><i></i><b>${esc(db.set.club)}</b></span>
    <span class="mc-plan">${esc(o.plan)}</span>
  </header>
  <div class="mc-mid">
    <h3>${esc(o.name)}</h3>
    ${o.phone?`<small class="ltr">${fa(o.phone)}</small>`:''}
  </div>
  <footer>
    <div><span>شماره عضویت</span><b>${fa(o.id)}</b></div>
    <div><span>${fa(o.sessions)} جلسه · اعتبار تا</span><b>${dShort(o.end)}</b></div>
  </footer>
</div>`;

PARTS['join-side']=()=>{
  const j=ui.join;
  if(j.done){
    const m=M(j.done.id),p=j.done.pay?db.payments.find(x=>x.id===j.done.pay):null;
    const card=m?mcard({name:full(m),id:m.id,plan:plan(m.tariff).name,sessions:m.total,end:m.end,phone:m.phone}):'';
    return`<div class="stack" style="gap:12px">${card}${p?`<div class="rc-cab"><div class="rc-slot" aria-hidden="true"></div><div class="rc-w"><div class="rc">${rcLines(Object.assign({},p,{t:plan(p.tariff)}))}</div></div></div>`:''}</div>`;
  }
  const b=bill(j),n=j.fingers.filter(Boolean).length,end=now()+(b.t.days+j.extra)*DAY;
  const fullName=[j.first.trim(),j.last.trim()].filter(Boolean).join(' ')||'عضو جدید';
  const card=mcard({name:fullName,id:nextMemberId(),plan:b.t.name,sessions:j.sessions,end,phone:j.phone});
  return`<div class="stack" style="gap:12px">
    ${card}
    <div class="rc-cab">
      <div class="rc-slot" aria-hidden="true"></div>
      <div class="rc-w"><div class="rc">${rcLines(b)}</div></div>
      <div class="stack" style="margin-top:12px;gap:8px">
        ${btn('ثبت‌نام و فعال‌سازی اشتراک','join-save',{i:'check',k:'pri big wide'})}
        <p class="rc-foot">${j.method==='deal'?'بدون دریافت وجه':PAY[j.method][0]+' · '+toman(b.paid)}${n?` · ${fa(n)} اثر انگشت`:''}</p>
      </div>
    </div>
  </div>`;
};

function joinErrors(j){
  const e={},dup=j.phone&&db.members.find(m=>m.phone===j.phone);
  if(!j.first.trim())e.first='نام را بنویسید';
  if(!j.last.trim())e.last='نام خانوادگی را بنویسید';
  if(!/^09\d{9}$/.test(j.phone))e.phone='۱۱ رقم است و با ۰۹ شروع می‌شود';else if(dup)e.phone=`برای ${esc(full(dup))} (عضو ${fa(dup.id)}) ثبت شده است`;
  if(j.nid?!nidOk(j.nid):j.ins)e.nid=j.nid?'رقم‌های این کد ملی درست نیست':'برای بیمه، کد ملی لازم است';
  return e;
}

document.addEventListener('change',ev=>{
  const j=ui.join;if(!j||!j.tried||j.done||!/^f-join-(first|last|phone|nid|ins)$/.test(ev.target.id))return;
  const e=joinErrors(j);if(JSON.stringify(e)===JSON.stringify(j.err))return;
  j.err=e;setTimeout(()=>paint('join-id','join-steps'),0);
});

Object.assign(ACTS,{
  'join-plan':d=>{const t=plan(d.v);Object.assign(ui.join,{tariff:t.id,sessions:t.sessions});paint('join-plan','join-pay','join-side','join-steps')},
  'join-finger-toggle':()=>{ui.join.fingerOpen=!ui.join.fingerOpen;paint('join-finger')},
  'join-jump':d=>{const el=document.getElementById(d.v);if(el)el.scrollIntoView({behavior:'smooth',block:'start'})},
  'join-new':()=>{ui.enroll=null;ui.join=freshJoin();mount();const f=$('#f-join-first');if(f)f.focus()},
  'join-save':async()=>{
    const j=ui.join;if(j.done)return;
    j.tried=true;j.err=joinErrors(j);paint('join-id','join-steps');
    const k=Object.keys(j.err)[0];
    if(k){toast('فرم کامل نیست؛ موردهای قرمز را درست کنید','err');const el=$('#f-join-'+k);if(el){el.focus();el.scrollIntoView({block:'center'})}return}
    ui.enroll=null;
    const r=await run('member.add',{d:{k:j.k,first:j.first,last:j.last,phone:j.phone,nid:j.nid,g:j.g,tariff:j.tariff,sessions:j.sessions,extra:j.extra,ins:j.ins,method:j.method,paid:j.paid,rest:j.rest,fingers:j.fingers.slice()}});
    if(r){j.done={id:r.id,pay:r.pay};paint('join-main','join-side');$('#view').scrollTop=0;beep(880,.09);beep(1175,.12,.1)}
  }
});
