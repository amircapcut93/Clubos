import type { LockerTileDto } from '../api/types';
import { fa, normalizeLockerVisual } from '../utils/format';

interface LockerCard3DProps {
  locker: LockerTileDto;
  isOpening?: boolean;
  highlighted?: boolean;
  onSelect: (locker: LockerTileDto) => void;
}

export function LockerCard3D({ locker, isOpening, highlighted, onSelect }: LockerCard3DProps) {
  const visual = normalizeLockerVisual(locker);
  const led =
    visual === 'free'
      ? 'led-green'
      : visual === 'busy'
        ? 'led-orange'
        : visual === 'late'
          ? 'led-amber'
          : visual === 'vip'
            ? 'led-blue'
            : 'led-off';

  const owner = locker.assignedMemberName || locker.reservedForMemberName || '';
  const sub =
    visual === 'off'
      ? 'غیرفعال'
      : visual === 'late'
        ? owner || 'معوق'
        : visual === 'busy'
          ? owner || 'پر'
          : visual === 'vip'
            ? owner || 'VIP'
            : 'آزاد';

  return (
    <button
      type="button"
      onClick={() => onSelect(locker)}
      data-locker={locker.lockerNumber}
      className={`locker-3d st-${visual} ${isOpening ? 'is-opening' : ''} ${
        highlighted ? 'ring-2 ring-orange-400 ring-offset-2 ring-offset-[var(--bg)]' : ''
      }`}
    >
      <div className="flex items-center justify-between w-full pl-1.5">
        <span className="font-black text-[16px] leading-none num">{fa(locker.lockerNumber)}</span>
        <span className={`led ${led}`} />
      </div>
      <div className="w-full pl-2 mt-1.5">
        <div
          className={`text-[11px] font-bold truncate ${
            visual === 'free' || visual === 'off' ? 'text-[var(--ink-2)]' : 'text-white/95'
          }`}
        >
          {sub}
        </div>
      </div>
    </button>
  );
}
