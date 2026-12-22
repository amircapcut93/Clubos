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
  '--window-size=1440,900',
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
  await send('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
  await send('Page.navigate', { url: `${baseUrl}/#/desk` });
  await sleep(1800);

  const deskInfo = await evalJs(`(() => {
    const d = document.querySelector('.wall .door[data-no="5"]');
    const r = d ? d.getBoundingClientRect() : null;
    const doors = document.querySelector('.wall .doors');
    const cols = doors ? getComputedStyle(doors).gridTemplateColumns.split(' ').length : 0;
    const conn = document.querySelector('.conn')?.innerText?.trim() || '';
    const qactCount = document.querySelectorAll('.wall .door .d-qact').length;
    const broken = [...document.querySelectorAll('.broken')].map(x => x.innerText.trim());
    return { conn, cols, cardW: r ? Math.round(r.width) : 0, cardH: r ? Math.round(r.height) : 0, qactCount, broken };
  })()`);
  console.log('DESK:', JSON.stringify(deskInfo));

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
  console.log('CONSOLE ERRORS:', JSON.stringify(consoleErrors));
  console.log('PAGE ERRORS:', JSON.stringify(pageErrors));

  if (totalBroken || drawerBroken || pageErrors.length || !l5Off.hasOnBtn || !l5On.hasOffBtn || !l3After.hasOff) exitCode = 1;
  ws.close();
} finally {
  edge.kill('SIGKILL');
  try { fs.rmSync(userDir, { recursive: true, force: true }); } catch {}
}
process.exit(exitCode);
