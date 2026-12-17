import type {
  BootstrapData,
  Locker,
  LockerStatus,
  Member,
  BackupItem,
  RuntimeModulesConfig,
  RouteKey,
} from '../types/clubos';
import { DEFAULT_MODULES_CONFIG } from '../types/clubos';

const API_BASE =
  typeof window !== 'undefined' && window.location.protocol.startsWith('http')
    ? ''
    : 'http://127.0.0.1:43880';

export function faNum(val: number | string): string {
  const s = typeof val === 'number' ? val.toLocaleString('en-US') : String(val);
  return s.replace(/[0-9]/g, (d) => '۰۱۲۳۴۵۶۷۸۹'[Number(d)]);
}

export function normFa(s: string): string {
  return (s || '')
    .trim()
    .toLowerCase()
    .replace(/ي/g, 'ی')
    .replace(/ك/g, 'ک')
    .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)));
}

export function getTehranShamsiDate(): string {
  try {
    return new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
      weekday: 'long',
      day: 'numeric',
      month: 'long',
      year: 'numeric',
    }).format(new Date());
  } catch {
    return 'امروز';
  }
}

export function getTehranClock(): string {
  try {
    return new Intl.DateTimeFormat('fa-IR', {
      hour: '2-digit',
      minute: '2-digit',
      second: '2-digit',
      hour12: false,
    }).format(new Date());
  } catch {
    return faNum(new Date().toTimeString().slice(0, 8));
  }
}

export async function apiGet<T>(path: string): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`);
  const text = await res.text();
  let parsed: any = {};
  try {
    parsed = text ? JSON.parse(text) : {};
  } catch {
    parsed = { ok: res.ok, message: text };
  }
  if (!res.ok) {
    throw new Error(parsed?.message || parsed?.error || `HTTP ${res.status}`);
  }
  return parsed as T;
}

export async function apiPost<T = { ok: boolean; message?: string }>(
  path: string,
  body: Record<string, unknown> = {}
): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  const text = await res.text();
  let parsed: any = {};
  try {
    parsed = text ? JSON.parse(text) : {};
  } catch {
    parsed = { ok: res.ok, message: text };
  }
  if (!res.ok) {
    throw new Error(parsed?.message || parsed?.error || `HTTP ${res.status}`);
  }
  return parsed as T;
}

function mapLockerState(raw: any): LockerStatus {
  if (raw.isEnabled === false) return 'Disabled';
  const s = String(raw.state || raw.status || 'available').toLowerCase();
  if (s === 'occupied') return 'Occupied';
  if (s === 'overdue') return 'Overdue';
  if (s === 'reserved') return 'Reserved';
  if (s === 'disabled') return 'Disabled';
  return 'Available';
}

function mapMemberStatus(raw: any): Member['status'] {
  const s = String(raw.status || 'active').toLowerCase();
  if (s === 'expiring' || s === 'expiringsoon') return 'ExpiringSoon';
  if (s === 'expired') return 'Expired';
  return 'Active';
}

export async function fetchBootstrap(): Promise<BootstrapData> {
  const raw: any = await apiGet<any>('/api/bootstrap');

  const lockers: Locker[] = (raw.lockers || []).map((l: any) => ({
    number: Number(l.number),
    boardIp: l.boardIp || '',
    port: Number(l.port || 0),
    status: mapLockerState(l),
    isEnabled: l.isEnabled !== false,
    memberName: l.memberName || '',
    memberId: l.memberId ?? null,
    checkInTime: l.enteredAt || l.checkInTime || '—',
    checkOutTime: l.exitedAt || l.checkOutTime || '—',
    isReserved: mapLockerState(l) === 'Reserved',
    reservedOwner: l.reservedFor || l.reservedOwner || '',
  }));

  const members: Member[] = (raw.members || []).map((m: any) => ({
    id: Number(m.id),
    memberCode: m.memberCode || String(m.id),
    fullName: m.fullName || '',
    phone: m.phone || '',
    nationalCode: m.nationalCode || '',
    gender: m.gender || 'آقا',
    planName: m.planName || 'بدنسازی هر روز',
    sessionsRemaining: Number(m.sessionsLeft ?? m.sessionsRemaining ?? 0),
    sessionsTotal: Number(m.sessionsTotal ?? 26),
    expiryShamsi: m.expiryShamsi || 'بدون اشتراک',
    status: mapMemberStatus(m),
    hasInsurance: Boolean(m.hasInsurance),
    insuranceExpiry: m.insuranceExpiry || '',
    paidAmount: Number(m.paidToman ?? m.paidAmount ?? 0),
    debtAmount: Number(m.debtToman ?? m.debtAmount ?? 0),
    discountAmount: Number(m.discountToman ?? m.discountAmount ?? 0),
    graceDaysUsed: Number(m.graceDays ?? m.graceDaysUsed ?? 0),
    fingerprintsCount: Number(m.fingerprints ?? m.fingerprintsCount ?? 0),
    fingerprintIds: Array.isArray(m.fingerprintIds) ? m.fingerprintIds.map(Number) : [],
    cardNumber: m.cardNumber || '',
    reservedLocker: m.reservedLocker ?? null,
  }));

  const backups: BackupItem[] = (raw.backups || []).map((b: any) => ({
    fileName: b.fileName || '',
    createdShamsi: b.createdJalali || b.createdShamsi || '',
    sizeMb: b.sizeMb ? String(b.sizeMb) : ((Number(b.sizeKb || 142) / 1024).toFixed(2)),
    sha256: b.sha256Short || b.sha256 || 'VERIFIED',
    verified: Boolean(b.verified),
  }));

  const todayCheckins = Number(raw.summary?.todayCheckins ?? raw.todayCheckins ?? 0);
  const occupiedLockers = Number(
    raw.summary?.occupiedLockers ?? lockers.filter((l) => l.status === 'Occupied' || l.status === 'Overdue').length
  );
  const overdueLockers = Number(
    raw.summary?.overdueLockers ?? lockers.filter((l) => l.status === 'Overdue').length
  );
  const activeMembers = Number(
    raw.summary?.activeMembers ?? members.filter((m) => m.status !== 'Expired').length
  );
  const todayRevenueToman = Number(raw.summary?.todayRevenueToman ?? 0);

  return {
    summary: {
      todayCheckins,
      activeMembers,
      occupiedLockers,
      overdueLockers,
      todayRevenueToman,
    },
    hardwareStatus: raw.hardwareStatus
      ? {
          allowNonLoopbackHardware: Boolean(raw.hardwareStatus.allowNonLoopbackHardware),
          localBindIp: String(raw.hardwareStatus.localBindIp || ''),
          listenerRunning: Boolean(raw.hardwareStatus.listenerRunning),
          onlineBoardsCount: Number(raw.hardwareStatus.onlineBoardsCount ?? 0),
          totalBoardsCount: Number(raw.hardwareStatus.totalBoardsCount ?? 6),
        }
      : undefined,
    members,
    lockers,
    backups,
    settings: {
      activeSkin: raw.settings?.activeSkin || 'alpha-dark',
      lockerSize: raw.settings?.lockerSize === 'compact' ? 'compact' : 'standard',
      brandName: raw.settings?.clubName || 'ALPHA FITNESS GYM',
      fontScale: Number(raw.settings?.fontScale ?? 100),
    },
    todayCheckins,
    hardwareLogs: (raw.logs || []).map((x: any) =>
      typeof x === 'string' ? x : `[${x.time || ''}] ${x.message || ''}`
    ),
  };
}

export async function fetchRuntimeConfig(): Promise<RuntimeModulesConfig> {
  try {
    const res = await fetch(`./custom/modules.json?t=${Date.now()}`);
    if (!res.ok) return DEFAULT_MODULES_CONFIG;
    const raw = await res.json();
    const validKeys = new Set<RouteKey>(DEFAULT_MODULES_CONFIG.enabledRoutes);
    const enabled = Array.isArray(raw?.enabledRoutes)
      ? raw.enabledRoutes.filter((r: unknown): r is RouteKey => typeof r === 'string' && validKeys.has(r as RouteKey))
      : DEFAULT_MODULES_CONFIG.enabledRoutes;
    return {
      clubTitle: typeof raw?.clubTitle === 'string' && raw.clubTitle.trim() ? raw.clubTitle.trim() : DEFAULT_MODULES_CONFIG.clubTitle,
      instagram: typeof raw?.instagram === 'string' && raw.instagram.trim() ? raw.instagram.trim() : DEFAULT_MODULES_CONFIG.instagram,
      enabledRoutes: enabled.length > 0 ? enabled : DEFAULT_MODULES_CONFIG.enabledRoutes,
      plans: {
        dailyTitle: raw?.plans?.dailyTitle || DEFAULT_MODULES_CONFIG.plans.dailyTitle,
        dailyPriceToman: Number(raw?.plans?.dailyPriceToman) > 0 ? Number(raw.plans.dailyPriceToman) : DEFAULT_MODULES_CONFIG.plans.dailyPriceToman,
        dailySessions: Number(raw?.plans?.dailySessions) > 0 ? Number(raw.plans.dailySessions) : DEFAULT_MODULES_CONFIG.plans.dailySessions,
        threeDaysTitle: raw?.plans?.threeDaysTitle || DEFAULT_MODULES_CONFIG.plans.threeDaysTitle,
        threeDaysPriceToman: Number(raw?.plans?.threeDaysPriceToman) > 0 ? Number(raw.plans.threeDaysPriceToman) : DEFAULT_MODULES_CONFIG.plans.threeDaysPriceToman,
        threeDaysSessions: Number(raw?.plans?.threeDaysSessions) > 0 ? Number(raw.plans.threeDaysSessions) : DEFAULT_MODULES_CONFIG.plans.threeDaysSessions,
        insurancePriceToman: Number(raw?.plans?.insurancePriceToman) >= 0 ? Number(raw.plans.insurancePriceToman) : DEFAULT_MODULES_CONFIG.plans.insurancePriceToman,
      },
    };
  } catch {
    return DEFAULT_MODULES_CONFIG;
  }
}

export async function callMcp(method: string, params: Record<string, unknown> = {}) {
  return apiPost<{ result?: any; error?: any }>('/mcp', {
    jsonrpc: '2.0',
    id: Date.now(),
    method,
    params,
  });
}

export async function callMcpTool<T = any>(
  name: string,
  args: Record<string, unknown> = {}
): Promise<T | null> {
  try {
    const res = await callMcp('tools/call', { name, arguments: args });
    const txt = res?.result?.content?.[0]?.text;
    if (!txt) return null;
    return JSON.parse(txt) as T;
  } catch {
    return null;
  }
}
