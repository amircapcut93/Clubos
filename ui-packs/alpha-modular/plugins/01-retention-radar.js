'use strict';
/* ==========================================================================
   پلاگین ۰۱: رادار ریزش اعضا (در صفحه گزارش‌ها / مالی -> تب رادار ریزش)
   شناسایی اعضای فعال با غیبت طولانی، منقضی اخیر و افت حضور + ثبت وضعیت پیگیری
   ========================================================================== */
ClubOS.registerPlugin({
  id: 'retention-radar',
  name: 'رادار ریزش اعضا',
  version: '1.0.0',
  description: 'شناسایی اعضای در خطر ریزش، ثبت پیگیری تماس/پیامک و خروجی اکسل در صفحه گزارش‌ها',
  roles: ['manager', 'staff']
}, (api) => {
  const h = api.helpers;
  const st = api.ui.retention = {
    days: api.store.get('days', 10),
    bucket: 'all',
    statusFilter: 'all',
    q: ''
  };

  const STATUS = {
    new: ['پیگیری نشده', 'vip'],
    called: ['تماس گرفته شد', 'busy'],
    sms: ['پیامک ارسال شد', 'free'],
    promised: ['وعده تمدید', 'free'],
    lost: ['منصرف', 'off']
  };

  const getTrackMap = () => api.store.get('track', {});
  const setTrack = (memberId, status) => {
    const map = Object.assign({}, getTrackMap());
    map[memberId] = { status, ts: h.now() };
    api.store.set('track', map);
  };

  function analyzeRetention() {
    const db = api.getSnapshot();
    const T = h.now();
    const minAbsent = Math.max(3, +st.days || 10);
    const track = getTrackMap();
    const out = [];

    for (const m of db.members) {
      if (m.cancelled) continue;
      if (m.freeze && m.freeze.until > T) continue; // اعضای فریز‌شده ریزش محسوب نمی‌شوند

      const visitsToday = db.visits.filter(v => v.m === m.id).map(v => v.in);
      const histVisits = api.core.live ? [] : h.hist(m).map(x => x.ts);
      const allTs = [...histVisits, ...visitsToday].sort((a, b) => a - b);
      const lastTs = allTs.length ? allTs[allTs.length - 1] : (m.start || m.joined || 0);
      const absentDays = lastTs ? Math.max(0, Math.floor((T - lastTs) / h.DAY)) : 999;

      const isActive = h.alive(m);
      const isExpiredRecent = h.mst(m) === 'expired' && (T - m.end) <= 30 * h.DAY;

      let recent = 0, before = 0;
      if (allTs.length) {
        recent = allTs.filter(t => t > T - 21 * h.DAY).length / 3;
        before = allTs.filter(t => t > T - 63 * h.DAY && t <= T - 21 * h.DAY).length / 6;
      }
      const isDrop = isActive && before >= 1 && recent < before * 0.5;

      let bucket = null, reason = '', score = 0;
      if (isActive && absentDays >= minAbsent) {
        bucket = 'absent';
        reason = `${h.fa(absentDays)} روز بدون مراجعه (اشتراک فعال)`;
        score = 80 + Math.min(20, absentDays);
      } else if (isExpiredRecent) {
        const expDays = Math.max(1, Math.floor((T - m.end) / h.DAY));
        bucket = 'expired';
        reason = `${h.fa(expDays)} روز از پایان اشتراک گذشته`;
        score = 70 + Math.min(25, expDays);
      } else if (isDrop) {
        bucket = 'drop';
        reason = `افت حضور (${h.dec(recent)} جلسه/هفته نسبت به ${h.dec(before)})`;
        score = 60;
      }

      if (!bucket) continue;
      const tr = track[m.id] || { status: 'new', ts: 0 };
      out.push({ m, bucket, reason, absentDays, lastTs, score, followStatus: tr.status, followTs: tr.ts });
    }

    return out.sort((a, b) => b.score - a.score || b.absentDays - a.absentDays);
  }

  function filteredRows() {
    const q = h.norm(st.q || '');
    return analyzeRetention().filter(r => {
      if (st.bucket !== 'all' && r.bucket !== st.bucket) return false;
      if (st.statusFilter !== 'all' && r.followStatus !== st.statusFilter) return false;
      if (q) {
        const hay = h.norm(`${r.m.id} ${h.full(r.m)} ${r.m.phone} ${r.reason}`);
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }

  function smsText(r) {
    const club = api.getSnapshot().set.club || 'باشگاه آلفا فیتنس';
    const customTpl = typeof SET_PREFS !== 'undefined' && SET_PREFS.sms && SET_PREFS.sms.retention;
    if (customTpl) {
      return String(customTpl)
        .replace(/\{نام\}/g, r.m.first || h.full(r.m))
        .replace(/\{باشگاه\}/g, club)
        .replace(/\{انقضا\}/g, h.dMid(r.m.end))
        .replace(/\{بدهی\}/g, h.num(r.m.debt || 0));
    }
    if (r.bucket === 'expired') {
      return `${r.m.first} عزیز، اشتراک شما در ${club} به پایان رسیده است. خوشحال می‌شویم دوباره در سالن ببینیمتان؛ برای تمدید با پذیرش هماهنگ کنید.`;
    }
    return `${r.m.first} عزیز، ${h.fa(r.absentDays)} روز است که در ${club} ندیدیمتان. ${h.fa(h.left(r.m))} جلسه از اشتراک شما تا ${h.dMid(r.m.end)} باقی مانده است. منتظر دیدارتان هستیم!`;
  }

  // ثبت در حافظه عمومی برای استفاده در پلاگین خروجی‌گیر و دستیار
  api.expose('retention', { analyze: analyzeRetention, smsText });

  api.registerPart('ret-fig', () => {
    const all = analyzeRetention();
    const nAbs = all.filter(x => x.bucket === 'absent').length;
    const nExp = all.filter(x => x.bucket === 'expired').length;
    const nDrop = all.filter(x => x.bucket === 'drop').length;
    const nDone = all.filter(x => x.followStatus !== 'new').length;
    return [
      `<div class="fig"><b>${h.fa(all.length)}</b><span>کل در خطر ریزش<small>${h.fa(nDone)} مورد پیگیری شده</small></span></div>`,
      `<div class="fig"><b>${h.fa(nAbs)}</b><span>غیبت بالای ${h.fa(st.days)} روز<small>عضو فعال بدون حضور</small></span></div>`,
      `<div class="fig"><b>${h.fa(nExp)}</b><span>منقضی ۳۰ روز اخیر<small>نیازمند تماس تمدید</small></span></div>`,
      `<div class="fig"><b>${h.fa(nDrop)}</b><span>افت حضور شدید<small>نصف شدن جلسات هفتگی</small></span></div>`
    ].join('');
  });

  api.registerPart('ret-bar', () => {
    const daysOpts = [[7, '۷ روز'], [10, '۱۰ روز'], [14, '۱۴ روز'], [21, '۲۱ روز']];
    const bucketOpts = [['all', 'همه'], ['absent', 'غیبت طولانی'], ['expired', 'منقضی اخیر'], ['drop', 'افت حضور']];
    const stOpts = [['all', 'همه وضعیت‌ها'], ...Object.entries(STATUS).map(([k, [t]]) => [k, t])];
    return `<div class="sheet"><div class="tools">
      <label class="find">${h.ic('search')}<span class="sr">جست‌وجو در رادار ریزش</span><input class="inp" type="search" data-bind="retention.q" data-paint="ret-table" value="${h.esc(st.q)}" placeholder="نام، شماره عضویت یا موبایل" autocomplete="off"></label>
      <div class="seg" role="group" aria-label="دسته ریسک">${bucketOpts.map(([k, t]) => `<button type="button" data-act="ret-bucket" data-v="${k}" aria-pressed="${st.bucket === k}">${t}</button>`).join('')}</div>
      <div class="seg" role="group" aria-label="آستانه غیبت">${daysOpts.map(([d, t]) => `<button type="button" data-act="ret-days" data-v="${d}" aria-pressed="${+st.days === d}">${t}</button>`).join('')}</div>
      <select class="plg-sel" data-act="ret-stfilter" aria-label="فیلتر وضعیت پیگیری">${stOpts.map(([k, t]) => `<option value="${k}"${st.statusFilter === k ? ' selected' : ''}>${t}</option>`).join('')}</select>
      <span class="grow"></span>
      ${h.btn('خروجی اکسل', 'ret-xls', { i: 'down', k: 'sm' })}
    </div></div>`;
  });

  api.registerPart('ret-table', () => {
    const rows = filteredRows();
    if (!rows.length) {
      return h.empty('عضوی در خطر ریزش یافت نشد', 'با فیلترهای فعلی همه اعضا وضعیت حضور مناسبی دارند.');
    }
    return `<div class="tw fit"><table class="tbl"><thead><tr>
      <th scope="col">شماره</th><th scope="col">نام و نام خانوادگی</th><th scope="col">موبایل</th>
      <th scope="col">علت هشدار</th><th scope="col">آخرین حضور</th><th scope="col">جلسه / انقضا</th>
      <th scope="col">وضعیت پیگیری</th><th scope="col"><span class="sr">عملیات</span></th>
    </tr></thead><tbody>${rows.slice(0, 120).map(r => {
      const m = r.m;
      return `<tr data-dbl="${m.id}" data-ctx="member:${m.id}">
        <td>${h.fa(m.id)}</td>
        <td><button type="button" class="link" data-act="file" data-id="${m.id}">${h.esc(h.full(m))}</button></td>
        <td>${h.fa(m.phone)}</td>
        <td>${h.tag(r.reason, r.bucket === 'expired' ? 'late' : 'vip')}</td>
        <td>${r.lastTs ? h.agoD(r.lastTs) : 'ثبت نشده'}</td>
        <td>${h.fa(h.left(m))} جلسه · ${h.dMid(m.end)}</td>
        <td><select class="plg-sel" data-act="ret-status" data-id="${m.id}" aria-label="وضعیت پیگیری ${h.esc(h.full(m))}">${Object.entries(STATUS).map(([k, [t]]) => `<option value="${k}"${r.followStatus === k ? ' selected' : ''}>${t}</option>`).join('')}</select></td>
        <td><div class="acts">
          ${h.btn('پیامک', 'ret-sms', { i: 'copy', k: 'sm', d: { id: m.id }, title: 'کپی متن پیامک پیگیری' })}
          ${h.btn('پرونده', 'file', { i: 'file', k: 'quiet sm', d: { id: m.id } })}
        </div></td>
      </tr>`;
    }).join('')}</tbody></table></div>`;
  });

  // ثبت تب «رادار ریزش اعضا» در صفحه گزارش‌ها / مالی (#/finance/retention)
  api.registerFinanceTab('retention', 'رادار ریزش اعضا', () =>
    `${h.part('ret-fig', 'figures')}${h.part('ret-bar')}${h.part('ret-table')}`
  );

  // اکشن‌ها
  api.registerAction('ret-bucket', d => { st.bucket = d.v; api.paint('ret-bar', 'ret-table'); });
  api.registerAction('ret-days', d => { st.days = +d.v; api.store.set('days', st.days); api.paint('ret-fig', 'ret-bar', 'ret-table'); });
  api.registerAction('ret-sms', async d => {
    const r = analyzeRetention().find(x => x.m.id === +d.id);
    if (!r) return;
    try {
      await navigator.clipboard.writeText(smsText(r));
      setTrack(r.m.id, 'sms');
      api.paint('ret-fig', 'ret-table');
      api.toast(`متن پیامک پیگیری برای ${h.full(r.m)} کپی شد`);
    } catch {
      api.toast('مرورگر اجازه کپی نداد', 'err');
    }
  });
  api.registerAction('ret-xls', () => {
    const rows = filteredRows();
    h.xlsx('رادار ریزش اعضا',
      ['شماره عضویت', 'نام و نام خانوادگی', 'موبایل', 'رشته', 'علت هشدار', 'روزهای غیبت', 'جلسه مانده', 'انقضا', 'وضعیت پیگیری'],
      rows.map(r => [r.m.id, h.full(r.m), r.m.phone, h.plan(r.m.tariff).name, r.reason, r.absentDays, h.left(r.m), h.dShort(r.m.end), (STATUS[r.followStatus] || STATUS.new)[0]])
    );
  });

  // هندل تغییر selectها با change event
  document.addEventListener('change', ev => {
    const el = ev.target;
    if (!el || !el.dataset) return;
    if (el.dataset.act === 'ret-status') {
      setTrack(+el.dataset.id, el.value);
      api.paint('ret-fig');
      api.toast('وضعیت پیگیری ذخیره شد');
    } else if (el.dataset.act === 'ret-stfilter') {
      st.statusFilter = el.value;
      api.paint('ret-table');
    }
  });

  api.addQuickCommand({
    t: 'رادار ریزش اعضا (گزارش‌ها)',
    i: 'alert',
    w: 'ریزش غیبت پیگیری گزارش',
    f: () => api.go('finance/retention')
  });
});
