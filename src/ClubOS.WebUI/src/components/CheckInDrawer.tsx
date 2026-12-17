import React, { useEffect, useMemo, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import { X, ArrowRightLeft, Search, CheckCircle2, LogOut, Unlock, AlertTriangle } from 'lucide-react';
import type { Locker, Member } from '../types/clubos';
import { faNum, normFa } from '../api/client';
import { cn } from '../utils/cn';

interface CheckInDrawerProps {
  open: boolean;
  targetLocker: Locker | null;
  lockers: Locker[];
  members: Member[];
  onClose: () => void;
  onConfirmCheckin: (lockerNum: number, memberId?: number) => Promise<void>;
  onCheckoutLocker: (lockerNum: number) => Promise<void>;
  onOpenRelay: (lockerNum: number) => Promise<void>;
}

export const CheckInDrawer: React.FC<CheckInDrawerProps> = ({
  open,
  targetLocker,
  lockers,
  members,
  onClose,
  onConfirmCheckin,
  onCheckoutLocker,
  onOpenRelay,
}) => {
  const [memberSearch, setMemberSearch] = useState('');
  const [selectedLockerNum, setSelectedLockerNum] = useState<number | null>(null);
  const [selectedMemberId, setSelectedMemberId] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  const effectiveLocker = useMemo(() => {
    const num = targetLocker?.number ?? selectedLockerNum;
    if (num) return lockers.find((l) => l.number === num) || null;
    return lockers.find((l) => l.status === 'Available') || lockers[0] || null;
  }, [targetLocker, selectedLockerNum, lockers]);

  const availableLockers = useMemo(
    () => lockers.filter((l) => l.status === 'Available' || l.status === 'Reserved'),
    [lockers]
  );

  const occupiedLockers = useMemo(
    () => lockers.filter((l) => l.status === 'Occupied' || l.status === 'Overdue'),
    [lockers]
  );

  const filteredMembers = useMemo(() => {
    const q = normFa(memberSearch);
    const list = q
      ? members.filter(
          (m) =>
            normFa(m.fullName).includes(q) ||
            normFa(m.phone).includes(q) ||
            String(m.id).includes(q)
        )
      : members;
    return list.slice(0, 12);
  }, [members, memberSearch]);

  const handleCheckin = async () => {
    if (!effectiveLocker || busy) return;
    setBusy(true);
    try {
      await onConfirmCheckin(effectiveLocker.number, selectedMemberId ?? undefined);
      onClose();
    } finally {
      setBusy(false);
    }
  };

  return (
    <AnimatePresence>
      {open && (
        <>
          <motion.div
            key="checkin-backdrop"
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.16 }}
            onClick={onClose}
            className="fixed inset-0 z-40 bg-black/60 backdrop-blur-[2px]"
          />

          <motion.aside
            key="checkin-drawer"
            initial={{ x: '-100%' }}
            animate={{ x: 0 }}
            exit={{ x: '-100%' }}
            transition={{ type: 'spring', stiffness: 420, damping: 36, mass: 0.9 }}
            aria-label="پنل کشویی ثبت تردد"
            className="fixed top-0 left-0 bottom-0 z-50 w-[400px] max-w-[92vw] bg-club-surface border-r border-club-borderStrong shadow-2xl flex flex-col justify-between"
          >
            <div className="flex flex-col min-h-0 flex-1">
              {/* Header */}
              <div className="px-5 py-4 border-b border-club-border flex items-center justify-between">
                <div className="flex items-center gap-2.5">
                  <div className="w-9 h-9 rounded-xl bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center">
                    <ArrowRightLeft className="w-4 h-4" />
                  </div>
                  <div>
                    <h2 className="text-[14.5px] font-black">پنل کشویی ثبت تردد</h2>
                    <p className="text-[11px] text-club-muted">تحویل سریع شماره و باز کردن قفل</p>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={onClose}
                  aria-label="بستن پنل تردد"
                  className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border text-club-muted hover:text-club-text flex items-center justify-center"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              <div className="p-4 flex flex-col gap-4 overflow-y-auto flex-1">
                {/* Selected Locker Preview */}
                {effectiveLocker && (
                  <div className="rounded-xl bg-club-recessed border border-club-border p-3.5 flex items-center justify-between gap-3">
                    <div className="flex items-center gap-3">
                      <div
                        className={cn(
                          'w-12 h-12 rounded-xl flex items-center justify-center font-black text-[20px] tnum lk-anodized',
                          `lk-anodized--${effectiveLocker.status}`
                        )}
                      >
                        {faNum(effectiveLocker.number)}
                      </div>
                      <div>
                        <div className="text-[13px] font-black tnum">
                          شماره انتخاب‌شده: {faNum(effectiveLocker.number)}
                        </div>
                        <div className="text-[11px] text-club-muted mt-0.5 font-mono" dir="ltr">
                          {effectiveLocker.boardIp || '192.168.1.20x'} • Port{' '}
                          {effectiveLocker.port || 1}
                        </div>
                      </div>
                    </div>

                    <button
                      type="button"
                      onClick={() => onOpenRelay(effectiveLocker.number)}
                      className="hw-btn-ghost px-3 py-1.5 text-[11.5px] inline-flex items-center gap-1"
                    >
                      <Unlock className="w-3.5 h-3.5" />
                      <span>باز کردن</span>
                    </button>
                  </div>
                )}

                {/* Quick Available Locker Chips */}
                <div>
                  <div className="text-[11.5px] font-extrabold text-club-muted mb-2">
                    انتخاب شماره آزاد / رزروی ({faNum(availableLockers.length)} مورد):
                  </div>
                  <div className="flex flex-wrap gap-1.5 max-h-24 overflow-y-auto p-2 rounded-xl bg-club-recessed border border-club-border">
                    {availableLockers.slice(0, 24).map((l) => {
                      const active = effectiveLocker?.number === l.number;
                      return (
                        <button
                          key={l.number}
                          type="button"
                          onClick={() => setSelectedLockerNum(l.number)}
                          className={cn(
                            'px-2.5 py-1 rounded-lg text-[11.5px] font-black tnum border transition-all',
                            active
                              ? 'bg-club-primary text-black border-club-primary'
                              : 'bg-club-surface2 border-club-border text-club-text hover:border-club-primary/50'
                          )}
                        >
                          {faNum(l.number)}
                        </button>
                      );
                    })}
                  </div>
                </div>

                {/* Member Picker */}
                <div className="flex flex-col gap-2">
                  <div className="text-[11.5px] font-extrabold text-club-muted">
                    انتخاب عضو برای ورود ({faNum(members.length)} عضو):
                  </div>
                  <div className="hw-recessed flex items-center gap-2 px-3 h-9 rounded-xl">
                    <Search className="w-3.5 h-3.5 text-club-muted" />
                    <input
                      value={memberSearch}
                      onChange={(e) => setMemberSearch(e.target.value)}
                      placeholder="نام، موبایل یا کد عضویت..."
                      className="w-full bg-transparent text-[12px] outline-none placeholder:text-club-muted"
                    />
                  </div>

                  {members.length === 0 ? (
                    <div className="rounded-xl border border-amber-500/30 bg-amber-500/10 p-3 text-[11.5px] text-amber-300 flex items-start gap-2">
                      <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
                      <span>هنوز عضوی ثبت نشده است. ابتدا یک عضو جدید ثبت کنید.</span>
                    </div>
                  ) : (
                    <div className="flex flex-col gap-1.5 max-h-48 overflow-y-auto">
                      {filteredMembers.map((m) => {
                        const chosen = selectedMemberId === m.id;
                        return (
                          <button
                            key={m.id}
                            type="button"
                            onClick={() => setSelectedMemberId(chosen ? null : m.id)}
                            className={cn(
                              'w-full flex items-center justify-between px-3 py-2 rounded-xl border text-right transition-all',
                              chosen
                                ? 'bg-club-primary/15 border-club-primary text-club-text'
                                : 'bg-club-surface2/60 border-club-border hover:border-club-borderStrong'
                            )}
                          >
                            <div className="min-w-0">
                              <div className="text-[12.5px] font-extrabold truncate">
                                {m.fullName}
                              </div>
                              <div className="text-[10.5px] text-club-muted tnum">
                                {faNum(m.sessionsRemaining)} جلسه •{' '}
                                {m.debtAmount > 0
                                  ? `بدهی ${faNum(m.debtAmount)} ت`
                                  : 'حساب تسویه'}
                              </div>
                            </div>
                            <span
                              className={cn(
                                'text-[10.5px] font-bold px-2 py-0.5 rounded-full',
                                m.status === 'Active'
                                  ? 'bg-emerald-500/15 text-emerald-400'
                                  : m.status === 'ExpiringSoon'
                                  ? 'bg-amber-500/15 text-amber-400'
                                  : 'bg-rose-500/15 text-rose-400'
                              )}
                            >
                              {m.status === 'Active'
                                ? 'فعال'
                                : m.status === 'ExpiringSoon'
                                ? 'رو به اتمام'
                                : 'منقضی'}
                            </span>
                          </button>
                        );
                      })}
                    </div>
                  )}
                </div>

                {/* Live Occupied Feed for Quick Checkout */}
                {occupiedLockers.length > 0 && (
                  <div className="flex flex-col gap-2 pt-2 border-t border-club-border">
                    <div className="text-[11.5px] font-extrabold text-club-muted">
                      حاضرین فعلی ({faNum(occupiedLockers.length)}):
                    </div>
                    <div className="flex flex-col gap-1.5 max-h-36 overflow-y-auto">
                      {occupiedLockers.slice(0, 8).map((l) => (
                        <div
                          key={l.number}
                          className="flex items-center justify-between px-3 py-1.5 rounded-xl bg-club-recessed border border-club-border text-[11.5px]"
                        >
                          <div className="flex items-center gap-2 min-w-0">
                            <span className="font-black text-rose-400 tnum">
                              {faNum(l.number)}
                            </span>
                            <span className="font-bold truncate">{l.memberName || 'عضو'}</span>
                            <span className="text-club-muted tnum">{l.checkInTime}</span>
                          </div>
                          <button
                            type="button"
                            onClick={() => onCheckoutLocker(l.number)}
                            className="text-[11px] font-bold text-rose-400 hover:underline inline-flex items-center gap-1 shrink-0"
                          >
                            <LogOut className="w-3 h-3" />
                            <span>خروج</span>
                          </button>
                        </div>
                      ))}
                    </div>
                  </div>
                )}
              </div>
            </div>

            {/* Footer Action */}
            <div className="p-4 border-t border-club-border bg-club-recessed/70 flex items-center gap-2">
              <button
                type="button"
                disabled={!effectiveLocker || busy || members.length === 0}
                onClick={handleCheckin}
                className="hw-btn-primary flex-1 py-2.5 px-4 text-[13px] inline-flex items-center justify-center gap-2"
              >
                <CheckCircle2 className="w-4 h-4" />
                <span>
                  {busy
                    ? 'در حال ثبت...'
                    : effectiveLocker
                    ? `ثبت ورود روی شماره ${faNum(effectiveLocker.number)}`
                    : 'ثبت ورود'}
                </span>
              </button>
            </div>
          </motion.aside>
        </>
      )}
    </AnimatePresence>
  );
};
