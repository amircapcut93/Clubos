import type { BootstrapData, Locker, LockerStatus, Member, BackupItem } from '../types/clubos';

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

export async function apiGet<T>(path: string): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`);
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  return res.json();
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
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  return res.json();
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
    sizeMb: b.sizeMb ? String(b.sizeMb) : ((Number(b.sizeKb || 142) / 1024).toFixed(2)),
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
    hardwareLogs: (raw.logs || []).map((x: any) => typeof x === 'string' ? x : `[${x.time || ''}] ${x.message || ''}`),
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
