import { AlertTriangle, Clock, LogOut, Unlock } from 'lucide-react';
import type { AttendanceItem } from '../api/types';
import { fa, formatElapsed, formatTehranTime } from '../utils/format';

interface AttendancesPageProps {
  items: AttendanceItem[];
  busyLocker: number | null;
  onOpenLocker: (lockerNumber: number) => Promise<void>;
  onCheckoutLocker: (lockerNumber: number) => Promise<void>;
}

export function AttendancesPage({
  items,
  busyLocker,
  onOpenLocker,
  onCheckoutLocker,
}: AttendancesPageProps) {
  const overdueCount = items.filter((i) => i.isOverdue).length;

  return (
    <div className="space-y-3">
      <div className="tac-chassis rounded-2xl p-3.5 flex items-center justify-between">
        <div>
          <div className="text-xs text-slate-400 font-bold">حاضرین فعلی در سالن</div>
          <div className="text-2xl font-black text-white mt-0.5 num">{fa(items.length)} نفر</div>
        </div>
        {overdueCount > 0 ? (
          <div className="px-3 py-1.5 rounded-xl bg-rose-500/20 border border-rose-500/40 text-rose-300 text-xs font-extrabold inline-flex items-center gap-1.5">
            <AlertTriangle className="w-4 h-4" />
            {fa(overdueCount)} معوق
          </div>
        ) : (
          <div className="px-3 py-1.5 rounded-xl bg-emerald-500/20 border border-emerald-500/35 text-emerald-300 text-xs font-bold">
            همه در محدوده مجاز
          </div>
        )}
      </div>

      {items.length === 0 ? (
        <div className="tac-card rounded-2xl p-10 text-center text-sm text-[var(--ink-2)]">
          در حال حاضر ورزشکاری داخل سالن ثبت نشده است.
        </div>
      ) : (
        <div className="space-y-2.5">
          {items.map((item) => {
            const elapsed = formatElapsed(item.enteredAtUtc);
            const pct = Math.min(100, Math.round((elapsed.minutes / 180) * 100));
            const isBusy = busyLocker === item.lockerNumber;

            return (
              <div
                key={item.lockerNumber}
                className={`tac-card rounded-2xl p-3.5 space-y-2.5 ${
                  item.isOverdue ? 'border-rose-500/60' : ''
                }`}
              >
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <div className="font-extrabold text-[14.5px] truncate">{item.memberName}</div>
                    <div className="flex items-center gap-2 text-xs text-[var(--ink-2)] mt-1">
                      <span className="inline-flex items-center gap-1 num">
                        <Clock className="w-3.5 h-3.5 text-orange-500" />
                        ورود {formatTehranTime(item.enteredAtUtc)}
                      </span>
                      <span>•</span>
                      <span className={item.isOverdue ? 'text-rose-500 font-extrabold' : ''}>
                        {elapsed.text}
                      </span>
                    </div>
                  </div>
                  <div
                    className={`px-2.5 py-1 rounded-xl font-black text-sm num shrink-0 ${
                      item.isOverdue
                        ? 'bg-rose-600 text-white'
                        : 'bg-orange-500/15 text-orange-500 border border-orange-500/35'
                    }`}
                  >
                    کمد {fa(item.lockerNumber)}
                  </div>
                </div>

                {/* Duration LED bar */}
                <div className="h-1.5 rounded-full bg-[var(--surface-2)] overflow-hidden">
                  <div
                    className={`h-full rounded-full ${
                      item.isOverdue
                        ? 'bg-rose-500'
                        : pct > 70
                          ? 'bg-amber-500'
                          : 'bg-emerald-500'
                    }`}
                    style={{ width: `${Math.max(8, pct)}%` }}
                  />
                </div>

                <div className="grid grid-cols-2 gap-2 pt-0.5">
                  <button
                    type="button"
                    disabled={isBusy}
                    onClick={() => onOpenLocker(item.lockerNumber)}
                    className="tac-btn tac-btn-pri py-2 text-xs"
                  >
                    <Unlock className="w-3.5 h-3.5" />
                    <span>باز کردن کمد</span>
                  </button>
                  <button
                    type="button"
                    disabled={isBusy}
                    onClick={() => onCheckoutLocker(item.lockerNumber)}
                    className="tac-btn py-2 text-xs"
                  >
                    <LogOut className="w-3.5 h-3.5" />
                    <span>خروج و آزادسازی</span>
                  </button>
                </div>
              </div>
            );
          })}
        </div>
      )}
    </div>
  );
}
