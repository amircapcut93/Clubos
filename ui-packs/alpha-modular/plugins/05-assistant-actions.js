'use strict';
/* ==========================================================================
   پلاگین ۰۵ (فاز ۴): دستیار فرمان‌پذیر پذیرش (Assistant Actions)
   ارتقای تب دستیار به اجرای فرمان‌های عملیاتی، ساخت متن گروهی و عملیات تاییددار
   ========================================================================== */
ClubOS.registerPlugin({
  id: 'assistant-actions',
  name: 'دستیار فرمان‌پذیر',
  version: '1.0.0',
  description: 'اجرای فرمان‌های عملیاتی از داخل چت دستیار (فیلتر بدهکاران، پیامک گروهی، ریزش، فریز و سلامت بردها) با تایید امن',
  roles: ['manager', 'staff']
}, (api) => {
  const h = api.helpers;

  const ACTION_PROMPTS = [
    'بدهکاران بالای ۱ میلیون را لیست کن و متن یادآوری بساز',
    'اعضای در خطر ریزش را نشان بده',
    'لیست اشتراک‌های فریز‌شده',
    'سلامت بردهای کمد و کمدهای خراب را بررسی کن',
    'خلاصه صندوق امروز و آماده بستن روز'
  ];

  // ذخیره آخرین بسته یادآوری برای کپی یک‌جا
  let lastBulkSms = '';
  let lastFilteredDebtors = [];

  function parseThresholdToman(qNorm) {
    const mMil = qNorm.match(/(\d+(?:[.,]\d+)?)\s*میلیون/);
    if (mMil) return Math.round(parseFloat(mMil[1].replace(',', '.')) * 1e6);
    const mThou = qNorm.match(/(\d+(?:[.,]\d+)?)\s*هزار/);
    if (mThou) return Math.round(parseFloat(mThou[1].replace(',', '.')) * 1e3);
    const mNum = qNorm.match(/بالای\s*(\d{5,9})/);
    if (mNum) return +mNum[1];
    return 0;
  }

  api.registerAssistantHandler((q, n, ctx) => {
    const db = api.getSnapshot();
    const { has, mTable, mLink } = ctx;

    // ۱) بدهکاران بالای مبلغ مشخص + ساخت متن یادآوری گروهی
    if (has('بدهکار', 'بدهی') && (has('بالای', 'یادآوری', 'متن', 'پیامک', 'اکسل'))) {
      const minDebt = parseThresholdToman(n);
      const list = db.members.filter(m => m.debt >= Math.max(1, minDebt)).sort((a, b) => b.debt - a.debt);
      lastFilteredDebtors = list;
      const club = db.set.club || 'باشگاه آلفا فیتنس';
      lastBulkSms = list.map(m => `${h.full(m)} (${m.phone}): ${m.first} عزیز، مانده شهریه شما در ${club} ${h.toman(m.debt)} است. لطفاً در مراجعه بعدی تسویه بفرمایید.`).join('\n');

      if (!list.length) {
        return `<p>عضوی با بدهی بالای ${h.toman(minDebt)} یافت نشد.</p>`;
      }
      return `<p>${h.fa(list.length)} عضو${minDebt ? ` با بدهی بالای ${h.toman(minDebt)}` : ' بدهکار'} پیدا شد (جمع: <b>${h.toman(h.sum(list, m => m.debt))}</b>):</p>
        ${mTable(['نام', 'موبایل', 'بدهی (تومان)'], list.slice(0, 8).map(m => [mLink(m), h.fa(m.phone), h.num(m.debt)]))}
        <div class="row mid">
          ${h.btn('کپی متن گروهی یادآوری', 'asst-copy-debt-sms', { k: 'pri sm', i: 'copy' })}
          ${h.btn('خروجی اکسل این لیست', 'asst-xls-debt', { k: 'sm', i: 'down' })}
          ${h.btn('نمایش در صفحه اعضا', 'see', { k: 'quiet sm', d: { r: 'members', f: 'debt' } })}
        </div>`;
    }

    // ۲) اعضای در خطر ریزش
    if (has('ریزش', 'غیبت', 'نیامده')) {
      const list = api.retention ? api.retention.analyze() : [];
      if (!list.length) return '<p>در حال حاضر عضوی در فهرست خطر ریزش قرار ندارد.</p>';
      return `<p><b>${h.fa(list.length)} عضو</b> در رادار ریزش شناسایی شده‌اند. ۵ مورد اولویت‌دار:</p>
        ${mTable(['نام', 'موبایل', 'علت هشدار'], list.slice(0, 5).map(r => [mLink(r.m), h.fa(r.m.phone), h.esc(r.reason)]))}
        <div class="row mid">
          ${h.btn('باز کردن رادار ریزش', 'go', { k: 'pri sm', i: 'alert', d: { r: 'finance/retention' } })}
          ${h.btn('خروجی اکسل ریزش', 'exp-run', { k: 'sm', i: 'down', d: { id: 'retention', fmt: 'xlsx' } })}
        </div>`;
    }

    // ۳) اشتراک‌های فریز‌شده
    if (has('فریز', 'مرخصی')) {
      const list = api.freeze ? api.freeze.list() : db.members.filter(m => m.freeze && m.freeze.until > h.now());
      if (!list.length) return '<p>هیچ اشتراک فریزشده‌ای در حال حاضر فعال نیست. برای فریز اشتراک، پرونده عضو را باز کنید.</p>';
      return `<p><b>${h.fa(list.length)} اشتراک</b> هم‌اکنون در حالت فریز (مرخصی) است:</p>
        ${mTable(['نام', 'علت', 'تا تاریخ', 'عملیات'], list.slice(0, 6).map(m => [
          mLink(m), h.esc(m.freeze.reason || 'مرخصی'), h.dShort(m.freeze.until),
          h.btn('لغو فریز', 'freeze-unfreeze-ask', { k: 'sm quiet', i: 'play', d: { id: m.id } })
        ]))}
        <div class="row mid">${h.btn('خروجی اکسل فریزها', 'exp-run', { k: 'sm', i: 'down', d: { id: 'frozen', fmt: 'xlsx' } })}</div>`;
    }

    // ۴) سلامت بردها و کمدهای خراب
    if (has('برد', 'سلامت', 'خراب', 'سخت‌افزار', 'سخت افزار', 'esp')) {
      const wd = api.watchdog ? api.watchdog.summary() : { down: db.boards.filter(b => !b.online).map(b => b.id), slow: [], totalFails: 0 };
      const brokenLockers = db.lockers.filter(L => L.off);
      return `<p>وضعیت سخت‌افزار: <b>${h.fa(6 - wd.down.length)} از ۶ برد</b> آنلاین${wd.down.length ? ` (برد قطع: ${wd.down.map(h.fa).join('، ')})` : ''} · <b>${h.fa(brokenLockers.length)} کمد</b> غیرفعال است.</p>
        ${brokenLockers.length ? mTable(['کمد', 'برد', 'علت خرابی'], brokenLockers.map(L => [h.plate(L.no, 'off'), 'برد ' + h.fa(h.bno(L.no)), h.esc(L.note || 'ثبت نشده')])) : ''}
        <div class="row mid">
          ${h.btn('تست ایمن ۶ برد (۶۰ms)', 'asst-wd-confirm', { k: 'pri sm', i: 'play' })}
          ${h.btn('رفتن به دیده‌بان بردها', 'go', { k: 'sm quiet', d: { r: 'hardware/boards' } })}
        </div>`;
    }

    // ۵) خلاصه صندوق و بستن روز
    if (has('صندوق', 'بستن روز', 'تسویه صندوق')) {
      const c = h.dayCash(h.sod(h.now()));
      return `<p>صندوق امروز (${h.dLong(h.now())}): خالص گردش <b>${h.toman(c.net)}</b> از ${h.fa(c.n)} پرداخت (نقد داخل کشو: <b>${h.toman(c.drawer)}</b>، کارت‌خوان: ${h.toman(c.by.pos)}، کارت‌به‌کارت: ${h.toman(c.by.c2c)}).</p>
        <div class="row mid">
          ${h.btn('رفتن به صفحه صندوق امروز', 'go', { k: 'pri sm', i: 'cash', d: { r: 'finance/cash' } })}
          ${h.btn('خروجی اکسل امروز', 'exp-run', { k: 'sm', i: 'down', d: { id: 'revenue', fmt: 'xlsx' } })}
        </div>`;
    }

    return null;
  }, { prepend: true });

  // تزریق فرمان‌های عملیاتی آماده در سایدبار دستیار
  api.registerSlot('assistant.sidebar', 'asst-action-prompts', () =>
    `<h2>فرمان‌های عملیاتی</h2><div class="asks">${ACTION_PROMPTS.map(q => `<button type="button" data-act="ask" data-v="${h.esc(q)}">${h.esc(q)}</button>`).join('')}</div>`,
    { order: 10 }
  );

  // اکشن‌های عملیاتی با تایید امن برای کارهای تغییردهنده
  api.registerAction('asst-copy-debt-sms', async () => {
    if (!lastBulkSms) return api.toast('متن یادآوری آماده نیست', 'err');
    try {
      await navigator.clipboard.writeText(lastBulkSms);
      api.toast(`متن یادآوری ${h.fa(lastFilteredDebtors.length)} بدهکار کپی شد`);
    } catch {
      api.toast('مرورگر اجازه کپی نداد', 'err');
    }
  });
  api.registerAction('asst-xls-debt', () => {
    if (!lastFilteredDebtors.length) return api.toast('فهرست بدهکاران خالی است', 'err');
    h.xlsx('بدهکاران فیلترشده',
      ['شماره', 'نام و نام خانوادگی', 'موبایل', 'بدهی (تومان)', 'انقضا'],
      lastFilteredDebtors.map(m => [m.id, h.full(m), m.phone, m.debt, h.dShort(m.end)])
    );
  });
  api.registerAction('asst-wd-confirm', () => {
    h.confirmDlg('بررسی سلامت ۶ برد ESP8266',
      'تست رله پورت ۱ روی بردهای آنلاین با فاصله ایمن ۶۰ میلی‌ثانیه اجرا شود؟',
      'اجرای تست ایمن', 'asst-wd-go'
    );
  });
  api.registerAction('asst-wd-go', () => {
    api.closeDlg();
    if (api.watchdog) api.watchdog.runSafeCheck();
  });
});
