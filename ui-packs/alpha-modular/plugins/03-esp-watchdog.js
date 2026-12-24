'use strict';
/* ==========================================================================
   پلاگین ۰۳ (فاز ۴): دیده‌بان سلامت بردهای ESP8266 (ESP Watchdog)
   پایش تاریخچه تاخیر ۶ برد، شمارش خطاهای رله/قطع، نمودار Sparkline و هشدار صوتی
   با حفظ کامل تایمینگ ضد-هنگ (1500ms timeout / 1500ms debounce / 60ms spacing)
   ========================================================================== */
ClubOS.registerPlugin({
  id: 'esp-watchdog',
  name: 'دیده‌بان سلامت بردهای ESP8266',
  version: '1.0.0',
  description: 'نمودار لحظه‌ای تاخیر ۶ برد، شمارنده خطای رله، هشدار صوتی قطع و تست ایمن ۶۰ میلی‌ثانیه‌ای',
  roles: ['manager', 'staff']
}, (api) => {
  const h = api.helpers;
  const MAX_SAMPLES = 24;
  const WARN_MS = 400;
  const SPACING_MS = 60;
  const DEBOUNCE_MS = 1500;

  const state = {
    soundAlert: api.store.get('soundAlert', true),
    checking: false,
    lastCheck: 0,
    boards: {}
  };

  function ensureBoard(id) {
    if (!state.boards[id]) {
      state.boards[id] = { samples: [], fails: 0, drops: 0, lastOnline: true, lastTs: 0 };
    }
    return state.boards[id];
  }

  function recordBoards(alertOnDrop) {
    const db = api.getSnapshot();
    const T = h.now();
    let droppedNow = [];
    for (const b of db.boards) {
      const rec = ensureBoard(b.id);
      if (!b.online) {
        if (rec.lastOnline) {
          rec.drops++;
          droppedNow.push(b.id);
        }
        rec.samples.push(null);
      } else {
        rec.samples.push(typeof b.ms === 'number' ? b.ms : 0);
      }
      if (rec.samples.length > MAX_SAMPLES) rec.samples.shift();
      rec.lastOnline = !!b.online;
      rec.lastTs = T;
    }
    if (alertOnDrop && droppedNow.length) {
      if (state.soundAlert) {
        h.beep(320, 0.16, 0);
        h.beep(240, 0.22, 0.2);
      }
      api.toast(`هشدار دیده‌بان: ارتباط برد ${droppedNow.map(h.fa).join('، ')} قطع شد`, 'err');
      api.paint('status', 'hw-watchdog');
    }
  }

  function sparkSvg(samples) {
    const valid = samples.filter(v => v != null);
    if (!valid.length) return '<svg viewBox="0 0 120 34" aria-hidden="true"><line x1="0" y1="30" x2="120" y2="30" stroke="var(--line)" stroke-dasharray="3 3"/></svg>';
    const maxV = Math.max(60, ...valid);
    const n = Math.max(2, samples.length);
    const pts = samples.map((v, i) => {
      const x = ((i / (n - 1)) * 116 + 2).toFixed(1);
      const y = v == null ? 32 : (30 - (v / maxV) * 26).toFixed(1);
      return `${x},${y}`;
    }).join(' ');
    return `<svg viewBox="0 0 120 34" preserveAspectRatio="none" aria-hidden="true"><polyline points="${pts}"/></svg>`;
  }

  function boardMetrics(id) {
    const rec = ensureBoard(id);
    const valid = rec.samples.filter(v => v != null);
    const avg = valid.length ? Math.round(valid.reduce((a, b) => a + b, 0) / valid.length) : null;
    const peak = valid.length ? Math.max(...valid) : null;
    const uptime = rec.samples.length ? Math.round((valid.length / rec.samples.length) * 100) : 100;
    return { rec, avg, peak, uptime };
  }

  api.expose('watchdog', {
    summary: () => {
      const db = api.getSnapshot();
      const down = db.boards.filter(b => !b.online).map(b => b.id);
      const slow = db.boards.filter(b => b.online && b.ms >= WARN_MS).map(b => ({ id: b.id, ms: b.ms }));
      const totalFails = Object.values(state.boards).reduce((s, x) => s + x.fails, 0);
      return { down, slow, totalFails, boards: db.boards.map(b => Object.assign({ id: b.id, online: b.online, ms: b.ms }, boardMetrics(b.id))) };
    },
    runSafeCheck
  });

  // تست ایمن ۶ برد پشت سر هم با حفظ فاصله 60ms و دیبانس 1500ms
  async function runSafeCheck() {
    const T = Date.now();
    if (state.checking) return;
    if (T - state.lastCheck < DEBOUNCE_MS) {
      return api.toast('برای جلوگیری از هنگ بردها ۱٫۵ ثانیه صبر کنید', 'err');
    }
    state.checking = true;
    state.lastCheck = T;
    api.paint('hw-watchdog');
    try {
      const db = api.getSnapshot();
      for (const b of db.boards) {
        if (!b.online) continue;
        const r = await api.run('hw.relay', { b: b.id }, { quiet: true });
        if (!r) ensureBoard(b.id).fails++;
        await new Promise(res => setTimeout(res, SPACING_MS));
      }
      recordBoards(false);
      api.toast('بررسی سلامت ۶ برد با فاصله ایمن ۶۰ میلی‌ثانیه انجام شد');
    } finally {
      state.checking = false;
      api.paint('hw-watchdog', 'hw-boards', 'status');
    }
  }

  // ثبت PART اختصاصی داخل تب بردهای کمد (#/hardware/boards)
  api.registerPart('hw-watchdog', () => {
    const db = api.getSnapshot();
    const cards = db.boards.map(b => {
      const bl = h.bmeta(b.id);
      const { rec, avg, peak, uptime } = boardMetrics(b.id);
      const isBad = !b.online || (b.ms != null && b.ms >= WARN_MS);
      const statusTag = !b.online
        ? h.tag('آفلاین', 'late')
        : (b.ms != null && b.ms >= WARN_MS) ? h.tag('کند', 'vip') : h.tag('سالم', 'free');
      return `<div class="plg-spark${isBad ? ' is-bad' : ''}">
        <div class="plg-spark-h"><b>برد ${h.fa(b.id)}${bl.vip ? ' · VIP' : ''}</b>${statusTag}</div>
        ${sparkSvg(rec.samples)}
        <div class="plg-spark-f">
          <span>میانگین: ${avg != null ? h.fa(avg) + 'ms' : '—'}</span>
          <span>اوج: ${peak != null ? h.fa(peak) + 'ms' : '—'}</span>
        </div>
        <div class="plg-spark-f">
          <span>پایداری: ${h.pct(uptime)}</span>
          <span>قطع/خطا: ${h.fa(rec.drops + rec.fails)}</span>
        </div>
      </div>`;
    }).join('');

    return `<section class="sheet">
      <header>
        <div>
          <h2>دیده‌بان سلامت بردهای ESP8266</h2>
          <p>پایش غیرمخرب تاخیر و خطا (تایم‌اوت <span class="ltr">1500ms</span>، فاصله فرمان <span class="ltr">60ms</span>)</p>
        </div>
        <div class="row mid">
          ${h.btn(state.soundAlert ? 'هشدار صوتی: روشن' : 'هشدار صوتی: خاموش', 'wd-sound', { k: 'quiet sm', i: state.soundAlert ? 'check' : 'ban' })}
          ${h.btn(state.checking ? 'در حال بررسی...' : 'بررسی ایمن ۶ برد', 'wd-check', { k: 'pri sm', i: 'play', off: state.checking })}
        </div>
      </header>
      <div class="plg-spark-grid">${cards}</div>
    </section>`;
  });

  api.registerSlot('hardware.boards.after', 'esp-watchdog-panel', () => h.part('hw-watchdog'), { order: 10 });

  // بج هشدار در نوار بالا فقط وقتی بردی قطع باشد
  api.registerSlot('topbar.badges', 'esp-watchdog-alert', () => {
    const down = api.getSnapshot().boards.filter(b => !b.online);
    if (!down.length) return '';
    return `<button type="button" class="plg-badge warn" data-act="go" data-r="hardware/boards" title="بررسی بردهای قطع‌شده">${h.ic('alert')}<span>${h.fa(down.length)} برد قطع</span></button>`;
  }, { order: 10 });

  api.registerAction('wd-sound', () => {
    state.soundAlert = !state.soundAlert;
    api.store.set('soundAlert', state.soundAlert);
    api.paint('hw-watchdog');
    api.toast(state.soundAlert ? 'هشدار صوتی قطع برد روشن شد' : 'هشدار صوتی خاموش شد');
  });
  api.registerAction('wd-check', () => runSafeCheck());

  // گوش دادن به رویدادهای هسته برای ثبت خودکار نمونه‌ها
  api.on('clubos:ready', () => recordBoards(false));
  api.on('snapshot:updated', () => recordBoards(true));
  api.on('op:hw.board', () => recordBoards(true));
  api.on('op:hw.relay', ({ payload, result }) => {
    if (!result && payload && payload.b) ensureBoard(payload.b).fails++;
    recordBoards(false);
    api.paint('hw-watchdog');
  });
});
