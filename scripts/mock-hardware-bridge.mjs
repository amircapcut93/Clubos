#!/usr/bin/env node
/**
 * Club OS — Local Hardware Bridge Mock Simulator (Zero Dependencies)
 *
 * Simulates a LAN Hardware Bridge Agent for testing Club OS UI & APIs without
 * physical ESP8266 locker boards, ZKTeco/Suprema biometric terminals, or LCD displays.
 *
 * Usage:
 *   CLUBOS_URL=http://127.0.0.1:43880 CLUBOS_BRIDGE_SECRET=clubos-dev-bridge-token node scripts/mock-hardware-bridge.mjs
 */

import crypto from 'node:crypto';

const BASE_URL = (process.env.CLUBOS_URL || 'http://127.0.0.1:43880').replace(/\/$/, '');
const SECRET = process.env.CLUBOS_BRIDGE_SECRET || 'clubos-dev-bridge-token';
const BRIDGE_ID = process.env.CLUBOS_BRIDGE_ID || 'mock-bridge-01';
const DEVICE_ID = Number(process.env.CLUBOS_DEVICE_ID || '1');
const POLL_MS = Number(process.env.CLUBOS_POLL_MS || '1500');

function createSignedToken(bridgeId, secret) {
  const ts = Math.floor(Date.now() / 1000);
  const payload = `${bridgeId}:${ts}`;
  const sig = crypto.createHmac('sha256', secret).update(payload).digest('hex');
  return `${payload}:${sig}`;
}

async function apiFetch(path, options = {}) {
  const token = createSignedToken(BRIDGE_ID, SECRET);
  const res = await fetch(`${BASE_URL}${path}`, {
    ...options,
    headers: {
      'Content-Type': 'application/json',
      'X-Bridge-Token': token,
      ...(options.headers || {}),
    },
  });
  const text = await res.text();
  let json = null;
  try {
    json = text ? JSON.parse(text) : null;
  } catch {
    json = { raw: text };
  }
  return { status: res.status, ok: res.ok, json };
}

async function sendHeartbeat() {
  const latencyMs = 4 + Math.floor(Math.random() * 12);
  const res = await apiFetch(`/api/v1/devices/${DEVICE_ID}/heartbeat`, {
    method: 'POST',
    body: JSON.stringify({
      bridgeId: BRIDGE_ID,
      firmwareVersion: 'mock-bridge-1.0.0',
      latencyMs,
      isOnline: true,
    }),
  });
  if (res.ok) {
    console.log(`[heartbeat] OK device=${DEVICE_ID} latency=${latencyMs}ms`);
  } else {
    console.warn(`[heartbeat] HTTP ${res.status}`, res.json);
  }
}

async function pollAndExecuteCommands() {
  const res = await apiFetch('/api/v1/bridge/pending');
  if (!res.ok) {
    if (res.status === 401) {
      console.error('[bridge] 401 Unauthorized — check CLUBOS_BRIDGE_SECRET');
    }
    return;
  }

  const commands = res.json?.commands || [];
  for (const cmd of commands) {
    console.log(`[command] Executing ${cmd.commandType} (id=${cmd.commandId}, device=${cmd.deviceId})`);
    let parsed = {};
    try {
      parsed = JSON.parse(cmd.payloadJson || '{}');
    } catch {
      parsed = { raw: cmd.payloadJson };
    }

    if (cmd.commandType === 'lcd_display') {
      console.log(`  [LCD] Member: ${parsed.member_name || '-'} (#${parsed.member_number || '-'}) | Rem: ${parsed.remaining_sessions} | Locker: ${parsed.locker_label || '-'} | Msg: ${parsed.display_message || ''}`);
    } else if (cmd.commandType.startsWith('biometric_')) {
      console.log(`  [BIOMETRIC] Action=${parsed.action} Member=${parsed.member_id || 'ALL'} SyncJob=${parsed.sync_job_id || '-'}`);
    } else {
      console.log('  [PAYLOAD]', parsed);
    }

    // Acknowledge command back to Club OS
    const ack = await apiFetch('/api/v1/bridge/ack', {
      method: 'POST',
      body: JSON.stringify({
        commandId: cmd.commandId,
        succeeded: true,
        message: `Mock bridge executed ${cmd.commandType} successfully`,
      }),
    });
    console.log(`  [ack] status=${ack.status} ok=${ack.ok}`);
  }
}

console.log(`Club OS Mock Hardware Bridge starting -> ${BASE_URL} (bridgeId=${BRIDGE_ID}, deviceId=${DEVICE_ID})`);
console.log(`Auth mode: HMAC-SHA256 signed X-Bridge-Token | Poll interval: ${POLL_MS}ms`);

async function tick() {
  try {
    await sendHeartbeat();
    await pollAndExecuteCommands();
  } catch (err) {
    console.error('[bridge] Connection error (is Club OS running?):', err.message);
  }
}

tick();
setInterval(tick, POLL_MS);
