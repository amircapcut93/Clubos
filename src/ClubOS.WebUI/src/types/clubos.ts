export type RouteKey =
  | 'dashboard'
  | 'members'
  | 'newmember'
  | 'reports'
  | 'assistant'
  | 'devices'
  | 'migration'
  | 'settings';

export interface RuntimeModulesConfig {
  clubTitle: string;
  instagram: string;
  enabledRoutes: RouteKey[];
  plans: {
    dailyTitle: string;
    dailyPriceToman: number;
    dailySessions: number;
    threeDaysTitle: string;
    threeDaysPriceToman: number;
    threeDaysSessions: number;
    insurancePriceToman: number;
  };
}

export const DEFAULT_MODULES_CONFIG: RuntimeModulesConfig = {
  clubTitle: 'ALPHA FITNESS GYM',
  instagram: '@alpha_gymmmm',
  enabledRoutes: [
    'dashboard',
    'members',
    'newmember',
    'reports',
    'assistant',
    'devices',
    'migration',
    'settings',
  ],
  plans: {
    dailyTitle: 'بدنسازی هر روز',
    dailyPriceToman: 2500000,
    dailySessions: 26,
    threeDaysTitle: 'بدنسازی ۳ روز در هفته',
    threeDaysPriceToman: 2000000,
    threeDaysSessions: 12,
    insurancePriceToman: 210000,
  },
};

export type LockerStatus = 'Available' | 'Occupied' | 'Overdue' | 'Reserved' | 'Disabled';

export interface LongOccupiedLocker {
  number: number;
  memberName: string;
  checkInTime: string;
  /** لحظهٔ دقیق ورود (ISO با Z) برای نمایش تاریخ/مدت دقیق */
  enteredAtUtc?: string;
  /** ساعت‌های سپری‌شده از ورود؛ اگر از هسته نیامده باشد تقریبی است */
  hoursOccupied: number | null;
  /** منبع تشخیص: سرور (دقیق) یا تخمین رابط از ساعت ورود */
  source: 'server' | 'estimated';
}

export interface CloseLongOccupiedResult {
  closed: number[];
  failed: { number: number; reason: string }[];
  message: string;
  viaBatchApi: boolean;
}

export interface Locker {
  number: number;
  boardIp?: string;
  port?: number;
  status: LockerStatus;
  isEnabled: boolean;
  memberName?: string;
  memberId?: number | null;
  checkInTime?: string;
  checkOutTime?: string;
  /** لحظهٔ دقیق ورود/خروج (ISO با Z) برای محاسبهٔ مدت؛ برچسب‌های بالا فقط نمایشی‌اند */
  enteredAtUtc?: string;
  exitedAtUtc?: string;
  isReserved?: boolean;
  reservedOwner?: string;
}

export interface Member {
  id: number;
  memberCode?: string;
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
  fingerprintIds?: number[];
  cardNumber?: string;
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
  fontScale?: number;
}

export interface DashboardSummaryMetrics {
  todayCheckins: number;
  activeMembers: number;
  occupiedLockers: number;
  overdueLockers: number;
  todayRevenueToman: number;
}

export interface HardwareStatusSummary {
  allowNonLoopbackHardware: boolean;
  localBindIp: string;
  listenerRunning: boolean;
  onlineBoardsCount: number;
  totalBoardsCount: number;
}

export interface BornaRealtimeSyncSummary {
  isRunning: boolean;
  enabled: boolean;
  hasSourceConnection: boolean;
  sourceLabel: string;
  intervalSeconds: number;
  lastState: 'stopped' | 'idle' | 'syncing' | 'synced' | 'error' | 'paused-guard' | string;
  lastMessage: string;
  lastSuccessUtc?: string | null;
  lastChangeUtc?: string | null;
  totalChangesSynced: number;
  consecutiveFailures: number;
  lastElapsedMs: number;
}

export interface BornaSyncRecentEvent {
  atUtc: string;
  kind: 'sync' | 'error' | 'info' | 'guard' | string;
  summary: string;
  changesCount: number;
  elapsedMs: number;
}

export interface BornaSyncTickResult {
  ok: boolean;
  readOnlyEnforced: boolean;
  blockedByGuard: boolean;
  skippedNoSource: boolean;
  sourceLabel: string;
  plansUpserted: number;
  membersInserted: number;
  membersUpdated: number;
  fingerprintsSynced: number;
  feesInserted: number;
  feesUpdated: number;
  paymentsSynced: number;
  attendancesInserted: number;
  attendancesUpdated: number;
  lockersUpdated: number;
  activeLockersChanged: number;
  totalChanges?: number;
  elapsedMs: number;
  checkedAtUtc: string;
  message: string;
}

export interface BornaRealtimeSyncStatus {
  isRunning: boolean;
  enabled: boolean;
  readOnlyEnforced: boolean;
  hasSourceConnection: boolean;
  sourceLabel: string;
  requiresLiveConfirmation: boolean;
  intervalSeconds: number;
  syncPlans: boolean;
  syncMembers: boolean;
  syncFingerprints: boolean;
  syncFees: boolean;
  syncAttendance: boolean;
  syncLockers: boolean;
  totalTicks: number;
  totalSuccessfulTicks: number;
  totalChangesSynced: number;
  consecutiveFailures: number;
  nextDelaySeconds: number;
  lastTickUtc?: string | null;
  lastSuccessUtc?: string | null;
  lastChangeUtc?: string | null;
  lastElapsedMs: number;
  lastState: 'stopped' | 'idle' | 'syncing' | 'synced' | 'error' | 'paused-guard' | string;
  lastMessage: string;
  lastTick?: BornaSyncTickResult | null;
  recentEvents: BornaSyncRecentEvent[];
}

export interface BornaSyncConfigurePayload {
  sourceConnectionString?: string;
  clearConnectionString?: boolean;
  intervalSeconds?: number;
  syncPlans?: boolean;
  syncMembers?: boolean;
  syncFingerprints?: boolean;
  syncFees?: boolean;
  syncAttendance?: boolean;
  syncLockers?: boolean;
  enabled?: boolean;
  confirmLiveSync?: boolean;
}

export interface BootstrapData {
  summary: DashboardSummaryMetrics;
  hardwareStatus?: HardwareStatusSummary;
  bornaSync?: BornaRealtimeSyncSummary;
  members: Member[];
  lockers: Locker[];
  backups: BackupItem[];
  settings: AppSettings;
  todayCheckins: number;
  hardwareLogs: string[];
}

export interface LiveCheckInSheet {
  isAllowed: boolean;
  isGraceActive: boolean;
  actionType?: 'checkin' | 'checkout' | 'blocked';
  memberId?: number | null;
  memberCode: string;
  fullName: string;
  phoneNumber: string;
  fingerprintSlotId: number;
  terminalName: string;
  planTitle: string;
  remainingSessions: number;
  totalSessions: number;
  subscriptionStartJalali?: string;
  startJalali?: string;
  subscriptionEndJalali: string;
  debtToman: number;
  hasInsurance?: boolean;
  assignedLockerNumber?: number | null;
  scannedAt: string;
  totalGraceDaysHistory: number;
  statusHeadline: string;
  autoDismissSeconds: number;
}

export interface HardwareAutoDiagnosticReport {
  ok: boolean;
  allowNonLoopbackHardware: boolean;
  activeMode: 'live' | 'isolated';
  localBindIp: string;
  recommendedLocalBindIp: string;
  port101: number;
  port102: number;
  lockerBoardPort: number;
  openDurationSeconds: number;
  hasDualNicConflict: boolean;
  hasVpnWarning: boolean;
  conflictWarning?: string | null;
  vpnWarning?: string | null;
  databaseSummary: string;
  configFilePath: string;
  firewall: {
    port101RulePresent: boolean;
    port102RulePresent: boolean;
    port101: number;
    port102: number;
    elevationNeeded: boolean;
    message: string;
  };
  nics: {
    name: string;
    interfaceType: string;
    ipAddress: string;
    subnetMask: string;
    isClubSubnet: boolean;
    isWiredEthernet: boolean;
    isVirtualOrVpn: boolean;
    isRecommendedBindIp: boolean;
    hasDefaultGateway?: boolean;
    isWireless?: boolean;
  }[];
  hasDualModemSetup?: boolean;
  internetModemNic?: string | null;
  hardwareModemNic?: string | null;
  dualModemSummary?: string | null;
  devices: {
    name: string;
    ipAddress: string;
    tcpPort: number;
    blockedByLoopbackGuard: boolean;
    pingSucceeded: boolean;
    pingMs: number | null;
    tcpPortOpen: boolean;
    tcpMs: number | null;
    statusSummary: string;
    remediationHint?: string | null;
  }[];
  steps: {
    id: string;
    title: string;
    status: 'ok' | 'warn' | 'err' | 'blocked';
    detail: string;
    actionHint?: string | null;
  }[];
  recentScans: {
    atUtc: string;
    deviceName: string;
    listenPort: number;
    remoteIp: string;
    rawPayload: string;
    allowed: boolean;
    summary: string;
  }[];
  listenerRunning: boolean;
  listenerBoundAddress: string;
  listenerLastError: string;
  overallMessage: string;
}

export interface BornaLiveProbeResult {
  ok: boolean;
  readOnlyEnforced?: boolean;
  targetLabel?: string;
  membersCount?: number | null;
  fingerprintsCount?: number | null;
  elapsedMs?: number | null;
  message?: string;
  error?: string | null;
  checkedAtUtc?: string | null;
}

export interface LiveTestStatus {
  ok: boolean;
  hardwareLiveEnabled: boolean;
  useCustomBuzzerFrames: boolean;
  localBindIp: string;
  listenerRunning: boolean;
  listenerBoundAddress: string;
  bornaConnectionConfigured: boolean;
  bornaTargetLabel: string;
  bornaReadOnlyEnforced: boolean;
  lastBornaProbe: BornaLiveProbeResult | null;
  safety: {
    allowProductionInstance: boolean;
    expectedIsolatedInstance: string;
    writeToBornaBlocked: boolean;
  };
}

export interface LiveTestConnectPayload {
  confirmLiveTest: boolean;
  connectHardware: boolean;
  testBornaReadOnly: boolean;
  persistLocalConfig: boolean;
  localBindIp?: string;
  configureFirewall?: boolean;
  bornaConnectionString?: string;
}

export interface LiveTestConnectResponse {
  ok: boolean;
  hardwareLiveEnabled: boolean;
  persistedToLocalFile: boolean;
  useCustomBuzzerFrames: boolean;
  bornaReadOnlyEnforced: boolean;
  message: string;
  hardware?: HardwareAutoDiagnosticReport | null;
  borna?: BornaLiveProbeResult | null;
}

export interface LiveTestDisconnectResponse {
  ok: boolean;
  hardwareLiveEnabled: boolean;
  bornaReadOnlyEnforced: boolean;
  message: string;
  hardware?: HardwareAutoDiagnosticReport | null;
}

export interface FingerprintEnrollmentStepDto {
  stepNumber: number;
  title: string;
  status: string;
  capturedAt?: string | null;
  qualityScore?: number | null;
  source?: string | null;
  message?: string | null;
}

export interface FingerprintEnrollmentSessionDto {
  ok: boolean;
  sessionId: string;
  memberId?: number | null;
  slotIndex: number;
  fingerLabel: string;
  terminalFingerprintId?: number | null;
  nextFreeFingerprintId: number;
  mode: string;
  isSimulated: boolean;
  currentStep: number;
  stepKey: string;
  totalSteps: number;
  completedSteps: number;
  status: string;
  message: string;
  hasFinalTemplate: boolean;
  templateSizeBytes: number;
  templateSha256Short?: string | null;
  savedToMember: boolean;
  requiresLiveHardware: boolean;
  expiresAtUtc: string;
  steps: FingerprintEnrollmentStepDto[];
}

export interface AssistantGeneratedReport {
  fileName: string;
  filePath: string;
  summary: string;
  content: string;
  createdAtJalali: string;
}

export interface BoardSpec {
  id: number;
  name: string;
  shortIp: string;
  ip: string;
  port: number;
  start: number;
  end: number;
  count: number;
}

export const REAL_BOARDS: BoardSpec[] = [
  { id: 1, name: 'برد ۱', shortIp: '.201', ip: '192.168.1.201', port: 80, start: 1, end: 16, count: 16 },
  { id: 2, name: 'برد ۲', shortIp: '.202', ip: '192.168.1.202', port: 80, start: 17, end: 32, count: 16 },
  { id: 3, name: 'برد ۳', shortIp: '.203', ip: '192.168.1.203', port: 80, start: 33, end: 44, count: 12 },
  { id: 4, name: 'برد ۴', shortIp: '.204', ip: '192.168.1.204', port: 80, start: 45, end: 60, count: 16 },
  { id: 5, name: 'برد ۵', shortIp: '.205', ip: '192.168.1.205', port: 80, start: 61, end: 76, count: 16 },
  { id: 6, name: 'برد ۶', shortIp: '.206', ip: '192.168.1.206', port: 80, start: 77, end: 84, count: 8 },
];

export interface SkinMeta {
  key: string;
  name: string;
  tag: string;
  dark: boolean;
  bg: string;
  surf: string;
  pri: string;
  sec: string;
  desc: string;
}

export const SKINS: SkinMeta[] = [
  {
    key: 'alpha-dark',
    name: 'آلفا دارک v5',
    tag: 'تیره مرجع',
    dark: true,
    bg: '#0b0f14',
    surf: '#121821',
    pri: '#00e5a0',
    sec: '#38bdf8',
    desc: 'پوسته رسمی مرجع v5 با زمینه سرمه‌ای-تیره و تاکیدی سبز نئونی',
  },
  {
    key: 'obsidian-orange',
    name: 'آبسیدین نارنجی',
    tag: 'انرژیک',
    dark: true,
    bg: '#0c0a09',
    surf: '#171412',
    pri: '#f97316',
    sec: '#38bdf8',
    desc: 'کنتراست بالا با بدنه زغالی گرم و تاکیدی نارنجی باشگاه',
  },
  {
    key: 'midnight-gold',
    name: 'نیمه‌شب طلایی',
    tag: 'لوکس',
    dark: true,
    bg: '#090b12',
    surf: '#111524',
    pri: '#eab308',
    sec: '#60a5fa',
    desc: 'سرمه‌ای عمیق شبانه با تاکیدی طلایی دقیق مناسب سالن‌های VIP',
  },
  {
    key: 'crimson-iron',
    name: 'سرخ آهنی',
    tag: 'قدرتی • جدید',
    dark: true,
    bg: '#120609',
    surf: '#1a0b10',
    pri: '#e11d48',
    sec: '#fbbf24',
    desc: 'تم قدرتی v5 با گرافیت زرشکی و کنتراست یاقوتی پرشدت',
  },
  {
    key: 'ultraviolet',
    name: 'فرابنفش',
    tag: 'نئونی • جدید',
    dark: true,
    bg: '#0d0716',
    surf: '#150d24',
    pri: '#d946ef',
    sec: '#22d3ee',
    desc: 'تم مدرن v5 با پس‌زمینه فرابنفش و فیروزه‌ای درخشان',
  },
  {
    key: 'arctic-light',
    name: 'قطبی روشن',
    tag: 'روشن تمیز',
    dark: false,
    bg: '#eef2f7',
    surf: '#ffffff',
    pri: '#047857',
    sec: '#0369a1',
    desc: 'پوسته روشن و تمیز روزانه با خوانایی کامل زیر نور پذیرش',
  },
];
