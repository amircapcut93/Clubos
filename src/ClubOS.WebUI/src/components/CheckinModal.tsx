import React, { useEffect } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { X, ShieldCheck, ShieldX, User, Fingerprint } from 'lucide-react';
import type { LiveCheckInSheet } from '../types/clubos';
import { faNum } from '../api/client';

interface CheckinModalProps {
  mode: 'allowed' | 'blocked' | null;
  liveSheet?: LiveCheckInSheet | null;
  onClose: () => void;
}

export const CheckinModal: React.FC<CheckinModalProps> = ({ mode, liveSheet, onClose }) => {
  const open = Boolean(mode || liveSheet);
  const blocked = liveSheet ? !liveSheet.isAllowed : mode === 'blocked';

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  useEffect(() => {
    if (!liveSheet) return;
    const ms = Math.max(3, liveSheet.autoDismissSeconds || 5) * 1000;
    const timer = setTimeout(onClose, ms);
    return () => clearTimeout(timer);
  }, [liveSheet, onClose]);

  const title = liveSheet
    ? liveSheet.statusHeadline
    : blocked
    ? 'ورود مسدود — شهریه منقضی شده است'
    : 'ورود مجاز — قفل رله باز شد';

  const lockerLabel = liveSheet
    ? liveSheet.assignedLockerNumber
      ? faNum(liveSheet.assignedLockerNumber)
      : '—'
    : blocked
    ? '—'
    : '۱۲';

  const sessionsLabel = liveSheet
    ? `${faNum(liveSheet.remainingSessions)} از ${faNum(liveSheet.totalSessions)}`
    : blocked
    ? '۰ جلسه'
    : '۱۸ از ۲۶';

  return (
    <AnimatePresence>
      {open && (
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
            <div className="flex items-center justify-between mb-3">
              <div
                className={`flex items-center gap-2 font-black text-[15px] ${
                  blocked ? 'text-rose-400' : 'text-emerald-400'
                }`}
              >
                {blocked ? <ShieldX className="w-5 h-5 shrink-0" /> : <ShieldCheck className="w-5 h-5 shrink-0" />}
                <span>{title}</span>
              </div>
              <button
                type="button"
                onClick={onClose}
                className="p-1.5 rounded-lg hover:bg-club-surface2 text-club-muted"
              >
                <X className="w-4 h-4" />
              </button>
            </div>

            {liveSheet && (
              <div className="rounded-xl bg-club-recessed border border-club-border p-3 mb-3 flex items-center justify-between gap-3">
                <div className="flex items-center gap-2.5 min-w-0">
                  <div className="w-9 h-9 rounded-lg bg-club-surface2 border border-club-border flex items-center justify-center shrink-0">
                    <User className="w-4 h-4 text-club-primary" />
                  </div>
                  <div className="min-w-0">
                    <div className="font-black text-[13.5px] truncate">{liveSheet.fullName}</div>
                    <div className="text-[11px] text-club-muted tnum truncate">
                      {liveSheet.memberCode} • {liveSheet.planTitle} • تا {liveSheet.subscriptionEndJalali}
                    </div>
                  </div>
                </div>
                <span className="text-[10.5px] font-mono px-2 py-0.5 rounded bg-club-surface2 border border-club-border text-club-muted inline-flex items-center gap-1 shrink-0">
                  <Fingerprint className="w-3 h-3 text-club-primary" />
                  {liveSheet.terminalName}
                </span>
              </div>
            )}

            <div className="grid grid-cols-2 gap-3 mb-4">
              <div className="rounded-xl bg-club-recessed border border-club-border p-3 text-center">
                <div className="text-[11px] text-club-muted font-bold">شماره تخصیصی</div>
                <div
                  className={`text-[20px] font-black mt-1 tnum ${
                    blocked ? 'text-rose-400' : 'text-emerald-400'
                  }`}
                >
                  {lockerLabel}
                </div>
              </div>
              <div className="rounded-xl bg-club-recessed border border-club-border p-3 text-center">
                <div className="text-[11px] text-club-muted font-bold">جلسات باقی‌مانده</div>
                <div className="text-[20px] font-black mt-1 tnum">{sessionsLabel}</div>
              </div>
            </div>

            {liveSheet && liveSheet.debtToman > 0 && (
              <div className="mb-3 rounded-xl bg-amber-500/12 border border-amber-500/35 px-3 py-2 text-[11.5px] font-extrabold text-amber-300 tnum text-center">
                توجه پذیرش: بدهی باز {faNum(liveSheet.debtToman)} تومان
              </div>
            )}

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
