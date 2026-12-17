import React, { useEffect } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { X, ShieldCheck, ShieldX } from 'lucide-react';

interface CheckinModalProps {
  mode: 'allowed' | 'blocked' | null;
  onClose: () => void;
}

export const CheckinModal: React.FC<CheckinModalProps> = ({ mode, onClose }) => {
  const blocked = mode === 'blocked';

  useEffect(() => {
    if (!mode) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [mode, onClose]);

  return (
    <AnimatePresence>
      {mode && (
        <motion.div
          data-checkin-modal
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={{ duration: 0.12 }}
          className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4"
          onClick={onClose}
        >
          <motion.div
            initial={{ opacity: 0, scale: 0.95, y: 8 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.96, y: 8 }}
            transition={{ duration: 0.16 }}
            onClick={(e) => e.stopPropagation()}
            className={`w-full max-w-md hw-panel border-2 p-5 shadow-2xl ${
              blocked ? 'border-rose-500/70' : 'border-emerald-500/70'
            }`}
          >
            <div className="flex items-center justify-between mb-4">
              <div
                className={`flex items-center gap-2 font-black text-[15px] ${
                  blocked ? 'text-rose-400' : 'text-emerald-400'
                }`}
              >
                {blocked ? <ShieldX className="w-5 h-5" /> : <ShieldCheck className="w-5 h-5" />}
                <span>
                  {blocked ? 'ورود مسدود — شهریه منقضی شده است' : 'ورود مجاز — قفل رله باز شد'}
                </span>
              </div>
              <button
                type="button"
                onClick={onClose}
                className="p-1.5 rounded-lg hover:bg-club-surface2 text-club-muted"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            <div className="grid grid-cols-2 gap-3 mb-4">
              <div className="rounded-xl bg-club-recessed border border-club-border p-3 text-center">
                <div className="text-[11px] text-club-muted font-bold">شماره تخصیصی</div>
                <div
                  className={`text-[20px] font-black mt-1 tnum ${
                    blocked ? 'text-rose-400' : 'text-emerald-400'
                  }`}
                >
                  {blocked ? '—' : '۱۲'}
                </div>
              </div>
              <div className="rounded-xl bg-club-recessed border border-club-border p-3 text-center">
                <div className="text-[11px] text-club-muted font-bold">جلسات باقی‌مانده</div>
                <div className="text-[20px] font-black mt-1 tnum">
                  {blocked ? '۰ جلسه' : '۱۸ از ۲۶'}
                </div>
              </div>
            </div>

            <button
              type="button"
              onClick={onClose}
              className="hw-btn-ghost w-full py-2.5 text-[13px]"
            >
              بستن پنجره
            </button>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
};
