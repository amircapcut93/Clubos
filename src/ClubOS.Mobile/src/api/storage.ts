import { Preferences } from '@capacitor/preferences';
import type { PairingConfig } from './types';

const KEY_PAIR = 'clubos.mobile.pairing.v1';
const KEY_THEME = 'clubos.mobile.theme.v1';

async function getRaw(key: string): Promise<string | null> {
  try {
    const res = await Preferences.get({ key });
    if (res.value !== null) return res.value;
  } catch {}
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

async function setRaw(key: string, value: string): Promise<void> {
  try {
    await Preferences.set({ key, value });
  } catch {}
  try {
    localStorage.setItem(key, value);
  } catch {}
}

async function removeRaw(key: string): Promise<void> {
  try {
    await Preferences.remove({ key });
  } catch {}
  try {
    localStorage.removeItem(key);
  } catch {}
}

export async function loadPairing(): Promise<PairingConfig | null> {
  const raw = await getRaw(KEY_PAIR);
  if (!raw) return null;
  try {
    const parsed = JSON.parse(raw) as PairingConfig;
    if (!parsed.token || (!parsed.lanUrl && !parsed.tailscaleUrl)) return null;
    return parsed;
  } catch {
    return null;
  }
}

export async function savePairing(cfg: PairingConfig): Promise<void> {
  await setRaw(KEY_PAIR, JSON.stringify(cfg));
}

export async function clearPairing(): Promise<void> {
  await removeRaw(KEY_PAIR);
}

export async function loadThemeMode(): Promise<'dark' | 'light'> {
  const raw = await getRaw(KEY_THEME);
  return raw === 'light' ? 'light' : 'dark';
}

export async function saveThemeMode(mode: 'dark' | 'light'): Promise<void> {
  await setRaw(KEY_THEME, mode);
}
