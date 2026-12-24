'use strict';
/* ==========================================================================
   data: داده آزمایشی، پرس‌وجوها و همه عملیات برنامه (OPS)
   در حالت زنده، هر عملیات اول به مسیر متناظرش در مانیفست فرستاده می‌شود.
   ========================================================================== */
function seed(){
  let s=140506;
  const rnd=()=>{s=s+0x6D2B79F5|0;let t=Math.imul(s^s>>>15,1|s);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296};
  const int=(a,b)=>a+Math.floor(rnd()*(b-a+1)),pick=a=>a[Math.floor(rnd()*a.length)];
  const T=now(),D0=sod(T),H=(T-D0)/HOUR,at=(d,h)=>d+Math.round(h*60)*MIN;
  const hex=n=>Array.from({length:n},()=>int(0,15).toString(16)).join('');
  const MF='امیرحسین محمدرضا علی مهدی حسین رضا سعید آرش پویا کیان سینا نیما بهنام فرهاد حمید مجید شایان آرمان پارسا ماهان ایمان یاسین کامران بهروز مسعود امید میلاد داوود سامان عرفان'.split(' ');
  const FF='زهرا فاطمه مریم نرگس سارا الهام نگار مهسا پریسا شیما نازنین هانیه ریحانه ساناز آیدا مینا لیلا سپیده شقایق بهاره نسترن مهدیه یگانه الناز فرزانه سمیرا حدیث ترانه غزل ستاره'.split(' ');
  const LN='رضایی محمدی کریمی احمدی حسینی مرادی جعفری رحیمی قاسمی ابراهیمی صادقی اکبری نوری یوسفی کاظمی سلیمانی شریفی باقری حیدری طاهری فرهادی امینی زارعی عباسی موسوی هاشمی نجفی رستمی بهرامی شفیعی کیانی صالحی توکلی فتحی اسدی عزیزی ملکی نظری پناهی دهقان شجاعی وحیدی خسروی مقدم تهرانی شیرازی نیک‌پور آقایی درویشی پورمحمد'.split(' ');
  const tariffs=[
    {id:'t1',name:'بدنسازی ۱۲ جلسه',sport:'بدنسازی',sessions:12,days:30,price:1450000},
    {id:'t2',name:'بدنسازی ۲۴ جلسه',sport:'بدنسازی',sessions:24,days:30,price:2350000},
    {id:'t3',name:'کراس‌فیت',sport:'کراس‌فیت',sessions:12,days:30,price:2300000},
    {id:'t4',name:'تی‌آرایکس',sport:'تی‌آرایکس',sessions:12,days:30,price:1900000},
    {id:'t5',name:'بوکس',sport:'بوکس',sessions:12,days:30,price:1850000},
    {id:'t6',name:'یوگا',sport:'یوگا',sessions:8,days:30,price:1400000},
    {id:'t7',name:'پیلاتس',sport:'پیلاتس',sessions:12,days:30,price:1750000},
    {id:'t8',name:'ای‌ام‌اس',sport:'ای‌ام‌اس',sessions:8,days:30,price:4200000}
  ];
  const packages=[
    {id:'p1',title:'بدنسازی و کراس‌فیت',price:3100000,weekly:4,parts:['بدنسازی','کراس‌فیت']},
    {id:'p2',title:'یوگا و پیلاتس',price:2600000,weekly:3,parts:['یوگا','پیلاتس']},
    {id:'p3',title:'بوکس و بدنسازی',price:2850000,weekly:4,parts:['بوکس','بدنسازی']}
  ];
  const taste={m:['t1','t1','t1','t2','t2','t3','t5','t4','t8'],f:['t1','t1','t2','t6','t6','t7','t7','t4','t8']};
  const nid=()=>{const d=[0,0,int(1,8),int(0,9),int(0,9),int(0,9),int(0,9),int(0,9),int(0,9)],r=d.reduce((a,x,i)=>a+x*(10-i),0)%11;return d.join('')+(r<2?r:11-r)};

  /* اعضا و پرداخت‌ها */
  const members=[],payments=[];
  for(let i=0;i<420;i++){
    const g=rnd()<.57?'m':'f',tid=pick(taste[g]),t=tariffs.find(x=>x.id===tid),r=rnd();
    const ago=r<.65?int(0,23):r<.74?int(25,29):int(31,125);
    const start=at(D0-ago*DAY,ago?8.5+rnd()*12.5:8+rnd()*Math.max(.5,H-8.4));
    const m={id:1001+i,first:pick(g==='m'?MF:FF),last:pick(LN),g,phone:'09'+pick(['12','13','15','19','35','36','38','21','30','01'])+int(1000000,9999999),nid:nid(),tariff:t.id,total:t.sessions,used:0,start,end:start+t.days*DAY,debt:0,disc:0,ins:null,vip:null,fingers:[rnd()<.9,rnd()<.55,rnd()<.2],cancelled:false,joined:start,sub:'S-'+(48210+i*7)};
    m.used=ago>30?int(Math.floor(t.sessions*.5),t.sessions):Math.min(t.sessions-1,Math.round(t.sessions*ago/30*(.55+rnd()*.5)));
    members.push(m);
    const k=int(1,7);let ts=start;
    for(let j=0;j<k;j++){
      const first=j===k-1,base=Math.round(t.price*(1-j*.012)/1e4)*1e4,ins=(first||rnd()<.1)&&rnd()<.68?250000:0,total=base+ins,q=rnd();
      const p={id:0,m:m.id,ts,tariff:t.id,base,ins,total,paid:total,debt:0,disc:0,deal:0,method:q<.54?'pos':q<.69?'cash':q<.86?'c2c':q<.955?'online':'deal',kind:first?'new':'renew',sub:j?'S-'+(20000+i*7+j):m.sub};
      if(p.method==='deal'){p.paid=0;p.deal=total}
      else{const z=rnd();
        if(!j&&z<.13){p.debt=Math.max(1e5,Math.round(total*(.2+rnd()*.4)/5e4)*5e4);p.paid=total-p.debt;m.debt=p.debt}
        else if(z>.9){p.disc=Math.round(total*(.05+rnd()*.12)/1e4)*1e4;p.paid=total-p.disc;if(!j)m.disc=p.disc}}
      if(ins&&!m.ins)m.ins=ts+365*DAY;
      payments.push(p);m.joined=ts;
      ts=at(sod(ts)-int(31,38)*DAY,8.5+rnd()*12.5);
    }
  }
  payments.sort((a,b)=>a.ts-b.ts).forEach((p,i)=>p.id=i+1);

  /* کمدها، VIP و ترددهای امروز */
  const gAt=h=>h<8.5||h>=14.5?'m':'f',pool={m:[],f:[]};
  members.forEach(m=>{if(m.end>T&&m.total>m.used)pool[m.g].push(m)});
  const take=g=>pool[g].splice(Math.floor(rnd()*pool[g].length),1)[0];
  const lockers=Array.from({length:84},(_,i)=>({no:i+1,off:false,note:'',vip:null,visit:null}));
  [[18,'لولای در شکسته'],[45,'قفل برقی سوخته'],[72,'منتظر قطعه یدکی']].forEach(([n,w])=>Object.assign(lockers[n-1],{off:true,note:w}));
  const vips=[7,36,3,21,50,64,77].map((n,i)=>{const m=take(i<2?gAt(H-1):i%2?'m':'f');m.vip=n;lockers[n-1].vip=m.id;return m});
  const spare=lockers.filter(L=>!L.off&&!L.vip).map(L=>L.no),visits=[];
  const add=(m,l,a,b)=>visits.push({id:0,m:m.id,l,in:a,out:b});
  const load=h=>.55*Math.exp(-((h-7)**2)/1.6)+.85*Math.exp(-((h-10)**2)/4)+Math.exp(-((h-18.6)**2)/6)+.1;
  for(let i=0,n=Math.round((H-6)*4.4);i<n;i++){
    let h;do h=6.2+rnd()*(H-7.4);while(rnd()>load(h));
    add(take(gAt(h)),pick(spare),at(D0,h),at(D0,Math.min(H-.06,h+.85+rnd()*1.2)));
  }
  vips.slice(0,2).forEach((m,i)=>add(m,m.vip,T-Math.round(26+i*52)*MIN,null));
  const grab=()=>spare.splice(Math.floor(rnd()*spare.length),1)[0];
  for(let i=0;i<34;i++){const h=H-(.08+Math.pow(rnd(),1.35)*3.3);add(take(gAt(h)),grab(),at(D0,h),null)}
  for(let i=0;i<5;i++){const h=Math.max(6.03+i*.05,H-(4.2+rnd()*1.9));add(take(gAt(h)),grab(),at(D0,h),null)}
  visits.sort((a,b)=>a.in-b.in).forEach((v,i)=>{v.id=i+1;if(!v.out)lockers[v.l-1].visit=v.id});
  const old=members.filter(m=>m.end<T-2*DAY);
  const denies=[14,97,262].map((d,i)=>{const m=old[i*9+4];return{m:m.id,ts:T-d*MIN,why:`اشتراک ${fa(Math.max(1,Math.floor((T-m.end)/DAY)))} روز پیش تمام شده است`}});

  /* استرداد نمونه و بستن‌های قبلی صندوق */
  const rm=members.find(m=>m.start>T-9*DAY&&m.start<T-3*DAY&&!m.vip&&!visits.some(v=>v.m===m.id));
  rm.cancelled=true;rm.debt=0;
  const refunds=[{id:1,doc:'R-1007',ts:T-150*MIN,m:rm.id,sub:rm.sub,amount:900000,why:'مشکل پزشکی',note:'با ارائه نامه پزشک'}];
  const closings=[1,2,3,4,5].map(d=>{
    const a=D0-d*DAY,p=payments.filter(x=>x.ts>=a&&x.ts<a+DAY),cash=sum(p.filter(x=>x.method==='cash'),x=>x.paid),diff=[0,-20000,0,0,50000][d-1];
    return{day:a,ts:at(a,23.1),received:sum(p,x=>x.paid),refunds:0,cash,counted:cash+diff,diff};
  });

  /* سخت‌افزار */
  const boards=[18,22,17,31,20,26].map((ms,i)=>({id:i+1,ip:'192.168.1.20'+(i+1),online:true,ms,rssi:-48-i*3}));
  const devices=[
    {id:'relay',bus:'usb',name:'رله USB دربازکن (Devantech)',spec:'USB VID_04D8&PID_FFEE',on:true,info:'آماده فرمان'},
    {id:'zk9500',bus:'usb',name:'اسکنر اثر انگشت (Digent IZZIX)',spec:'USB VID_1053&PID_0100',on:true,info:'۵۰۰ نقطه در اینچ'},
    {id:'mifare',bus:'com',name:'ریدر کارت RFID / Mifare',spec:'COM3 · CP210x 10C4:EA60 / 0471:0222',on:true,info:'آخرین کارت ۱۲ دقیقه پیش'},
    {id:'recep',bus:'lan',name:'سیستم پذیرش',spec:'192.168.1.100',on:true,info:'آی‌پی ثابت'},
    {id:'term',bus:'lan',name:'ترمینال بیومتریک ورودی (.101)',spec:'192.168.1.101:43101',on:true,info:'ثبت تردد، گیت و اثر انگشت ۴۹۸ بایتی'},
    {id:'term-lk',bus:'lan',name:'ترمینال بیومتریک کمد (.102)',spec:'192.168.1.102:43102',on:true,info:'حالت فقط-کمد (IsTriggerLocker)'},
    {id:'gw',bus:'lan',name:'گیت‌وی شبکه',spec:'192.168.1.1',on:true,info:'پاسخ در ۲ میلی‌ثانیه'}
  ];
  const log=[
    [1,'ok','برد ۳','فرمان رله رسید، پاسخ در ۱۷ میلی‌ثانیه'],[3,'ok','ترمینال ورودی','اثر انگشت تطبیق داده شد'],
    [9,'warn','برد ۴','پاسخ دیر رسید، وضعیت از کش خوانده شد'],[14,'warn','ترمینال ورودی','ورود رد شد، اشتراک منقضی'],
    [21,'ok','ریدر کارت','کارت خوانده شد'],[34,'ok','برد ۶','اتصال دوباره برقرار شد'],[36,'err','برد ۶','پاسخی در ۱۵۰۰ میلی‌ثانیه نرسید'],
    [58,'ok','رله USB','دربازکن ورودی فعال شد'],[95,'ok','پل بیومتریک','۳ کاربر با ترمینال همگام شد']
  ].map(([d,lvl,src,msg])=>({ts:T-d*MIN,lvl,src,msg}));
  const who=i=>{const m=members[i];return m.first+' '+m.last};
  const queue=[
    {id:5,ts:T-4*MIN,op:'push',who:who(41),dev:'ترمینال ورودی',st:'ok',note:''},
    {id:4,ts:T-19*MIN,op:'finger',who:who(97),dev:'اسکنر پذیرش',st:'ok',note:''},
    {id:3,ts:T-31*MIN,op:'copy',who:who(120),dev:'ترمینال ورودی به اسکنر پذیرش',st:'err',note:'ترمینال مشغول بود'},
    {id:2,ts:T-66*MIN,op:'purge',who:'۱۴ کاربر منقضی',dev:'ترمینال ورودی',st:'ok',note:''},
    {id:1,ts:T-88*MIN,op:'del',who:who(203),dev:'ترمینال ورودی',st:'ok',note:''}
  ];

  /* سانس‌ها، پشتیبان‌ها، نسخه */
  const slots=[];
  for(let d=0;d<7;d++){
    const e=d%2===0,a=(start,end,title,g)=>slots.push({id:slots.length+1,day:d,start,end,title,g});
    a('06:00','08:30','بدنسازی صبح','m');
    if(e)a('08:30','14:30','بدنسازی','f');else{a('08:30','10:00','پیلاتس','f');a('10:00','14:30','بدنسازی','f')}
    if(e){a('15:00','18:00','بدنسازی','m');a('18:00','19:30','کراس‌فیت','m');a('19:30','23:00','بدنسازی','m')}else a('15:00','23:00','بدنسازی و بوکس','m');
  }
  const backups=[1,2,3,4,5,6,8].map((d,i)=>({id:7-i,ts:at(D0-d*DAY,23),mb:+(18.7-d*.07).toFixed(1),sum:hex(64),ok:i===3?null:true,copy:i!==5}));
  return{
    set:{club:'آلفا فیتنس',insurance:250000,lockSec:5,lateHours:4,friClosed:new Date(T).getDay()!==5,note:'سانس بانوان ۸:۳۰ تا ۱۴:۳۰. ساعت ۱۴:۳۰ تا ۱۵ نظافت سالن.'},
    tariffs,packages,slots,members,payments,refunds,closings,visits,denies,lockers,boards,devices,queue,log,backups,
    mock:true,lcd:null,bornaSync:{enabled:true,running:false,dir:'D:\\BackUp',intervalSec:30,lastFile:'',lastSyncTs:null,lastSummary:'',lastError:''},
    app:{ver:'2.6.1',commit:'a1c9f42',behind:7,news:[['e83b7d0','بستن خودکار پنجره ورود هنگام باز بودن پرونده'],['5f20c1b','کاهش زمان پاسخ برد کمد با کش وضعیت'],['97ad3e4','رفع خطای جمع بیمه در پرداخت ترکیبی'],['c04471a','نمایش یادداشت کمد خارج از سرویس'],['1be9f6d','ارسال دوباره خودکار صف بیومتریک'],['d72a058','خروجی اکسل راست‌به‌چپ'],['3c6f1e9','اصلاح تاریخ انقضا در سال کبیسه']]},
    ai:{provider:'offline',model:'',mask:''}
  };
}
/* وقتی خود هسته صفحه را سرو کرده، داده ساختگی حتی برای یک لحظه نباید به‌جای باشگاه واقعی دیده یا ویرایش شود. */
const HOSTED=/^https?:$/.test(location.protocol)&&/^(127\.0\.0\.1|localhost)$/.test(location.hostname);
let db=seed();
if(HOSTED){Object.assign(db,{members:[],payments:[],refunds:[],closings:[],visits:[],denies:[],queue:[],log:[],backups:[]});db.lockers.forEach(L=>Object.assign(L,{off:false,note:'',vip:null,visit:null}))}

/* ---------- پرس‌وجوها ---------- */
const _idx={mArr:null,mLen:-1,m:new Map(),vArr:null,vLen:-1,v:new Map(),lArr:null,lLen:-1,l:new Map()};
const M=id=>{if(id==null)return undefined;if(_idx.mArr!==db.members||_idx.mLen!==db.members.length){_idx.mArr=db.members;_idx.mLen=db.members.length;_idx.m=new Map(db.members.map(x=>[x.id,x]))}return _idx.m.get(id)};
const V=id=>{if(id==null)return undefined;if(_idx.vArr!==db.visits||_idx.vLen!==db.visits.length){_idx.vArr=db.visits;_idx.vLen=db.visits.length;_idx.v=new Map(db.visits.map(x=>[x.id,x]))}return _idx.v.get(id)};
const lk=no=>{if(no==null)return undefined;if(_idx.lArr!==db.lockers||_idx.lLen!==db.lockers.length){_idx.lArr=db.lockers;_idx.lLen=db.lockers.length;_idx.l=new Map(db.lockers.map(x=>[x.no,x]))}return _idx.l.get(no)};
const BOARD_LAYOUT=[
  {id:1,ip:'192.168.1.201',start:1,end:16,count:16,vip:false},
  {id:2,ip:'192.168.1.202',start:17,end:32,count:16,vip:false},
  {id:3,ip:'192.168.1.203',start:33,end:44,count:12,vip:false},
  {id:4,ip:'192.168.1.204',start:45,end:60,count:16,vip:false},
  {id:5,ip:'192.168.1.205',start:61,end:76,count:16,vip:false},
  {id:6,ip:'192.168.1.206',start:77,end:84,count:8,vip:true}
];
const bmeta=id=>BOARD_LAYOUT[id-1]||BOARD_LAYOUT[0];
const bno=no=>(BOARD_LAYOUT.find(x=>no>=x.start&&no<=x.end)||BOARD_LAYOUT[0]).id;
const bd=no=>{const id=bno(no);return db.boards.find(x=>x.id===id)||db.boards[id-1]};
const port=no=>no-bmeta(bno(no)).start+1;
window.ClubOSAdapter={version:MANIFEST.ui.version,manifest:MANIFEST,boardLayout:BOARD_LAYOUT,get live(){return Core.live},get base(){return Core.base},connect:q=>Core.connect(q),send:(op,p)=>Core.send(op,p),getSnapshot:()=>db};
const full=m=>m?((m.first||'')+(m.last?' '+m.last:'')).trim()||('عضو #'+m.id):'عضو ناشناس',left=m=>m?Math.max(0,(m.total||0)-(m.used||0)):0,dleft=m=>m&&m.end?Math.ceil((m.end-now())/DAY):0;
const STT={free:'آزاد',busy:'پر',vip:'رزرو VIP',off:'غیرفعال',late:'معوق'};
const MST={active:['فعال','free'],near:['نزدیک انقضا','vip'],expired:['منقضی','late'],cancelled:['لغوشده','off']};
const PAY={pos:['کارت‌خوان','card'],cash:['نقد','cash'],c2c:['کارت‌به‌کارت','transfer'],online:['آنلاین','wifi'],deal:['توافقی','deal'],mix:['ترکیبی','card']};
const KIND={new:'ثبت‌نام',renew:'تمدید',settle:'تسویه بدهی',mix:'پرداخت ترکیبی'};
const mst=m=>!m||m.cancelled?'cancelled':m.end<now()||left(m)<=0?'expired':dleft(m)<=5||left(m)<=2?'near':'active';
const isLate=v=>!!v&&!v.out&&now()-v.in>db.set.lateHours*HOUR;
const lstate=L=>{const v=L&&L.visit?V(L.visit):null;return v?(isLate(v)?'late':'busy'):L&&L.off?'off':L&&L.vip?'vip':'free'};
const inside=()=>db.visits.filter(v=>!v.out),openVisit=id=>db.visits.find(v=>v.m===id&&!v.out);
const plans=()=>[...db.tariffs,...db.packages.map(p=>({id:p.id,name:p.title,sessions:p.weekly*4,days:30,price:p.price,pack:true}))];
const plan=id=>plans().find(p=>p.id===id)||{id,name:'تعرفه حذف‌شده',sessions:12,days:30,price:0};
const insOk=m=>!!(m&&m.ins&&m.ins>now());
function stats(){
  const c={free:0,busy:0,vip:0,off:0,late:0},ms={active:0,near:0,expired:0,cancelled:0},d0=sod(now());
  db.lockers.forEach(L=>c[lstate(L)]++);db.members.forEach(m=>ms[mst(m)]++);
  const today=db.visits.filter(v=>v.in>=d0);
  return{c,used:c.busy+c.late,inside:inside().length,today:today.length,last:today[today.length-1],active:ms.active+ms.near,near:ms.near,expired:ms.expired};
}
const matchMember=(m,q,any)=>{
  if(!m)return false;
  if(/^\d+$/.test(q))return(any||q.length>2)&&(String(m.id).startsWith(q)||(m.phone||'').includes(q)||(m.nid||'').startsWith(q));
  const n=norm(full(m));return q.split(' ').every(t=>n.includes(t));
};
function access(m){
  if(m&&m.freeze&&m.freeze.until>now())return{ok:false,why:`اشتراک تا ${dMid(m.freeze.until)} در حالت فریز (مرخصی) است`};
  if(!m)return{ok:false,why:'عضو یافت نشد'};
  if(m.cancelled)return{ok:false,why:'اشتراک این عضو لغو شده است'};
  if(!m.total&&!m.end)return{ok:false,why:'اشتراک فعالی برای این عضو ثبت نشده است'};
  if(m.end<now())return{ok:false,why:`اشتراک ${fa(Math.max(1,Math.floor((now()-m.end)/DAY)))} روز پیش تمام شده است`};
  if(!left(m))return{ok:false,why:'جلسه‌ای باقی نمانده است'};
  return{ok:true};
}
function pickLocker(m){
  if(m&&m.vip){const L=lk(m.vip),b=bd(m.vip);if(L&&!L.visit&&!L.off&&b&&b.online)return m.vip}
  const use={};db.lockers.forEach(L=>{if(L.visit)use[bno(L.no)]=(use[bno(L.no)]||0)+1});
  const f=db.lockers.filter(L=>{const b=bd(L.no);return lstate(L)==='free'&&b&&b.online}).sort((a,b)=>(use[bno(a.no)]||0)-(use[bno(b.no)]||0)||a.no-b.no);
  return f.length?f[0].no:0;
}
const curSlot=()=>{const n=new Date(now()),h=p2(n.getHours())+':'+p2(n.getMinutes()),d=sat(n);return d===6&&db.set.friClosed?null:db.slots.find(s=>s.day===d&&s.start<=h&&h<s.end)||null};
const slotEnd=s=>{let e=s.end,n;while((n=db.slots.find(x=>x.day===s.day&&x.g===s.g&&x.start===e)))e=n.end;return e};
/* حساب شهریه: مشترک بین ثبت‌نام و تمدید. «توافقی» پرداختی و بدهی را صفر می‌کند. */
function bill(d){
  const t=plan(d.tariff),base=t.price,ins=d.ins?db.set.insurance:0,total=base+ins;
  if(d.method==='deal')return{t,base,ins,total,paid:0,rest:0,debt:0,disc:0,deal:total};
  const paid=d.paid==null?total:Math.min(d.paid,total),rest=total-paid;
  return{t,base,ins,total,paid,rest,debt:d.rest==='debt'?rest:0,disc:d.rest==='disc'?rest:0,deal:0};
}
const newPlan=id=>{const t=plan(id);return{k:Date.now().toString(36)+Math.random().toString(36).slice(2,10),tariff:t.id,sessions:t.sessions,extra:0,ins:false,method:'pos',paid:null,rest:'debt'}};
const newSub=()=>'S-'+(90000+db.payments.length);
function addPay(m,b,method,kind,extra){const p=Object.assign({id:db.payments.length+1,m:m.id,ts:now(),tariff:b.t.id,base:b.base,ins:b.ins,total:b.total,paid:b.paid,debt:b.debt,disc:b.disc,deal:b.deal,method,kind,sub:m.sub},extra);db.payments.push(p);return p}
function hwlog(lvl,src,msg){db.log.unshift({ts:now(),lvl,src,msg});if(db.log.length>140)db.log.length=140}

/* ---------- عملیات ---------- */
const BIO={push:'ارسال کاربر',del:'حذف کاربر',purge:'پاک‌سازی منقضی‌ها',copy:'کپی بین دستگاه‌ها',finger:'ثبت اثر انگشت',face:'ثبت چهره'};
const DEV={term:'ترمینال ورودی',usb:'اسکنر پذیرش'};
const OPS={
  'locker.open':{undo:false,run({no}){
    const L=lk(no),b=bd(no);
    if(L.off)throw Error(`کمد ${fa(no)} غیرفعال است؛ اول آن را فعال کنید`);
    if(!b.online){hwlog('err','برد '+fa(b.id),`پاسخی نرسید، کمد ${fa(no)} باز نشد`);throw Error(`برد ${fa(b.id)} پاسخ نمی‌دهد؛ کمد ${fa(no)} باز نشد`)}
    hwlog('ok','برد '+fa(b.id),`رله پورت ${fa(port(no))} فعال شد، کمد ${fa(no)} باز است`);
    return{msg:`قفل کمد ${fa(no)} باز شد`,after:()=>swing(no)}}},
  'locker.off':{run({no,note}){const L=lk(no);if(L.visit)throw Error('اول خروج عضو را ثبت کنید');L.off=true;L.note=note||'';return{msg:`کمد ${fa(no)} از سرویس خارج شد`}}},
  'locker.on':{run({no}){const L=lk(no);L.off=false;L.note='';return{msg:`کمد ${fa(no)} دوباره فعال شد`}}},
  'visit.in':{run({m,l}){
    const p=M(m),L=lk(l);
    if(L.visit||L.off)throw Error(`کمد ${fa(l)} آزاد نیست`);
    if(L.vip&&L.vip!==m)throw Error(`کمد ${fa(l)} برای ${full(M(L.vip))} رزرو است`);
    if(!bd(l).online)throw Error(`برد ${fa(bno(l))} قطع است؛ کمد دیگری انتخاب کنید`);
    const v={id:p._srvId||(db.visits.length+1),m,l,in:now(),out:null};db.visits.push(v);L.visit=v.id;p.used++;
    hwlog('ok','ترمینال ورودی',`${full(p)} وارد شد، کمد ${fa(l)}`);
    return{msg:`ورود ${full(p)} روی کمد ${fa(l)} ثبت شد`,after:()=>swing(l)}}},
  'visit.deny':{undo:false,run({m,why}){db.denies.unshift({m,ts:now(),why});hwlog('warn','ترمینال ورودی',`ورود ${full(M(m))} رد شد`);return{}}},
  'visit.out':{run({v}){const x=V(v);if(x.out)throw Error('خروج این عضو قبلاً ثبت شده است');x.out=now();lk(x.l).visit=null;hwlog('ok','پذیرش',`کمد ${fa(x.l)} آزاد شد`);return{msg:`خروج ${full(M(x.m))} ثبت شد؛ کمد ${fa(x.l)} آزاد است`}}},
  'visit.outMany':{run({list}){let n=0;list.forEach(id=>{const x=V(id);if(x&&!x.out){x.out=now();lk(x.l).visit=null;n++}});hwlog('ok','پذیرش',`${fa(n)} کمد یکجا آزاد شد`);return{msg:`${fa(n)} کمد آزاد و خروج ثبت شد`}}},
  'member.add':{run({d}){
    const b=bill(d),ts=now(),m={id:1001+db.members.length,first:d.first.trim(),last:d.last.trim(),g:d.g,phone:d.phone,nid:d.nid,tariff:d.tariff,total:d.sessions,used:0,start:ts,end:ts+(b.t.days+d.extra)*DAY,debt:b.debt,disc:b.disc,ins:d.ins?ts+365*DAY:null,vip:null,fingers:d.fingers.slice(),cancelled:false,joined:ts,sub:newSub()};
    db.members.push(m);const p=addPay(m,b,d.method,'new');
    return{msg:`${full(m)} با شماره عضویت ${fa(m.id)} ثبت شد`,id:m.id,pay:p.id}}},
  'member.renew':{run({m,d}){
    const p=M(m),b=bill(d),t0=now(),keep=!p.cancelled&&p.end>t0?left(p):0;
    p.total=keep+d.sessions;p.used=0;p.start=t0;p.end=Math.max(t0,p.cancelled?0:p.end)+(b.t.days+d.extra)*DAY;
    p.tariff=d.tariff;p.debt+=b.debt;p.disc=b.disc;p.cancelled=false;p.sub=newSub();if(d.ins)p.ins=Math.max(t0,p.ins||0)+365*DAY;
    const pay=addPay(p,b,d.method,'renew');
    return{msg:`اشتراک ${full(p)} تا ${dMid(p.end)} تمدید شد`,pay:pay.id}}},
  'member.settle':{run({m,method}){
    const p=M(m),a=p.debt;if(!a)throw Error('این عضو بدهی ندارد');
    db.payments.forEach(x=>{if(x.m===m&&x.debt)x.debt=0});p.debt=0;
    addPay(p,{t:plan(p.tariff),base:0,ins:0,total:a,paid:a,debt:0,disc:0,deal:0},method,'settle');
    return{msg:`بدهی ${full(p)} به مبلغ ${toman(a)} تسویه شد`}}},
  'member.grace':{run({m,days}){const p=M(m),d=Math.max(1,Math.min(14,+(days||db.set.defaultGraceDays||1)));if(p.cancelled)throw Error('اشتراک لغوشده مهلت نمی‌گیرد؛ شهریه جدید ثبت کنید');p.end=Math.max(p.end,now())+d*DAY;if(!left(p))p.total=p.used+d;return{msg:`${fa(d)} روز مهلت به ${full(p)} داده شد، تا ${dMid(p.end)}`}}},
  'member.ins':{run({m,on}){const p=M(m);p.ins=on?now()+365*DAY:null;return{msg:on?`بیمه ${full(p)} تا ${dMid(p.ins)} فعال شد`:`بیمه ${full(p)} غیرفعال شد`}}},
  'member.vip':{run({m,no}){
    const p=M(m);
    if(no){const L=lk(no);if(!L)throw Error('شماره کمد باید بین ۱ تا ۸۴ باشد');if(L.off)throw Error(`کمد ${fa(no)} غیرفعال است`);if(L.vip&&L.vip!==m)throw Error(`کمد ${fa(no)} برای ${full(M(L.vip))} رزرو است`);if(L.visit&&V(L.visit).m!==m)throw Error(`کمد ${fa(no)} الان دست ${full(M(V(L.visit).m))} است`)}
    const oldL=p.vip?lk(p.vip):null;if(oldL)oldL.vip=null;p.vip=no||null;if(no)lk(no).vip=m;
    return{msg:no?`کمد ${fa(no)} برای ${full(p)} رزرو شد`:`رزرو کمد ${full(p)} لغو شد`}}},
  'member.finger':{run({m,slot,on}){M(m).fingers[slot]=on;return{msg:on?`اثر انگشت ${FINGER[slot]} ثبت شد`:`اثر انگشت ${FINGER[slot]} حذف شد`}}},
  'member.freeze':{run({m,days,reason}){
    const x=M(m),d=Math.max(1,Math.min(90,+days||7)),t0=now(),until=t0+d*DAY;
    if(!x)throw Error('عضو یافت نشد');if(x.cancelled)throw Error('اشتراک لغو شده قابل فریز نیست');
    if(x.freeze&&x.freeze.until>t0)throw Error('این اشتراک هم‌اکنون در حالت فریز است');
    x.end=Math.max(t0,x.end)+d*DAY;
    x.freeze={from:t0,until,days:d,reason:String(reason||'مرخصی').trim()};
    x.freezes=x.freezes||[];x.freezes.unshift(Object.assign({active:true},x.freeze));
    return{msg:`اشتراک ${full(x)} به مدت ${fa(d)} روز فریز و انقضا تا ${dMid(x.end)} تمدید شد`};
  }},
  'member.unfreeze':{run({m}){
    const x=M(m),t0=now();if(!x||!x.freeze)throw Error('این اشتراک در حالت فریز نیست');
    const remDays=Math.max(0,Math.floor((x.freeze.until-t0)/DAY));
    if(remDays>0)x.end=Math.max(t0,x.end-remDays*DAY);
    if(Array.isArray(x.freezes)&&x.freezes[0]&&x.freezes[0].active){x.freezes[0].active=false;x.freezes[0].endedAt=t0;x.freezes[0].usedDays=Math.max(0,x.freeze.days-remDays)}
    x.freeze=null;
    return{msg:`فریز اشتراک ${full(x)} لغو شد${remDays?` (${fa(remDays)} روز استفاده‌نشده کسر شد)`:''}`};
  }},
  'pay.mix':{run({m,base,pos,disc,tax}){
    const p=M(m),x=mixCalc({base,pos,disc,tax});
    addPay(p,{t:plan(p.tariff),base,ins:0,total:x.final,paid:x.final,debt:0,disc:x.off,deal:0},'mix','mix',{split:{pos:x.pos,cash:x.cash},tax:x.tax});
    const cut=Math.min(p.debt,x.final);p.debt-=cut;if(cut){let c=cut;db.payments.forEach(y=>{if(y.m===m&&y.debt&&c){const k=Math.min(c,y.debt);y.debt-=k;c-=k}})}
    return{msg:`${toman(x.final)} از ${full(p)} به‌صورت ترکیبی ثبت شد`}}},
  'pay.refund':{run({sub,amount,why,note}){
    const m=db.members.find(x=>x.sub===sub);if(!m)throw Error('اشتراکی با این شناسه پیدا نشد');if(m.cancelled)throw Error('این اشتراک قبلاً لغو شده است');
    const r={id:db.refunds.length+1,doc:'R-'+(1007+db.refunds.length),ts:now(),m:m.id,sub,amount,why,note};db.refunds.push(r);m.cancelled=true;m.debt=0;db.payments.forEach(x=>{if(x.sub===sub)x.debt=0});
    return{msg:`سند جبرانی ${fa(r.doc.slice(2))} ثبت و اشتراک ${full(m)} غیرفعال شد`}}},
  'cash.close':{run({counted}){const c=dayCash(sod(now()));db.closings.unshift({day:sod(now()),ts:now(),received:c.received,refunds:c.refunds,cash:c.drawer,counted,diff:counted-c.drawer});return{msg:'صندوق امروز بسته شد'}}},
  'hw.scan':{undo:false,run(){ui.hw.last=now();hwlog('ok','تشخیص خودکار',`${fa(db.devices.filter(d=>d.on).length)} دستگاه و ${fa(db.boards.filter(b=>b.online).length)} برد پیدا شد`);return{msg:'اسکن دستگاه‌ها تمام شد'}}},
  'hw.mock':{undo:false,run({on}){db.mock=on;hwlog('warn','درایور',on?'حالت شبیه‌ساز روشن شد':'حالت شبیه‌ساز خاموش شد');return{msg:on?'حالت شبیه‌ساز روشن شد':'حالت شبیه‌ساز خاموش شد'}}},
  'hw.board':{undo:false,run({b,online}){const x=db.boards[b-1];x.online=online;hwlog(online?'ok':'err','برد '+fa(b),online?'اتصال برقرار شد':'پاسخی در ۱۵۰۰ میلی‌ثانیه نرسید');return{msg:online?`برد ${fa(b)} وصل شد`:`برد ${fa(b)} قطع شد`,kind:online?'ok':'err'}}},
  'hw.relay':{undo:false,run({b,port:pt}){const x=db.boards[b-1],p=Math.max(1,+(pt||1));if(!x.online){hwlog('err','برد '+fa(b),'تست رله بی‌پاسخ ماند');throw Error(`برد ${fa(b)} پاسخ نمی‌دهد`)}hwlog('ok','برد '+fa(b),`تست رله پورت ${fa(p)} موفق، ${fa(x.ms)} میلی‌ثانیه`);return{msg:`رله پورت ${fa(p)} برد ${fa(b)} در ${fa(x.ms)} میلی‌ثانیه پاسخ داد`,after:()=>beep(990,.08)}}},
  'hw.gate':{undo:false,run(){hwlog('ok','گیت ورودی','دستور باز کردن گیت ارسال شد');return{msg:'دستور باز کردن گیت ارسال شد',after:()=>beep(1050,.08)}}},
  'bio.job':{undo:false,run({op,m,dev,to}){const id=(db.queue[0]?db.queue[0].id:0)+1;db.queue.unshift({id,ts:now(),op,who:op==='purge'?`${fa(stats().expired)} کاربر منقضی`:full(M(m)),dev:op==='copy'?`${DEV[dev]} به ${DEV[to]}`:DEV[dev],st:'wait',note:''});return{msg:`«${BIO[op]}» به صف رفت`,after:pump}}},
  'bio.retry':{undo:false,run({id}){const q=db.queue.find(x=>x.id===id);q.st='wait';q.note='';return{msg:'دوباره به صف رفت',after:pump}}},
  'lcd.send':{undo:false,run({a,b,sec}){db.lcd={a,b,sec,ts:now()};hwlog('ok','ترمینال ورودی','پیام روی نمایشگر رفت');return{msg:`پیام برای ${fa(sec)} ثانیه روی ترمینال رفت`}}},
  'set.save':{run({set,tariffs}){Object.assign(db.set,set);db.tariffs=tariffs;return{msg:'تنظیمات باشگاه ذخیره شد'}}},
  'pkg.add':{run(p){db.packages.push({id:'p'+Date.now().toString(36),title:p.title,price:p.price,weekly:p.weekly,parts:p.parts.slice()});return{msg:`پکیج «${p.title}» اضافه شد`}}},
  'pkg.del':{run({id}){const i=db.packages.findIndex(p=>p.id===id),t=db.packages[i].title;db.packages.splice(i,1);return{msg:`پکیج «${t}» حذف شد`}}},
  'slot.add':{run(s){db.slots.push({id:Math.max(0,...db.slots.map(x=>x.id))+1,day:+s.day,start:s.start,end:s.end,title:s.title,g:s.g});return{msg:`سانس «${s.title}» برای ${SAT[+s.day]} اضافه شد`}}},
  'slot.del':{run({id}){const i=db.slots.findIndex(s=>s.id===id),x=db.slots[i];db.slots.splice(i,1);return{msg:`سانس «${x.title}» ${SAT[x.day]} حذف شد`}}},
  'backup.make':{undo:false,run({sum:s,mb,path}){db.backups.unshift({id:(db.backups[0]?db.backups[0].id:0)+1,ts:now(),mb,sum:s,ok:true,copy:!!path});return{msg:'بکاپ گرفته و امضای آن تایید شد'}}},
  'backup.verify':{undo:false,run({id}){const b=db.backups.find(x=>x.id===id);b.ok=true;return{msg:`بکاپ ${dMid(b.ts)} سالم است`}}},
  'app.update':{undo:false,run(){const n=db.app.news[0];db.app={ver:'2.7.0',commit:n[0],behind:0,news:[]};return{msg:'برنامه به نسخه ۲٫۷٫۰ رسید'}}},
  'ai.save':{undo:false,run({provider,model,mask}){db.ai={provider,model,mask};return{msg:'سرویس دستیار تنظیم شد'}}},
  'ai.drop':{undo:false,run(){db.ai={provider:'offline',model:'',mask:''};return{msg:'کلید حذف شد؛ دستیار در حالت آفلاین است'}}},
  'borna.sync':{undo:false,run(){return{msg:'در حالت پیش‌نمایش، همگام‌سازی برنا غیرفعال است'}}},
  'borna.cfg':{undo:false,run(p){db.bornaSync=Object.assign({},db.bornaSync,p);return{msg:'تنظیمات همگام‌سازی خودکار برنا ذخیره شد'}}}
};
const FINGER=['شست راست','اشاره راست','اشاره چپ'];
const undoStack=[];
const _inFlight=new Set();
async function run(name,p={},o={}){
  const op=OPS[name];
  emit('op:before',{name,payload:p,live:Core.live});
  if(HOSTED&&!Core.live){toast('هنوز به هسته محلی وصل نشده‌ایم؛ چیزی ثبت نشد','err');return null}
  if(Core.live){
    const key=`${name}:${p.no??p.m??p.v??p.id??p.sub??''}`;
    if(_inFlight.has(key))return null;
    _inFlight.add(key);
    let res;
    try{
      try{res=await Core.send(name,p)}catch(e){toast(e.message,'err');return null}
      if(res&&res.ok===false){toast(res.message||res.error||'عملیات انجام نشد','err');return null}
      if(name==='locker.open'&&p.no)swing(p.no);
      if(name==='visit.in'){const assigned=(res&&(res.l||res.lockerNo))||p.l;if(assigned&&(!res||res.opened!==false))swing(assigned)}
      try{await Core.pull()}catch{}
      refresh();
      const msg=(res&&res.message)||`عملیات انجام شد`;
      if(msg&&!o.quiet)toast(msg,res&&res.kind||'ok',Boolean(res&&res.undoable));
      const out=name==='member.add'&&res&&res.id?{id:res.id,pay:res.pay||res.paymentId||null,msg}:(res||{ok:true,msg});
      emit('op:after',{name,payload:p,result:out,live:true});emit('op:'+name,{name,payload:p,result:out,live:true});
      return out;
    }finally{_inFlight.delete(key)}
  }
  const snap=op.undo===false?null:structuredClone(db);let r;
  try{r=op.run(p)||{}}catch(e){if(snap)db=snap;console.warn('[ClubOS] '+name,e);toast(e.message,'err');refresh();return null}
  if(snap){undoStack.push({label:r.msg||name,snap});if(undoStack.length>25)undoStack.shift()}
  refresh();
  if(r.msg&&!o.quiet)toast(r.msg,r.kind||'ok',!!snap);
  if(r.after)r.after();
  emit('op:after',{name,payload:p,result:r,live:false});emit('op:'+name,{name,payload:p,result:r,live:false});
  return r;
}
let _undoBusy=false,_checkInBusy=false;
async function undo(){
  if(_undoBusy)return false;
  if(Core.live){
    _undoBusy=true;
    try{
      const res=await Core.send('undo');
      if(res&&(res.ok===false||res.undone===false)){toast(res.message||res.error||'عملیاتی برای برگرداندن وجود ندارد','err');return false}
      await Core.pull();
      if(ui.file&&!M(ui.file.id))closeFile();
      if(ui.join&&ui.join.done&&!M(ui.join.done.id))ui.join.done=null;
      refresh();
      toast(res.message||(res.label?'برگردانده شد: '+res.label:'آخرین عملیات برگردانده شد'));
      return true;
    }catch(e){toast(e.message,'err');return false}
    finally{_undoBusy=false}
  }
  const u=undoStack.pop();if(!u){toast('عملیاتی برای برگرداندن نیست','err');return false}
  /* فقط عملیات پذیرش و مالی برمی‌گردد؛ لاگ، بکاپ‌ها، بردها و نسخه برنامه دست نمی‌خورند */
  const keep={};['log','queue','backups','boards','devices','denies','mock','lcd','app','ai'].forEach(k=>{keep[k]=db[k]});
  db=Object.assign(u.snap,keep);
  if(ui.file&&!M(ui.file.id))closeFile();
  if(ui.join&&ui.join.done&&!M(ui.join.done.id))ui.join.done=null;
  refresh();
  toast('برگردانده شد: '+u.label);
  return true;
}
/* ورود عضو: اگر حاضر است کمدش باز می‌شود، اگر مجاز نیست رد و ثبت می‌شود */
async function checkIn(id,no){
  if(_checkInBusy)return;
  const m=M(id);
  if(!m)return toast('عضو یافت نشد','err');
  _checkInBusy=true;
  try{
    const v=openVisit(id);
    if(v)return await run('locker.open',{no:v.l});
    const a=access(m);
    if(!a.ok){await run('visit.deny',{m:id,why:a.why},{quiet:true});return gate({ok:false,m,why:a.why})}
    const l=no||pickLocker(m);
    if(!l)return toast('کمد آزادی باقی نمانده است','err');
    const res=await run('visit.in',{m:id,l},{quiet:true});
    if(res){const assigned=(res&&(res.l||res.lockerNo))||(openVisit(id)&&openVisit(id).l)||l;if(ui.route==='desk')selectDoor(assigned,false);gate({ok:true,m:M(id)||m,no:assigned,opened:res.opened!==false})}
  }finally{_checkInBusy=false}
}
const dayPays=d=>db.payments.filter(p=>p.ts>=d&&p.ts<d+DAY);
const byMethod=ps=>{const o={pos:0,cash:0,c2c:0,online:0};ps.forEach(p=>{if(p.split){o.pos+=p.split.pos;o.cash+=p.split.cash}else if(p.method in o)o[p.method]+=p.paid});return o};
const dayCash=d=>{const p=dayPays(d),by=byMethod(p),refunds=sum(db.refunds.filter(r=>r.ts>=d&&r.ts<d+DAY),r=>r.amount),received=sum(p,x=>x.paid);return{by,received,refunds,net:received-refunds,drawer:by.cash,deal:sum(p,x=>x.deal),n:p.length}};
const mixCalc=({base,pos,disc,tax})=>{const b=base||0,off=Math.round(b*disc/100),t=Math.round((b-off)*tax/100),final=b-off+t,a=Math.round(final*pos/100/1000)*1000;return{off,tax:t,final,pos:Math.min(a,final),cash:final-Math.min(a,final)}};
const hist=m=>{
  let s=m.id*7919;const r=()=>{s=s+0x6D2B79F5|0;let t=Math.imul(s^s>>>15,1|s);t=t+Math.imul(t^t>>>7,61|t)^t;return((t^t>>>14)>>>0)/4294967296};
  const odd=r()<.5?1:0,h=m.g==='m'?(r()<.25?6.8:16.5+r()*4):8.8+r()*4,o=[],d0=sod(now()),joined=m.joined||(now()-30*DAY);
  for(let d=69;d>0;d--){const a=sod(d0-d*DAY+12*HOUR),w=sat(a),go=r(),j=r(),k=r();if(a<sod(joined)||a>m.end||w===6)continue;if(go<(w%2===odd?.74:.1))o.push({ts:a+h*HOUR+Math.round(j*50-20)*MIN,stay:Math.round(55+k*55)})}
  return o;
};
