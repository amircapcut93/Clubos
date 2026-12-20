import React, { useEffect, useState } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  X,
  ShieldCheck,
  ShieldX,
  User,
  Fingerprint,
  Unlock,
  Clock,
  Wallet,
  ShieldPlus,
  FolderOpen,
  LogOut,
  Phone,
  Timer,
} from 'lucide-react';
import type { LiveCheckInSheet } from '../types/clubos';
import { faNum } from '../api/client';
import { cn } from '../utils/cn';
import { SubscriptionTimeline } from './SubscriptionTimeline';

interface CheckinModalProps {
  sheet: LiveCheckInSheet | null;
  onClose: () => void;
  onOpenLocker?: (lockerNum: number) => void;
  onViewMember?: (memberId: number) => void;
  onGrantGrace?: (memberId: number, days: number) => Promise<void> | void;
}

export const CheckinModal: React.FC<CheckinModalProps> = ({
  sheet,
  onClose,
  onOpenLocker,
  onViewMember,
  onGrantGrace,
}) => {
  const [paused, setPaused] = useState(false);
  const [remainingMs, setRemainingMs] = useState(6000);
  const [totalMs, setTotalMs] = useState(6000);

  const open = Boolean(sheet);
  const blocked = sheet ? !sheet.isAllowed : false;
  const isCheckout = sheet?.actionType === 'checkout';
  const isGrace = sheet?.isGraceActive && sheet?.isAllowed && !isCheckout;

  useEffect(() => {
    if (!sheet) return;
    const ms = sheet.actionType === 'checkout' ? 3000 : Math.max(3, sheet.autoDismissSeconds || 6) * 1000;
    setTotalMs(ms);
    setRemainingMs(ms);
    setPaused(false);
  }, [sheet]);

  useEffect(() => {
    if (!sheet || paused) return;
    const interval = setInterval(() => {
      setRemainingMs((prev) => {
        if (prev <= 100) {
          onClose();
          return 0;
        }
        return prev - 100;
      });
    }, 100);
    return () => clearInterval(interval);
  }, [sheet, paused, onClose]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  const countdownPct = totalMs > 0 ? Math.max(0, Math.min(100, (remainingMs / totalMs) * 100)) : 0;
  const remainSecs = Math.max(1, Math.ceil(remainingMs / 1000));

  const sessionPct =
    sheet && sheet.totalSessions > 0
      ? Math.max(0, Math.min(100, Math.round((sheet.remainingSessions / sheet.totalSessions) * 100)))
      : 0;

  return (
    <AnimatePresence>
      {sheet && isCheckout && (
        <motion.div
          key="checkout-toast"
          data-checkin-modal
          data-checkout-toast="true"
          dir="rtl"
          initial={{ opacity: 0, y: 18, scale: 0.96 }}
          animate={{ opacity: 1, y: 0, scale: 1 }}
          exit={{ opacity: 0, y: 14, scale: 0.96 }}
          transition={{ duration: 0.16, ease: 'easeOut' }}
          onMouseEnter={() => setPaused(true)}
          onMouseLeave={() => setPaused(false)}
          className="fixed bottom-5 right-5 z-50 w-[336px] max-w-[calc(100vw-2rem)] hw-panel border-2 border-sky-500/70 overflow-hidden shadow-[0_18px_42px_rgba(0,0,0,0.55)]"
        >
          <div className="px-3.5 py-2.5 flex items-center justify-between gap-2 bg-sky-500/14 border-b border-club-border">
            <div className="flex items-center gap-2 font-black text-[12.5px] text-club-secondary min-w-0">
              <LogOut className="w-4 h-4 shrink-0" />
              <span className="truncate">{sheet.statusHeadline || 'خروج ثبت شد'}</span>
            </div>

            <div className="flex items-center gap-1.5 shrink-0">
              <span className="px-2 py-0.5 rounded-full bg-club-recessed border border-club-border text-[10px] font-extrabold text-club-muted inline-flex items-center gap-1 tnum">
                <Timer className="w-2.5 h-2.5" />
                <span>{paused ? 'مکث' : `${faNum(remainSecs)}ث`}</span>
              </span>
              <button
                type="button"
                onClick={onClose}
                aria-label="بستن اعلان خروج"
                className="p-1 rounded-md hover:bg-club-surface2 text-club-muted hover:text-club-text transition-colors"
              >
                <X className="w-3.5 h-3.5" />
              </button>
            </div>
          </div>

          <div className="h-1 w-full bg-club-recessed">
            <div
              className="h-full bg-sky-400 transition-[width] duration-100 ease-linear"
              style={{ width: `${countdownPct}%` }}
            />
          </div>

          <div className="p-3 flex items-center justify-between gap-3">
            <div className="min-w-0 flex flex-col gap-1">
              <div className="flex items-center gap-1.5 min-w-0">
                <User className="w-3.5 h-3.5 text-club-secondary shrink-0" />
                <span data-checkin-member-name className="text-[13px] font-black truncate">
                  {sheet.fullName}
                </span>
              </div>
              <div className="flex flex-wrap items-center gap-x-2 gap-y-0.5 text-[10.5px] text-club-muted tnum">
                <span>ساعت {sheet.scannedAt}</span>
                {sheet.debtToman > 0 && (
                  <span className="px-1.5 py-0.5 rounded bg-rose-500/15 text-club-danger font-extrabold">
                    بدهی: {faNum(sheet.debtToman)} ت
                  </span>
                )}
              </div>
            </div>

            <div className="flex items-center gap-2 shrink-0">
              {sheet.memberId && onViewMember && (
                <button
                  type="button"
                  data-open-member-dossier
                  onClick={() => {
                    onViewMember(sheet.memberId!);
                    onClose();
                  }}
                  title="باز کردن پرونده عضو"
                  className="w-8 h-8 rounded-lg bg-club-primary/15 border border-club-primary/40 text-club-primary hover:bg-club-primary/25 flex items-center justify-center transition-colors"
                >
                  <FolderOpen className="w-3.5 h-3.5" />
                </button>
              )}
              <div className="w-11 h-11 rounded-xl flex items-center justify-center font-black text-[18px] tnum lk-anodized lk-anodized--Available">
                {sheet.assignedLockerNumber ? faNum(sheet.assignedLockerNumber) : '—'}
              </div>
            </div>
          </div>
        </motion.div>
      )}

      {sheet && !isCheckout && (
        <motion.div
          key="checkin-full-modal"
          data-checkin-modal
          initial={{ opacity: 0 }}
          animate={{ opacity: 1 }}
          exit={{ opacity: 0 }}
          transition={{ duration: 0.14 }}
          className="fixed inset-0 z-50 bg-black/72 backdrop-blur-[4px] flex items-center justify-center p-4"
          onClick={onClose}
        >
          <motion.div
            initial={{ opacity: 0, scale: 0.94, y: 12 }}
            animate={{ opacity: 1, scale: 1, y: 0 }}
            exit={{ opacity: 0, scale: 0.96, y: 8 }}
            transition={{ type: 'spring', stiffness: 420, damping: 32 }}
            onClick={(e) => e.stopPropagation()}
            onMouseEnter={() => setPaused(true)}
            onMouseLeave={() => setPaused(false)}
            className={cn(
              'w-full max-w-[600px] hw-panel border-2 overflow-hidden shadow-2xl',
              blocked
                ? 'border-rose-500/75'
                : isCheckout
                ? 'border-sky-500/70'
                : isGrace
                ? 'border-amber-500/75'
                : 'border-emerald-500/75'
            )}
          >
            {/* Status Header Banner */}
            <div
              className={cn(
                'px-5 py-3.5 flex items-center justify-between gap-3 border-b border-club-border',
                blocked
                  ? 'bg-rose-500/14'
                  : isCheckout
                  ? 'bg-sky-500/14'
                  : isGrace
                  ? 'bg-amber-500/14'
                  : 'bg-emerald-500/14'
              )}
            >
              <div
                className={cn(
                  'flex items-center gap-2.5 font-black text-[15px]',
                  blocked
                    ? 'text-club-danger'
                    : isCheckout
                    ? 'text-club-secondary'
                    : isGrace
                    ? 'text-club-warning'
                    : 'text-club-ok'
                )}
              >
                {blocked ? (
                  <ShieldX className="w-5 h-5 shrink-0" />
                ) : isCheckout ? (
                  <LogOut className="w-5 h-5 shrink-0" />
                ) : (
                  <ShieldCheck className="w-5 h-5 shrink-0" />
                )}
                <span>{sheet.statusHeadline}</span>
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <span className="px-2.5 py-1 rounded-full bg-club-recessed border border-club-border text-[10.5px] font-extrabold text-club-muted inline-flex items-center gap-1 tnum">
                  <Timer className="w-3 h-3" />
                  <span>{paused ? 'مکث' : `${faNum(remainSecs)} ثانیه`}</span>
                </span>
                <button
                  type="button"
                  onClick={onClose}
                  aria-label="بستن کارت تردد"
                  className="p-1.5 rounded-lg hover:bg-club-surface2 text-club-muted hover:text-club-text transition-colors"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>
            </div>

            {/* 5-6s Auto-Dismiss Progress Track */}
            <div className="h-1 w-full bg-club-recessed">
              <div
                className={cn(
                  'h-full transition-[width] duration-100 ease-linear',
                  blocked
                    ? 'bg-rose-500'
                    : isCheckout
                    ? 'bg-sky-400'
                    : isGrace
                    ? 'bg-amber-400'
                    : 'bg-emerald-500'
                )}
                style={{ width: `${countdownPct}%` }}
              />
            </div>

            <div className="p-5 flex flex-col gap-4">
              {/* Prominent Member Identity Profile */}
              <div className="rounded-2xl bg-club-recessed border border-club-border p-4 flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-3.5 min-w-0">
                  <div
                    className={cn(
                      'w-14 h-14 rounded-2xl border-2 flex items-center justify-center shrink-0',
                      blocked
                        ? 'border-rose-500/60 bg-rose-500/10 text-club-danger'
                        : isCheckout
                        ? 'border-sky-500/60 bg-sky-500/10 text-club-secondary'
                        : 'border-emerald-500/60 bg-emerald-500/10 text-club-ok'
                    )}
                  >
                    <User className="w-7 h-7" />
                  </div>

                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <h2 data-checkin-member-name className="text-[19px] font-black tracking-tight truncate">
                        {sheet.fullName}
                      </h2>
                      <span className="px-2 py-0.5 rounded-md bg-club-surface2 border border-club-border font-mono text-[11px] font-bold text-club-primary">
                        {sheet.memberCode}
                      </span>
                    </div>

                    <div className="flex flex-wrap items-center gap-x-3 gap-y-1 text-[11.5px] text-club-muted mt-1 tnum">
                      <span className="inline-flex items-center gap-1" dir="ltr">
                        <Phone className="w-3 h-3 text-club-secondary" />
                        {sheet.phoneNumber || '-'}
                      </span>
                      <span>•</span>
                      <span className="inline-flex items-center gap-1">
                        <Clock className="w-3 h-3" />
                        ساعت {sheet.scannedAt}
                      </span>
                      <span>•</span>
                      <span className="inline-flex items-center gap-1">
                        <Fingerprint className="w-3 h-3 text-club-primary" />
                        {sheet.terminalName}
                      </span>
                    </div>
                  </div>
                </div>

                {/* Insurance & Grace Badges */}
                <div className="flex flex-wrap items-center gap-1.5 shrink-0">
                  {sheet.hasInsurance !== undefined && (
                    <span
                      className={cn(
                        'px-2.5 py-1 rounded-lg border text-[11px] font-extrabold inline-flex items-center gap-1',
                        sheet.hasInsurance
                          ? 'border-emerald-500/35 bg-emerald-500/10 text-club-ok'
                          : 'border-rose-500/35 bg-rose-500/10 text-club-danger'
                      )}
                    >
                      <ShieldPlus className="w-3.5 h-3.5" />
                      <span>{sheet.hasInsurance ? 'بیمه معتبر' : 'بدون بیمه'}</span>
                    </span>
                  )}
                  {sheet.totalGraceDaysHistory > 0 && (
                    <span className="px-2.5 py-1 rounded-lg border border-amber-500/35 bg-amber-500/10 text-club-warning text-[11px] font-extrabold tnum">
                      {faNum(sheet.totalGraceDaysHistory)} روز مهلت
                    </span>
                  )}
                </div>
              </div>

              {/* Locker + Subscription Telemetry Boxes */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                <div className="rounded-xl bg-club-recessed border border-club-border p-4 flex items-center justify-between gap-3">
                  <div>
                    <div className="text-[11px] text-club-muted font-extrabold">شماره کمد</div>
                    <div className="text-[11.5px] text-club-muted mt-1">
                      {isCheckout
                        ? 'کمد آزاد و آماده تحویل بعدی شد'
                        : sheet.assignedLockerNumber
                        ? 'قفل رله وای‌فای فعال'
                        : 'بدون کمد تخصیصی'}
                    </div>
                  </div>
                  <div
                    className={cn(
                      'w-16 h-16 rounded-2xl flex items-center justify-center font-black text-[28px] tnum lk-anodized shrink-0',
                      sheet.assignedLockerNumber
                        ? isCheckout
                          ? 'lk-anodized--Available'
                          : 'lk-anodized--Occupied'
                        : 'lk-anodized--Disabled'
                    )}
                  >
                    {sheet.assignedLockerNumber ? faNum(sheet.assignedLockerNumber) : '—'}
                  </div>
                </div>

                <div className="rounded-xl bg-club-recessed border border-club-border p-4 flex flex-col justify-between gap-2">
                  <div className="flex items-center justify-between gap-2">
                    <span className="text-[11px] text-club-muted font-extrabold truncate">
                      {sheet.planTitle}
                    </span>
                    <span className="text-[11px] font-bold text-club-muted tnum shrink-0">
                      جلسات باقی‌مانده
                    </span>
                  </div>

                  <div className="flex items-baseline justify-between tnum">
                    <span
                      className={cn(
                        'text-[24px] font-black leading-none',
                        blocked || sheet.remainingSessions <= 2 ? 'text-club-warning' : 'text-club-text'
                      )}
                    >
                      {faNum(sheet.remainingSessions)}{' '}
                      <span className="text-[12.5px] text-club-muted font-bold">
                        از {faNum(sheet.totalSessions)} جلسه
                      </span>
                    </span>
                    <span className="text-[11px] font-mono font-bold text-club-primary">
                      {faNum(sessionPct)}٪
                    </span>
                  </div>

                  <div className="h-2 rounded-full bg-club-surface2 overflow-hidden">
                    <div
                      className={cn(
                        'h-full rounded-full transition-all',
                        blocked ? 'bg-rose-500' : sheet.remainingSessions <= 2 ? 'bg-amber-400' : 'bg-emerald-500'
                      )}
                      style={{ width: `${sessionPct}%` }}
                    />
                  </div>
                </div>
              </div>

              {/* Graphical Subscription Start/End Timeline */}
              <SubscriptionTimeline
                startJalali={sheet.subscriptionStartJalali ?? sheet.startJalali}
                endJalali={sheet.subscriptionEndJalali}
                compact
              />

              {/* Financial Debt Alert */}
              {sheet.debtToman > 0 && (
                <div className="rounded-xl bg-rose-500/12 border border-rose-500/40 px-4 py-2.5 text-[12px] font-extrabold text-club-danger tnum flex items-center justify-between gap-2">
                  <span className="inline-flex items-center gap-2">
                    <Wallet className="w-4 h-4 shrink-0" />
                    <span>هشدار مالی پذیرش: عضو دارای بدهی باز است</span>
                  </span>
                  <span className="font-black text-[13.5px]">{faNum(sheet.debtToman)} تومان</span>
                </div>
              )}

              {/* Quick Reception Actions */}
              <div className="flex flex-wrap items-center justify-between gap-2 pt-1">
                <div className="flex flex-wrap items-center gap-2">
                  {sheet.assignedLockerNumber && onOpenLocker && !isCheckout && (
                    <button
                      type="button"
                      onClick={() => onOpenLocker(sheet.assignedLockerNumber!)}
                      className="hw-btn-primary h-9 px-4 text-[12px] inline-flex items-center gap-1.5"
                    >
                      <Unlock className="w-3.5 h-3.5" />
                      <span>باز کردن قفل {faNum(sheet.assignedLockerNumber)}</span>
                    </button>
                  )}

                  {blocked && sheet.memberId && onGrantGrace && (
                    <>
                      <button
                        type="button"
                        onClick={() => onGrantGrace(sheet.memberId!, 1)}
                        className="h-9 px-3.5 rounded-xl bg-amber-500/15 border border-amber-500/45 text-club-warning text-[12px] font-extrabold hover:bg-amber-500/25 transition-colors"
                      >
                        +۱ روز مهلت موقت
                      </button>
                      <button
                        type="button"
                        onClick={() => onGrantGrace(sheet.memberId!, 2)}
                        className="h-9 px-3.5 rounded-xl bg-amber-500/15 border border-amber-500/45 text-club-warning text-[12px] font-extrabold hover:bg-amber-500/25 transition-colors"
                      >
                        +۲ روز مهلت
                      </button>
                    </>
                  )}

                  {sheet.memberId && onViewMember && (
                    <button
                      type="button"
                      data-open-member-dossier
                      onClick={() => {
                        onViewMember(sheet.memberId!);
                        onClose();
                      }}
                      className="h-9 px-3.5 rounded-xl bg-club-primary/15 border border-club-primary/45 text-club-primary hover:bg-club-primary/25 text-[12px] font-extrabold inline-flex items-center gap-1.5 transition-colors"
                    >
                      <FolderOpen className="w-3.5 h-3.5" />
                      <span>باز کردن پرونده</span>
                    </button>
                  )}
                </div>

                <button type="button" onClick={onClose} className="hw-btn-ghost h-9 px-4 text-[12px]">
                  بستن
                </button>
              </div>
            </div>
          </motion.div>
        </motion.div>
      )}
    </AnimatePresence>
  );
};
