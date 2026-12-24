import { useEffect } from 'react';
import { BellRing, CheckCircle2, ShieldAlert, Unlock } from 'lucide-react';
import type { MobileLiveEvent } from '../api/types';

interface LiveToastProps {
  event: MobileLiveEvent | null;
  onDismiss: () => void;
  onClick: (evt: MobileLiveEvent) => void;
}

export function LiveToast({ event, onDismiss, onClick }: LiveToastProps) {
  useEffect(() => {
    if (!event) return;
    const ms = Math.max(1800, Math.min(event.autoDismissMs || 3000, 6000));
    const timer = setTimeout(onDismiss, ms);
    return () => clearTimeout(timer);
  }, [event, onDismiss]);

  if (!event) return null;

  const isDenied = event.type === 'checkin_denied';
  const isOpen = event.type === 'locker_opened';
  const isCheckin = event.type === 'checkin' || event.type === 'member_checkin';

  return (
    <div
      className="fixed inset-x-3 z-50 pointer-events-none"
      style={{ top: 'calc(var(--safe-top) + 66px)' }}
    >
      <button
        type="button"
        onClick={() => onClick(event)}
        className={`toast-in pointer-events-auto w-full text-right rounded-2xl p-3 flex items-center gap-3 shadow-2xl border backdrop-blur-md transition active:scale-[0.98] ${
          isDenied
            ? 'bg-rose-950/95 border-rose-500/60 text-rose-50'
            : isOpen
              ? 'bg-slate-900/95 border-orange-500/60 text-white'
              : 'bg-slate-900/95 border-emerald-500/60 text-white'
        }`}
      >
        <div
          className={`w-10 h-10 rounded-xl flex items-center justify-center shrink-0 ${
            isDenied
              ? 'bg-rose-500/25 text-rose-300'
              : isOpen
                ? 'bg-orange-500/25 text-orange-300'
                : 'bg-emerald-500/25 text-emerald-300'
          }`}
        >
          {isDenied ? (
            <ShieldAlert className="w-5 h-5" />
          ) : isOpen ? (
            <Unlock className="w-5 h-5" />
          ) : isCheckin ? (
            <CheckCircle2 className="w-5 h-5" />
          ) : (
            <BellRing className="w-5 h-5" />
          )}
        </div>
        <div className="min-w-0 flex-1">
          <div className="font-extrabold text-[13px] truncate">{event.title}</div>
          <div className="text-[11.5px] opacity-85 truncate mt-0.5">{event.message}</div>
        </div>
        <span className="text-[10.5px] font-bold px-2 py-1 rounded-lg bg-white/10 shrink-0">
          مشاهده
        </span>
      </button>
    </div>
  );
}
