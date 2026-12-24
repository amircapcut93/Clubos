'use strict';
/* ==========================================================================
   پلاگین ۰۲: فریز / مرخصی اشتراک (Freeze Membership)
   توقف موقت اشتراک برای سفر یا مصدومیت، تمدید خودکار انقضا و مدیریت فریزها
   ========================================================================== */
ClubOS.registerPlugin({
  id: 'freeze-membership',
  name: 'فریز / مرخصی اشتراک',
  version: '1.0.0',
  description: 'توقف موقت اشتراک عضو، تمدید خودکار تاریخ انقضا، مسدودسازی ورود در دوران فریز و لغو زودهنگام',
  roles: ['manager', 'staff']
}, (api) => {
  const h = api.helpers;
  const isFrozen = m => !!(m && m.freeze && m.freeze.until > h.now());

  api.expose('freeze', {
    isFrozen,
    list: () => api.getSnapshot().members.filter(isFrozen)
  });

  // ۱) تزریق بخش فریز در تب وضعیت پرونده کشویی عضو (file.status)
  api.registerSlot('file.status', 'freeze-section', ({ m }) => {
    if (!m) return '';
    const active = isFrozen(m);
    const histList = Array.isArray(m.freezes) ? m.freezes.slice(0, 4) : [];
    const histHtml = histList.length
      ? `<ul class="share" style="margin-top:8px">${histList.map(f =>
          `<li><b>${h.esc(f.reason || 'مرخصی')}</b><span>${h.dShort(f.from)} تا ${h.dShort(f.until)} (${h.fa(f.days)} روز)</span><span>${f.active ? h.tag('فعال', 'vip') : h.tag('پایان‌یافته', 'off')}</span></li>`
        ).join('')}</ul>`
      : '';

    if (active) {
      const rem = Math.max(1, Math.ceil((m.freeze.until - h.now()) / h.DAY));
      return `<section class="plg-freeze-box">
        <h3>فریز / مرخصی اشتراک</h3>
        <p class="note c-vip"><b>اشتراک در حالت فریز است</b> (${h.esc(m.freeze.reason || 'مرخصی')}) — تا <b>${h.dLong(m.freeze.until)}</b> (${h.fa(rem)} روز باقی‌مانده).</p>
        <div class="row mid">${h.btn('لغو فریز و فعال‌سازی مجدد', 'freeze-unfreeze-ask', { k: 'pri sm', i: 'play', d: { id: m.id } })}</div>
        ${histHtml}
      </section>`;
    }

    return `<section class="plg-freeze-box">
      <h3>فریز / مرخصی اشتراک</h3>
      <div class="row mid">
        <span class="mut">در صورت سفر یا مصدومیت، اشتراک موقتاً متوقف و همان تعداد روز به تاریخ انقضا اضافه می‌شود.</span>
        <span class="grow"></span>
        ${h.btn('ثبت فریز اشتراک', 'freeze-dlg', { i: 'clock', k: 'sm', d: { id: m.id }, off: m.cancelled })}
      </div>
      ${histHtml}
    </section>`;
  }, { order: 20 });

  // ۲) هشدار فریز در پاپ‌آپ ورود (#gate)
  api.registerSlot('gate.meta', 'freeze-gate-badge', ({ m }) => {
    if (!isFrozen(m)) return '';
    return `<p style="margin-top:4px"><span class="plg-badge warn">فریز تا ${h.dMid(m.freeze.until)} (${h.esc(m.freeze.reason || 'مرخصی')})</span></p>`;
  });

  // ۳) دیالوگ ثبت فریز
  function freezeBounds() {
    const set = (api.getSnapshot() && api.getSnapshot().set) || {};
    const maxD = Math.max(1, Math.min(90, +(set.maxFreezeDays || 15)));
    const minD = Math.max(1, Math.min(maxD, +(set.minFreezeDays || 3)));
    return { minD, maxD };
  }
  function openFreezeDialog(memberId) {
    const m = h.M(memberId);
    if (!m) return;
    const { minD, maxD } = freezeBounds();
    const defD = Math.max(minD, Math.min(maxD, 7));
    api.ui.freezeForm = { id: m.id, days: defD, reason: 'سفر' };
    const presets = [3, 7, 14, 30].filter(d => d >= minD && d <= maxD);
    if (!presets.length) presets.push(minD, maxD);
    const reasons = ['سفر', 'مصدومیت / پزشکی', 'امتحانات / کاری', 'سایر'];
    const body = `<div class="stack">
      <p class="mut">عضو: <b>${h.esc(h.full(m))}</b> · انقضای فعلی: <b>${h.dLong(m.end)}</b></p>
      <div class="plg-chips">${presets.map(d =>
        `<button type="button" class="btn sm quiet" data-act="freeze-preset" data-d="${d}">${h.fa(d)} روز</button>`
      ).join('')}</div>
      <div class="g2">
        <label class="fld"><span>تعداد روز فریز (${h.fa(minD)} تا ${h.fa(maxD)})</span><input class="inp num" id="plg-frz-days" type="number" min="${minD}" max="${maxD}" value="${defD}"></label>
        <label class="fld"><span>علت مرخصی</span><select class="inp" id="plg-frz-reason">${reasons.map(r => `<option value="${h.esc(r)}">${h.esc(r)}</option>`).join('')}</select></label>
      </div>
      <p class="note c-free" id="plg-frz-preview">انقضای جدید پس از فریز: <b>${h.dLong(Math.max(h.now(), m.end) + defD * h.DAY)}</b></p>
    </div>`;
    api.dlg(`فریز اشتراک ${h.esc(h.full(m))}`, body,
      h.btn('تایید و فریز اشتراک', 'freeze-commit', { k: 'pri', i: 'check', d: { id: m.id } }) +
      h.btn('انصراف', 'dlg-x', { k: 'quiet' })
    );
    const inp = h.$('#plg-frz-days');
    const prev = h.$('#plg-frz-preview');
    if (inp && prev) {
      const upd = () => {
        const d = Math.max(minD, Math.min(maxD, +inp.value || minD));
        prev.innerHTML = `انقضای جدید پس از فریز: <b>${h.dLong(Math.max(h.now(), m.end) + d * h.DAY)}</b>`;
      };
      inp.addEventListener('input', upd);
    }
  }

  // ۴) دیالوگ مدیریت همه اعضای فریز‌شده
  function openFrozenListDialog() {
    const list = api.freeze.list();
    if (!list.length) {
      return api.dlg('اشتراک‌های فریز‌شده', h.empty('هیچ اشتراک فریزشده‌ای نیست', 'از داخل پرونده هر عضو می‌توانید اشتراک را فریز کنید.'), h.btn('بستن', 'dlg-x', { k: 'quiet' }));
    }
    const rows = list.map(m => {
      const rem = Math.max(1, Math.ceil((m.freeze.until - h.now()) / h.DAY));
      return `<tr>
        <td>${h.fa(m.id)}</td>
        <td><button type="button" class="link" data-act="file" data-id="${m.id}">${h.esc(h.full(m))}</button></td>
        <td>${h.esc(m.freeze.reason || 'مرخصی')}</td>
        <td>${h.dShort(m.freeze.until)} (${h.fa(rem)} روز)</td>
        <td>${h.btn('لغو فریز', 'freeze-unfreeze-ask', { k: 'sm', i: 'play', d: { id: m.id } })}</td>
      </tr>`;
    }).join('');
    api.dlg(`اشتراک‌های فریز‌شده (${h.fa(list.length)})`,
      `<div class="tw"><table class="tbl"><thead><tr><th>شماره</th><th>نام</th><th>علت</th><th>تا تاریخ</th><th></th></tr></thead><tbody>${rows}</tbody></table></div>`,
      h.btn('بستن', 'dlg-x', { k: 'quiet' })
    );
  }

  api.registerAction('freeze-dlg', d => openFreezeDialog(+d.id));
  api.registerAction('freeze-preset', d => {
    const inp = h.$('#plg-frz-days');
    if (inp) { inp.value = d.d; inp.dispatchEvent(new Event('input')); }
  });
  api.registerAction('freeze-commit', async d => {
    const { minD, maxD } = freezeBounds();
    const days = Math.max(minD, Math.min(maxD, +(h.$('#plg-frz-days') && h.$('#plg-frz-days').value) || minD));
    const reason = (h.$('#plg-frz-reason') && h.$('#plg-frz-reason').value) || 'مرخصی';
    api.closeDlg();
    await api.run('member.freeze', { m: +d.id, days, reason });
    api.paint('file', 'file-status');
  });
  api.registerAction('freeze-unfreeze-ask', d => {
    const m = h.M(+d.id);
    if (!m || !isFrozen(m)) return;
    const rem = Math.max(0, Math.floor((m.freeze.until - h.now()) / h.DAY));
    h.confirmDlg('لغو فریز اشتراک',
      `فریز اشتراک ${h.esc(h.full(m))} لغو شود؟ ${rem ? `${h.fa(rem)} روز استفاده‌نشده از تاریخ انقضا کسر می‌شود.` : ''}`,
      'لغو فریز', 'freeze-unfreeze-go', { id: m.id }
    );
  });
  api.registerAction('freeze-unfreeze-go', async d => {
    api.closeDlg();
    await api.run('member.unfreeze', { m: +d.id });
    api.paint('file', 'file-status');
  });

  api.addQuickCommand({
    t: 'اشتراک‌های فریز‌شده (مرخصی)',
    i: 'clock',
    w: 'فریز مرخصی توقف اشتراک',
    f: openFrozenListDialog
  });
});
