import React, { useEffect, useRef, useState } from 'react';
import { Menu, Search, Sun, Moon, UserPlus, Undo2 } from 'lucide-react';
import type { Locker, Member, RouteKey } from '../types/clubos';
import { NAV_ITEMS } from './SidebarDrawer';
import { LiveTestControl } from './LiveTestControl';
import { useUndo } from '../context/UndoContext';
import { faNum, getTehranClock, getTehranShamsiDate, normFa } from '../api/client';
import { fuzzyMatchMember } from '../utils/fuzzySearch';

interface TopBarProps {
  route: RouteKey;
  members: Member[];
  lockers: Locker[];
  isDark: boolean;
  clubTitle?: string;
  showNewMemberShortcut?: boolean;
  onOpenMenu: () => void;
  onToggleTheme: () => void;
  onJumpMember: (id: number) => void;
  onJumpLocker: (num: number) => void;
  onNavigate: (r: RouteKey) => void;
  onNotify?: (msg: string, kind?: 'ok' | 'err') => void;
  onRefresh?: () => void;
}

export const TopBar: React.FC<TopBarProps> = ({
  route,
  members,
  lockers,
  isDark,
  clubTitle,
  showNewMemberShortcut = true,
  onOpenMenu,
  onToggleTheme,
  onJumpMember,
  onJumpLocker,
  onNavigate,
  onNotify,
  onRefresh,
}) => {
  const [query, setQuery] = useState('');
  const [openSearch, setOpenSearch] = useState(false);
  const [clock, setClock] = useState(() => getTehranClock());
  const [todayDate] = useState(() => getTehranShamsiDate());
  const inputRef = useRef<HTMLInputElement>(null);
  const { undoCount, maxHistory, canUndo, busy: undoBusy, entries: undoEntries, performUndo } = useUndo();

  const currentNav = NAV_ITEMS.find((n) => n.key === route) || NAV_ITEMS[0];

  useEffect(() => {
    const t = setInterval(() => setClock(getTehranClock()), 1000);
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        inputRef.current?.focus();
        setOpenSearch(true);
      }
      if (e.key === 'Escape') {
        setOpenSearch(false);
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      clearInterval(t);
      window.removeEventListener('keydown', onKey);
    };
  }, []);

  const nq = normFa(query);
  const hitMembers = nq
    ? members
        .map((m) => ({ member: m, match: fuzzyMatchMember(query, m) }))
        .filter((x): x is { member: Member; match: NonNullable<typeof x.match> } => x.match !== null)
        .sort((a, b) => b.match.score - a.match.score || a.member.id - b.member.id)
        .slice(0, 6)
    : [];
  const hitLockers = nq
    ? lockers
        .filter(
          (l) =>
            String(l.number) === nq ||
            normFa(l.memberName || '').includes(nq) ||
            normFa(l.reservedOwner || '').includes(nq)
        )
        .slice(0, 4)
    : [];

  return (
    <header className="sticky top-0 z-30 border-b border-club-border bg-club-surface/92 backdrop-blur-md">
      <div className="max-w-[1800px] mx-auto h-[58px] px-4 flex items-center justify-between gap-3">
        {/* Right: Hamburger Drawer Trigger + Clean Hardware Brand Identity */}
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
            className="flex items-center gap-2.5 text-right"
          >
            <div className="w-8 h-8 rounded-lg bg-[#0b0d12] border border-white/15 flex items-center justify-center shrink-0">
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-5 h-5 object-contain" />
            </div>
            <div className="hidden sm:flex items-center gap-2">
              <span className="font-black text-[13px] tracking-tight">{clubTitle || 'ALPHA FITNESS GYM'}</span>
              <span className="text-club-borderStrong">/</span>
              <span className="text-[12px] font-bold text-club-primary">{currentNav.label}</span>
            </div>
          </button>
        </div>

        {/* Center: Instant Member / Locker Command Search */}
        <div className="relative flex-1 max-w-[430px]">
          <div className="hw-recessed flex items-center gap-2 px-3 h-9 rounded-xl focus-within:border-club-primary/60 transition-colors">
            <Search className="w-3.5 h-3.5 text-club-muted shrink-0" />
            <input
              ref={inputRef}
              value={query}
              onFocus={() => setOpenSearch(true)}
              onBlur={() => setTimeout(() => setOpenSearch(false), 180)}
              onChange={(e) => {
                setQuery(e.target.value);
                setOpenSearch(true);
              }}
              placeholder="جست‌وجوی سریع عضو، موبایل یا شماره..."
              className="w-full bg-transparent text-[12px] text-club-text placeholder:text-club-muted outline-none"
            />
            <kbd
              dir="ltr"
              className="hidden sm:inline-block text-[10px] px-1.5 py-0.5 rounded bg-club-surface border border-club-border text-club-muted font-mono shrink-0"
            >
              Ctrl+K
            </kbd>
          </div>

          {openSearch && nq && (
            <div className="absolute top-full mt-2 right-0 left-0 hw-panel p-2 z-50">
              {hitMembers.length === 0 && hitLockers.length === 0 ? (
                <div className="text-[12px] text-club-muted py-3 text-center">موردی یافت نشد</div>
              ) : (
                <div className="flex flex-col gap-1">
                  {hitMembers.map(({ member: m, match }) => (
                    <button
                      key={`m-${m.id}`}
                      type="button"
                      onMouseDown={() => {
                        onJumpMember(m.id);
                        setQuery('');
                        setOpenSearch(false);
                      }}
                      className="w-full flex items-center justify-between px-3 py-2 rounded-xl hover:bg-club-surface2 text-[12px] transition-colors"
                    >
                      <span className="font-extrabold inline-flex items-center gap-1.5 min-w-0">
                        <span className="truncate">{m.fullName}</span>
                        {match.type === 'fuzzy' && (
                          <span className="px-1.5 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-300 text-[9.5px] font-bold shrink-0 tnum">
                            تقریبی {faNum(match.score)}٪
                          </span>
                        )}
                      </span>
                      <span className="text-club-muted tnum text-[11px] shrink-0">
                        کد {faNum(m.id)} • {m.phone}
                      </span>
                    </button>
                  ))}
                  {hitLockers.map((l) => (
                    <button
                      key={`l-${l.number}`}
                      type="button"
                      onMouseDown={() => {
                        onJumpLocker(l.number);
                        setQuery('');
                        setOpenSearch(false);
                      }}
                      className="w-full flex items-center justify-between px-3 py-2 rounded-xl hover:bg-club-surface2 text-[12px] transition-colors"
                    >
                      <span className="font-extrabold text-club-primary tnum">
                        شماره {faNum(l.number)}
                      </span>
                      <span className="text-club-muted text-[11px]">
                        {l.memberName || l.reservedOwner || 'آزاد'}
                      </span>
                    </button>
                  ))}
                </div>
              )}
            </div>
          )}
        </div>

        {/* Left: Live Status Indicator, New Member & Theme */}
        <div className="flex items-center gap-2 shrink-0">
          <div className="hidden xl:flex items-center gap-2 px-3 h-9 rounded-xl bg-club-recessed border border-club-border text-[11px] font-bold text-club-muted tnum">
            <span className="w-2 h-2 rounded-full bg-emerald-400 shadow-[0_0_8px_#34d399]" />
            <span>{todayDate}</span>
            <span className="text-club-borderStrong">•</span>
            <span className="text-club-text font-extrabold">{clock}</span>
          </div>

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
            className={`relative h-9 px-2.5 rounded-xl border text-[11px] font-extrabold inline-flex items-center gap-1.5 transition-colors ${
              canUndo && !undoBusy
                ? 'bg-club-surface2 border-club-primary/45 text-club-text hover:border-club-primary hover:bg-club-primary/10'
                : 'bg-club-recessed border-club-border text-club-muted opacity-65 cursor-not-allowed'
            }`}
          >
            <Undo2 className={`w-3.5 h-3.5 ${canUndo ? 'text-club-primary' : ''} ${undoBusy ? 'animate-pulse' : ''}`} />
            <span className="hidden md:inline">بازگردانی</span>
            <span
              data-undo-count
              className={`min-w-[18px] h-[18px] px-1 rounded-full text-[10px] font-black tnum inline-flex items-center justify-center ${
                canUndo
                  ? 'bg-club-primary text-slate-950'
                  : 'bg-club-surface2 text-club-muted border border-club-border'
              }`}
            >
              {faNum(undoCount)}
            </span>
          </button>

          {showNewMemberShortcut && (
            <button
              type="button"
              onClick={() => onNavigate('newmember')}
              className="hidden sm:inline-flex items-center gap-1.5 h-9 px-3 rounded-xl bg-club-primary/15 border border-club-primary/35 text-club-primary hover:bg-club-primary/25 text-[11.5px] font-extrabold transition-colors"
            >
              <UserPlus className="w-3.5 h-3.5" />
              <span>عضو جدید</span>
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
    </header>
  );
};
