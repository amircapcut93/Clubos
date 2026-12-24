export type MobileRole = 'staff' | 'manager';

export type ConnectionMode = 'lan' | 'tailscale' | 'offline';

export interface PairingConfig {
  lanUrl: string;
  tailscaleUrl: string;
  token: string;
  role: MobileRole;
  deviceLabel: string;
}

export interface PingResponse {
  ok: boolean;
  role: MobileRole;
  deviceLabel: string;
  serverTimeUtc: string;
  toastDurationMs: number;
}

export interface LockerTileDto {
  lockerId: number;
  lockerNumber: number;
  boardIp: string;
  boardPortZeroBased: number;
  isEnabled: boolean;
  state: number | string;
  assignedMemberId?: number | null;
  assignedMemberName?: string | null;
  reservedForMemberId?: number | null;
  reservedForMemberName?: string | null;
  enteredAtUtc?: string | null;
  exitedAtUtc?: string | null;
  isOverdue: boolean;
}

export interface AttendanceItem {
  lockerNumber: number;
  memberId?: number | null;
  memberName: string;
  enteredAtUtc?: string | null;
  status: string;
  isOverdue: boolean;
}

export interface DashboardSummaryDto {
  activeMembersCount: number;
  todayEntriesCount: number;
  occupiedLockersCount: number;
  totalEnabledLockersCount: number;
  overdueLockersCount: number;
  expiringSoonMembersCount: number;
  todayRevenueIrr: number;
  onlineBoardsCount: number;
  totalBoardsCount: number;
}

export interface MemberListItemDto {
  id: number;
  memberCode: string;
  fullName: string;
  phoneNumber?: string | null;
  hasFingerprint: boolean;
  status: number | string;
  remainingSessions: number;
  subscriptionEndDate?: string | null;
  isSubscriptionExpired: boolean;
  hasActiveGraceExtension: boolean;
  totalGraceDaysTaken: number;
  debtAmountIrr: number;
  reservedLockerNumber?: number | null;
  hasInsurance?: boolean;
  activePlanTitle?: string | null;
  totalSessions?: number;
}

export interface MemberDetailDto {
  id: number;
  memberCode: string;
  fullName: string;
  phoneNumber?: string | null;
  nationalCode?: string | null;
  isSubscriptionExpired: boolean;
  hasActiveGraceExtension: boolean;
  totalGraceDaysTaken: number;
  reservedLockerNumber?: number | null;
  totalDebtToman: number;
  totalDiscountToman: number;
  hasInsurance: boolean;
  insuranceValid: boolean;
  insuranceStartJalali?: string | null;
  subscriptions: Array<{
    id: number;
    planTitle: string;
    startJalali: string;
    endJalali: string;
    totalSessions: number;
    usedSessions: number;
    remainingSessions: number;
    paidToman: number;
    discountToman: number;
    debtToman: number;
    status: string;
  }>;
  recentAttendances: Array<{
    enteredTehran: string;
    exitedTehran?: string | null;
    lockerNumber?: number | null;
    isBlocked: boolean;
    blockReason?: string | null;
  }>;
}

export interface HardwareBoardDto {
  id: number;
  ip: string;
  start: number;
  end: number;
  count: number;
  online: boolean;
  pingMs?: number | null;
  isVip: boolean;
}

export interface ReportChartPoint {
  label: string;
  value: number;
  formattedValue: string;
  subLabel?: string | null;
}

export interface ReportDonutSlice {
  label: string;
  value: number;
  percent: number;
  colorHex: string;
  formattedValue: string;
}

export interface ComprehensiveReportDto {
  period: number | string;
  isSampleData: boolean;
  totalRevenueIrr: number;
  revenueGrowthPercent: number;
  totalAttendances: number;
  averageDailyAttendances: number;
  peakHourLabel: string;
  activeMembersCount: number;
  expiringSoonCount: number;
  lockerUtilizationPercent: number;
  unsettledGraceCount: number;
  totalDebtIrr: number;
  totalDiscountIrr?: number;
  revenueTrend: ReportChartPoint[];
  paymentMethodSlices: ReportDonutSlice[];
}

export interface MobileAuditEntry {
  id: string;
  timestampUtc: string;
  timestampTehran: string;
  deviceLabel: string;
  role: string;
  action: string;
  targetLockerNumber?: number | null;
  clientIp: string;
  details: string;
}

export interface MobileLiveEvent {
  id: string;
  type: string;
  title: string;
  message: string;
  routeHint: string;
  targetId?: number | null;
  audience: string;
  createdAtUtc: string;
  autoDismissMs: number;
}

export type TabKey = 'overview' | 'lockers' | 'attendances' | 'members' | 'reports';
