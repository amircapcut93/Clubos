'use strict';
/* ==========================================================================
   پلاگین ۰۴ (فاز ۴): خروجی‌گیر مدیریتی Excel / CSV / PDF (Export Reports)
   خروجی استاندارد ماهانه درآمد، بدهکاران، بیمه، تردد، ریزش و فریز با تاریخ شمسی
   ========================================================================== */
ClubOS.registerPlugin({
  id: 'export-reports',
  name: 'خروجی‌گیر مدیریتی',
  version: '1.0.0',
  description: 'خروجی Excel (.xlsx)، CSV (UTF-8 BOM) و چاپ/PDF رسمی A4 برای گزارش‌های مدیریتی',
  roles: ['manager']
}, (api) => {
  const h = api.helpers;

  function toCsv(title, head, rows) {
    const q = v => `"${String(v == null ? '' : v).replace(/"/g, '""')}"`;
    const lines = [head.map(q).join(','), ...rows.map(r => r.map(q).join(','))];
    const bom = '\uFEFF';
    const blob = new Blob([bom + lines.join('\r\n')], { type: 'text/csv;charset=utf-8' });
    const dt = h.J(h.now()).map(x => String(x).padStart(2, '0')).join('-');
    h.saveBlob(blob, `${title} ${dt}.csv`);
    api.toast(`فایل CSV «${title}» با ${h.num(rows.length)} ردیف ذخیره شد`);
  }

  function printPdf(title, subtitle, head, rows) {
    const host = h.$('#print');
    if (!host) return api.toast('بخش چاپ در صفحه یافت نشد', 'err');
    const club = api.getSnapshot().set.club || 'باشگاه آلفا فیتنس';
    const tableHtml = rows.length
      ? `<table><thead><tr>${head.map(x => `<th>${h.esc(x)}</th>`).join('')}</tr></thead><tbody>${rows.slice(0, 400).map(r => `<tr>${r.map(c => `<td>${h.esc(c)}</td>`).join('')}</tr>`).join('')}</tbody></table>`
      : '<p>ردیفی برای نمایش وجود ندارد.</p>';
    host.innerHTML = `<div class="plg-print-doc">
      <h1>${h.esc(club)} — ${h.esc(title)}</h1>
      <div class="meta"><span>${h.esc(subtitle)}</span><span>تاریخ تهیه: ${h.dLong(h.now())} · ساعت ${h.tm(h.now())} · تعداد ردیف: ${h.num(rows.length)}</span></div>
      ${tableHtml}
    </div>`;
    setTimeout(() => { window.print(); }, 80);
  }

  function buildReport(kind) {
    const db = api.getSnapshot();
    const [a, b] = h.finRange();

    if (kind === 'revenue') {
      const ps = h.paysIn(a, b);
      return {
        title: 'گزارش درآمد و پرداخت‌ها',
        sub: `از ${h.dMid(a)} تا ${h.dMid(b)} · جمع دریافتی: ${h.toman(h.sum(ps, p => p.paid))}`,
        head: ['تاریخ', 'ساعت', 'شماره عضو', 'نام عضو', 'رشته', 'نوع', 'روش', 'جمع کل', 'پرداختی', 'بدهی', 'تخفیف', 'بیمه'],
        rows: ps.map(p => {
          const m = h.M(p.m);
          return [h.dShort(p.ts), h.tm(p.ts), p.m, h.full(m), h.plan(p.tariff).name, h.KIND[p.kind] || p.kind, (h.PAY[p.method] || [p.method])[0], p.total, p.paid, p.debt, p.disc, p.ins];
        })
      };
    }

    if (kind === 'debtors') {
      const ds = db.members.filter(m => m.debt > 0).sort((x, y) => y.debt - x.debt);
      return {
        title: 'فهرست بدهکاران باشگاه',
        sub: `کل بدهی باز: ${h.toman(h.sum(ds, m => m.debt))} (${h.fa(ds.length)} نفر)`,
        head: ['شماره', 'نام و نام خانوادگی', 'موبایل', 'رشته', 'بدهی (تومان)', 'جلسه مانده', 'انقضا', 'وضعیت'],
        rows: ds.map(m => [m.id, h.full(m), m.phone, h.plan(m.tariff).name, m.debt, h.left(m), h.dShort(m.end), h.MST[h.mst(m)][0]])
      };
    }

    if (kind === 'insurance') {
      const T = h.now();
      const list = db.members.filter(m => h.alive(m) && (!h.insOk(m) || (m.ins - T) <= 30 * h.DAY));
      return {
        title: 'اعضای بدون بیمه یا نزدیک انقضای بیمه',
        sub: `${h.fa(list.length)} عضو فعال نیازمند تمدید بیمه ورزشی`,
        head: ['شماره', 'نام و نام خانوادگی', 'موبایل', 'کد ملی', 'رشته', 'وضعیت بیمه', 'تاریخ انقضای اشتراک'],
        rows: list.map(m => [m.id, h.full(m), m.phone, m.nid || '—', h.plan(m.tariff).name, h.insOk(m) ? `تا ${h.dShort(m.ins)}` : 'فاقد بیمه معتبر', h.dShort(m.end)])
      };
    }

    if (kind === 'traffic') {
      const vs = h.dayVisits().slice().reverse();
      return {
        title: 'گزارش ترددهای امروز',
        sub: `${h.dLong(h.now())} · ${h.fa(vs.length)} ورود ثبت‌شده`,
        head: ['شماره عضو', 'نام و نام خانوادگی', 'موبایل', 'کمد', 'ساعت ورود', 'ساعت خروج', 'مدت حضور'],
        rows: vs.map(v => {
          const m = h.M(v.m);
          return [v.m, h.full(m), m ? m.phone : '', v.l, h.tm(v.in), v.out ? h.tm(v.out) : 'در سالن', h.durL((v.out || h.now()) - v.in)];
        })
      };
    }

    if (kind === 'retention') {
      const list = api.retention ? api.retention.analyze() : [];
      return {
        title: 'گزارش اعضای در خطر ریزش',
        sub: `${h.fa(list.length)} عضو نیازمند پیگیری تمدید یا بازگشت`,
        head: ['شماره', 'نام و نام خانوادگی', 'موبایل', 'علت هشدار', 'روزهای غیبت', 'جلسه مانده', 'انقضا'],
        rows: list.map(r => [r.m.id, h.full(r.m), r.m.phone, r.reason, r.absentDays, h.left(r.m), h.dShort(r.m.end)])
      };
    }

    if (kind === 'frozen') {
      const list = api.freeze ? api.freeze.list() : db.members.filter(m => m.freeze && m.freeze.until > h.now());
      return {
        title: 'گزارش اشتراک‌های فریز‌شده',
        sub: `${h.fa(list.length)} عضو در حالت مرخصی موقت`,
        head: ['شماره', 'نام و نام خانوادگی', 'موبایل', 'علت فریز', 'شروع فریز', 'پایان فریز', 'انقضای جدید'],
        rows: list.map(m => [m.id, h.full(m), m.phone, m.freeze.reason || 'مرخصی', h.dShort(m.freeze.from), h.dShort(m.freeze.until), h.dShort(m.end)])
      };
    }

    return null;
  }

  const CATALOG = [
    ['revenue', 'درآمد و پرداخت‌ها', 'cash', 'فهرست کامل پرداخت‌ها، بیمه، تخفیف و بدهی در بازه انتخاب‌شده صفحه مالی'],
    ['debtors', 'لیست بدهکاران', 'alert', 'همه اعضای دارای بدهی باز به ترتیب بیشترین مبلغ همراه با شماره تماس'],
    ['insurance', 'بیمه منقضی و فاقد بیمه', 'shield', 'اعضای فعال بدون بیمه معتبر یا با کمتر از ۳۰ روز اعتبار بیمه'],
    ['traffic', 'ترددهای امروز', 'traffic', 'جدول کامل ورود، خروج، شماره کمد و مدت حضور ورزشکاران امروز'],
    ['retention', 'اعضای در خطر ریزش', 'users', 'اعضای فعال با غیبت طولانی، منقضی اخیر و افت حضور شدید'],
    ['frozen', 'اشتراک‌های فریز‌شده', 'clock', 'اعضای در حالت مرخصی موقت همراه با تاریخ شروع، پایان و انقضای جدید']
  ];

  api.expose('exporter', { buildReport, toCsv, printPdf });

  api.registerPart('exp-cards', () => `<div class="sheet"><header><div><h2>خروجی‌های مدیریتی</h2><p>همه گزارش‌ها با تاریخ شمسی در ۳ فرمت Excel، CSV و چاپ رسمی A4 آماده دریافت هستند.</p></div></header>
    <div class="plg-grid">${CATALOG.map(([id, title, icon, desc]) => {
      const rep = buildReport(id);
      const count = rep ? rep.rows.length : 0;
      return `<article class="plg-card">
        <h3>${h.ic(icon)}<span>${title}</span><span class="grow"></span><span class="plg-badge info">${h.fa(count)} ردیف</span></h3>
        <p>${desc}</p>
        <div class="acts">
          ${h.btn('Excel', 'exp-run', { k: 'pri sm', i: 'down', d: { id, fmt: 'xlsx' } })}
          ${h.btn('CSV', 'exp-run', { k: 'sm', i: 'down', d: { id, fmt: 'csv' } })}
          ${h.btn('چاپ / PDF', 'exp-run', { k: 'quiet sm', i: 'print', d: { id, fmt: 'pdf' } })}
        </div>
      </article>`;
    }).join('')}</div></div>`);

  api.registerFinanceTab('exports', 'خروجی مدیریتی', () => h.part('exp-cards'));
  api.registerSlot('finance.bar', 'exp-shortcut', () =>
    h.btn('خروجی‌های مدیریتی', 'go', { k: 'quiet sm', i: 'print', d: { r: 'finance/exports' } })
  );

  api.registerAction('exp-run', d => {
    const rep = buildReport(d.id);
    if (!rep) return;
    if (d.fmt === 'xlsx') h.xlsx(rep.title, rep.head, rep.rows);
    else if (d.fmt === 'csv') toCsv(rep.title, rep.head, rep.rows);
    else if (d.fmt === 'pdf') printPdf(rep.title, rep.sub, rep.head, rep.rows);
  });

  api.addQuickCommand({
    t: 'خروجی‌گیر مدیریتی (Excel / CSV / PDF)',
    i: 'print',
    w: 'خروجی گزارش اکسل پی‌دی‌اف چاپ',
    f: () => api.go('finance/exports')
  });
});
