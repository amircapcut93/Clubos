import React, { useEffect, useMemo, useRef, useState } from 'react';
import {
  Menu,
  Moon,
  Search,
  Sun,
  Undo2,
  UserPlus,
  Users,
  Lock,
} from 'lucide-react';
import type { HardwareStatusSummary, Locker, Member, RouteKey } from '../types/clubos';
import { useThemePack } from '../themes/ThemePackContext';
import { useUndo } from '../context/UndoContext';
import { faNum, getTehranClock, normFa } from '../api/client';
import { cn } from '../utils/cn';

interface TopBarProps {
  route: RouteKey;
  isDark: boolean;
  clubTitle?: string;
  hardwareStatus?: HardwareStatusSummary;
  members?: Member[];
  lockers?: Locker[];
  showNewMemberShortcut?: boolean;
  onOpenMenu: () => void;
  onToggleTheme: () => void;
  onNavigate: (r: RouteKey) => void;
  onJumpMember?: (id: number) => void;
  onJumpLocker?: (num: number) => void;
}

export const TopBar: React.FC<TopBarProps> = ({
  route,
  isDark,
  clubTitle,
  hardwareStatus,
  members = [],
  lockers = [],
  showNewMemberShortcut = true,
  onOpenMenu,
  onToggleTheme,
  onNavigate,
  onJumpMember,
  onJumpLocker,
}) => {
  const { activePack } = useThemePack();
  const { canUndo, undoCount, busy: undoBusy, entries: undoEntries, performUndo } = useUndo();
  const [clock, setClock] = useState(() => getTehranClock());
  const [query, setQuery] = useState('');
  const [searchFocused, setSearchFocused] = useState(false);
  const searchInputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    const t = setInterval(() => setClock(getTehranClock()), 1000);
    return () => clearInterval(t);
  }, []);

  // Global Ctrl+K shortcut focuses the single-line search bar cleanly.
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        searchInputRef.current?.focus();
        searchInputRef.current?.select();
      } else if (e.key === 'Escape' && document.activeElement === searchInputRef.current) {
        setSearchFocused(false);
        setQuery('');
        searchInputRef.current?.blur();
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  const searchResults = useMemo(() => {
    const q = normFa(query);
    if (!q) return { members: [] as Member[], lockers: [] as Locker[] };
    const mHits = members
      .filter(
        (m) =>
          normFa(m.fullName).includes(q) ||
          normFa(m.phone).includes(q) ||
          String(m.id).includes(q) ||
          normFa(m.memberCode || '').includes(q)
      )
      .slice(0, 5);
    const lHits = lockers
      .filter(
        (l) =>
          String(l.number).includes(q) ||
          normFa(l.memberName || l.reservedOwner || '').includes(q)
      )
      .slice(0, 4);
    return { members: mHits, lockers: lHits };
  }, [query, members, lockers]);

  const hwLive = hardwareStatus?.allowNonLoopbackHardware === true;
  const activeHub = activePack.layout.hubs.find((h) => h.matchRoutes.includes(route));
  const showUndo = activePack.layout.contextualUndo ? canUndo : true;
  const hasDropdown =
    searchFocused &&
    query.trim().length > 0 &&
    (searchResults.members.length > 0 || searchResults.lockers.length > 0);

  return (
    <header className="sg-topbar sticky top-0 z-30">
      <div className="max-w-[1800px] mx-auto h-14 px-4 flex items-center justify-between gap-3">
        {/* Right: Hamburger Drawer Trigger + Brand + Minimal Status */}
        <div className="flex items-center gap-2.5 shrink-0">
          <button
            id="hamburgerBtn"
            type="button"
            onClick={onOpenMenu}
            aria-label="باز کردن منوی ناوبری"
            className="w-9 h-9 rounded-xl bg-club-surface2/80 border border-club-border hover:border-club-primary/60 text-club-text flex items-center justify-center transition-colors active:scale-95"
          >
            <Menu className="w-4 h-4" />
          </button>

          <button
            type="button"
            onClick={() => onNavigate('dashboard')}
            className="flex items-center gap-2.5 text-start"
          >
            <div className="w-8 h-8 rounded-xl bg-[#0b0d12] border border-white/15 flex items-center justify-center shrink-0">
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-5 h-5 object-contain" />
            </div>
            <div className="leading-tight hidden sm:block">
              <div className="font-black text-[13px] tracking-wide flex items-center gap-2">
                <span>{clubTitle || 'ALPHA FITNESS GYM'}</span>
                {activeHub && (
                  <span className="text-[10.5px] font-bold text-club-muted hidden md:inline">
                    / {activeHub.label}
                  </span>
                )}
              </div>
              <div className="text-[10.5px] flex items-center gap-1.5 text-club-muted tnum">
                <span
                  className={cn(
                    'w-1.5 h-1.5 rounded-full inline-block',
                    hwLive ? 'bg-emerald-400' : 'bg-amber-400'
                  )}
                />
                <span>{hwLive ? 'متصل به باشگاه' : 'حالت ایزوله امن'}</span>
                <span>•</span>
                <span>{clock}</span>
              </div>
            </div>
          </button>
        </div>

        {/* Center: Global Ctrl+K Instant Search */}
        {activePack.layout.showGlobalSearchInTopBar && (
          <div className="relative flex-1 max-w-[460px] hidden sm:block">
            <div className="h-9 px-3 rounded-xl bg-club-recessed/90 border border-club-border focus-within:border-club-primary/60 flex items-center gap-2 transition-colors">
              <Search className="w-3.5 h-3.5 text-club-muted shrink-0" />
              <input
                ref={searchInputRef}
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                onFocus={() => setSearchFocused(true)}
                onBlur={() => setTimeout(() => setSearchFocused(false), 180)}
                placeholder="جستجوی فوری عضو یا کمد..."
                className="w-full bg-transparent text-[12px] outline-none placeholder:text-club-muted"
              />
              <kbd
                dir="ltr"
                className="px-1.5 py-0.5 rounded bg-club-surface2 border border-club-border text-[9.5px] font-mono text-club-muted shrink-0"
              >
                Ctrl+K
              </kbd>
            </div>

            {hasDropdown && (
              <div className="absolute top-11 inset-x-0 rounded-2xl hw-panel border border-club-borderStrong shadow-2xl p-2 z-50 flex flex-col gap-1 max-h-[340px] overflow-y-auto">
                {searchResults.members.map((m) => (
                  <button
                    key={`m-${m.id}`}
                    type="button"
                    onMouseDown={() => {
                      onJumpMember?.(m.id);
                      setQuery('');
                      setSearchFocused(false);
                    }}
                    className="w-full px-3 py-2 rounded-xl hover:bg-club-primary/12 flex items-center justify-between gap-2 text-right transition-colors"
                  >
                    <span className="flex items-center gap-2 min-w-0">
                      <Users className="w-3.5 h-3.5 text-club-primary shrink-0" />
                      <span className="text-[12px] font-extrabold truncate">{m.fullName}</span>
                    </span>
                    <span className="text-[10.5px] font-mono text-club-muted tnum shrink-0">
                      #{faNum(m.id)}
                    </span>
                  </button>
                ))}
                {searchResults.lockers.map((l) => (
                  <button
                    key={`l-${l.number}`}
                    type="button"
                    onMouseDown={() => {
                      onJumpLocker?.(l.number);
                      setQuery('');
                      setSearchFocused(false);
                    }}
                    className="w-full px-3 py-2 rounded-xl hover:bg-sky-500/12 flex items-center justify-between gap-2 text-right transition-colors"
                  >
                    <span className="flex items-center gap-2 min-w-0">
                      <Lock className="w-3.5 h-3.5 text-club-secondary shrink-0" />
                      <span className="text-[12px] font-extrabold tnum">
                        شماره {faNum(l.number)}
                        {l.memberName ? ` — ${l.memberName}` : ''}
                      </span>
                    </span>
                    <span className="text-[10px] font-bold text-club-muted shrink-0">
                      {l.status}
                    </span>
                  </button>
                ))}
              </div>
            )}
          </div>
        )}

        {/* Left: Contextual Undo (only when an action can be undone) + New Member + Theme Toggle */}
        <div className="flex items-center gap-2 shrink-0">
          {showUndo && (
            <button
              type="button"
              disabled={!canUndo || undoBusy}
              onClick={() => void performUndo()}
              title={undoEntries[0]?.label || 'بازگشت به عملیات قبل'}
              className={cn(
                'h-9 px-3 rounded-xl border text-[11.5px] font-extrabold inline-flex items-center gap-1.5 transition-all tnum',
                canUndo
                  ? 'border-amber-500/45 bg-amber-500/14 text-amber-300 hover:bg-amber-500/24'
                  : 'border-club-border bg-club-surface2 text-club-muted opacity-50'
              )}
            >
              <Undo2 className="w-3.5 h-3.5" />
              <span>بازگشت{undoCount > 0 ? ` (${faNum(undoCount)})` : ''}</span>
            </button>
          )}

          {showNewMemberShortcut && activePack.layout.showNewMemberInTopBar && (
            <button
              type="button"
              onClick={() => onNavigate('newmember')}
              className="hw-btn-primary h-9 px-3.5 text-[12px] inline-flex items-center gap-1.5"
            >
              <UserPlus className="w-3.5 h-3.5" />
              <span>عضو جدید</span>
            </button>
          )}

          <button
            type="button"
            onClick={onToggleTheme}
            aria-label="تغییر تم روشن یا تیره"
            title={isDark ? 'تغییر به پوسته روشن' : 'تغییر به پوسته تیره'}
            className="w-9 h-9 rounded-xl bg-club-surface2/80 border border-club-border hover:border-club-primary/50 text-club-text flex items-center justify-center transition-colors active:scale-95"
          >
            {isDark ? <Sun className="w-4 h-4 text-amber-400" /> : <Moon className="w-4 h-4 text-sky-500" />}
          </button>
        </div>
      </div>
    </header>
  );
};
