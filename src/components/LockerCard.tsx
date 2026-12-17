import React from 'react';
import { Power } from 'lucide-react';
import type { Locker } from '../types/clubos';
import { faNum } from '../api/client';

interface LockerCardProps {
  locker: Locker;
  compact?: boolean;
  highlighted?: boolean;
  onOpenRelay: (num: number) => void;
  onToggleCheckin: (locker: Locker) => void;
  onToggleEnable: (num: number) => void;
}

const CARD_THEMES = {
  Available: {
    label: 'آزاد',
    card: 'bg-emerald-500/[0.12] border-emerald-500/30 hover:border-emerald-500/65',
    fgVar: 'var(--lk-ok-fg)',
    pillVar: 'var(--lk-ok-pill)',
    pillBg: 'bg-emerald-500/20',
    openBtn: 'bg-emerald-500/20 border-emerald-500/35 hover:bg-emerald-600 hover:text-white',
  },
  Occupied: {
    label: 'پر',
    card: 'bg-rose-500/[0.14] border-rose-500/35 hover:border-rose-500/70',
    fgVar: 'var(--lk-occ-fg)',
    pillVar: 'var(--lk-occ-pill)',
    pillBg: 'bg-rose-500/20',
    openBtn: 'bg-rose-500/20 border-rose-500/35 hover:bg-rose-600 hover:text-white',
  },
  Overdue: {
    label: 'معوق',
    card: 'bg-rose-600/[0.22] border-rose-500/65 hover:border-rose-500',
    fgVar: 'var(--lk-occ-fg)',
    pillVar: '#ffffff',
    pillBg: 'bg-rose-600 animate-pulse',
    openBtn: 'bg-rose-500/25 border-rose-500/45 hover:bg-rose-600 hover:text-white',
  },
  Reserved: {
    label: 'رزروی',
    card: 'bg-amber-500/[0.16] border-amber-500/40 hover:border-amber-500/75',
    fgVar: 'var(--lk-res-fg)',
    pillVar: 'var(--lk-res-pill)',
    pillBg: 'bg-amber-500/25',
    openBtn: 'bg-amber-500/20 border-amber-500/40 hover:bg-amber-600 hover:text-white',
  },
  Disabled: {
    label: 'غیرفعال',
    card: 'bg-zinc-500/[0.10] border-zinc-400/40 border-dashed opacity-65',
    fgVar: 'var(--club-muted)',
    pillVar: 'var(--club-muted)',
    pillBg: 'bg-zinc-500/20',
    openBtn: 'bg-zinc-500/10 border-zinc-400/25',
  },
};

export const LockerCard: React.FC<LockerCardProps> = ({
  locker, compact, highlighted, onOpenRelay, onToggleCheckin, onToggleEnable
}) => {
  const t = CARD_THEMES[locker.status] || CARD_THEMES.Available;
  const isDisabled = locker.status === 'Disabled';
  const person = locker.memberName || locker.reservedOwner || '';
  const hasEntry = (locker.status === 'Occupied' || locker.status === 'Overdue') && locker.checkInTime && locker.checkInTime !== '—';

  return (
    <div
      className={`rounded-2xl border ${t.card} ${
        highlighted ? 'ring-2 ring-club-primary' : ''
      } transition-all flex flex-col justify-between ${
        compact ? 'p-2.5 gap-2' : 'p-3.5 gap-2.5'
      }`}
    >
      {/* Top: Oversized Locker Number ONLY + Status Pill */}
      <div className="flex items-start justify-between gap-2">
        <div
          style={{ color: t.fgVar }}
          className={`font-black leading-none tracking-tight tnum ${compact ? 'text-[24px]' : 'text-[30px]'}`}
        >
          {faNum(locker.number)}
        </div>
        <span
          style={{ color: t.pillVar }}
          className={`text-[10.5px] px-2 py-0.5 rounded-full font-extrabold shrink-0 ${t.pillBg}`}
        >
          {t.label}
        </span>
      </div>

      {/* Minimalist Middle */}
      <div className="min-h-[34px] flex flex-col justify-center">
        {person ? (
          <>
            <div className="text-[12.5px] font-extrabold text-club-text truncate leading-snug">{person}</div>
            {hasEntry && (
              <div className="text-[10.5px] text-club-muted font-bold tnum mt-0.5">ورود {locker.checkInTime}</div>
            )}
          </>
        ) : (
          <div className="text-[11.5px] text-club-muted/75 font-semibold">
            {isDisabled ? 'خارج از سرویس' : '—'}
          </div>
        )}
      </div>

      {/* Crisp 1-Line Actions + UNTOUCHED ⏻ Enable/Disable button */}
      <div className="flex items-center gap-1.5">
        <button
          disabled={isDisabled}
          onClick={() => onOpenRelay(locker.number)}
          style={{ color: t.pillVar === '#ffffff' ? t.fgVar : t.pillVar }}
          className={`flex-1 py-1.5 px-2 rounded-xl border text-[11.5px] font-extrabold whitespace-nowrap transition-colors disabled:opacity-40 ${t.openBtn}`}
        >
          باز کردن
        </button>
        <button
          disabled={isDisabled}
          onClick={() => onToggleCheckin(locker)}
          className="px-2.5 py-1.5 rounded-xl text-[11px] font-extrabold bg-club-surface/85 border border-club-border text-club-text hover:bg-club-surface whitespace-nowrap disabled:opacity-40 transition-colors"
        >
          {locker.status === 'Occupied' || locker.status === 'Overdue'
            ? 'خروج'
            : locker.status === 'Reserved'
            ? 'ورود'
            : 'تردد'}
        </button>
        <button
          onClick={() => onToggleEnable(locker.number)}
          title={isDisabled ? 'فعال‌سازی کمد' : 'غیرفعال‌سازی کمد'}
          aria-label="فعال یا غیرفعال کردن کمد"
          className="w-8 h-8 shrink-0 rounded-xl border border-amber-500/45 bg-club-surface/80 text-amber-500 hover:bg-amber-500 hover:text-white flex items-center justify-center transition-colors"
        >
          <Power className="w-3.5 h-3.5" />
        </button>
      </div>
    </div>
  );
};
