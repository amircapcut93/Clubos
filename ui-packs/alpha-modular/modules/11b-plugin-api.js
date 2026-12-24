'use strict';
/* ==========================================================================
   plugin-api: زیرساخت رسمی افزونه‌ها (Event Bus، Slotها، ایزوله‌سازی خطا، نقش‌ها)
   در هر دو حالت باندل تک‌فایلی و توسعه ماژولار (index.html) قبل از plugins بارگذاری می‌شود.
   ========================================================================== */
const _pluginRegistry = [];
const _pluginMap = Object.create(null);

function _isPluginDisabled(id) {
  const cfg = (MANIFEST && MANIFEST.plugins) || {};
  if (Array.isArray(cfg.disabled) && cfg.disabled.includes(id)) return true;
  if (cfg.plugins && cfg.plugins[id] && cfg.plugins[id].enabled === false) return true;
  const localOff = store.get('plugins.disabled', []);
  return Array.isArray(localOff) && localOff.includes(id);
}

function getRole() {
  return (db && db.set && db.set.role) || store.get('role', 'manager') || 'manager';
}

function setRole(role) {
  const r = role === 'staff' ? 'staff' : 'manager';
  store.set('role', r);
  if (db && db.set) db.set.role = r;
  emit('role:change', { role: r });
  refresh();
  return r;
}

function pluginStorage(pluginId) {
  const prefix = 'plg.' + String(pluginId || 'anon').replace(/[^a-zA-Z0-9_-]/g, '') + '.';
  return {
    get: (k, d) => store.get(prefix + k, d),
    set: (k, v) => store.set(prefix + k, v),
    remove: k => { try { localStorage.removeItem('clubos.' + prefix + k); } catch {} }
  };
}

function registerPlugin(meta, initFn) {
  const m = typeof meta === 'string' ? { id: meta, name: meta } : Object.assign({}, meta);
  const id = String(m.id || '').trim();
  if (!id) throw Error('شناسه افزونه (id) الزامی است');
  const rec = {
    id,
    name: m.name || id,
    version: m.version || '1.0.0',
    description: m.description || '',
    roles: Array.isArray(m.roles) ? m.roles.slice() : null,
    status: 'pending',
    error: null
  };
  _pluginMap[id] = rec;
  const idx = _pluginRegistry.findIndex(x => x.id === id);
  if (idx >= 0) _pluginRegistry[idx] = rec;
  else _pluginRegistry.push(rec);

  if (_isPluginDisabled(id)) {
    rec.status = 'disabled';
    return rec;
  }
  if (rec.roles && !rec.roles.includes(getRole())) {
    rec.status = 'skipped-role';
    return rec;
  }
  if (typeof initFn === 'function') {
    try {
      const api = Object.assign(Object.create(window.ClubOS), { store: pluginStorage(id), pluginId: id, expose(k, v) { window.ClubOS[k] = v; return v; } });
      initFn(api);
      rec.status = 'ok';
      emit('plugin:loaded', { id, version: rec.version });
    } catch (e) {
      rec.status = 'error';
      rec.error = (e && e.message) || String(e);
      console.error('[ClubOS:plugin:' + id + ']', e);
      reportErr('plugin:' + id, e);
      emit('plugin:error', { id, error: rec.error });
    }
  } else {
    rec.status = 'ok';
  }
  return rec;
}

function _recordPluginError(id, err) {
  const rec = _pluginMap[id] || { id, name: id, version: '0.0.0', description: '', roles: null };
  rec.status = 'error';
  rec.error = (err && err.message) || String(err);
  if (!_pluginMap[id]) {
    _pluginMap[id] = rec;
    _pluginRegistry.push(rec);
  }
  console.error('[ClubOS:plugin:' + id + ']', err);
  reportErr('plugin:' + id, err);
  emit('plugin:error', { id, error: rec.error });
}

function registerFinanceTab(id, title, renderFn, opts = {}) {
  const k = String(id || '').trim();
  if (!k || typeof renderFn !== 'function') return;
  const idx = FIN_TABS.findIndex(x => x[0] === k);
  if (idx >= 0) FIN_TABS[idx] = [k, title];
  else if (typeof opts.index === 'number') FIN_TABS.splice(opts.index, 0, [k, title]);
  else FIN_TABS.push([k, title]);
  FIN_VIEW[k] = renderFn;
}

function registerAssistantHandler(fn, opts = {}) {
  if (typeof fn !== 'function') return;
  if (opts.prepend) _aiHandlers.unshift(fn);
  else _aiHandlers.push(fn);
}

function registerFileTab(id, title, renderFn, opts = {}) {
  const k = String(id || '').trim();
  if (!k || typeof renderFn !== 'function') return;
  const idx = FTAB.findIndex(x => x[0] === k);
  if (idx >= 0) FTAB[idx] = [k, title];
  else if (typeof opts.index === 'number') FTAB.splice(opts.index, 0, [k, title]);
  else FTAB.push([k, title]);
  PARTS['file-' + k] = () => {
    const m = ui.file && M(ui.file.id);
    if (!m) return '';
    return renderFn(m, ui.file) || '';
  };
}

window.ClubOS = {
  version: MANIFEST.ui.version,
  pluginApiVersion: 2,
  manifest: MANIFEST,
  core: Core,
  ui,
  prefs,

  /* رجیستری و ایزوله‌سازی افزونه‌ها */
  plugins: _pluginRegistry,
  registerPlugin,
  _recordPluginError,
  storage: pluginStorage,
  getRole,
  setRole,

  /* رویدادها (Event Bus) */
  on,
  once,
  off,
  emit,

  /* نقاط تزریق UI (Slots) و تب‌های پرونده */
  registerSlot,
  unregisterSlot,
  renderSlot,
  registerFileTab,
  registerFinanceTab,
  registerAssistantHandler,

  /* توسعه صفحات، بخش‌ها، فرمان‌ها و پوسته‌ها (سازگار با نسخه ۱) */
  registerPage(id, def) { PAGES[id] = def; },
  registerPart(id, fn) { PARTS[id] = fn; },
  registerAction(name, fn) { ACTS[name] = fn; },
  registerMenu(name, fn) { MENUS[name] = fn; },
  registerIcon(name, svg) { IC[name] = svg; },
  addNavItem(id, title, icon, index) {
    const i = NAV.findIndex(x => x[0] === id);
    if (i >= 0) NAV[i] = [id, title, icon];
    else if (typeof index === 'number') NAV.splice(index, 0, [id, title, icon]);
    else NAV.push([id, title, icon]);
    paint('rail');
  },
  addQuickCommand(cmd) { QUICK.push(cmd); },
  registerSkin(key, label, accent, chassis) {
    const list = typeof TACTILE_SKINS !== 'undefined' ? TACTILE_SKINS : [];
    const i = list.findIndex(x => x[0] === key);
    if (i >= 0) list[i] = [key, label, accent, chassis];
    else list.push([key, label, accent, chassis]);
  },

  /* ابزارهای هسته و قالب‌بندی برای استفاده در افزونه‌ها */
  run, undo, checkIn, paint, refresh, toast, dlg, closeDlg, openFile, closeFile, go,
  getSnapshot: () => db,
  helpers: {
    $, $$, esc, fa, en, num, toman, dec, short, pct, norm,
    now, J, dShort, dMid, dLong, tm, durL, durS, agoD,
    ic, btn, tag, plate, part, empty, xlsx, saveBlob, beep, confirmDlg, sum, sorted, sod,
    DAY, HOUR, MIN, M, V, lk, bmeta, bno, full, plan, left, dleft, mst, MST, alive, insOk,
    inside, lateVisits, stats, hist, dayVisits, dayCash, paysIn, byMethod, finRange, PAY, KIND, ask
  }
};
