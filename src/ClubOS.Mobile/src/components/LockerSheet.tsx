import { useEffect, useState } from 'react';
import { AlertTriangle, Ban, CheckCircle2, LogOut, Unlock, X } from 'lucide-react';
import type { LockerTileDto } from '../api/types';
import {
  fa,
  formatElapsed,
  formatTehranTime,
  lockerVisualLabel,
  normalizeLockerVisual,
} from '../utils/format';

interface LockerSheetProps {
  locker: LockerTileDto | null;
  busy: boolean;
  onClose: () => void;
  onOpen: (lockerNumber: number) => Promise<void>;
  onCheckout: (lockerNumber: number) => Promise<void>;
  onToggle: (lockerNumber: number, enabled: boolean, note: string) => Promise<void>;
}

export function LockerSheet({
  locker,
  busy,
  onClose,
  onOpen,
  onCheckout,
  onToggle,
}: LockerSheetProps) {
  const [note, setNote] = useState('');

  useEffect(() => {
    setNote('');
  }, [locker?.lockerNumber]);

  if (!locker) return null;

  const visual = normalizeLockerVisual(locker);
  const occupied = !!locker.assignedMemberName;
  const elapsed = formatElapsed(locker.enteredAtUtc);

  return (
    <div
      className="fixed inset-0 z-50 bg-black/65 backdrop-blur-[2px] flex items-end justify-center"
      onClick={onClose}
    >
      <div
        className="sheet-up w-full max-w-lg rounded-t-3xl bg-[var(--surface)] border-t border-[var(--line-2)] shadow-2xl p-4"
        style={{ paddingBottom: 'calc(var(--safe-bot) + 18px)' }}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="w-10 h-1 rounded-full bg-[var(--line-2)] mx-auto mb-3" />

        <div className="tac-chassis rounded-2xl p-3.5 mb-3.5 flex items-center justify-between">
          <div>
            <div className="flex items-center gap-2">
              <span className="text-2xl font-black text-white num">کمد {fa(locker.lockerNumber)}</span>
              <span className="text-[11px] font-bold px-2 py-0.5 rounded-full bg-white/10 text-orange-300">
                {lockerVisualLabel(visual)}
              </span>
            </div>
            <div className="text-[11.5px] text-slate-300 mt-1 ltr text-right">
              {locker.boardIp} • Relay #{locker.boardPortZeroBased + 1}
            </div>
          </div>
          <button
            type="button"
            onClick={onClose}
            aria-label="بستن"
            className="w-9 h-9 rounded-xl bg-white/10 text-slate-200 flex items-center justify-center"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {occupied && (
          <div className="tac-card rounded-2xl p-3 mb-3.5 space-y-1.5">
            <div className="flex items-center justify-between">
              <span className="text-xs text-[var(--ink-2)]">ورزشکار حاضر</span>
              <span className="font-extrabold text-sm">{locker.assignedMemberName}</span>
            </div>
            <div className="flex items-center justify-between text-xs">
              <span className="text-[var(--ink-2)]">ساعت ورود</span>
              <span className="font-bold num">{formatTehranTime(locker.enteredAtUtc)}</span>
            </div>
            <div className="flex items-center justify-between text-xs">
              <span className="text-[var(--ink-2)]">مدت حضور</span>
              <span className={`font-bold ${locker.isOverdue ? 'text-rose-500' : ''}`}>
                {elapsed.text}
                {locker.isOverdue ? ' (معوق!)' : ''}
              </span>
            </div>
          </div>
        )}

        {locker.reservedForMemberName && (
          <div className="rounded-xl px-3 py-2 mb-3.5 bg-blue-500/15 border border-blue-500/35 text-xs flex items-center justify-between">
            <span>کمد اختصاصی VIP</span>
            <span className="font-bold">{locker.reservedForMemberName}</span>
          </div>
        )}

        {locker.isOverdue && (
          <div className="rounded-xl px-3 py-2 mb-3.5 bg-amber-500/15 border border-amber-500/40 text-xs flex items-center gap-2 text-amber-500 font-bold">
            <AlertTriangle className="w-4 h-4 shrink-0" />
            <span>این کمد بیش از زمان مجاز در حالت اشغال بوده است.</span>
          </div>
        )}

        <div className="grid gap-2.5">
          <button
            type="button"
            disabled={busy || !locker.isEnabled}
            onClick={() => onOpen(locker.lockerNumber)}
            className="tac-btn tac-btn-pri w-full py-3.5 text-[15px]"
          >
            <Unlock className="w-5 h-5" />
            <span>{busy ? 'در حال ارسال فرمان رله...' : 'باز کردن قفل کمد'}</span>
          </button>

          {occupied && (
            <button
              type="button"
              disabled={busy}
              onClick={() => onCheckout(locker.lockerNumber)}
              className="tac-btn tac-btn-ok w-full py-3"
            >
              <LogOut className="w-4 h-4" />
              <span>ثبت خروج و آزادسازی کمد</span>
            </button>
          )}

          {!occupied && (
            <div className="pt-1 border-t border-[var(--line)] space-y-2">
              {locker.isEnabled && (
                <input
                  type="text"
                  value={note}
                  onChange={(e) => setNote(e.target.value)}
                  placeholder="علت غیرفعال‌سازی (اختیاری، مثلاً قفل خراب)"
                  className="tac-inp text-xs"
                />
              )}
              <button
                type="button"
                disabled={busy}
                onClick={() => onToggle(locker.lockerNumber, !locker.isEnabled, note)}
                className={`tac-btn w-full py-2.5 ${locker.isEnabled ? 'tac-btn-danger' : 'tac-btn-ok'}`}
              >
                {locker.isEnabled ? <Ban className="w-4 h-4" /> : <CheckCircle2 className="w-4 h-4" />}
                <span>{locker.isEnabled ? 'غیرفعال کردن موقت کمد' : 'فعال‌سازی مجدد کمد'}</span>
              </button>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
