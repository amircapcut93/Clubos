import type { LockerTileDto, MobileRole, PairingConfig } from '../api/types';

const FA_DIGITS = '۰۱۲۳۴۵۶۷۸۹';

export function fa(v: string | number | null | undefined): string {
  if (v === null || v === undefined) return '—';
  return String(v).replace(/\d/g, (d) => FA_DIGITS[Number(d)]);
}

export function enDigits(v: string): string {
  return v
    .replace(/[۰-۹]/g, (d) => String(FA_DIGITS.indexOf(d)))
    .replace(/[٠-٩]/g, (d) => String('٠١٢٣٤٥٦٧٨٩'.indexOf(d)));
}

export function num(n: number | null | undefined): string {
  const r = Math.round(Number(n) || 0);
  const abs = Math.abs(r)
    .toString()
    .replace(/\B(?=(\d{3})+$)/g, '٬');
  return (r < 0 ? '−' : '') + fa(abs);
}

export function irrToToman(irr: number | null | undefined): string {
  return num(Math.round((Number(irr) || 0) / 10));
}

export function shortToman(toman: number): string {
  const abs = Math.abs(toman);
  if (abs >= 1_000_000_000) return fa((toman / 1_000_000_000).toFixed(2).replace('.', '٫')) + ' میلیارد';
  if (abs >= 1_000_000) return fa((toman / 1_000_000).toFixed(1).replace('.', '٫')) + ' میلیون';
  if (abs >= 1_000) return fa(Math.round(toman / 1_000)) + ' هزار';
  return num(toman);
}

export function formatTehranTime(iso?: string | null): string {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  try {
    return new Intl.DateTimeFormat('fa-IR', {
      timeZone: 'Asia/Tehran',
      hour: '2-digit',
      minute: '2-digit',
      hour12: false,
    }).format(d);
  } catch {
    return fa(`${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`);
  }
}

export function formatJalaliDate(iso?: string | null): string {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  try {
    return new Intl.DateTimeFormat('fa-IR-u-ca-persian', {
      timeZone: 'Asia/Tehran',
      year: 'numeric',
      month: '2-digit',
      day: '2-digit',
    }).format(d);
  } catch {
    return iso.slice(0, 10);
  }
}

export function formatElapsed(enteredAtUtc?: string | null): { text: string; minutes: number } {
  if (!enteredAtUtc) return { text: '—', minutes: 0 };
  const ms = Date.now() - Date.parse(enteredAtUtc);
  const mins = Math.max(0, Math.floor(ms / 60_000));
  const h = Math.floor(mins / 60);
  const m = mins % 60;
  const text = h > 0 ? `${fa(h)} ساعت${m ? ` و ${fa(m)} دقیقه` : ''}` : `${fa(m)} دقیقه`;
  return { text, minutes: mins };
}

export type NormalizedLockerVisual = 'free' | 'busy' | 'late' | 'vip' | 'off';

export function normalizeLockerVisual(l: LockerTileDto): NormalizedLockerVisual {
  if (!l.isEnabled) return 'off';
  const s = typeof l.state === 'number' ? l.state : String(l.state || '').toLowerCase();
  if (l.isOverdue || s === 3 || s === 'overdue') return 'late';
  if (l.assignedMemberName || s === 2 || s === 'occupied') return 'busy';
  if (l.reservedForMemberName || s === 6 || s === 'reserved') return 'vip';
  if (s === 4 || s === 5 || s === 'disabled' || s === 'maintenance') return 'off';
  return 'free';
}

export function lockerVisualLabel(v: NormalizedLockerVisual): string {
  switch (v) {
    case 'free':
      return 'آزاد';
    case 'busy':
      return 'پر';
    case 'late':
      return 'معوق';
    case 'vip':
      return 'اختصاصی VIP';
    case 'off':
      return 'غیرفعال';
  }
}

export function normalizeUrl(raw: string): string {
  const s = raw.trim().replace(/\/+$/, '');
  if (!s) return '';
  if (/^https?:\/\//i.test(s)) return s;
  return `http://${s}`;
}

export function decodePairingCode(raw: string): Partial<PairingConfig> | null {
  const s = raw.trim();
  if (!s.startsWith('CLUBOS1:')) return null;
  try {
    const b64 = s.slice('CLUBOS1:'.length).trim();
    const bin = atob(b64);
    const bytes = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    const json = new TextDecoder().decode(bytes);
    const obj = JSON.parse(json) as {
      l?: string;
      t?: string;
      k?: string;
      r?: string;
      n?: string;
    };
    if (!obj.k) return null;
    const role: MobileRole = obj.r === 'manager' ? 'manager' : 'staff';
    return {
      lanUrl: normalizeUrl(obj.l || ''),
      tailscaleUrl: normalizeUrl(obj.t || ''),
      token: String(obj.k).trim(),
      role,
      deviceLabel: String(obj.n || '').trim() || (role === 'manager' ? 'گوشی مدیر' : 'گوشی پذیرش'),
    };
  } catch {
    return null;
  }
}

export const CABINETS = [
  { id: 1, title: 'کابینت ۱ (برد ۲۰۱)', ip: '192.168.1.201', start: 1, end: 16, vip: false },
  { id: 2, title: 'کابینت ۲ (برد ۲۰۲)', ip: '192.168.1.202', start: 17, end: 32, vip: false },
  { id: 3, title: 'کابینت ۳ (برد ۲۰۳)', ip: '192.168.1.203', start: 33, end: 44, vip: false },
  { id: 4, title: 'کابینت ۴ (برد ۲۰۴)', ip: '192.168.1.204', start: 45, end: 60, vip: false },
  { id: 5, title: 'کابینت ۵ (برد ۲۰۵)', ip: '192.168.1.205', start: 61, end: 76, vip: false },
  { id: 6, title: 'کابینت ۶ — VIP (برد ۲۰۶)', ip: '192.168.1.206', start: 77, end: 84, vip: true },
] as const;
