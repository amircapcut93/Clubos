import React, { useEffect, useState } from 'react';
import {
  Activity,
  LayoutGrid,
  Menu,
  Moon,
  SlidersHorizontal,
  Sun,
  Undo2,
  UserPlus,
  Users,
  Wallet,
} from 'lucide-react';
import type { BornaRealtimeSyncSummary, HardwareStatusSummary, RouteKey } from '../types/clubos';
import { LiveTestControl } from './LiveTestControl';
import { TECH_HUB_ROUTES } from './TechHubSubNav';
import { useUndo } from '../context/UndoContext';
import { faNum, getTehranClock, getTehranShamsiDate } from '../api/client';
import { cn } from '../utils/cn';

interface TopBarProps {
  route: RouteKey;
  isDark: boolean;
  clubTitle?: string;
  hardwareStatus?: HardwareStatusSummary;
  bornaSync?: BornaRealtimeSyncSummary;
  showNewMemberShortcut?: boolean;
  onOpenMenu: () => void;
  onToggleTheme: () => void;
  onNavigate: (r: RouteKey) => void;
  onNotify?: (msg: string, kind?: 'ok' | 'err') => void;
  onRefresh?: () => void;
}

const WORKSPACE_TABS: {
  key: 'reception' | 'members' | 'finance' | 'admin';
  target: RouteKey;
  label: string;
  shortLabel: string;
  icon: React.ComponentType<{ className?: string }>;
  matches: (r: RouteKey) => boolean;
}[] = [
  {
    key: 'reception',
    target: 'dashboard',
    label: 'میز پذیرش و کمدها',
    shortLabel: 'میز پذیرش',
    icon: LayoutGrid,
    matches: (r) => r === 'dashboard',
  },
  {
    key: 'members',
    target: 'members',
    label: 'اعضا و مالی',
    shortLabel: 'اعضا و مالی',
    icon: Users,
    matches: (r) => r === 'members' || r === 'newmember',
  },
  {
    key: 'finance',
    target: 'reports',
    label: 'صندوق و گزارش',
    shortLabel: 'صندوق',
    icon: Wallet,
    matches: (r) => r === 'reports',
  },
  {
    key: 'admin',
    target: 'devices',
    label: 'مرکز فنی',
    shortLabel: 'مرکز فنی',
    icon: SlidersHorizontal,
    matches: (r) => TECH_HUB_ROUTES.includes(r),
  },
];

export const TopBar: React.FC<TopBarProps> = ({
  route,
  isDark,
  clubTitle,
  hardwareStatus,
  bornaSync,
  showNewMemberShortcut = true,
  onOpenMenu,
  onToggleTheme,
  onNavigate,
  onNotify,
  onRefresh,
}) => {
  const [clock, setClock] = useState(() => getTehranClock());
  const [todayDate] = useState(() => getTehranShamsiDate());
  const { undoCount, maxHistory, canUndo, busy: undoBusy, entries: undoEntries, performUndo } = useUndo();

  useEffect(() => {
    const t = setInterval(() => setClock(getTehranClock()), 1000);
    return () => clearInterval(t);
  }, []);

  const hwLive = hardwareStatus?.allowNonLoopbackHardware === true;
  const onlineBoards = hardwareStatus?.onlineBoardsCount ?? 0;
  const totalBoards = hardwareStatus?.totalBoardsCount ?? 6;

  return (
    <header className="sticky top-0 z-30 border-b border-club-border bg-club-surface/95 backdrop-blur-md">
      <div className="max-w-[1800px] mx-auto h-16 px-4 flex items-center justify-between gap-3">
        {/* Right: Drawer Trigger + Alpha Brand + Tehran Clock & Hardware Status */}
        <div className="flex items-center gap-2.5 shrink-0">
          <button
            id="hamburgerBtn"
            type="button"
            onClick={onOpenMenu}
            aria-label="باز کردن منوی ناوبری"
            className="w-9 h-9 rounded-xl bg-club-surface2 border border-club-borderStrong hover:border-club-primary/60 text-club-text flex items-center justify-center transition-colors active:scale-95"
          >
            <Menu className="w-4 h-4" />
          </button>

          <button
            type="button"
            onClick={() => onNavigate('dashboard')}
            className="flex items-center gap-2.5 text-start"
          >
            <div className="w-9 h-9 rounded-xl bg-[#0b0d12] border border-white/15 flex items-center justify-center shrink-0">
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-6 h-6 object-contain" />
            </div>
            <div className="leading-tight hidden sm:block">
              <div className="font-black text-[13.5px] tracking-wide flex items-center gap-1.5">
                <span>{clubTitle || 'ALPHA FITNESS GYM'}</span>
                <span className="text-[10px] font-extrabold px-1.5 py-0.5 rounded-md bg-club-primary/15 text-club-primary border border-club-primary/30">
                  v4
                </span>
              </div>
              <div className="text-[11px] flex items-center gap-2 text-club-muted mt-0.5 tnum">
                <span className="font-bold text-club-text/90">{clock}</span>
                <span className="hidden 2xl:inline">• {todayDate}</span>
                <span>•</span>
                <span
                  className={cn(
                    'inline-flex items-center gap-1 font-bold',
                    hwLive ? 'text-club-ok' : 'text-club-warning'
                  )}
                >
                  <span
                    className={cn(
                      'w-1.5 h-1.5 rounded-full inline-block',
                      hwLive ? 'bg-emerald-400' : 'bg-amber-400'
                    )}
                  />
                  {hwLive
                    ? `${faNum(onlineBoards)}/${faNum(totalBoards)} برد آنلاین`
                    : 'حالت ایزوله امن'}
                </span>
              </div>
            </div>
          </button>
        </div>

        {/* Center: 4 Focused Workspace Tabs (v4 Redesign) */}
        <nav
          data-workspace-nav
          aria-label="فضاهای کاری اصلی"
          className="hidden lg:flex items-center gap-1 p-1 rounded-xl bg-club-bg border border-club-border"
        >
          {WORKSPACE_TABS.map((tab) => {
            const Icon = tab.icon;
            const active = tab.matches(route);
            return (
              <button
                key={tab.key}
                type="button"
                data-workspace-tab={tab.key}
                onClick={() => onNavigate(tab.target)}
                className={cn(
                  'v4-nav-pill px-3.5 py-1.5 text-[12px] font-extrabold inline-flex items-center gap-1.5 whitespace-nowrap',
                  active && 'v4-nav-pill--active'
                )}
              >
                <Icon className="w-3.5 h-3.5 shrink-0" />
                <span>{tab.label}</span>
              </button>
            );
          })}
        </nav>

        {/* Left: Borna Sync Pill, Live Test, Undo, New Member, Theme */}
        <div className="flex items-center gap-2 shrink-0">
          {bornaSync && (bornaSync.isRunning || bornaSync.lastState === 'error') && (
            <button
              type="button"
              onClick={() => onNavigate('migration')}
              title={bornaSync.lastMessage || 'وضعیت سینک لحظه‌ای با برنا'}
              className={cn(
                'h-9 px-2.5 rounded-xl border text-[10.5px] font-extrabold inline-flex items-center gap-1.5 transition-colors shrink-0',
                bornaSync.lastState === 'error'
                  ? 'bg-rose-500/15 border-rose-500/40 text-rose-300 hover:bg-rose-500/25'
                  : 'bg-emerald-500/12 border-emerald-500/40 text-emerald-300 hover:bg-emerald-500/20'
              )}
            >
              <Activity
                className={cn(
                  'w-3.5 h-3.5',
                  bornaSync.isRunning && bornaSync.lastState !== 'error' && 'animate-pulse'
                )}
              />
              <span className="hidden xl:inline">
                {bornaSync.lastState === 'error' ? 'خطای سینک برنا' : 'سینک زنده برنا'}
              </span>
            </button>
          )}

          <LiveTestControl onNotify={onNotify} onRefresh={onRefresh} />

          <button
            type="button"
            data-undo-btn
            disabled={!canUndo || undoBusy}
            onClick={() => void performUndo()}
            title={
              canUndo
                ? `بازگردانی آخرین عملیات (Ctrl+Z): ${undoEntries[0]?.label || ''} — ${faNum(undoCount)} از ${faNum(maxHistory)}`
                : `عملیاتی برای بازگردانی نیست (Ctrl+Z • سقف ${faNum(maxHistory)} عملیات)`
            }
            aria-label="بازگردانی آخرین عملیات با Ctrl+Z"
            className={cn(
              'relative h-9 px-2.5 rounded-xl border text-[11px] font-extrabold inline-flex items-center gap-1.5 transition-colors',
              canUndo && !undoBusy
                ? 'bg-club-surface2 border-club-primary/45 text-club-text hover:border-club-primary hover:bg-club-primary/10'
                : 'bg-club-recessed border-club-border text-club-muted opacity-65 cursor-not-allowed'
            )}
          >
            <Undo2 className={cn('w-3.5 h-3.5', canUndo && 'text-club-primary', undoBusy && 'animate-pulse')} />
            <span className="hidden md:inline">بازگشت</span>
            <span
              data-undo-count
              className={cn(
                'min-w-[18px] h-[18px] px-1 rounded-full text-[10px] font-black tnum inline-flex items-center justify-center',
                canUndo
                  ? 'bg-club-primary text-slate-950'
                  : 'bg-club-surface2 text-club-muted border border-club-border'
              )}
            >
              {faNum(undoCount)}
            </span>
          </button>

          {showNewMemberShortcut && (
            <button
              type="button"
              onClick={() => onNavigate('newmember')}
              className="hw-btn-primary h-9 px-3 text-[11.5px] inline-flex items-center gap-1.5 shrink-0"
            >
              <UserPlus className="w-3.5 h-3.5" />
              <span className="hidden sm:inline">عضو جدید</span>
              <kbd dir="ltr" className="hidden xl:inline text-[10px] px-1 rounded bg-black/15 font-mono">
                Ctrl+N
              </kbd>
            </button>
          )}

          <button
            type="button"
            onClick={onToggleTheme}
            title={isDark ? 'تغییر به پوسته روشن' : 'تغییر به پوسته تیره'}
            aria-label="تغییر تم روز و شب"
            className="w-9 h-9 rounded-xl bg-club-surface2 border border-club-border hover:border-club-primary/50 flex items-center justify-center transition-colors"
          >
            {isDark ? (
              <Sun className="w-4 h-4 text-amber-400" />
            ) : (
              <Moon className="w-4 h-4 text-slate-700" />
            )}
          </button>
        </div>
      </div>

      {/* Compact Mobile / Tablet 4-Tab Nav */}
      <nav
        aria-label="ناوبری سریع موبایل"
        className="flex lg:hidden border-t border-club-border bg-club-bg px-2 py-1.5 gap-1 overflow-x-auto"
      >
        {WORKSPACE_TABS.map((tab) => {
          const active = tab.matches(route);
          return (
            <button
              key={tab.key}
              type="button"
              onClick={() => onNavigate(tab.target)}
              className={cn(
                'v4-nav-pill flex-1 py-1.5 px-2 text-[11px] font-extrabold text-center whitespace-nowrap',
                active && 'v4-nav-pill--active'
              )}
            >
              {tab.shortLabel}
            </button>
          );
        })}
      </nav>
    </header>
  );
};
