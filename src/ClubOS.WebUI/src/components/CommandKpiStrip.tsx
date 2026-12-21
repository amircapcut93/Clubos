import React, { useEffect, useMemo, useRef, useState } from 'react';
import { Search, Sparkles } from 'lucide-react';
import type { Locker, Member } from '../types/clubos';
import { faNum, fetchSmartNextLocker, normFa } from '../api/client';
import { fuzzyMatchMember } from '../utils/fuzzySearch';

interface CommandKpiStripProps {
  members: Member[];
  lockers: Locker[];
  todayCheckins: number;
  onJumpMember: (id: number) => void;
  onJumpLocker: (num: number) => void;
  onNotify?: (text: string, kind?: 'ok' | 'err') => void;
}

export const CommandKpiStrip: React.FC<CommandKpiStripProps> = ({
  members,
  lockers,
  todayCheckins,
  onJumpMember,
  onJumpLocker,
  onNotify,
}) => {
  const [query, setQuery] = useState('');
  const [openSearch, setOpenSearch] = useState(false);
  const [smartBusy, setSmartBusy] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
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
    return () => window.removeEventListener('keydown', onKey);
  }, []);

  const stats = useMemo(() => {
    let available = 0;
    let occupied = 0;
    let overdue = 0;
    let reserved = 0;
    for (const l of lockers) {
      if (l.status === 'Available') available++;
      else if (l.status === 'Occupied') occupied++;
      else if (l.status === 'Overdue') {
        occupied++;
        overdue++;
      } else if (l.status === 'Reserved') reserved++;
    }
    return { available, occupied, overdue, reserved };
  }, [lockers]);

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

  const handleSmartNext = async () => {
    if (smartBusy) return;
    setSmartBusy(true);
    try {
      const res = await fetchSmartNextLocker();
      if (res.ok && res.recommendedLockerNumber) {
        onJumpLocker(res.recommendedLockerNumber);
        onNotify?.(
          `کمد پیشنهادی هوشمند با بیشترین فاصله از سایرین: شماره ${faNum(res.recommendedLockerNumber)}`,
          'ok'
        );
      } else {
        onNotify?.('در حال حاضر جایگاه آزاد برای پیشنهاد هوشمند وجود ندارد.', 'err');
      }
    } catch {
      onNotify?.('دریافت پیشنهاد هوشمند در دسترس نیست.', 'err');
    } finally {
      setSmartBusy(false);
    }
  };

  return (
    <div
      data-command-kpi-strip
      className="border-b border-club-border bg-club-surface2/80"
    >
      <div className="max-w-[1800px] mx-auto px-4 py-2 flex flex-wrap items-center justify-between gap-2.5">
        {/* Global Instant Fuzzy Search (Ctrl+K) */}
        <div className="relative flex-1 min-w-[230px] max-w-xl">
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
              placeholder="جست‌وجوی آنی نام عضو، موبایل، کد یا شماره کمد..."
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
            <div className="absolute top-full mt-1.5 start-0 end-0 v4-panel p-2 z-50 shadow-2xl">
              {hitMembers.length === 0 && hitLockers.length === 0 ? (
                <div className="text-[12px] text-club-muted py-3 text-center">نتیجه‌ای یافت نشد</div>
              ) : (
                <div className="flex flex-col gap-1">
                  {hitLockers.map((l) => (
                    <button
                      key={`l-${l.number}`}
                      type="button"
                      onMouseDown={() => {
                        onJumpLocker(l.number);
                        setQuery('');
                        setOpenSearch(false);
                      }}
                      className="w-full flex items-center justify-between px-3 py-2 rounded-xl hover:bg-club-surface2 text-[12px] transition-colors border-b border-club-border/60"
                    >
                      <span className="font-extrabold text-club-primary tnum">
                        شماره {faNum(l.number)}
                      </span>
                      <span className="text-club-muted text-[11px]">
                        {l.memberName || l.reservedOwner || 'آزاد'}
                      </span>
                    </button>
                  ))}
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
                          <span className="px-1.5 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-500 text-[9.5px] font-bold shrink-0 tnum">
                            تقریبی {faNum(match.score)}٪
                          </span>
                        )}
                      </span>
                      <span className="text-club-muted tnum text-[11px] shrink-0">
                        کد {faNum(m.id)} • {m.phone}
                      </span>
                    </button>
                  ))}
                </div>
              )}
            </div>
          )}
        </div>

        {/* Compact Live Metrics Strip */}
        <div className="flex flex-wrap items-center gap-1.5 text-[11.5px] tnum">
          <span className="px-2.5 py-1 rounded-lg bg-club-bg border border-club-border inline-flex items-center gap-1.5 font-bold">
            <span className="w-2 h-2 rounded-full bg-emerald-400" />
            <span className="text-club-muted">آزاد:</span>
            <strong className="text-club-ok">{faNum(stats.available)}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-club-bg border border-club-border inline-flex items-center gap-1.5 font-bold">
            <span className="w-2 h-2 rounded-full bg-rose-500" />
            <span className="text-club-muted">پر:</span>
            <strong className="text-club-danger">{faNum(stats.occupied)}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-club-bg border border-club-border inline-flex items-center gap-1.5 font-bold">
            <span className="w-2 h-2 rounded-full bg-orange-400" />
            <span className="text-club-muted">معوق:</span>
            <strong className="text-club-warning">{faNum(stats.overdue)}</strong>
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-club-bg border border-club-border inline-flex items-center gap-1.5 font-bold">
            <span className="w-2 h-2 rounded-full bg-amber-400" />
            <span className="text-club-muted">رزروی:</span>
            <strong className="text-amber-500">{faNum(stats.reserved)}</strong>
          </span>
          <span className="hidden sm:inline-flex px-2.5 py-1 rounded-lg bg-club-bg border border-club-border items-center gap-1.5 font-bold">
            <span className="text-club-muted">تردد امروز:</span>
            <strong className="text-club-primary">{faNum(todayCheckins)}</strong>
          </span>
          <button
            type="button"
            data-smart-next-btn
            disabled={smartBusy || stats.available === 0}
            onClick={handleSmartNext}
            title="پیشنهاد هوشمند با بیشترین فاصله از کمدهای پر"
            className="px-2.5 py-1 rounded-lg bg-club-primary/14 border border-club-primary/35 text-club-primary hover:bg-club-primary/22 text-[11px] font-extrabold inline-flex items-center gap-1 transition-colors disabled:opacity-45"
          >
            <Sparkles className="w-3.5 h-3.5" />
            <span>کمد هوشمند</span>
          </button>
        </div>
      </div>
    </div>
  );
};
