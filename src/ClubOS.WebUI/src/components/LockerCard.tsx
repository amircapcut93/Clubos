import React from 'react';
import { Power, Unlock } from 'lucide-react';
import type { Locker } from '../types/clubos';
import { faNum } from '../api/client';
import { cn } from '../utils/cn';

interface LockerCardProps {
  locker: Locker;
  compact?: boolean;
  highlighted?: boolean;
  busy?: boolean;
  onOpenRelay: (num: number) => void;
  onToggleCheckin: (locker: Locker) => void;
  onToggleEnable: (num: number) => void;
  onSelectForCheckin?: (locker: Locker) => void;
}

const STATUS_LABELS: Record<Locker['status'], string> = {
  Available: 'آزاد',
  Occupied: 'پر',
  Overdue: 'معوق',
  Reserved: 'رزروی',
  Disabled: 'غیرفعال',
};

export const LockerCard: React.FC<LockerCardProps> = ({
  locker,
  compact,
  highlighted,
  busy,
  onOpenRelay,
  onToggleCheckin,
  onToggleEnable,
  onSelectForCheckin,
}) => {
  const status = STATUS_LABELS[locker.status] ? locker.status : 'Available';
  const isDisabled = status === 'Disabled';
  const isOccupied = status === 'Occupied' || status === 'Overdue';
  const person = locker.memberName || locker.reservedOwner || '';
  const hasEntry = isOccupied && locker.checkInTime && locker.checkInTime !== '—';

  const handleActionClick = () => {
    if (isOccupied || status === 'Reserved') {
      onToggleCheckin(locker);
    } else if (onSelectForCheckin) {
      onSelectForCheckin(locker);
    } else {
      onToggleCheckin(locker);
    }
  };

  return (
    <div
      data-locker-card={locker.number}
      data-locker-status={status}
      className={cn(
        `lk-anodized lk-anodized--${status}`,
        'flex flex-col justify-between select-none relative',
        compact ? 'p-2.5 gap-2' : 'p-3.5 gap-2.5',
        highlighted && 'ring-2 ring-white ring-offset-2 ring-offset-club-bg'
      )}
    >
      {/* Top Row: Oversized Numeric Identifier ONLY + Physical LED Status Bezel */}
      <div className="flex items-start justify-between gap-1.5 relative z-10">
        <span
          className={cn(
            'font-black leading-none tracking-tight tnum drop-shadow-sm',
            compact ? 'text-[26px]' : 'text-[34px]'
          )}
        >
          {faNum(locker.number)}
        </span>

        <span className="lk-led-bezel shrink-0">
          <i className={`lk-led-dot lk-led-dot--${status}`} aria-hidden="true" />
          <span className="text-[10px] font-extrabold tracking-tight leading-none">
            {STATUS_LABELS[status]}
          </span>
        </span>
      </div>

      {/* Middle: Sub-0.5s Occupant & Entry Telemetry */}
      <div className={cn('relative z-10 flex flex-col justify-center', compact ? 'min-h-[30px]' : 'min-h-[34px]')}>
        {person ? (
          <>
            <div className="text-[12px] font-extrabold truncate leading-snug text-white/95" title={person}>
              {status === 'Reserved' && !isOccupied ? `رزرو: ${person}` : person}
            </div>
            {hasEntry ? (
              <div className="text-[10.5px] font-bold tnum mt-0.5 text-white/75 flex items-center gap-1">
                <span>ورود</span>
                <span>{locker.checkInTime}</span>
              </div>
            ) : (
              <div className="text-[10px] font-semibold text-white/65 mt-0.5">
                {status === 'Reserved' ? 'اختصاصی عضو' : 'ثبت‌شده'}
              </div>
            )}
          </>
        ) : (
          <div className="text-[11px] font-semibold text-white/70">
            {isDisabled ? 'خارج از سرویس' : 'آماده تحویل'}
          </div>
        )}
      </div>

      {/* Bottom: Single-line Hardware Action Bar + Untouched Always-Available ⏻ Toggle */}
      <div className="flex items-center gap-1.5 relative z-10">
        <button
          type="button"
          disabled={busy}
          onClick={() => onOpenRelay(locker.number)}
          title={isDisabled ? 'باز کردن دستی قفل (حتی در حالت غیرفعال)' : 'ارسال پالس باز کردن قفل'}
          className="flex-1 h-[29px] px-2 rounded-[7px] border border-white/25 bg-white/15 hover:bg-white/25 active:scale-[0.97] text-[11px] font-extrabold whitespace-nowrap transition-all inline-flex items-center justify-center gap-1 disabled:opacity-35 disabled:cursor-not-allowed"
        >
          {!compact && <Unlock className="w-3 h-3 shrink-0 opacity-85" />}
          <span>باز کردن</span>
        </button>

        <button
          type="button"
          disabled={isDisabled || busy}
          onClick={handleActionClick}
          className="h-[29px] px-2.5 rounded-[7px] border border-white/15 bg-black/35 hover:bg-black/55 active:scale-[0.97] text-[11px] font-extrabold whitespace-nowrap transition-all disabled:opacity-35 disabled:cursor-not-allowed"
        >
          {isOccupied ? 'خروج' : status === 'Reserved' ? 'ورود' : 'تردد'}
        </button>

        <button
          type="button"
          data-power-toggle={locker.number}
          disabled={busy}
          onClick={() => onToggleEnable(locker.number)}
          title={isDisabled ? 'فعال‌سازی مجدد' : 'غیرفعال‌سازی'}
          aria-label={isDisabled ? 'فعال‌سازی' : 'غیرفعال‌سازی'}
          className={cn(
            'w-[29px] h-[29px] shrink-0 rounded-[7px] border flex items-center justify-center transition-all active:scale-[0.95]',
            isDisabled
              ? 'border-emerald-400/60 bg-emerald-500/20 text-emerald-300 hover:bg-emerald-500 hover:text-white'
              : 'border-amber-400/50 bg-black/40 text-amber-400 hover:bg-amber-500 hover:text-white'
          )}
        >
          <Power className="w-3.5 h-3.5" />
        </button>
      </div>
    </div>
  );
};
