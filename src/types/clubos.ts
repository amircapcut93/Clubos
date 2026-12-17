export type RouteKey =
  | 'dashboard'
  | 'members'
  | 'newmember'
  | 'reports'
  | 'assistant'
  | 'devices'
  | 'migration'
  | 'settings';

export type LockerStatus = 'Available' | 'Occupied' | 'Overdue' | 'Reserved' | 'Disabled';

export interface Locker {
  number: number;
  status: LockerStatus;
  memberName?: string;
  memberId?: number | null;
  checkInTime?: string;
  checkOutTime?: string;
  isReserved?: boolean;
  reservedOwner?: string;
}

export interface Member {
  id: number;
  fullName: string;
  phone: string;
  nationalCode?: string;
  gender?: string;
  planName: string;
  sessionsRemaining: number;
  sessionsTotal: number;
  expiryShamsi: string;
  status: 'Active' | 'ExpiringSoon' | 'Expired';
  hasInsurance: boolean;
  insuranceExpiry?: string;
  paidAmount: number;
  debtAmount: number;
  discountAmount: number;
  graceDaysUsed: number;
  fingerprintsCount: number;
  reservedLocker?: number | null;
}

export interface BackupItem {
  fileName: string;
  createdShamsi: string;
  sizeMb: string;
  sha256: string;
  verified: boolean;
}

export interface AppSettings {
  activeSkin: string;
  lockerSize: 'compact' | 'standard' | 'large';
  brandName?: string;
}

export interface BootstrapData {
  members: Member[];
  lockers: Locker[];
  backups: BackupItem[];
  settings: AppSettings;
  todayCheckins: number;
  revenueMonthly?: { month: string; value: number }[];
  hardwareLogs?: string[];
}

export interface BoardSpec {
  id: number;
  name: string;
  ip: string;
  port: number;
  start: number;
  end: number;
  count: number;
}

export const REAL_BOARDS: BoardSpec[] = [
  { id: 1, name: 'برد ۱', ip: '192.168.1.201', port: 80, start: 1, end: 16, count: 16 },
  { id: 2, name: 'برد ۲', ip: '192.168.1.202', port: 80, start: 17, end: 32, count: 16 },
  { id: 3, name: 'برد ۳', ip: '192.168.1.203', port: 80, start: 33, end: 44, count: 12 },
  { id: 4, name: 'برد ۴', ip: '192.168.1.204', port: 80, start: 45, end: 60, count: 16 },
  { id: 5, name: 'برد ۵', ip: '192.168.1.205', port: 80, start: 61, end: 76, count: 16 },
  { id: 6, name: 'برد ۶', ip: '192.168.1.206', port: 80, start: 77, end: 84, count: 8 },
];

export interface SkinMeta {
  key: string;
  name: string;
  dark: boolean;
  bg: string;
  surf: string;
  pri: string;
  sec: string;
  desc: string;
}

export const SKINS: SkinMeta[] = [
  { key: 'alabaster-studio', name: 'آلاباستر استودیو (سبک جدید)', dark: false, bg: '#f3f2ee', surf: '#ffffff', pri: '#ff4d2e', sec: '#4f46e5', desc: 'طراحی روشن معماری با کارت‌های بنتو، جوهر مشکی و مرجانی ورزشی' },
  { key: 'obsidian-coral', name: 'آبسیدین مرجانی مات (شب)', dark: true, bg: '#0e0e11', surf: '#17171c', pri: '#ff5a3c', sec: '#818cf8', desc: 'نسخه شب مات و لوکس با رنگ تاکیدی مرجانی و نیلی' },
  { key: 'alpha-dark', name: 'آلفا دارک متالیک (کلاسیک)', dark: true, bg: '#070b14', surf: '#0d1424', pri: '#10e894', sec: '#38bdf8', desc: 'پوسته کلاسیک باشگاه آلفا با سرمه‌ای تیره و سبز زمردی' },
  { key: 'midnight-gold', name: 'نیمه‌شب طلایی VIP', dark: true, bg: '#080b14', surf: '#101626', pri: '#eab308', sec: '#60a5fa', desc: 'ظاهر لوکس باشگاهی با سرمه‌ای عمیق و طلایی' },
  { key: 'arctic-light', name: 'آرکتیک روشن پذیرش', dark: false, bg: '#eef2f7', surf: '#ffffff', pri: '#0ea5e9', sec: '#6366f1', desc: 'پوسته روشن آبی یخی مناسب فضاهای پرنور' },
];
