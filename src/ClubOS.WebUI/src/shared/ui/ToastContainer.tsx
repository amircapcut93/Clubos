import React from 'react';
import { CheckCircle2, AlertTriangle, Info, XCircle, X } from 'lucide-react';

export type ToastTone = 'info' | 'success' | 'warning' | 'error';

export interface ToastItem {
  id: string;
  message: string;
  tone: ToastTone;
  onClick?: () => void;
}

interface Props {
  toasts: ToastItem[];
  onDismiss: (id: string) => void;
}

const TONE_STYLE: Record<ToastTone, { border: string; icon: React.ReactNode }> = {
  info: {
    border: 'border-club-primary/45',
    icon: <Info className="w-4 h-4 text-club-primary shrink-0" />,
  },
  success: {
    border: 'border-emerald-500/45',
    icon: <CheckCircle2 className="w-4 h-4 text-emerald-500 shrink-0" />,
  },
  warning: {
    border: 'border-amber-500/45',
    icon: <AlertTriangle className="w-4 h-4 text-amber-500 shrink-0" />,
  },
  error: {
    border: 'border-rose-500/50',
    icon: <XCircle className="w-4 h-4 text-rose-500 shrink-0" />,
  },
};

/**
 * کادر نوتیفیکیشن لحظه‌ای کوچک و قابل کلیک با محو خودکار ۳ ثانیه‌ای
 */
export const ToastContainer: React.FC<Props> = ({ toasts, onDismiss }) => {
  if (toasts.length === 0) return null;

  return (
    <div
      className="fixed bottom-5 left-5 z-50 flex flex-col gap-2 max-w-sm pointer-events-none"
      aria-live="polite"
    >
      {toasts.map((t) => {
        const meta = TONE_STYLE[t.tone];
        return (
          <div
            key={t.id}
            role="status"
            onClick={() => {
              t.onClick?.();
              onDismiss(t.id);
            }}
            className={`toast-enter pointer-events-auto cursor-pointer flex items-center gap-2.5 px-3.5 py-2.5 rounded-xl bg-club-surface border ${meta.border} text-[12.5px] font-bold shadow-2xl hover:brightness-105 transition-all`}
          >
            {meta.icon}
            <span className="flex-1 leading-snug">{t.message}</span>
            <button
              type="button"
              aria-label="بستن"
              onClick={(e) => {
                e.stopPropagation();
                onDismiss(t.id);
              }}
              className="p-0.5 rounded-lg text-club-muted hover:text-club-text"
            >
              <X className="w-3.5 h-3.5" />
            </button>
          </div>
        );
      })}
    </div>
  );
};
