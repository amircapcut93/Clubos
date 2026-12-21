import type { BootstrapData, Locker, LockerStatus, Member, BackupItem } from '@shared/types/clubos';
export { faNum, normFa } from '@shared/lib/persian';

const API_BASE =
  typeof window !== 'undefined' && window.location.protocol.startsWith('http')
    ? ''
    : 'http://127.0.0.1:43880';

const DEFAULT_TIMEOUT_MS = 12_000;

export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;

  constructor(message: string, status: number, code?: string) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
  }
}

async function requestJson<T>(
  path: string,
  init: RequestInit = {},
  timeoutMs = DEFAULT_TIMEOUT_MS
): Promise<T> {
  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), timeoutMs);

  try {
    const res = await fetch(`${API_BASE}${path}`, {
      ...init,
      signal: controller.signal,
    });

    const rawText = await res.text();
    let parsed: any = null;
    if (rawText) {
      try {
        parsed = JSON.parse(rawText);
      } catch {
        parsed = null;
      }
    }

    if (!res.ok) {
      const serverMsg = parsed?.message || parsed?.error || `خطای سرور (HTTP ${res.status})`;
      throw new ApiError(serverMsg, res.status, parsed?.code);
    }

    return (parsed ?? {}) as T;
  } catch (err) {
    if (err instanceof ApiError) throw err;
    if (err instanceof DOMException && err.name === 'AbortError') {
      throw new ApiError('زمان انتظار پاسخ سرور به پایان رسید (Timeout)', 408, 'TIMEOUT');
    }
    throw new ApiError('خطا در برقراری ارتباط با سرویس پذیرش ClubOS', 0, 'NETWORK_ERROR');
  } finally {
    clearTimeout(timer);
  }
}

export function apiGet<T>(path: string, timeoutMs?: number): Promise<T> {
  return requestJson<T>(path, { method: 'GET' }, timeoutMs);
}

export function apiPost<T = { ok: boolean; message?: string }>(
  path: string,
  body: Record<string, unknown> = {},
  timeoutMs?: number
): Promise<T> {
  return requestJson<T>(
    path,
    {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(body),
    },
    timeoutMs
  );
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
    status: mapLockerState(l),
    memberName: l.memberName || '',
    memberId: l.memberId ?? null,
    checkInTime: l.enteredAt || l.checkInTime || '—',
    checkOutTime: l.exitedAt || l.checkOutTime || '—',
    isReserved: mapLockerState(l) === 'Reserved',
    reservedOwner: l.reservedFor || l.reservedOwner || '',
  }));

  const members: Member[] = (raw.members || []).map((m: any) => ({
    id: Number(m.id),
    fullName: m.fullName || '',
    phone: m.phone || '',
    nationalCode: m.nationalCode || '',
    gender: m.gender || 'آقا',
    planName: m.planName || 'بدنسازی هر روز',
    sessionsRemaining: Number(m.sessionsLeft ?? m.sessionsRemaining ?? 0),
    sessionsTotal: Number(m.sessionsTotal ?? 26),
    expiryShamsi: m.expiryShamsi || '۱۴۰۵/۱۰/۲۶',
    status: mapMemberStatus(m),
    hasInsurance: Boolean(m.hasInsurance),
    insuranceExpiry: m.insuranceExpiry || '',
    paidAmount: Number(m.paidToman ?? m.paidAmount ?? 0),
    debtAmount: Number(m.debtToman ?? m.debtAmount ?? 0),
    discountAmount: Number(m.discountToman ?? m.discountAmount ?? 0),
    graceDaysUsed: Number(m.graceDays ?? m.graceDaysUsed ?? 0),
    fingerprintsCount: Number(m.fingerprints ?? m.fingerprintsCount ?? 0),
    reservedLocker: m.reservedLocker ?? null,
  }));

  const backups: BackupItem[] = (raw.backups || []).map((b: any) => ({
    fileName: b.fileName || '',
    createdShamsi: b.createdJalali || b.createdShamsi || '',
    sizeMb: b.sizeMb ? String(b.sizeMb) : (Number(b.sizeKb || 142) / 1024).toFixed(2),
    sha256: b.sha256Short || b.sha256 || '',
    verified: Boolean(b.verified),
  }));

  return {
    members,
    lockers,
    backups,
    settings: {
      activeSkin: raw.settings?.activeSkin || 'alpha-dark',
      lockerSize: raw.settings?.lockerSize === 'compact' ? 'compact' : 'standard',
      brandName: raw.settings?.clubName || 'ALPHA FITNESS GYM',
    },
    todayCheckins: Number(raw.summary?.todayCheckins ?? raw.todayCheckins ?? 118),
    hardwareLogs: (raw.logs || []).map((x: any) =>
      typeof x === 'string' ? x : `[${x.time || ''}] ${x.message || ''}`
    ),
  };
}

export async function callMcp(method: string, params: Record<string, unknown> = {}) {
  return apiPost<{ result?: unknown; error?: unknown }>('/mcp', {
    jsonrpc: '2.0',
    id: Date.now(),
    method,
    params,
  });
}
