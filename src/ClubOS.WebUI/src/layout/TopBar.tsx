import React, { useEffect, useRef, useState } from 'react';
import { Menu, Search, Sun, Moon, ChevronDown, ShieldCheck, ShieldX, Clock } from 'lucide-react';
import type { Locker, Member, RouteKey } from '@shared/types/clubos';
import { NAV_ITEMS } from './SidebarDrawer';
import { faNum, normFa } from '@shared/lib/persian';

interface TopBarProps {
  route: RouteKey;
  members: Member[];
  lockers: Locker[];
  isDark: boolean;
  onOpenMenu: () => void;
  onToggleTheme: () => void;
  onJumpMember: (id: number) => void;
  onJumpLocker: (num: number) => void;
  onTestPopup: (mode: 'allowed' | 'blocked') => void;
  onNavigate: (r: RouteKey) => void;
}

export const TopBar: React.FC<TopBarProps> = ({
  route, members, lockers, isDark, onOpenMenu, onToggleTheme, onJumpMember, onJumpLocker, onTestPopup, onNavigate
}) => {
  const [query, setQuery] = useState('');
  const [openSearch, setOpenSearch] = useState(false);
  const [openTest, setOpenTest] = useState(false);
  const [clock, setClock] = useState(() => new Date().toLocaleTimeString('fa-IR', { hour12: false }));
  const inputRef = useRef<HTMLInputElement>(null);

  const currentNav = NAV_ITEMS.find((n) => n.key === route) || NAV_ITEMS[0];

  useEffect(() => {
    const t = setInterval(() => setClock(new Date().toLocaleTimeString('fa-IR', { hour12: false })), 1000);
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        inputRef.current?.focus();
        setOpenSearch(true);
      }
      if (e.key === 'Escape') { setOpenSearch(false); setOpenTest(false); }
    };
    window.addEventListener('keydown', onKey);
    return () => { clearInterval(t); window.removeEventListener('keydown', onKey); };
  }, []);

  const nq = normFa(query);
  const hitMembers = nq
    ? members.filter((m) => normFa(m.fullName).includes(nq) || normFa(m.phone).includes(nq) || String(m.id).includes(nq)).slice(0, 4)
    : [];
  const hitLockers = nq
    ? lockers.filter((l) => String(l.number) === nq || normFa(l.memberName || '').includes(nq)).slice(0, 4)
    : [];

  return (
    <div className="px-5 pt-4 pb-1 sticky top-0 z-30">
      <header className="max-w-[1640px] mx-auto h-[62px] px-4 rounded-2xl bg-club-surface/90 backdrop-blur-xl border border-club-border shadow-sm flex items-center justify-between gap-4">
        {/* Right: Hamburger + Architectural Brand Badge */}
        <div className="flex items-center gap-3 shrink-0">
          <button
            id="hamburgerBtn"
            onClick={onOpenMenu}
            aria-label="باز کردن منو"
            className="w-10 h-10 rounded-xl bg-club-text text-club-surface hover:opacity-90 flex items-center justify-center transition-all shadow-sm"
          >
            <Menu className="w-5 h-5" />
          </button>

          <button onClick={() => onNavigate('dashboard')} className="flex items-center gap-2.5">
            <div className="w-9 h-9 rounded-xl bg-[#121215] flex items-center justify-center shadow-sm">
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-5 h-5 object-contain" />
            </div>
            <div className="text-right hidden md:block">
              <div className="font-black text-[13px] tracking-tight leading-tight">ALPHA FITNESS GYM</div>
              <div className="text-[11px] font-bold text-club-primary leading-tight">{currentNav.label}</div>
            </div>
          </button>
        </div>

        {/* Center: Recessed Stone Ctrl+K Search */}
        <div className="relative flex-1 max-w-[440px]">
          <div className="flex items-center gap-2 px-3.5 py-2 rounded-full bg-club-bg border border-club-border focus-within:border-club-primary/50 focus-within:bg-club-surface transition-all">
            <Search className="w-4 h-4 text-club-muted shrink-0" />
            <input
              ref={inputRef}
              value={query}
              onFocus={() => setOpenSearch(true)}
              onBlur={() => setTimeout(() => setOpenSearch(false), 180)}
              onChange={(e) => { setQuery(e.target.value); setOpenSearch(true); }}
              placeholder="جست‌وجوی سریع عضو، موبایل یا شماره کمد..."
              className="w-full bg-transparent text-[12.5px] text-club-text placeholder:text-club-muted outline-none"
            />
            <kbd className="text-[10px] px-2 py-0.5 rounded-full bg-club-surface border border-club-border text-club-muted font-mono shrink-0">
              Ctrl+K
            </kbd>
          </div>

          {openSearch && nq && (
            <div className="absolute top-full mt-2 right-0 left-0 club-card p-2 z-50">
              {hitMembers.length === 0 && hitLockers.length === 0 ? (
                <div className="text-[12px] text-club-muted p-2 text-center">موردی پیدا نشد</div>
              ) : (
                <div className="flex flex-col gap-1">
                  {hitMembers.map((m) => (
                    <button
                      key={m.id}
                      onMouseDown={() => { onJumpMember(m.id); setQuery(''); setOpenSearch(false); }}
                      className="w-full flex items-center justify-between px-3 py-2 rounded-xl hover:bg-club-bg text-[12px]"
                    >
                      <span className="font-bold">{m.fullName}</span>
                      <span className="text-club-muted tnum">عضو {faNum(m.id)} • {m.phone}</span>
                    </button>
                  ))}
                  {hitLockers.map((l) => (
                    <button
                      key={l.number}
                      onMouseDown={() => { onJumpLocker(l.number); setQuery(''); setOpenSearch(false); }}
                      className="w-full flex items-center justify-between px-3 py-2 rounded-xl hover:bg-club-bg text-[12px]"
                    >
                      <span className="font-bold text-club-primary">کمد {faNum(l.number)}</span>
                      <span className="text-club-muted">{l.memberName || 'آزاد'}</span>
                    </button>
                  ))}
                </div>
              )}
            </div>
          )}
        </div>

        {/* Left: Minimalist Clock, Test Dropdown, Theme Switch */}
        <div className="flex items-center gap-2 shrink-0">
          <div className="hidden lg:flex items-center gap-1.5 px-3 py-1.5 rounded-full bg-club-bg border border-club-border text-[11.5px] font-bold text-club-muted tnum">
            <Clock className="w-3.5 h-3.5 text-club-primary" />
            <span>پنج‌شنبه ۲۶ آذر ۱۴۰۵ • {clock}</span>
          </div>

          <div className="relative">
            <button
              onClick={() => setOpenTest((v) => !v)}
              className="flex items-center gap-1 px-3 py-1.5 rounded-full bg-club-bg border border-club-border text-[12px] font-bold hover:border-club-primary/50 transition-colors"
            >
              <span>ابزار تست</span>
              <ChevronDown className="w-3.5 h-3.5 text-club-muted" />
            </button>
            {openTest && (
              <div className="absolute left-0 top-full mt-2 w-44 club-card p-1.5 z-50 flex flex-col gap-1">
                <button
                  onClick={() => { onTestPopup('allowed'); setOpenTest(false); }}
                  className="flex items-center gap-2 px-3 py-2 rounded-xl hover:bg-emerald-500/10 text-emerald-600 text-[12px] font-bold"
                >
                  <ShieldCheck className="w-4 h-4" />
                  <span>تست ورود مجاز</span>
                </button>
                <button
                  onClick={() => { onTestPopup('blocked'); setOpenTest(false); }}
                  className="flex items-center gap-2 px-3 py-2 rounded-xl hover:bg-rose-500/10 text-rose-600 text-[12px] font-bold"
                >
                  <ShieldX className="w-4 h-4" />
                  <span>تست ورود منقضی</span>
                </button>
              </div>
            )}
          </div>

          <button
            onClick={onToggleTheme}
            className="flex items-center gap-1.5 px-3 py-1.5 rounded-full bg-club-bg border border-club-border text-[12px] font-bold hover:border-club-primary/50 transition-colors"
          >
            {isDark ? <Sun className="w-3.5 h-3.5 text-amber-500" /> : <Moon className="w-3.5 h-3.5 text-indigo-600" />}
            <span className="hidden sm:inline">{isDark ? 'روز' : 'شب'}</span>
          </button>
        </div>
      </header>
    </div>
  );
};
