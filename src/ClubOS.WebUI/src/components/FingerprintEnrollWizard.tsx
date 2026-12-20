import React, { useCallback, useEffect, useState } from 'react';
import {
  CheckCircle2,
  Fingerprint,
  Loader2,
  Radio,
  RotateCcw,
  ShieldCheck,
  X,
  XCircle,
} from 'lucide-react';
import type { FingerprintEnrollmentSessionDto } from '../types/clubos';
import {
  advanceFingerprintEnrollment,
  cancelFingerprintEnrollment,
  faNum,
  startFingerprintEnrollment,
} from '../api/client';
import { cn } from '../utils/cn';

interface FingerprintEnrollWizardProps {
  open: boolean;
  memberId?: number | null;
  memberName?: string;
  slotIndex: number;
  fingerLabel: string;
  initialTerminalFingerprintId?: number | null;
  onClose: () => void;
  onCompleted: (session: FingerprintEnrollmentSessionDto) => void;
}

export const FingerprintEnrollWizard: React.FC<FingerprintEnrollWizardProps> = ({
  open,
  memberId,
  memberName,
  slotIndex,
  fingerLabel,
  initialTerminalFingerprintId,
  onClose,
  onCompleted,
}) => {
  const [session, setSession] = useState<FingerprintEnrollmentSessionDto | null>(null);
  const [mode, setMode] = useState<'auto' | 'simulated' | 'live'>('auto');
  const [busy, setBusy] = useState<'starting' | 'scanning' | 'cancelling' | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const startNew = useCallback(
    async (selectedMode: 'auto' | 'simulated' | 'live') => {
      setBusy('starting');
      setErrorMsg(null);
      try {
        const res = await startFingerprintEnrollment({
          memberId: memberId ?? null,
          slotIndex,
          fingerLabel,
          terminalFingerprintId: initialTerminalFingerprintId ?? null,
          mode: selectedMode,
        });
        setSession(res);
        if (!res.ok) {
          setErrorMsg(res.message || 'شروع ثبت سه‌مرحله‌ای ناموفق بود.');
        }
      } catch (e: any) {
        setSession(null);
        setErrorMsg(e?.message || 'خطا در شروع جلسه ثبت اثرانگشت');
      } finally {
        setBusy(null);
      }
    },
    [memberId, slotIndex, fingerLabel, initialTerminalFingerprintId]
  );

  useEffect(() => {
    if (!open) {
      setSession(null);
      setErrorMsg(null);
      setBusy(null);
      return;
    }
    startNew(mode);
    // Only auto-start when opening or changing slot/member.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, memberId, slotIndex]);

  const handleScanStep = async () => {
    if (!session || busy) return;
    setBusy('scanning');
    setErrorMsg(null);
    try {
      const res = await advanceFingerprintEnrollment({
        memberId: memberId ?? null,
        sessionId: session.sessionId,
        timeoutSeconds: 12,
        autoCommit: Boolean(memberId && memberId > 0),
      });
      setSession(res);
      if (!res.ok) {
        setErrorMsg(res.message || 'ثبت این مرحله ناموفق بود.');
        return;
      }
      if (res.status === 'completed' || res.completedSteps >= res.totalSteps) {
        onCompleted(res);
      }
    } catch (e: any) {
      setErrorMsg(e?.message || 'خطا در ثبت مرحله اسکن');
    } finally {
      setBusy(null);
    }
  };

  const handleCancelAndClose = async () => {
    if (session && session.status !== 'completed' && session.status !== 'cancelled') {
      setBusy('cancelling');
      try {
        await cancelFingerprintEnrollment({
          memberId: memberId ?? null,
          sessionId: session.sessionId,
        });
      } catch {
        // Ignore cancel errors on close.
      } finally {
        setBusy(null);
      }
    }
    onClose();
  };

  if (!open) return null;

  const isCompleted = session?.status === 'completed';
  const totalSteps = session?.totalSteps || 3;
  const completedSteps = session?.completedSteps || 0;
  const activeStepNumber = isCompleted ? totalSteps : Math.min(totalSteps, (completedSteps || 0) + 1);
  const progressPct = Math.round((completedSteps / Math.max(1, totalSteps)) * 100);

  const steps =
    session?.steps && session.steps.length > 0
      ? session.steps
      : [
          { stepNumber: 1, title: 'اسکن اول (ثبت اولیه)', status: 'pending' },
          { stepNumber: 2, title: 'اسکن دوم (تأیید تطبیق)', status: 'pending' },
          { stepNumber: 3, title: 'اسکن سوم (نهایی‌سازی قالب ۴۹۸ بایتی)', status: 'pending' },
        ];

  return (
    <div
      data-fp-wizard-modal
      className="fixed inset-0 z-[60] bg-black/75 backdrop-blur-sm flex items-center justify-center p-4"
      onMouseDown={(e) => {
        if (e.target === e.currentTarget && !busy) handleCancelAndClose();
      }}
    >
      <div
        dir="rtl"
        className="w-full max-w-lg hw-panel border-2 border-club-primary/50 shadow-2xl overflow-hidden flex flex-col"
      >
        {/* Header */}
        <div className="px-5 py-4 border-b border-club-border bg-club-recessed flex items-center justify-between gap-3">
          <div className="flex items-center gap-3 min-w-0">
            <div className="w-10 h-10 rounded-xl bg-violet-500/15 border border-violet-500/40 text-violet-300 flex items-center justify-center shrink-0">
              <Fingerprint className="w-5 h-5" />
            </div>
            <div className="min-w-0">
              <h3 className="text-[15px] font-black truncate">
                ثبت ۳مرحله‌ای اثرانگشت (سبک برنا)
              </h3>
              <p className="text-[11px] text-club-muted mt-0.5 truncate tnum">
                {memberName ? `${memberName} • ` : ''}
                {fingerLabel} (اسلات {faNum(slotIndex)})
                {session?.terminalFingerprintId ? ` • شناسه #${session.terminalFingerprintId}` : ''}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={handleCancelAndClose}
            disabled={busy === 'cancelling'}
            aria-label="بستن ویزارد اثرانگشت"
            className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border hover:border-rose-500/60 flex items-center justify-center shrink-0"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        {/* Body */}
        <div className="p-5 flex flex-col gap-4">
          {/* Mode Bar */}
          <div className="flex flex-wrap items-center justify-between gap-2 text-[11px]">
            <div className="flex items-center gap-1.5">
              {(
                [
                  ['auto', 'خودکار'],
                  ['simulated', 'شبیه‌سازی (ایزوله)'],
                  ['live', 'اسکنر زنده .۱۰۱'],
                ] as const
              ).map(([k, lbl]) => (
                <button
                  key={k}
                  type="button"
                  disabled={busy !== null}
                  onClick={() => {
                    setMode(k);
                    startNew(k);
                  }}
                  className={cn(
                    'px-2.5 py-1 rounded-lg border font-bold transition-colors',
                    mode === k
                      ? 'bg-club-primary/15 border-club-primary/45 text-club-primary'
                      : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
                  )}
                >
                  {lbl}
                </button>
              ))}
            </div>

            {session && (
              <span
                className={cn(
                  'px-2 py-0.5 rounded-full border font-extrabold text-[10.5px]',
                  session.isSimulated
                    ? 'bg-amber-500/12 border-amber-500/35 text-amber-300'
                    : 'bg-emerald-500/15 border-emerald-500/40 text-club-ok'
                )}
              >
                {session.isSimulated ? 'ایزوله / شبیه‌سازی' : 'متصل به .۱۰۱'}
              </span>
            )}
          </div>

          {/* Center Pulse Visual */}
          <div className="rounded-2xl bg-club-recessed border border-club-border py-5 px-4 flex flex-col items-center gap-2.5 text-center">
            <div
              className={cn(
                'w-20 h-20 rounded-full border-2 flex items-center justify-center transition-all',
                isCompleted
                  ? 'bg-emerald-500/15 border-emerald-500 text-club-ok'
                  : busy === 'scanning'
                  ? 'bg-violet-500/20 border-violet-400 text-violet-300 animate-pulse'
                  : errorMsg
                  ? 'bg-rose-500/15 border-rose-500 text-club-danger'
                  : 'bg-club-surface2 border-club-primary/45 text-club-primary'
              )}
            >
              {isCompleted ? (
                <ShieldCheck className="w-10 h-10" />
              ) : busy === 'scanning' || busy === 'starting' ? (
                <Loader2 className="w-9 h-9 animate-spin" />
              ) : errorMsg ? (
                <XCircle className="w-9 h-9" />
              ) : (
                <Fingerprint className="w-10 h-10" />
              )}
            </div>

            <div className="text-[13.5px] font-black tnum">
              {isCompleted
                ? 'ثبت ۳مرحله‌ای اثرانگشت تکمیل شد'
                : busy === 'scanning'
                ? `در حال دریافت اسکن مرحله ${faNum(activeStepNumber)} از ${faNum(totalSteps)}...`
                : busy === 'starting'
                ? 'در حال آماده‌سازی جلسه...'
                : `مرحله ${faNum(activeStepNumber)} از ${faNum(totalSteps)}: انگشت را روی سنسور قرار دهید`}
            </div>

            <div className="text-[11.5px] text-club-muted leading-relaxed">
              {errorMsg || session?.message || 'برای شروع، دکمه ثبت اسکن این مرحله را بزنید.'}
            </div>

            {/* Progress Bar */}
            <div className="w-full max-w-xs h-2 rounded-full bg-club-surface2 border border-club-border/70 overflow-hidden mt-1">
              <div
                className={cn(
                  'h-full rounded-full transition-all duration-300',
                  isCompleted ? 'bg-emerald-500' : 'bg-club-primary'
                )}
                style={{ width: `${progressPct}%` }}
              />
            </div>
            <div className="text-[10.5px] font-extrabold text-club-muted tnum">
              {faNum(completedSteps)} از {faNum(totalSteps)} مرحله انجام شده ({faNum(progressPct)}٪)
            </div>
          </div>

          {/* 3-Step Checklist */}
          <div className="flex flex-col gap-2">
            {steps.map((st) => {
              const done = st.status === 'captured' || st.status === 'completed' || st.status === 'ok';
              const isCurrent = !isCompleted && st.stepNumber === activeStepNumber;
              return (
                <div
                  key={st.stepNumber}
                  data-fp-step={st.stepNumber}
                  className={cn(
                    'flex items-center justify-between gap-3 rounded-xl border px-3.5 py-2.5 text-[11.5px] transition-colors',
                    done
                      ? 'bg-emerald-500/10 border-emerald-500/35'
                      : isCurrent
                      ? 'bg-violet-500/10 border-violet-500/40'
                      : 'bg-club-recessed border-club-border'
                  )}
                >
                  <div className="flex items-center gap-2.5 min-w-0">
                    {done ? (
                      <CheckCircle2 className="w-4 h-4 text-club-ok shrink-0" />
                    ) : (
                      <span
                        className={cn(
                          'w-5 h-5 rounded-full text-[10.5px] font-black flex items-center justify-center shrink-0 tnum',
                          isCurrent
                            ? 'bg-violet-500 text-white'
                            : 'bg-club-surface2 border border-club-border text-club-muted'
                        )}
                      >
                        {faNum(st.stepNumber)}
                      </span>
                    )}
                    <div className="min-w-0">
                      <div className="font-extrabold truncate">{st.title}</div>
                      {st.message && (
                        <div className="text-[10.5px] text-club-muted truncate">{st.message}</div>
                      )}
                    </div>
                  </div>
                  <div className="text-[10.5px] font-mono text-club-muted shrink-0 tnum">
                    {typeof st.qualityScore === 'number'
                      ? `کیفیت ${faNum(st.qualityScore)}٪`
                      : done
                      ? 'تأیید شد'
                      : isCurrent
                      ? 'منتظر اسکن'
                      : 'در انتظار'}
                  </div>
                </div>
              );
            })}
          </div>

          {isCompleted && session?.hasFinalTemplate && (
            <div className="rounded-xl bg-emerald-500/10 border border-emerald-500/35 px-3.5 py-2 text-[11px] font-bold text-club-ok flex flex-wrap items-center justify-between gap-2 tnum">
              <span>قالب نهایی: {faNum(session.templateSizeBytes)} بایت (سازگار با برنا)</span>
              {session.templateSha256Short && (
                <span dir="ltr" className="font-mono text-[10px]">
                  SHA256: {session.templateSha256Short}
                </span>
              )}
            </div>
          )}
        </div>

        {/* Footer */}
        <div className="px-5 py-3.5 border-t border-club-border bg-club-recessed/70 flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2">
            <button
              type="button"
              disabled={busy !== null}
              onClick={handleCancelAndClose}
              className="hw-btn-ghost h-9 px-3.5 text-[12px]"
            >
              {isCompleted ? 'بستن' : 'انصراف'}
            </button>
            {!isCompleted && (
              <button
                type="button"
                disabled={busy !== null}
                onClick={() => startNew(mode)}
                className="h-9 px-3 rounded-xl border border-club-border bg-club-surface2 text-club-muted hover:text-club-text text-[11.5px] font-bold inline-flex items-center gap-1"
              >
                <RotateCcw className="w-3.5 h-3.5" />
                <span>از نو</span>
              </button>
            )}
          </div>

          {!isCompleted && (
            <button
              type="button"
              data-fp-wizard-scan-btn
              disabled={!session || !session.ok || busy !== null}
              onClick={handleScanStep}
              className="hw-btn-primary h-9 px-4 text-[12px] inline-flex items-center gap-1.5 disabled:opacity-45"
            >
              <Radio className={cn('w-4 h-4', busy === 'scanning' && 'animate-pulse')} />
              <span>
                {busy === 'scanning'
                  ? 'در حال اسکن...'
                  : `ثبت اسکن مرحله ${faNum(activeStepNumber)} از ${faNum(totalSteps)}`}
              </span>
            </button>
          )}
        </div>
      </div>
    </div>
  );
};
