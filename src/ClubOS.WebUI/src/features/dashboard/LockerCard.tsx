import React from 'react';
import { Power } from 'lucide-react';
import type { Locker } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';

interface LockerCardProps {
  locker: Locker;
  compact?: boolean;
  highlighted?: boolean;
  onOpenRelay: (num: number) => void;
  onToggleCheckin: (locker: Locker) => void;
  onToggleEnable: (num: number) => void;
}

const STATUS_LABELS: Record<Locker['status'], string> = {
  Available: 'آزاد',
  Occupied: 'پر',
  Overdue: 'معوق',
  Reserved: 'رزروی',
  Disabled: 'غیرفعال',
};

export const LockerCard: React.FC<LockerCardProps> = ({
  locker, compact, highlighted, onOpenRelay, onToggleCheckin, onToggleEnable
}) => {
  const status = STATUS_LABELS[locker.status] ? locker.status : 'Available';
  const isDisabled = status === 'Disabled';
  const person = locker.memberName || locker.reservedOwner || '';
  const hasEntry =
    (status === 'Occupied' || status === 'Overdue') &&
    locker.checkInTime &&
    locker.checkInTime !== '—';

  return (
    <div
      className={`lk-anodized lk-anodized--${status} ${
        highlighted ? 'ring-2 ring-club-primary ring-offset-2 ring-offset-club-bg' : ''
      } flex flex-col justify-between select-none ${
        compact ? 'p-2.5 gap-2' : 'p-3.5 gap-2.5'
      }`}
    >
      {/* Top: Oversized Locker Number ONLY + Hardware LED Status Indicator */}
      <div className="flex items-start justify-between gap-2">
        <div
          className={`font-black leading-none tracking-tight tnum ${
            compact ? 'text-[26px]' : 'text-[34px]'
          }`}
        >
          {faNum(locker.number)}
        </div>
        <span
          className={`inline-flex items-center gap-1.5 text-[10.5px] font-extrabold shrink-0 pt-0.5 ${
            status === 'Overdue' ? 'animate-pulse' : ''
          }`}
        >
          <i className={`lk-anodized-led lk-anodized-led--${status}`} aria-hidden="true" />
          <span>{STATUS_LABELS[status]}</span>
        </span>
      </div>

      {/* Minimalist Middle */}
      <div className="min-h-[34px] flex flex-col justify-center">
        {person ? (
          <>
            <div className="text-[12.5px] font-extrabold truncate leading-snug text-white/95">
              {person}
            </div>
            {hasEntry && (
              <div className="text-[10.5px] font-bold tnum mt-0.5 text-white/75">
                ورود {locker.checkInTime}
              </div>
            )}
          </>
        ) : (
          <div className="text-[11px] font-semibold opacity-70">
            {isDisabled ? 'خارج از سرویس' : 'آماده تحویل'}
          </div>
        )}
      </div>

      {/* Crisp Hardware Actions + UNTOUCHED ⏻ Enable/Disable button */}
      <div className="flex items-center gap-1.5">
        <button
          disabled={isDisabled}
          onClick={() => onOpenRelay(locker.number)}
          className="flex-1 h-[30px] px-2 rounded-[7px] border border-white/25 bg-white/15 hover:bg-white/25 text-[11.5px] font-extrabold whitespace-nowrap transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
        >
          باز کردن
        </button>
        <button
          disabled={isDisabled}
          onClick={() => onToggleCheckin(locker)}
          className="h-[30px] px-2.5 rounded-[7px] border border-white/15 bg-black/35 hover:bg-black/50 text-[11px] font-extrabold whitespace-nowrap transition-colors disabled:opacity-40 disabled:cursor-not-allowed"
        >
          {status === 'Occupied' || status === 'Overdue'
            ? 'خروج'
            : status === 'Reserved'
            ? 'ورود'
            : 'تردد'}
        </button>
        <button
          onClick={() => onToggleEnable(locker.number)}
          title={isDisabled ? 'فعال‌سازی کمد' : 'غیرفعال‌سازی کمد'}
          aria-label="فعال یا غیرفعال کردن کمد"
          className="w-[30px] h-[30px] shrink-0 rounded-[7px] border border-amber-400/50 bg-black/40 text-amber-400 hover:bg-amber-500 hover:text-white flex items-center justify-center transition-colors"
        >
          <Power className="w-3.5 h-3.5" />
        </button>
      </div>
    </div>
  );
};
