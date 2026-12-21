import type {
  BootstrapData,
  BornaRealtimeSyncStatus,
  BornaSyncConfigurePayload,
  BornaSyncTickResult,
  CloseLongOccupiedResult,
  FingerprintEnrollmentSessionDto,
  LiveTestConnectPayload,
  LiveTestConnectResponse,
  LiveTestDisconnectResponse,
  LiveTestStatus,
  Locker,
  LockerStatus,
  LongOccupiedLocker,
  Member,
  BackupItem,
  RuntimeModulesConfig,
  RouteKey,
} from '../types/clubos';
import { DEFAULT_MODULES_CONFIG } from '../types/clubos';
import { estimateOccupiedHours, isFromPreviousTehranDay, normalizeUtcIso } from '../utils/tehranTime';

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

function getClubOsSessionToken(): string {
  if (typeof document === 'undefined') return '';
  const meta = document.querySelector('meta[name="clubos-session-token"]');
  return meta?.getAttribute('content')?.trim() || '';
}

function buildAuthHeaders(extra: Record<string, string> = {}): Record<string, string> {
  const token = getClubOsSessionToken();
  return token ? { ...extra, 'X-ClubOS-Token': token } : extra;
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
  const res = await fetch(`${API_BASE}${path}`, {
    headers: buildAuthHeaders(),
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

export async function apiPost<T = { ok: boolean; message?: string }>(
  path: string,
  body: Record<string, unknown> = {}
): Promise<T> {
  const res = await fetch(`${API_BASE}${path}`, {
    method: 'POST',
    headers: buildAuthHeaders({ 'Content-Type': 'application/json' }),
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
  if (
    typeof window !== 'undefined' &&
    path !== '/api/undo' &&
    path !== '/api/checkin/dismiss' &&
    path !== '/mcp' &&
    parsed?.ok !== false
  ) {
    window.dispatchEvent(new CustomEvent('clubos:mutation', { detail: { path } }));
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

  const lockers: Locker[] = (raw.lockers || []).map((l: any) => {
    const checkInTime = l.enteredAt || l.checkInTime || '—';
    const enteredAtUtc = normalizeUtcIso(l.enteredAtUtc);
    const rawStatus = mapLockerState(l);
    const status: LockerStatus =
      rawStatus === 'Overdue' && isFromPreviousTehranDay(checkInTime, enteredAtUtc)
        ? 'Occupied'
        : rawStatus;
    return {
      number: Number(l.number),
      boardIp: l.boardIp || '',
      port: Number(l.port || 0),
      status,
      isEnabled: l.isEnabled !== false,
      memberName: l.memberName || '',
      memberId: l.memberId ?? null,
      checkInTime,
      checkOutTime: l.exitedAt || l.checkOutTime || '—',
      enteredAtUtc,
      exitedAtUtc: normalizeUtcIso(l.exitedAtUtc),
      isReserved: status === 'Reserved',
      reservedOwner: l.reservedFor || l.reservedOwner || '',
    };
  });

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
    bornaSync: raw.bornaSync
      ? {
          isRunning: Boolean(raw.bornaSync.isRunning),
          enabled: Boolean(raw.bornaSync.enabled),
          hasSourceConnection: Boolean(raw.bornaSync.hasSourceConnection),
          sourceLabel: String(raw.bornaSync.sourceLabel || ''),
          intervalSeconds: Number(raw.bornaSync.intervalSeconds ?? 5),
          lastState: String(raw.bornaSync.lastState || 'stopped'),
          lastMessage: String(raw.bornaSync.lastMessage || ''),
          lastSuccessUtc: raw.bornaSync.lastSuccessUtc || null,
          lastChangeUtc: raw.bornaSync.lastChangeUtc || null,
          totalChangesSynced: Number(raw.bornaSync.totalChangesSynced ?? 0),
          consecutiveFailures: Number(raw.bornaSync.consecutiveFailures ?? 0),
          lastElapsedMs: Number(raw.bornaSync.lastElapsedMs ?? 0),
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

async function apiPostWithStatus<T>(
  path: string,
  body: Record<string, unknown> = {}
): Promise<{ ok: boolean; status: number; data: T | null }> {
  try {
    const res = await fetch(`${API_BASE}${path}`, {
      method: 'POST',
      headers: buildAuthHeaders({ 'Content-Type': 'application/json' }),
      body: JSON.stringify(body),
    });
    const text = await res.text();
    let data: T | null = null;
    try {
      data = text ? (JSON.parse(text) as T) : null;
    } catch {
      data = null;
    }
    return { ok: res.ok, status: res.status, data };
  } catch {
    return { ok: false, status: 0, data: null };
  }
}

async function apiGetWithStatus<T>(
  path: string
): Promise<{ ok: boolean; status: number; data: T | null }> {
  try {
    const res = await fetch(`${API_BASE}${path}`, {
      headers: buildAuthHeaders(),
    });
    const text = await res.text();
    let data: T | null = null;
    try {
      data = text ? (JSON.parse(text) as T) : null;
    } catch {
      data = null;
    }
    return { ok: res.ok, status: res.status, data };
  } catch {
    return { ok: false, status: 0, data: null };
  }
}

function toFiniteNumber(v: unknown): number | null {
  const n = Number(v);
  return Number.isFinite(n) ? n : null;
}

/**
 * فهرست کمدهایی که بیش از `hours` ساعت پر مانده‌اند.
 * قرارداد هسته: GET /api/lockers/long-occupied?hours=N
 *   → { ok, hours, lockers: [{ number, memberName, enteredAt, enteredAtUtc, hoursOccupied }] }
 * اگر این endpoint هنوز در هسته نباشد، رابط با تخمین از تاریخ/ساعت ورود (bootstrap) کار می‌کند.
 */
export async function fetchLongOccupiedLockers(
  hours: number,
  lockers: Locker[]
): Promise<LongOccupiedLocker[]> {
  const safeHours = Math.max(1, Math.round(hours));
  const srv = await apiGetWithStatus<any>(`/api/lockers/long-occupied?hours=${safeHours}`);
  if (srv.ok && srv.data) {
    const root = srv.data;
    const rawList = Array.isArray(root)
      ? root
      : Array.isArray(root.lockers)
      ? root.lockers
      : Array.isArray(root.items)
      ? root.items
      : null;
    if (rawList) {
      return rawList
        .map((x: any) => {
          const number = toFiniteNumber(x?.number ?? x?.lockerNumber ?? x?.locker) ?? 0;
          const checkInTime = String(x?.enteredAt ?? x?.checkInTime ?? x?.checkIn ?? '—');
          const enteredAtUtc = normalizeUtcIso(x?.enteredAtUtc);
          const serverHours = toFiniteNumber(x?.hoursOccupied ?? x?.occupiedHours ?? x?.hours);
          const h = serverHours !== null ? serverHours : estimateOccupiedHours(checkInTime, enteredAtUtc);
          return {
            number,
            memberName: String(x?.memberName ?? x?.fullName ?? x?.member ?? ''),
            checkInTime,
            enteredAtUtc,
            hoursOccupied: h,
            source: 'server' as const,
          };
        })
        .filter(
          (x: LongOccupiedLocker) =>
            x.number >= 1 &&
            x.number <= 999 &&
            !isFromPreviousTehranDay(x.checkInTime, x.enteredAtUtc) &&
            x.hoursOccupied !== null &&
            x.hoursOccupied >= safeHours
        )
        .sort(
          (a: LongOccupiedLocker, b: LongOccupiedLocker) =>
            (b.hoursOccupied ?? 0) - (a.hoursOccupied ?? 0) || a.number - b.number
        );
    }
  }

  // Fallback: تخمین محلی از UTC یا تاریخ/ساعت ورود (پشتیبانی از HH:mm، MM/DD HH:mm و YYYY/MM/DD HH:mm)
  const estimated: LongOccupiedLocker[] = [];
  for (const l of lockers) {
    if (l.status !== 'Occupied' && l.status !== 'Overdue') continue;
    const h = estimateOccupiedHours(l.checkInTime || '', l.enteredAtUtc);
    if (h === null || h < safeHours || isFromPreviousTehranDay(l.checkInTime || '', l.enteredAtUtc)) continue;
    estimated.push({
      number: l.number,
      memberName: l.memberName || '',
      checkInTime: l.checkInTime || '—',
      enteredAtUtc: normalizeUtcIso(l.enteredAtUtc),
      hoursOccupied: h,
      source: 'estimated',
    });
  }
  return estimated.sort(
    (a, b) => (b.hoursOccupied ?? 0) - (a.hoursOccupied ?? 0) || a.number - b.number
  );
}

/**
 * آزادسازی گروهی کمدهای طولانی‌مدت‌پر.
 * قرارداد هسته: POST /api/lockers/long-occupied/close  { lockerNumbers: number[], hours: number }
 *   → { ok, message, closed: number[], failed: [{ number, reason }] }
 * اگر endpoint گروهی موجود نباشد، همان شماره‌ها یکی‌یکی با POST /api/lockers/{n}/checkout آزاد می‌شوند.
 */
export async function closeLongOccupiedLockers(
  lockerNumbers: number[],
  hours: number
): Promise<CloseLongOccupiedResult> {
  const nums = Array.from(new Set(lockerNumbers.filter((n) => Number.isFinite(n) && n > 0)));
  if (nums.length === 0) {
    return {
      closed: [],
      failed: [],
      message: 'هیچ کمدی برای آزادسازی انتخاب نشده است.',
      viaBatchApi: false,
    };
  }

  const batch = await apiPostWithStatus<any>('/api/lockers/long-occupied/close', {
    lockerNumbers: nums,
    hours: Math.max(1, Math.round(hours)),
  });

  const batchMissing = [404, 405, 501].includes(batch.status);
  if (!batchMissing && batch.data && typeof batch.data === 'object') {
    if (!batch.ok || batch.data.ok === false) {
      throw new Error(batch.data.message || batch.data.error || `HTTP ${batch.status}`);
    }
    const pickList = (v: unknown): any[] => (Array.isArray(v) ? v : []);
    const closedRaw = pickList(
      batch.data.closed ?? batch.data.closedLockers ?? batch.data.released ?? batch.data.succeeded
    );
    const closed = closedRaw.length > 0 || batch.data.closed !== undefined
      ? closedRaw
          .map((x: any) => toFiniteNumber(typeof x === 'object' && x ? x.number ?? x.lockerNumber : x) ?? 0)
          .filter((n: number) => n > 0)
      : [...nums];
    const failedRaw = pickList(batch.data.failed ?? batch.data.errors);
    const failed: { number: number; reason: string }[] = failedRaw
      .map((x: any) =>
        typeof x === 'object' && x
          ? { number: toFiniteNumber(x.number ?? x.lockerNumber) ?? 0, reason: String(x.reason ?? x.message ?? '') }
          : { number: toFiniteNumber(x) ?? 0, reason: '' }
      )
      .filter((x) => x.number > 0);
    for (const n of nums) {
      if (!closed.includes(n) && !failed.some((f) => f.number === n)) {
        failed.push({ number: n, reason: 'پاسخ نامشخص از هسته' });
      }
    }
    if (closed.length > 0 && typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent('clubos:mutation', { detail: { path: '/api/lockers/long-occupied/close' } }));
    }
    return {
      closed,
      failed,
      message: String(batch.data.message || ''),
      viaBatchApi: true,
    };
  }

  // Fallback: آزادسازی تک‌به‌تک با endpoint موجود خروج کمد
  const closed: number[] = [];
  const failed: { number: number; reason: string }[] = [];
  for (const n of nums) {
    const r = await apiPostWithStatus<any>(`/api/lockers/${n}/checkout`, {});
    if (r.ok && r.data && r.data.ok !== false) {
      closed.push(n);
    } else {
      failed.push({
        number: n,
        reason: String(r.data?.message || r.data?.error || `HTTP ${r.status || 'network'}`),
      });
    }
  }
  if (closed.length > 0 && typeof window !== 'undefined') {
    window.dispatchEvent(new CustomEvent('clubos:mutation', { detail: { path: '/api/lockers/long-occupied/close' } }));
  }
  return { closed, failed, message: '', viaBatchApi: false };
}

export async function fetchLiveTestStatus(): Promise<LiveTestStatus> {
  return apiGet<LiveTestStatus>('/api/live-test/status');
}

export async function connectLiveTest(
  payload: LiveTestConnectPayload
): Promise<LiveTestConnectResponse> {
  return apiPost<LiveTestConnectResponse>('/api/live-test/connect', {
    ...payload,
  });
}

export async function disconnectLiveTest(
  persistLocalConfig = false
): Promise<LiveTestDisconnectResponse> {
  return apiPost<LiveTestDisconnectResponse>('/api/live-test/disconnect', {
    persistLocalConfig,
  });
}

function enrollRouteBase(memberId?: number | null): string {
  return memberId && memberId > 0
    ? `/api/members/${memberId}/fingerprints/enroll`
    : '/api/hardware/fingerprint/enroll';
}

export async function startFingerprintEnrollment(params: {
  memberId?: number | null;
  slotIndex: number;
  fingerLabel: string;
  terminalFingerprintId?: number | null;
  mode?: 'auto' | 'simulated' | 'live';
}): Promise<FingerprintEnrollmentSessionDto> {
  return apiPost<FingerprintEnrollmentSessionDto>(`${enrollRouteBase(params.memberId)}/start`, {
    memberId: params.memberId ?? 0,
    slotIndex: params.slotIndex,
    fingerLabel: params.fingerLabel,
    terminalFingerprintId: params.terminalFingerprintId ?? 0,
    mode: params.mode ?? 'auto',
  });
}

export async function advanceFingerprintEnrollment(params: {
  memberId?: number | null;
  sessionId: string;
  timeoutSeconds?: number;
  autoCommit?: boolean;
}): Promise<FingerprintEnrollmentSessionDto> {
  return apiPost<FingerprintEnrollmentSessionDto>(`${enrollRouteBase(params.memberId)}/step`, {
    sessionId: params.sessionId,
    timeoutSeconds: params.timeoutSeconds ?? 12,
    autoCommit: params.autoCommit ?? Boolean(params.memberId && params.memberId > 0),
  });
}

export async function cancelFingerprintEnrollment(params: {
  memberId?: number | null;
  sessionId: string;
}): Promise<FingerprintEnrollmentSessionDto> {
  return apiPost<FingerprintEnrollmentSessionDto>(`${enrollRouteBase(params.memberId)}/cancel`, {
    sessionId: params.sessionId,
  });
}

export interface OperatorInfo {
  ok: boolean;
  operatorName: string;
  role: string;
  message?: string;
}

export interface SmartNextLockerResponse {
  ok: boolean;
  recommendedLockerNumber: number | null;
  availableCount: number;
  occupiedCount: number;
  strategy: string;
}

export interface NightlyOwnerReport {
  ok: boolean;
  scheduledHourTehran: string;
  generatedAtTehran: string;
  activeOperator: string;
  todayEntries: number;
  todayRevenueToman: number;
  totalDebtToman: number;
  totalDiscountToman: number;
  unsettledGraces: number;
  anomalies: { code: string; severity: string; message: string }[];
  formattedMessage: string;
}

export interface BlindShiftClosePayload {
  operatorName: string;
  countedPosToman: number;
  countedCardToCardToman: number;
  countedCashToman: number;
  notes?: string;
}

export interface BlindShiftCloseResponse {
  ok: boolean;
  operatorName: string;
  closedAtTehran: string;
  expectedTotalToman: number;
  countedTotalToman: number;
  countedPosToman: number;
  countedCardToCardToman: number;
  countedCashToman: number;
  varianceToman: number;
  varianceStatus: 'matched' | 'surplus' | 'shortage';
  notes?: string;
  message: string;
}

export async function fetchCurrentOperator(): Promise<OperatorInfo> {
  return apiGet<OperatorInfo>('/api/operator/current');
}

export async function selectOperator(operatorName: string, role = 'reception'): Promise<OperatorInfo> {
  return apiPost<OperatorInfo>('/api/operator/select', { operatorName, role });
}

export async function fetchSmartNextLocker(): Promise<SmartNextLockerResponse> {
  return apiGet<SmartNextLockerResponse>('/api/lockers/smart-next');
}

export async function fetchNightlyOwnerReport(): Promise<NightlyOwnerReport> {
  return apiGet<NightlyOwnerReport>('/api/reports/nightly-owner');
}

export async function submitBlindShiftClose(
  payload: BlindShiftClosePayload
): Promise<BlindShiftCloseResponse> {
  return apiPost<BlindShiftCloseResponse>('/api/shift/close-blind', { ...payload });
}

export async function fetchBornaSyncStatus(): Promise<{ ok: boolean; status: BornaRealtimeSyncStatus }> {
  return apiGet<{ ok: boolean; status: BornaRealtimeSyncStatus }>('/api/borna-sync/status');
}

export async function configureBornaSync(
  payload: BornaSyncConfigurePayload
): Promise<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }> {
  return apiPost<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }>('/api/borna-sync/configure', {
    ...payload,
  });
}

export async function startBornaSync(
  confirmLiveSync = false
): Promise<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }> {
  return apiPost<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }>('/api/borna-sync/start', {
    confirmLiveSync,
  });
}

export async function stopBornaSync(): Promise<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }> {
  return apiPost<{ ok: boolean; message: string; status: BornaRealtimeSyncStatus }>('/api/borna-sync/stop', {});
}

export async function runBornaSyncNow(
  confirmLiveSync = false,
  forceFullRescan = false
): Promise<{ ok: boolean; message: string; tick: BornaSyncTickResult; status: BornaRealtimeSyncStatus }> {
  return apiPost<{ ok: boolean; message: string; tick: BornaSyncTickResult; status: BornaRealtimeSyncStatus }>(
    '/api/borna-sync/run-now',
    { confirmLiveSync, forceFullRescan }
  );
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
