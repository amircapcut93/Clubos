import React, { useMemo, useState } from 'react';
import {
  RefreshCw,
  Search,
  SlidersHorizontal,
  ArrowRightLeft,
  Users,
  Activity,
  Lock,
  Unlock,
  Zap,
  ShieldAlert,
  Wifi,
  ChevronDown,
} from 'lucide-react';
import type { BootstrapData, Locker, LockerStatus, RouteKey } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { faNum, normFa } from '../api/client';
import { LockerCard } from '../components/LockerCard';
import { CheckInDrawer } from '../components/CheckInDrawer';
import { LongOccupiedPanel } from '../components/LongOccupiedPanel';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  highlightLocker: number | null;
  busyLocker?: number | null;
  syncing?: boolean;
  onRefresh: () => void;
  onSyncLockers?: () => void;
  onOpenHardwareSetup?: () => void;
  onNavigate: (r: RouteKey) => void;
  onOpenRelay: (num: number) => Promise<void>;
  onToggleCheckin: (l: Locker, memberId?: number) => Promise<void>;
  onToggleEnable: (num: number) => Promise<void>;
  onSaveDensity: (compact: boolean) => void;
  onNotify?: (text: string, kind?: 'ok' | 'err') => void;
}

type StatusFilter = 'all' | LockerStatus;

export const DashboardPage: React.FC<Props> = ({
  data,
  highlightLocker,
  busyLocker,
  syncing,
  onRefresh,
  onSyncLockers,
  onOpenHardwareSetup,
  onOpenRelay,
  onToggleCheckin,
  onToggleEnable,
  onSaveDensity,
  onNotify,
}) => {
  const [statusFilter, setStatusFilter] = useState<StatusFilter>('all');
  const [boardFilter, setBoardFilter] = useState<number>(0);
  const [boardMenuOpen, setBoardMenuOpen] = useState(false);
  const [search, setSearch] = useState('');
  const [compact, setCompact] = useState(() => data.settings.lockerSize === 'compact');
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [drawerLocker, setDrawerLocker] = useState<Locker | null>(null);

  const counts = useMemo(() => {
    const c = {
      all: data.lockers.length,
      Available: 0,
      Occupied: 0,
      Overdue: 0,
      Reserved: 0,
      Disabled: 0,
    };
    for (const l of data.lockers) {
      c[l.status] = (c[l.status] || 0) + 1;
    }
    return c;
  }, [data.lockers]);

  const totalOccupied = counts.Occupied + counts.Overdue;
  const enabledCount = Math.max(1, counts.all - counts.Disabled);
  const occPct = Math.round((totalOccupied / enabledCount) * 100);
  const expiringMembers = data.members.filter((m) => m.status === 'ExpiringSoon').length;
  const hwLive = data.hardwareStatus?.allowNonLoopbackHardware === true;
  const activeBoard = REAL_BOARDS.find((b) => b.id === boardFilter);

  const visibleLockers = useMemo(() => {
    const q = normFa(search);
    const board = REAL_BOARDS.find((b) => b.id === boardFilter);
    return data.lockers.filter((l) => {
      if (board && (l.number < board.start || l.number > board.end)) return false;
      if (statusFilter !== 'all' && l.status !== statusFilter) return false;
      if (
        q &&
        !String(l.number).includes(q) &&
        !normFa(l.memberName || l.reservedOwner || '').includes(q)
      ) {
        return false;
      }
      return true;
    });
  }, [data.lockers, boardFilter, statusFilter, search]);

  const toggleDensity = () => {
    const next = !compact;
    setCompact(next);
    onSaveDensity(next);
  };

  const handleOpenCheckinDrawer = (locker: Locker | null) => {
    setDrawerLocker(locker);
    setDrawerOpen(true);
  };

  return (
    <div className="flex flex-col gap-3.5 max-w-[1800px] mx-auto">
      {/* Compact Telemetry Strip */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3">
        <div className="hw-panel px-4 py-3 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="w-9 h-9 rounded-xl bg-emerald-500/12 border border-emerald-500/25 text-emerald-400 flex items-center justify-center shrink-0">
              <Unlock className="w-4 h-4" />
            </div>
            <div className="min-w-0">
              <div className="text-[11.5px] text-club-muted font-bold">آزاد آماده تحویل</div>
              <div className="text-[11px] text-amber-400 font-bold mt-0.5 tnum">
                {faNum(counts.Reserved)} رزروی • {faNum(counts.Disabled)} غیرفعال
              </div>
            </div>
          </div>
          <div className="text-[26px] font-black text-emerald-400 tnum leading-none">
            {faNum(counts.Available)}
          </div>
        </div>

        <div className="hw-panel px-4 py-3 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="w-9 h-9 rounded-xl bg-rose-500/12 border border-rose-500/25 text-rose-400 flex items-center justify-center shrink-0">
              <Lock className="w-4 h-4" />
            </div>
            <div className="min-w-0">
              <div className="text-[11.5px] text-club-muted font-bold tnum">
                اشغال سالن ({faNum(occPct)}٪)
              </div>
              <div className="text-[11px] text-rose-400 font-bold mt-0.5 tnum">
                {counts.Overdue > 0 ? `${faNum(counts.Overdue)} مورد معوق` : 'بدون تاخیر معوق'}
              </div>
            </div>
          </div>
          <div className="text-[24px] font-black text-club-text tnum leading-none">
            {faNum(totalOccupied)}
            <span className="text-[13px] text-club-muted font-bold">/{faNum(enabledCount)}</span>
          </div>
        </div>

        <div className="hw-panel px-4 py-3 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="w-9 h-9 rounded-xl bg-sky-500/12 border border-sky-500/25 text-sky-400 flex items-center justify-center shrink-0">
              <Activity className="w-4 h-4" />
            </div>
            <div className="min-w-0">
              <div className="text-[11.5px] text-club-muted font-bold">تردد امروز</div>
              <div className="text-[11px] text-club-muted mt-0.5">دابل‌اسکن هوشمند فعال</div>
            </div>
          </div>
          <div className="text-[26px] font-black text-sky-400 tnum leading-none">
            {faNum(data.todayCheckins)}
          </div>
        </div>

        <div className="hw-panel px-4 py-3 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="w-9 h-9 rounded-xl bg-club-primary/12 border border-club-primary/25 text-club-primary flex items-center justify-center shrink-0">
              <Users className="w-4 h-4" />
            </div>
            <div className="min-w-0">
              <div className="text-[11.5px] text-club-muted font-bold">اعضای فعال</div>
              <div className="text-[11px] text-amber-400 font-bold mt-0.5 tnum">
                {faNum(expiringMembers)} نزدیک انقضا
              </div>
            </div>
          </div>
          <div className="text-[26px] font-black text-club-primary tnum leading-none">
            {faNum(data.summary.activeMembers)}
          </div>
        </div>
      </div>

      {/* Unified Reception Hardware Control Deck */}
      <div className="hw-panel p-3 flex flex-col gap-2.5">
        <div className="flex flex-wrap items-center justify-between gap-2.5">
          {/* Status Filter Pills */}
          <div className="flex flex-wrap items-center gap-1.5">
            {(
              [
                ['all', `همه (${faNum(counts.all)})`, 'bg-club-text'],
                ['Available', `آزاد (${faNum(counts.Available)})`, 'bg-emerald-400'],
                ['Occupied', `پر (${faNum(counts.Occupied)})`, 'bg-rose-400'],
                ['Overdue', `معوق (${faNum(counts.Overdue)})`, 'bg-red-500'],
                ['Reserved', `رزروی (${faNum(counts.Reserved)})`, 'bg-amber-400'],
                ['Disabled', `غیرفعال (${faNum(counts.Disabled)})`, 'bg-zinc-500'],
              ] as const
            ).map(([key, label, dot]) => {
              const active = statusFilter === key;
              return (
                <button
                  key={key}
                  type="button"
                  onClick={() => setStatusFilter(key)}
                  className={cn(
                    'h-8 px-3 rounded-lg text-[11.5px] font-extrabold transition-all tnum inline-flex items-center gap-1.5 border',
                    active
                      ? 'bg-club-text text-club-surface border-transparent shadow-sm'
                      : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
                  )}
                >
                  <span className={cn('w-2 h-2 rounded-full', dot)} />
                  <span>{label}</span>
                </button>
              );
            })}
          </div>

          {/* Search + Controls */}
          <div className="flex flex-wrap items-center gap-2">
            <div className="hw-recessed flex items-center gap-2 px-3 h-8 rounded-lg w-48 sm:w-56">
              <Search className="w-3.5 h-3.5 text-club-muted shrink-0" />
              <input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="فیلتر شماره یا عضو..."
                className="w-full bg-transparent text-[11.5px] outline-none placeholder:text-club-muted"
              />
            </div>

            <button
              type="button"
              onClick={toggleDensity}
              className="hw-btn-ghost h-8 px-2.5 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <SlidersHorizontal className="w-3.5 h-3.5 text-club-muted" />
              <span>{compact ? 'فشرده (۸ ستون)' : 'استاندارد (۷ ستون)'}</span>
            </button>

            <button
              type="button"
              onClick={() => handleOpenCheckinDrawer(null)}
              className="hw-btn-primary h-8 px-3 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <ArrowRightLeft className="w-3.5 h-3.5" />
              <span>پنل ثبت تردد</span>
            </button>

            <button
              type="button"
              onClick={onSyncLockers || onRefresh}
              disabled={syncing}
              title="همگام‌سازی زنده کمدها و بردها"
              className="hw-btn-ghost h-8 px-2.5 text-[11px] inline-flex items-center gap-1.5"
            >
              <RefreshCw className={cn('w-3.5 h-3.5', syncing && 'animate-spin')} />
              <span>همگام‌سازی</span>
            </button>
          </div>
        </div>

        {/* Hardware Live Sync Banner + 6 Real Wi-Fi Boards Selector */}
        {data.hardwareStatus && (
          <div
            className={cn(
              'flex flex-wrap items-center justify-between gap-2 px-3 py-2 rounded-xl border text-[11.5px] font-bold',
              hwLive
                ? 'border-emerald-500/30 bg-emerald-500/8 text-club-ok'
                : 'border-amber-500/35 bg-amber-500/8 text-club-warning'
            )}
          >
            <div className="flex items-center gap-2 min-w-0">
              {hwLive ? <Wifi className="w-4 h-4 shrink-0" /> : <ShieldAlert className="w-4 h-4 shrink-0" />}
              <span className="truncate">
                {hwLive
                  ? `همگام‌سازی سخت‌افزاری فعال (${faNum(data.hardwareStatus.onlineBoardsCount)} از ${faNum(data.hardwareStatus.totalBoardsCount)} برد آنلاین • همگام‌سازی خودکار هر ۴٫۵ ثانیه)`
                  : 'کمدها در حالت ایزوله (127.0.0.1) هستند و هنوز به بردهای واقعی باشگاه (.201 تا .206) متصل نشده‌اند'}
              </span>
            </div>
            {!hwLive && onOpenHardwareSetup && (
              <button
                type="button"
                onClick={onOpenHardwareSetup}
                className="hw-btn-primary h-7 px-3 text-[11px] inline-flex items-center gap-1.5 shrink-0"
              >
                <Zap className="w-3.5 h-3.5" />
                <span>اتصال خودکار کمدها به سخت‌افزار</span>
              </button>
            )}
          </div>
        )}
        {/* 6 Real Wi-Fi Boards Filter: collapsed behind one button by default */}
        <div className="flex flex-wrap items-center gap-2 pt-2 border-t border-club-border/70 text-[11px]">
          <button
            type="button"
            data-board-filter-toggle
            aria-expanded={boardMenuOpen}
            aria-controls="board-filter-panel"
            onClick={() => setBoardMenuOpen((v) => !v)}
            className={cn(
              'h-8 px-3 rounded-[11px] font-extrabold border inline-flex items-center gap-2 transition-colors active:scale-[0.98]',
              boardMenuOpen || activeBoard
                ? 'bg-club-primary/15 border-club-primary/45 text-club-primary'
                : 'bg-club-surface2 border-club-border text-club-text hover:border-club-borderStrong'
            )}
          >
            <Wifi className="w-3.5 h-3.5 shrink-0" />
            <span>فیلتر ۶ برد وای‌فای</span>
            <span
              data-board-filter-current
              className="px-1.5 py-0.5 rounded-md bg-club-recessed border border-club-border text-[10.5px] font-bold text-club-muted tnum"
            >
              {activeBoard
                ? `${activeBoard.name} • ${faNum(activeBoard.start)}–${faNum(activeBoard.end)}`
                : 'همه ۶ برد (۱–۸۴)'}
            </span>
            <ChevronDown
              className={cn('w-3.5 h-3.5 shrink-0 transition-transform duration-150', boardMenuOpen && 'rotate-180')}
            />
          </button>

          {activeBoard && !boardMenuOpen && (
            <button
              type="button"
              data-board-filter-clear
              onClick={() => setBoardFilter(0)}
              className="h-7 px-2.5 rounded-lg font-extrabold border bg-club-recessed border-club-border text-club-muted hover:text-club-text transition-colors"
            >
              نمایش همه کمدها
            </button>
          )}

          {boardMenuOpen && (
            <div
              id="board-filter-panel"
              data-board-filter-panel
              className="w-full flex flex-wrap items-center gap-1.5 rounded-xl hw-recessed border border-club-border p-2"
            >
              <button
                type="button"
                data-board-filter-option={0}
                onClick={() => {
                  setBoardFilter(0);
                  setBoardMenuOpen(false);
                }}
                className={cn(
                  'h-7 px-2.5 rounded-lg font-extrabold border transition-colors',
                  boardFilter === 0
                    ? 'bg-club-primary/20 border-club-primary/50 text-club-primary'
                    : 'bg-club-surface border-club-border text-club-muted hover:text-club-text'
                )}
              >
                همه ۶ برد (۱–۸۴)
              </button>
              {REAL_BOARDS.map((b) => {
                const active = boardFilter === b.id;
                return (
                  <button
                    key={b.id}
                    type="button"
                    data-board-filter-option={b.id}
                    onClick={() => {
                      setBoardFilter(b.id);
                      setBoardMenuOpen(false);
                    }}
                    className={cn(
                      'h-7 px-2.5 rounded-lg font-bold border transition-colors tnum inline-flex items-center gap-1.5',
                      active
                        ? 'bg-club-primary/20 border-club-primary/50 text-club-primary'
                        : 'bg-club-surface border-club-border text-club-muted hover:text-club-text'
                    )}
                  >
                    <span className="font-mono text-[10px] opacity-80" dir="ltr">
                      {b.shortIp}
                    </span>
                    <span>
                      {faNum(b.start)}–{faNum(b.end)}
                    </span>
                  </button>
                );
              })}
            </div>
          )}
        </div>
      </div>

      {/* Long-Occupied Lockers: bulk close & release with threshold + confirmation */}
      <LongOccupiedPanel lockers={data.lockers} onRefreshed={onRefresh} onNotify={onNotify} />

      {/* Full-Width 84 Anodized Matte Hardware Locker Deck */}
      {visibleLockers.length === 0 ? (
        <div className="hw-panel p-10 text-center text-club-muted text-[13px] font-bold">
          هیچ موردی با فیلتر انتخاب‌شده مطابقت ندارد.
        </div>
      ) : (
        <div
          className={cn(
            'grid gap-2.5',
            compact
              ? 'grid-cols-2 sm:grid-cols-4 md:grid-cols-6 lg:grid-cols-8'
              : 'grid-cols-2 sm:grid-cols-3 md:grid-cols-5 lg:grid-cols-7'
          )}
        >
          {visibleLockers.map((locker) => (
            <LockerCard
              key={locker.number}
              locker={locker}
              compact={compact}
              highlighted={highlightLocker === locker.number}
              busy={busyLocker === locker.number}
              onOpenRelay={onOpenRelay}
              onToggleCheckin={(lk) => onToggleCheckin(lk)}
              onToggleEnable={onToggleEnable}
              onSelectForCheckin={(lk) => handleOpenCheckinDrawer(lk)}
            />
          ))}
        </div>
      )}

      {/* Slide-Over Check-In Drawer */}
      <CheckInDrawer
        open={drawerOpen}
        targetLocker={drawerLocker}
        lockers={data.lockers}
        members={data.members}
        onClose={() => setDrawerOpen(false)}
        onConfirmCheckin={async (lockerNum, memberId) => {
          const lk = data.lockers.find((x) => x.number === lockerNum);
          if (lk) await onToggleCheckin(lk, memberId);
        }}
        onCheckoutLocker={async (lockerNum) => {
          const lk = data.lockers.find((x) => x.number === lockerNum);
          if (lk) await onToggleCheckin(lk);
        }}
        onOpenRelay={onOpenRelay}
      />
    </div>
  );
};
