import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const baseUrl = process.argv[2] || 'http://127.0.0.1:43880';
const edgePath = 'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe';
if (!fs.existsSync(edgePath)) {
  console.error('Microsoft Edge not found at ' + edgePath);
  process.exit(1);
}

const userDir = fs.mkdtempSync(path.join(os.tmpdir(), 'clubos-qa-'));
const edge = spawn(edgePath, [
  '--headless=new',
  '--disable-gpu',
  '--no-first-run',
  '--no-default-browser-check',
  '--window-size=1536,816',
  '--remote-debugging-port=9229',
  `--user-data-dir=${userDir}`,
  'about:blank'
], { stdio: 'ignore' });

const sleep = ms => new Promise(r => setTimeout(r, ms));
async function waitJson(url) {
  for (let i = 0; i < 40; i++) {
    try { const r = await fetch(url); if (r.ok) return await r.json(); } catch {}
    await sleep(250);
  }
  throw new Error('CDP timeout: ' + url);
}

let exitCode = 0;
try {
  const targets = await waitJson('http://127.0.0.1:9229/json');
  const page = targets.find(t => t.type === 'page') || targets[0];
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });

  let id = 1;
  const pending = new Map();
  const consoleErrors = [];
  const pageErrors = [];
  ws.onmessage = ev => {
    const msg = JSON.parse(ev.data);
    if (msg.id && pending.has(msg.id)) {
      const { res, rej } = pending.get(msg.id);
      pending.delete(msg.id);
      if (msg.error) rej(new Error(JSON.stringify(msg.error)));
      else res(msg.result);
    } else if (msg.method === 'Runtime.exceptionThrown') {
      pageErrors.push(msg.params.exceptionDetails?.exception?.description || msg.params.exceptionDetails?.text || 'exception');
    } else if (msg.method === 'Runtime.consoleAPICalled' && msg.params.type === 'error') {
      consoleErrors.push(msg.params.args.map(a => a.value ?? a.description ?? '').join(' '));
    }
  };
  const send = (method, params = {}) => new Promise((res, rej) => {
    const cid = id++;
    pending.set(cid, { res, rej });
    ws.send(JSON.stringify({ id: cid, method, params }));
  });
  const evalJs = async expr => {
    const r = await send('Runtime.evaluate', { expression: expr, returnByValue: true, awaitPromise: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.text + ': ' + (r.exceptionDetails.exception?.description || ''));
    return r.result?.value;
  };

  await send('Page.enable');
  await send('Runtime.enable');
  await send('Emulation.setDeviceMetricsOverride', { width: 1536, height: 784, deviceScaleFactor: 1, mobile: false });
  await send('Page.navigate', { url: `${baseUrl}/#/desk` });
  await sleep(1800);

  const deskInfo = await evalJs(`(() => {
    const d = document.querySelector('.wall .door[data-no="5"]');
    const r = d ? d.getBoundingClientRect() : null;
    const d84 = document.querySelector('.wall .door[data-no="84"]');
    const r84 = d84 ? d84.getBoundingClientRect() : null;
    const wall = document.querySelector('.wall');
    const wallCols = wall ? getComputedStyle(wall).gridTemplateColumns.split(' ').length : 0;
    const doors = document.querySelector('.wall .doors');
    const cols = doors ? getComputedStyle(doors).gridTemplateColumns.split(' ').length : 0;
    const conn = document.querySelector('.conn')?.getAttribute('title') || document.querySelector('.conn')?.innerText?.trim() || '';
    const qactCount = document.querySelectorAll('.wall .door .d-qact').length;
    const broken = [...document.querySelectorAll('.broken')].map(x => x.innerText.trim());
    const hasPluginApi = ['registerPage','registerPart','registerAction','addNavItem','registerSkin'].every(k => typeof window.ClubOS?.[k] === 'function');
    return { conn, wallCols, cols, cardW: r ? Math.round(r.width) : 0, cardH: r ? Math.round(r.height) : 0, bottom84: r84 ? Math.round(r84.bottom) : 0, qactCount, hasPluginApi, broken };
  })()`);
  console.log('DESK:', JSON.stringify(deskInfo));

  // Save laptop viewport screenshot (1536x784)
  try {
    const shotDir = path.join(process.cwd(), 'docs', 'previews');
    fs.mkdirSync(shotDir, { recursive: true });
    const shot = await send('Page.captureScreenshot', { format: 'png' });
    fs.writeFileSync(path.join(shotDir, 'alpha-wall-1536x784.png'), Buffer.from(shot.data, 'base64'));
    console.log('SCREENSHOT: docs/previews/alpha-wall-1536x784.png');
  } catch (e) { console.log('SCREENSHOT SKIPPED:', e.message); }

  // In-card quick-action icon tests
  await evalJs(`document.querySelector('.wall .door[data-no="5"] [data-act="door-off"]').click()`);
  await sleep(700);
  const l5Off = await evalJs(`({ cls: document.querySelector('.wall .door[data-no="5"]')?.className, hasOnBtn: !!document.querySelector('.wall .door[data-no="5"] [data-act="door-on"]') })`);
  console.log('L5 AFTER DISABLE:', JSON.stringify(l5Off));

  await evalJs(`document.querySelector('.wall .door[data-no="5"] [data-act="door-on"]').click()`);
  await sleep(700);
  const l5On = await evalJs(`({ cls: document.querySelector('.wall .door[data-no="5"]')?.className, hasOffBtn: !!document.querySelector('.wall .door[data-no="5"] [data-act="door-off"]') })`);
  console.log('L5 AFTER ENABLE:', JSON.stringify(l5On));

  const l3Before = await evalJs(`({ hasOut: !!document.querySelector('.wall .door[data-no="3"] [data-act="door-out"]') })`);
  if (l3Before.hasOut) {
    await evalJs(`document.querySelector('.wall .door[data-no="3"] [data-act="door-out"]').click()`);
    await sleep(700);
  }
  const l3After = await evalJs(`({ cls: document.querySelector('.wall .door[data-no="3"]')?.className, hasOff: !!document.querySelector('.wall .door[data-no="3"] [data-act="door-off"]') })`);
  console.log('L3 AFTER CHECKOUT:', JSON.stringify(l3After));

  // Walk ALL 20 routes & subtabs
  const routes = [
    'desk','traffic','members','join',
    'finance/overview','finance/fees','finance/deals','finance/cash',
    'hardware/bus','hardware/boards','hardware/bio',
    'assistant/chat','assistant/key','assistant/mcp',
    'settings/club','settings/packs','settings/look','settings/backup','settings/update','settings/link'
  ];
  let totalBroken = 0;
  for (const rt of routes) {
    await evalJs(`location.hash = '#/${rt}'`);
    await sleep(250);
    const b = await evalJs(`[...document.querySelectorAll('.broken')].map(x => x.innerText.replace(/\\s+/g,' ').trim())`);
    if (b.length) { totalBroken += b.length; console.log(`BROKEN on #/${rt}:`, JSON.stringify(b)); }
  }
  console.log(`ROUTES CHECKED: ${routes.length}, TOTAL BROKEN: ${totalBroken}`);

  // Member drawer all 4 tabs
  await evalJs(`location.hash = '#/members'`);
  await sleep(300);
  await evalJs(`{ const b = document.querySelector('[data-act="file"][data-id="1"]'); if (b) b.click(); }`);
  await sleep(300);
  let drawerBroken = 0;
  for (const tab of ['status','fee','access','habit']) {
    await evalJs(`{ const t = document.querySelector('[data-act="file-tab"][data-v="${tab}"]'); if (t) t.click(); }`);
    await sleep(250);
    const b = await evalJs(`[...document.querySelectorAll('#drawer .broken')].map(x => x.innerText.replace(/\\s+/g,' ').trim())`);
    if (b.length) { drawerBroken += b.length; console.log(`DRAWER BROKEN on ${tab}:`, JSON.stringify(b)); }
  }
  console.log(`MEMBER DRAWER TABS BROKEN: ${drawerBroken}`);
  // Measure /api/ui/snapshot fetch latency
  const snapLatency = await evalJs(`(async () => {
    const t0 = performance.now();
    const r = await fetch('/api/ui/snapshot', { cache: 'no-store' });
    await r.text();
    return { status: r.status, ms: Math.round(performance.now() - t0) };
  })()`);
  console.log('SNAPSHOT LATENCY:', JSON.stringify(snapLatency));

  // #gate safe preview tests (moved to settings/link inside details.fold)
  await evalJs(`location.hash = '#/settings/link'`);
  await sleep(300);
  await evalJs(`{ const d = document.querySelector('details.fold'); if (d) d.open = true; }`);
  await sleep(100);
  await evalJs(`{ const b = document.querySelector('[data-act="sim"][data-v="ok"]'); if (b) b.click(); }`);
  await sleep(250);
  const gateOkPreview = await evalJs(`(() => {
    const g = document.querySelector('#gate');
    const txt = g && !g.hidden ? g.innerText.replace(/\\s+/g,' ').trim() : '';
    return { open: !!g && !g.hidden, hasNull: /\\bnull\\b/i.test(txt), hasPreview: g?.dataset?.preview === '1' && txt.includes('آزمایشی'), cls: g?.className || '' };
  })()`);
  await evalJs(`{ const x = document.querySelector('#gate [data-act="gate-x"]'); if (x) x.click(); }`);
  await sleep(150);
  const gateOkClosed = await evalJs(`!!document.querySelector('#gate')?.hidden`);
  console.log('GATE PREVIEW OK:', JSON.stringify({ ...gateOkPreview, closed: gateOkClosed }));

  await evalJs(`{ const b = document.querySelector('[data-act="sim"][data-v="no"]'); if (b) b.click(); }`);
  await sleep(250);
  const gateNoPreview = await evalJs(`(() => {
    const g = document.querySelector('#gate');
    const txt = g && !g.hidden ? g.innerText.replace(/\\s+/g,' ').trim() : '';
    return { open: !!g && !g.hidden, hasNull: /\\bnull\\b/i.test(txt), hasPreview: g?.dataset?.preview === '1' && txt.includes('آزمایشی'), cls: g?.className || '' };
  })()`);
  await evalJs(`{ const x = document.querySelector('#gate [data-act="gate-x"]'); if (x) x.click(); }`);
  await sleep(150);
  const gateNoClosed = await evalJs(`!!document.querySelector('#gate')?.hidden`);
  console.log('GATE PREVIEW NO:', JSON.stringify({ ...gateNoPreview, closed: gateNoClosed }));

  // Real check-in + undo inside #gate
  const gateReal = await evalJs(`(async () => {
    const here = new Set(inside().map(v => v.m));
    const cand = db.members.find(m => !here.has(m.id) && access(m).ok);
    if (!cand) return { skipped: true };
    await checkIn(cand.id);
    await new Promise(r => setTimeout(r, 350));
    const g = document.querySelector('#gate');
    const txt = g && !g.hidden ? g.innerText.replace(/\\s+/g,' ').trim() : '';
    const hasAllowed = txt.includes('ورود مجاز');
    const hasSessionOf = /از\\s+[۰-۹\\d]+\\s+جلسه/.test(txt);
    const hasNull = /\\bnull\\b/i.test(txt);
    const undoBtn = document.querySelector('#gate [data-act="undo"]');
    let undone = false;
    if (undoBtn) {
      undoBtn.click();
      await new Promise(r => setTimeout(r, 500));
      undone = !inside().some(v => v.m === cand.id);
    }
    if (g && !g.hidden) gateClose();
    return { skipped: false, memberId: cand.id, open: !!g && !g.hidden, hasAllowed, hasSessionOf, hasNull, hasUndoBtn: !!undoBtn, undone };
  })()`);
  console.log('GATE REAL CHECKIN+UNDO:', JSON.stringify(gateReal));

  // Wave 1: SSE stream check
  const sse = await evalJs(`(() => {
    const es = window.__clubosCore?.es;
    return { hasCore: !!window.__clubosCore, readyState: es ? es.readyState : -1 };
  })()`);
  console.log('SSE:', JSON.stringify(sse));

  // Wave 1: Core invariants & keyboard trap check
  await evalJs(`location.hash = '#/desk'`);
  await sleep(250);
  const w1 = await evalJs(`(() => {
    const qacts = [...document.querySelectorAll('.wall .door .d-qact')];
    return {
      mMissing: M(999999) === undefined,
      vMissing: V(999999) === undefined,
      dZero: dShort(0) === '—',
      evilBlocked: safeLocalBase('http://localhost.evil.com:43880') === null,
      lanBlocked: safeLocalBase('http://192.168.1.201') === null,
      loopbackOk: safeLocalBase('http://127.0.0.1:43880') === 'http://127.0.0.1:43880',
      lockerTimeout: opTimeout('locker.open') === 12000,
      qactCount: qacts.length,
      qactTabOk: qacts.every(b => b.tabIndex === -1)
    };
  })()`);
  console.log('WAVE1 INVARIANTS:', JSON.stringify(w1));

  // Wave 1: CHG-01 & CHG-02 mocked regression checks (restores Core.send)
  const w1Reg = await evalJs(`(async () => {
    const orig = Core.send.bind(Core);
    Core.send = async (name) => {
      if (name === 'undo') return { undone: false, message: 'عملیاتی برای برگرداندن نیست' };
      if (name === 'locker.open') return { ok: false, message: 'برد پاسخ نمی‌دهد' };
      return orig(name);
    };
    try {
      document.querySelectorAll('#toasts .toast').forEach(e => e.remove());
      const undoRes = await undo();
      await new Promise(r => setTimeout(r, 200));
      const undoOkToasts = [...document.querySelectorAll('#toasts .toast.ok')].map(e => e.textContent);
      const noFalseUndoToast = undoRes === false && !undoOkToasts.some(t => /برگردانده شد/.test(t));

      document.querySelectorAll('#toasts .toast').forEach(e => e.remove());
      await run('locker.open', { no: 20 });
      await new Promise(r => setTimeout(r, 200));
      const doorOpened = !!document.querySelector('.door[data-no="20"]')?.classList.contains('is-open');
      const hasErrToast = !!document.querySelector('#toasts .toast.err');
      return { noFalseUndoToast, doorBlockedOnFail: !doorOpened && hasErrToast, doorOpened, hasErrToast };
    } finally {
      Core.send = orig;
    }
  })()`);
  console.log('WAVE1 REGRESSION:', JSON.stringify(w1Reg));

  // Wave 1: #gate clean teardown check
  await evalJs(`{ if (typeof gateClose === 'function') gateClose(); }`);
  await sleep(100);
  const gateTeardown = await evalJs(`({ hidden: document.querySelector('#gate')?.hidden ?? true, htmlLen: document.querySelector('#gate')?.innerHTML.length ?? 0 })`);
  console.log('GATE TEARDOWN:', JSON.stringify(gateTeardown));

  console.log('CONSOLE ERRORS:', JSON.stringify(consoleErrors));
  console.log('PAGE ERRORS:', JSON.stringify(pageErrors));

  const w1Fail = !sse.hasCore || sse.readyState !== 1
    || !Object.values(w1).every(v => v === true || typeof v === 'number')
    || !w1Reg.noFalseUndoToast || !w1Reg.doorBlockedOnFail
    || !gateTeardown.hidden || gateTeardown.htmlLen !== 0;
  const gateFail = !gateOkPreview.open || gateOkPreview.hasNull || !gateOkClosed
    || !gateNoPreview.open || gateNoPreview.hasNull || !gateNoClosed
    || (!gateReal.skipped && (!gateReal.hasAllowed || !gateReal.hasSessionOf || gateReal.hasNull || (gateReal.hasUndoBtn && !gateReal.undone)));
  if (totalBroken || drawerBroken || pageErrors.length || !l5Off.hasOnBtn || !l5On.hasOffBtn || !l3After.hasOff || gateFail || w1Fail || !deskInfo.hasPluginApi || deskInfo.bottom84 > 784) exitCode = 1;
  ws.close();
} finally {
  edge.kill('SIGKILL');
  try { fs.rmSync(userDir, { recursive: true, force: true }); } catch {}
}
process.exit(exitCode);
