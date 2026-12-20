import React, { useState } from 'react';
import {
  Fingerprint,
  Check,
  Shield,
  UserPlus,
  Radio,
  Trash2,
  KeyRound,
  Loader2,
  User,
  Smartphone,
  CreditCard,
  CornerDownLeft,
  CheckCircle2,
  Wallet,
  Sparkles,
  Dumbbell,
  ScanLine,
  IdCard,
} from 'lucide-react';
import type { RuntimeModulesConfig } from '../types/clubos';
import { DEFAULT_MODULES_CONFIG } from '../types/clubos';
import { apiPost, faNum } from '../api/client';
import { FingerprintEnrollWizard } from '../components/FingerprintEnrollWizard';
import { cn } from '../utils/cn';

interface FingerSlotDraft {
  slotIndex: number;
  fingerLabel: string;
  enrolled: boolean;
  terminalFingerprintId: number | null;
  manualIdText: string;
}

interface Props {
  plansConfig?: RuntimeModulesConfig['plans'];
  onCreateMember: (payload: {
    fullName: string;
    phone: string;
    nationalCode: string;
    gender: string;
    planName: string;
    hasInsurance: boolean;
    paidAmount: number;
    treatRemainderAsDiscount: boolean;
    fingerprintsCount: number;
    fingerprints?: { slotIndex: number; fingerLabel: string; terminalFingerprintId: number | null }[];
  }) => Promise<void>;
}

type StationAccent = 'emerald' | 'sky' | 'violet';

interface StationTone {
  card: string;
  rail: string;
  header: string;
  iconBox: string;
  stepBadge: string;
  iconText: string;
}

/** پالت رنگی ملایم و متمایز برای هر ایستگاه ثبت‌نام (سازگار با همه پوسته‌ها) */
const STATION_TONES: Record<StationAccent, StationTone> = {
  emerald: {
    card: 'bg-emerald-500/[0.055] border-emerald-500/35',
    rail: 'bg-gradient-to-b from-emerald-300 via-emerald-500 to-emerald-700',
    header: 'bg-emerald-500/[0.10] border-emerald-500/25',
    iconBox: 'bg-emerald-500/15 border-emerald-500/40 text-emerald-500',
    stepBadge: 'bg-emerald-500/15 border-emerald-500/40 text-emerald-500',
    iconText: 'text-emerald-500',
  },
  sky: {
    card: 'bg-sky-500/[0.055] border-sky-500/35',
    rail: 'bg-gradient-to-b from-sky-300 via-sky-500 to-blue-700',
    header: 'bg-sky-500/[0.10] border-sky-500/25',
    iconBox: 'bg-sky-500/15 border-sky-500/40 text-sky-500',
    stepBadge: 'bg-sky-500/15 border-sky-500/40 text-sky-500',
    iconText: 'text-sky-500',
  },
  violet: {
    card: 'bg-violet-500/[0.055] border-violet-500/35',
    rail: 'bg-gradient-to-b from-violet-300 via-violet-500 to-purple-700',
    header: 'bg-violet-500/[0.10] border-violet-500/25',
    iconBox: 'bg-violet-500/15 border-violet-500/40 text-violet-500',
    stepBadge: 'bg-violet-500/15 border-violet-500/40 text-violet-500',
    iconText: 'text-violet-500',
  },
};

interface StationCardProps {
  accent: StationAccent;
  step: string;
  title: string;
  subtitle: string;
  icon: React.ReactNode;
  accessory?: React.ReactNode;
  children: React.ReactNode;
  testId: string;
}

/** کارت ایستگاه با نوار رنگی کنار، هدر رنگی و آیکون متمایز */
const StationCard: React.FC<StationCardProps> = ({
  accent,
  step,
  title,
  subtitle,
  icon,
  accessory,
  children,
  testId,
}) => {
  const tone = STATION_TONES[accent];
  return (
    <section
      data-station={testId}
      data-station-accent={accent}
      className={cn('relative overflow-hidden rounded-2xl border-2 shadow-[var(--club-shadow)]', tone.card)}
    >
      <div className={cn('absolute inset-y-0 right-0 w-[5px]', tone.rail)} aria-hidden="true" />
      <div
        className={cn(
          'flex flex-wrap items-center justify-between gap-2 pr-5 sm:pr-6 pl-4 sm:pl-5 py-3 border-b',
          tone.header
        )}
      >
        <div className="flex items-center gap-3 min-w-0">
          <span
            className={cn(
              'w-10 h-10 rounded-xl border flex items-center justify-center shrink-0 shadow-inner',
              tone.iconBox
            )}
          >
            {icon}
          </span>
          <div className="min-w-0">
            <div className="flex items-center gap-2 flex-wrap">
              <span
                className={cn(
                  'px-2 py-0.5 rounded-md border text-[10.5px] font-black tnum shrink-0',
                  tone.stepBadge
                )}
              >
                گام {step}
              </span>
              <h2 className="font-black text-[15px] text-club-text tracking-tight">{title}</h2>
            </div>
            <p className="text-[11px] text-club-muted mt-1">{subtitle}</p>
          </div>
        </div>
        {accessory}
      </div>
      <div className="pr-5 sm:pr-6 pl-4 sm:pl-5 py-4 flex flex-col gap-4">{children}</div>
    </section>
  );
};

export const NewMemberPage: React.FC<Props> = ({ plansConfig, onCreateMember }) => {
  const cfg = plansConfig || DEFAULT_MODULES_CONFIG.plans;
  const [fullName, setFullName] = useState('');
  const [phone, setPhone] = useState('');
  const [nationalCode, setNationalCode] = useState('');
  const [gender, setGender] = useState<'آقا' | 'خانم'>('آقا');
  const [plan, setPlan] = useState<'daily' | '3days'>('daily');
  const [hasInsurance, setHasInsurance] = useState(false);
  const [paidAmount, setPaidAmount] = useState(cfg.dailyPriceToman);
  const [asDiscount, setAsDiscount] = useState(false);
  const [slots, setSlots] = useState<FingerSlotDraft[]>([
    { slotIndex: 1, fingerLabel: 'شست راست', enrolled: false, terminalFingerprintId: null, manualIdText: '' },
    { slotIndex: 2, fingerLabel: 'اشاره راست', enrolled: false, terminalFingerprintId: null, manualIdText: '' },
    { slotIndex: 3, fingerLabel: 'اشاره چپ', enrolled: false, terminalFingerprintId: null, manualIdText: '' },
  ]);
  const [capturingSlot, setCapturingSlot] = useState<number | null>(null);
  const [wizardSlot, setWizardSlot] = useState<{ slotIndex: number; label: string } | null>(null);
  const [fpNotice, setFpNotice] = useState<{
    kind: 'ok' | 'warn';
    text: string;
    suggestedId?: number | null;
    targetSlot?: number;
  } | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');

  const planPrice = plan === 'daily' ? cfg.dailyPriceToman : cfg.threeDaysPriceToman;
  const planSessions = plan === 'daily' ? cfg.dailySessions : cfg.threeDaysSessions;
  const planName = plan === 'daily' ? cfg.dailyTitle : cfg.threeDaysTitle;
  const total = planPrice + (hasInsurance ? cfg.insurancePriceToman : 0);
  const clampedPaid = Math.min(total, Math.max(0, paidAmount));
  const diff = Math.max(0, total - clampedPaid);
  const paidPct = total > 0 ? Math.round((clampedPaid / total) * 100) : 100;
  const diffPct = Math.max(0, 100 - paidPct);

  const enrolledCount = slots.filter((s) => s.enrolled).length;
  const identityReady = Boolean(fullName.trim() && phone.trim());
  const initials =
    fullName
      .trim()
      .split(/\s+/)
      .slice(0, 2)
      .map((w) => w[0])
      .join('‌') || 'آلفا';

  const selectPlan = (nextPlan: 'daily' | '3days') => {
    setPlan(nextPlan);
    const nextTotal =
      (nextPlan === 'daily' ? cfg.dailyPriceToman : cfg.threeDaysPriceToman) +
      (hasInsurance ? cfg.insurancePriceToman : 0);
    setPaidAmount(nextTotal);
    setAsDiscount(false);
  };

  const toggleInsurance = () => {
    setHasInsurance((prev) => {
      const next = !prev;
      setPaidAmount(planPrice + (next ? cfg.insurancePriceToman : 0));
      return next;
    });
  };

  const handleEnterNext = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return;
    e.preventDefault();
    const form = e.currentTarget.closest('[data-enter-form]');
    if (!form) return;
    const inputs = Array.from(form.querySelectorAll<HTMLInputElement>('input[data-step]')).sort(
      (a, b) => Number(a.dataset.step) - Number(b.dataset.step)
    );
    const idx = inputs.indexOf(e.currentTarget);
    if (idx >= 0 && idx + 1 < inputs.length) {
      inputs[idx + 1].focus();
      inputs[idx + 1].select();
    }
  };

  const formatTomanEdit = (n: number) => (n <= 0 ? '0' : n.toLocaleString('en-US'));
  const parseTomanEdit = (raw: string) => {
    const normalized = raw
      .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
      .replace(/[^0-9]/g, '');
    return normalized ? Math.min(999_999_999, Number(normalized)) : 0;
  };

  const captureFingerSlot = async (slotIndex: number, allocateFallback = false) => {
    if (capturingSlot !== null) return;
    setCapturingSlot(slotIndex);
    setFpNotice(null);
    try {
      const res = await apiPost<{
        ok: boolean;
        captured: boolean;
        terminalFingerprintId?: number | null;
        nextFreeFingerprintId?: number;
        message: string;
      }>('/api/hardware/fingerprint/capture', { timeoutSeconds: 10, allocateFallback });

      if (res.captured && res.terminalFingerprintId) {
        const usedByOther = slots.some(
          (s) => s.slotIndex !== slotIndex && s.enrolled && s.terminalFingerprintId === res.terminalFingerprintId
        );
        const finalId = usedByOther ? (res.nextFreeFingerprintId ?? res.terminalFingerprintId + 1) : res.terminalFingerprintId;
        setSlots((prev) =>
          prev.map((s) =>
            s.slotIndex === slotIndex
              ? { ...s, enrolled: true, terminalFingerprintId: finalId, manualIdText: String(finalId) }
              : s
          )
        );
        setFpNotice({ kind: 'ok', text: `انگشت ${faNum(slotIndex)} با کد اسکنر #${faNum(String(finalId))} آماده ثبت شد.` });
      } else {
        setFpNotice({
          kind: 'warn',
          text: res.message,
          suggestedId: res.nextFreeFingerprintId,
          targetSlot: slotIndex,
        });
      }
    } catch (e: any) {
      setFpNotice({ kind: 'warn', text: e?.message || 'خطا در ارتباط با اسکنر اثرانگشت .101' });
    } finally {
      setCapturingSlot(null);
    }
  };

  const applyManualFingerId = (slotIndex: number, rawId: string) => {
    const num = Number(rawId.replace(/[^0-9]/g, ''));
    if (!num || num <= 0) {
      setFpNotice({ kind: 'warn', text: 'لطفاً یک کد عددی معتبر برای دستگاه اثرانگشت وارد کنید.' });
      return;
    }
    setSlots((prev) =>
      prev.map((s) =>
        s.slotIndex === slotIndex
          ? { ...s, enrolled: true, terminalFingerprintId: num, manualIdText: String(num) }
          : s
      )
    );
    setFpNotice({ kind: 'ok', text: `کد اسکنر #${faNum(String(num))} روی انگشت ${faNum(slotIndex)} تنظیم شد.` });
  };

  const clearFingerSlot = (slotIndex: number) => {
    setSlots((prev) =>
      prev.map((s) =>
        s.slotIndex === slotIndex ? { ...s, enrolled: false, terminalFingerprintId: null, manualIdText: '' } : s
      )
    );
  };

  const submit = async () => {
    if (!fullName.trim()) {
      setErrorMsg('لطفاً نام و نام خانوادگی عضو را وارد کنید.');
      return;
    }
    if (!phone.trim()) {
      setErrorMsg('لطفاً شماره موبایل عضو را وارد کنید.');
      return;
    }
    setErrorMsg('');
    setSubmitting(true);
    try {
      const enrolledFingers = slots
        .filter((s) => s.enrolled)
        .map((s) => ({
          slotIndex: s.slotIndex,
          fingerLabel: s.fingerLabel,
          terminalFingerprintId: s.terminalFingerprintId,
        }));
      await onCreateMember({
        fullName: fullName.trim(),
        phone: phone.trim(),
        nationalCode: nationalCode.trim(),
        gender,
        planName,
        hasInsurance,
        paidAmount,
        treatRemainderAsDiscount: asDiscount,
        fingerprintsCount: enrolledFingers.length,
        fingerprints: enrolledFingers,
      });
    } catch (e: any) {
      setErrorMsg(e?.message || 'خطا در ثبت عضو جدید.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="flex flex-col gap-4 max-w-[1640px] mx-auto" data-enter-form>
      {/* Top Intake Header + Live Progress Stepper */}
      <div className="relative overflow-hidden hw-panel p-4 sm:p-5 flex flex-wrap items-center justify-between gap-3">
        <div
          className="absolute inset-y-0 right-0 w-1.5 bg-gradient-to-b from-emerald-400 via-sky-500 to-violet-500"
          aria-hidden="true"
        />
        <div className="flex items-center gap-3.5 pr-2">
          <div className="w-12 h-12 rounded-2xl bg-club-primary/15 border border-club-primary/40 text-club-primary flex items-center justify-center shrink-0 shadow-inner">
            <UserPlus className="w-6 h-6" />
          </div>
          <div>
            <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2 flex-wrap">
              <span>ثبت‌نام عضو جدید</span>
              <span className="text-[10.5px] font-mono px-2 py-0.5 rounded-md bg-club-primary/12 border border-club-primary/30 text-club-primary font-bold">
                FAST INTAKE
              </span>
            </h1>
            <p className="text-[11.5px] text-club-muted mt-1 leading-relaxed">
              سه گام رنگی: <b className="text-emerald-500">هویت</b>، <b className="text-sky-500">اشتراک و مالی</b> و{' '}
              <b className="text-violet-500">اثرانگشت</b> • ورود سریع با کلید Enter • محاسبه آنی بدهی و تخفیف
            </p>
          </div>
        </div>

        {/* Live 3-Stage Stepper Chips + Keyboard Hint */}
        <div className="flex flex-wrap items-center gap-2">
          <div className="flex items-center gap-1.5 hw-recessed px-2 py-1.5 rounded-xl border border-club-border text-[11px] font-extrabold tnum">
            <span
              className={cn(
                'inline-flex items-center gap-1.5 px-2 py-1 rounded-lg border transition-colors',
                identityReady
                  ? 'bg-emerald-500/12 border-emerald-500/35 text-emerald-500'
                  : 'bg-amber-500/10 border-amber-500/30 text-amber-500'
              )}
            >
              <span
                className={cn(
                  'w-2 h-2 rounded-full',
                  identityReady ? 'bg-emerald-400' : 'bg-amber-400 animate-pulse'
                )}
              />
              ۱. هویت
            </span>
            <span className="text-club-muted/40">‹</span>
            <span className="inline-flex items-center gap-1.5 px-2 py-1 rounded-lg border bg-sky-500/12 border-sky-500/35 text-sky-500">
              <span className="w-2 h-2 rounded-full bg-sky-400" />
              ۲. اشتراک و مالی
            </span>
            <span className="text-club-muted/40">‹</span>
            <span
              className={cn(
                'inline-flex items-center gap-1.5 px-2 py-1 rounded-lg border transition-colors',
                enrolledCount > 0
                  ? 'bg-violet-500/12 border-violet-500/35 text-violet-500'
                  : 'bg-club-surface2 border-club-border text-club-muted'
              )}
            >
              <span
                className={cn(
                  'w-2 h-2 rounded-full',
                  enrolledCount > 0 ? 'bg-violet-400' : 'bg-zinc-600'
                )}
              />
              ۳. اثرانگشت ({faNum(enrolledCount)}/۳)
            </span>
          </div>

          <span className="px-2.5 py-1.5 rounded-xl bg-club-recessed border border-club-border text-[11px] font-bold text-club-muted inline-flex items-center gap-1.5">
            <CornerDownLeft className="w-3.5 h-3.5 text-club-primary" />
            <span>Enter = فیلد بعدی</span>
          </span>
        </div>
      </div>

      {errorMsg && (
        <div
          role="alert"
          className="rounded-xl bg-rose-500/12 border-2 border-rose-500/45 px-4 py-3 text-[12px] font-bold text-rose-400 flex items-center gap-2"
        >
          <Shield className="w-4 h-4 shrink-0" />
          <span>{errorMsg}</span>
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        {/* Right (RTL main): 3 color-coded Stations */}
        <div className="lg:col-span-8 flex flex-col gap-5">
          {/* Station 1: Member Identity — Emerald */}
          <StationCard
            accent="emerald"
            step="۱"
            testId="identity"
            title="مشخصات فردی عضو"
            subtitle="نام و شماره تماس برای ایجاد پرونده و صدور کارت"
            icon={<IdCard className="w-5 h-5" />}
            accessory={
              identityReady ? (
                <span className="px-2.5 py-1 rounded-full bg-emerald-500/15 border border-emerald-500/40 text-emerald-500 text-[11px] font-extrabold inline-flex items-center gap-1">
                  <CheckCircle2 className="w-3.5 h-3.5" />
                  <span>هویت تکمیل شد</span>
                </span>
              ) : (
                <span className="px-2.5 py-1 rounded-full bg-club-surface2 border border-club-border text-club-muted text-[11px] font-bold inline-flex items-center gap-1">
                  <span className="w-1.5 h-1.5 rounded-full bg-amber-400 animate-pulse" />
                  <span>در انتظار نام و موبایل</span>
                </span>
              )
            }
          >
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">نام و نام خانوادگی *</label>
                <div className="hw-recessed mt-1 flex items-center gap-2 px-3 h-10 rounded-xl border border-club-border focus-within:border-club-primary transition-colors">
                  <User className="w-4 h-4 text-club-muted shrink-0" />
                  <input
                    data-step="1"
                    placeholder="مثلاً آرش رضایی"
                    value={fullName}
                    onChange={(e) => setFullName(e.target.value)}
                    onKeyDown={handleEnterNext}
                    className="w-full bg-transparent text-[13px] font-bold outline-none"
                  />
                </div>
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">شماره موبایل *</label>
                <div className="hw-recessed mt-1 flex items-center gap-2 px-3 h-10 rounded-xl border border-club-border focus-within:border-club-primary transition-colors">
                  <Smartphone className="w-4 h-4 text-club-muted shrink-0" />
                  <input
                    data-step="2"
                    dir="ltr"
                    placeholder="0912..."
                    value={phone}
                    onChange={(e) => setPhone(e.target.value)}
                    onKeyDown={handleEnterNext}
                    className="w-full bg-transparent text-[13px] font-mono text-left tnum font-bold outline-none"
                  />
                </div>
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">کد ملی (اختیاری)</label>
                <div className="hw-recessed mt-1 flex items-center gap-2 px-3 h-10 rounded-xl border border-club-border focus-within:border-club-primary transition-colors">
                  <CreditCard className="w-4 h-4 text-club-muted shrink-0" />
                  <input
                    data-step="3"
                    dir="ltr"
                    placeholder="اختیاری"
                    value={nationalCode}
                    onChange={(e) => setNationalCode(e.target.value)}
                    onKeyDown={handleEnterNext}
                    className="w-full bg-transparent text-[13px] font-mono text-left tnum outline-none"
                  />
                </div>
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">بخش / جنسیت</label>
                <div className="mt-1 hw-recessed p-1 rounded-xl border border-club-border grid grid-cols-2 gap-1 h-10">
                  {(['آقا', 'خانم'] as const).map((g) => {
                    const active = gender === g;
                    return (
                      <button
                        key={g}
                        type="button"
                        onClick={() => setGender(g)}
                        className={cn(
                          'rounded-lg text-[12px] font-black transition-all flex items-center justify-center gap-1.5',
                          active
                            ? g === 'آقا'
                              ? 'bg-club-primary text-slate-950 shadow-sm'
                              : 'bg-sky-500 text-slate-950 shadow-sm'
                            : 'text-club-muted hover:text-club-text'
                        )}
                      >
                        <span
                          className={cn(
                            'w-1.5 h-1.5 rounded-full',
                            active ? 'bg-slate-950' : 'bg-club-muted/40'
                          )}
                        />
                        <span>{g}</span>
                      </button>
                    );
                  })}
                </div>
              </div>
            </div>
          </StationCard>

          {/* Station 2: Plan Pads, Insurance Switch & Financial Allocation — Sky */}
          <StationCard
            accent="sky"
            step="۲"
            testId="plan-finance"
            title="انتخاب پلن ورزشی، بیمه و محاسبه پرداخت"
            subtitle="تغییر پلن یا بیمه، مبلغ نهایی را به‌صورت خودکار به‌روزرسانی می‌کند"
            icon={<Dumbbell className="w-5 h-5" />}
            accessory={
              <span className="px-3 py-1.5 rounded-xl bg-sky-500/12 border border-sky-500/40 text-[12px] font-black text-sky-500 tnum">
                جمع کل: {faNum(total)} تومان
              </span>
            }
          >
            {/* Hardware Plan Pads */}
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {(
                [
                  {
                    key: 'daily' as const,
                    title: cfg.dailyTitle,
                    sessions: cfg.dailySessions,
                    price: cfg.dailyPriceToman,
                    sub: 'مناسب تمرین روزانه و بدنسازی حرفه‌ای',
                  },
                  {
                    key: '3days' as const,
                    title: cfg.threeDaysTitle,
                    sessions: cfg.threeDaysSessions,
                    price: cfg.threeDaysPriceToman,
                    sub: 'برنامه یک‌روزدرمیان استاندارد باشگاه',
                  },
                ]
              ).map((p) => {
                const isSelected = plan === p.key;
                return (
                  <button
                    key={p.key}
                    type="button"
                    onClick={() => selectPlan(p.key)}
                    className={cn(
                      'p-3.5 rounded-2xl border text-right transition-all relative overflow-hidden group',
                      isSelected
                        ? 'bg-club-primary/14 border-club-primary shadow-[0_0_0_1px_rgba(16,185,129,0.25)]'
                        : 'bg-club-recessed border-club-border hover:border-club-borderStrong'
                    )}
                  >
                    <div className="flex items-start justify-between gap-2">
                      <div className="flex items-center gap-2">
                        <span
                          className={cn(
                            'w-2.5 h-2.5 rounded-full transition-all',
                            isSelected
                              ? 'bg-club-primary shadow-[0_0_8px_var(--club-primary)]'
                              : 'bg-zinc-600'
                          )}
                        />
                        <span className="font-black text-[13.5px]">{p.title}</span>
                      </div>
                      <span
                        className={cn(
                          'text-[10.5px] px-2.5 py-0.5 rounded-full font-extrabold tnum',
                          isSelected
                            ? 'bg-club-primary text-slate-950'
                            : 'bg-club-surface2 text-club-muted'
                        )}
                      >
                        {faNum(p.sessions)} جلسه
                      </span>
                    </div>
                    <div className="text-[11px] text-club-muted mt-1">{p.sub}</div>
                    <div className="mt-3 flex items-baseline justify-between">
                      <span className={cn('text-[16px] font-black tnum', isSelected ? 'text-club-primary' : 'text-club-text')}>
                        {faNum(p.price)} <span className="text-[11px] font-bold">تومان</span>
                      </span>
                      <span className="text-[10px] font-mono text-club-muted">۳۰ روزه</span>
                    </div>
                  </button>
                );
              })}
            </div>

            {/* 1-Year Insurance Hardware Toggle Switch */}
            <button
              type="button"
              role="switch"
              aria-checked={hasInsurance}
              onClick={toggleInsurance}
              className={cn(
                'p-3.5 rounded-2xl border flex items-center justify-between gap-3 transition-all',
                hasInsurance
                  ? 'bg-sky-500/14 border-sky-500/55 shadow-[0_0_0_1px_rgba(56,189,248,0.2)]'
                  : 'bg-club-recessed border-club-border hover:border-club-borderStrong'
              )}
            >
              <div className="flex items-center gap-3 text-right">
                <div
                  className={cn(
                    'w-9 h-9 rounded-xl flex items-center justify-center border shrink-0 transition-colors',
                    hasInsurance
                      ? 'bg-sky-500/20 border-sky-500/40 text-sky-300'
                      : 'bg-club-surface2 border-club-border text-club-muted'
                  )}
                >
                  <Shield className="w-5 h-5" />
                </div>
                <div>
                  <div className="text-[13px] font-black text-sky-300 tnum">
                    بیمه ورزشی ۱ ساله (+{faNum(cfg.insurancePriceToman)} تومان)
                  </div>
                  <div className="text-[11px] text-club-muted">
                    فعال‌سازی فوری از امروز با محاسبه اتوماتیک تاریخ انقضای ۱۲ ماهه
                  </div>
                </div>
              </div>
              {/* Pill Switch */}
              <div
                className={cn(
                  'w-12 h-6 rounded-full p-0.5 transition-colors flex items-center shrink-0 border',
                  hasInsurance ? 'bg-sky-500 border-sky-400 justify-start' : 'bg-club-surface2 border-club-border justify-end'
                )}
              >
                <span className="w-5 h-5 rounded-full bg-white shadow" />
              </div>
            </button>

            {/* Financial Input + Allocation Progress Bar */}
            <div className="rounded-2xl bg-club-recessed border border-club-border p-3.5 flex flex-col gap-3">
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-3.5">
                <div>
                  <div className="flex items-center justify-between gap-1">
                    <label className="text-[11.5px] text-club-muted font-bold flex items-center gap-1">
                      <Wallet className="w-3.5 h-3.5 text-club-primary" />
                      <span>مبلغ دریافتی الان (تومان)</span>
                    </label>
                    <div className="flex items-center gap-1">
                      <button
                        type="button"
                        onClick={() => setPaidAmount(total)}
                        className="text-[10px] font-extrabold px-2 py-0.5 rounded bg-emerald-500/15 text-emerald-400 hover:bg-emerald-500/25"
                      >
                        کامل
                      </button>
                      <button
                        type="button"
                        onClick={() => setPaidAmount(1500000)}
                        className="text-[10px] font-bold px-2 py-0.5 rounded bg-club-surface2 text-club-muted hover:text-club-text tnum"
                      >
                        ۱.۵ م
                      </button>
                      <button
                        type="button"
                        onClick={() => setPaidAmount(1000000)}
                        className="text-[10px] font-bold px-2 py-0.5 rounded bg-club-surface2 text-club-muted hover:text-club-text tnum"
                      >
                        ۱ م
                      </button>
                      <button
                        type="button"
                        onClick={() => {
                          setPaidAmount(0);
                          setAsDiscount(false);
                        }}
                        className="text-[10px] font-bold px-2 py-0.5 rounded bg-rose-500/12 text-rose-400 hover:bg-rose-500/20"
                      >
                        صفر
                      </button>
                    </div>
                  </div>
                  <input
                    data-step="4"
                    type="text"
                    inputMode="numeric"
                    dir="ltr"
                    value={formatTomanEdit(paidAmount)}
                    onChange={(e) => setPaidAmount(parseTomanEdit(e.target.value))}
                    onKeyDown={handleEnterNext}
                    className="hw-panel mt-1.5 w-full px-3 h-10 rounded-xl text-[14.5px] font-mono tnum text-left font-black text-emerald-400 outline-none focus:border-club-primary"
                  />
                </div>

                <div>
                  <label className="text-[11.5px] text-club-muted font-bold tnum">
                    تکلیف باقیمانده ({faNum(diff)} تومان)
                  </label>
                  <div className="mt-1.5 hw-panel p-1 rounded-xl grid grid-cols-2 gap-1 h-10">
                    <button
                      type="button"
                      onClick={() => setAsDiscount(false)}
                      className={cn(
                        'rounded-lg text-[11.5px] font-black transition-all',
                        !asDiscount
                          ? diff > 0
                            ? 'bg-rose-500 text-white'
                            : 'bg-club-surface2 text-club-text'
                          : 'text-club-muted hover:text-club-text'
                      )}
                    >
                      بدهی عضو
                    </button>
                    <button
                      type="button"
                      onClick={() => setAsDiscount(true)}
                      className={cn(
                        'rounded-lg text-[11.5px] font-black transition-all',
                        asDiscount
                          ? 'bg-sky-500 text-slate-950'
                          : 'text-club-muted hover:text-club-text'
                      )}
                    >
                      ثبت تخفیف
                    </button>
                  </div>
                </div>
              </div>

              {/* Allocation Meter Bar */}
              <div className="flex flex-col gap-1.5">
                <div className="h-2 rounded-full bg-club-surface2 overflow-hidden flex">
                  <div
                    className="h-full bg-emerald-400 transition-all duration-300"
                    style={{ width: `${paidPct}%` }}
                  />
                  {diffPct > 0 && (
                    <div
                      className={cn(
                        'h-full transition-all duration-300',
                        asDiscount ? 'bg-sky-400' : 'bg-rose-400'
                      )}
                      style={{ width: `${diffPct}%` }}
                    />
                  )}
                </div>
                <div className="flex items-center justify-between text-[10.5px] font-bold tnum">
                  <span className="text-emerald-400">
                    پرداخت‌شده: {faNum(paidPct)}٪ ({faNum(clampedPaid)} تومان)
                  </span>
                  {diff > 0 ? (
                    <span className={asDiscount ? 'text-sky-400' : 'text-rose-400'}>
                      {asDiscount ? 'تخفیف' : 'مانده بدهی'}: {faNum(diffPct)}٪ ({faNum(diff)} تومان)
                    </span>
                  ) : (
                    <span className="text-emerald-400">تسویه کامل هنگام ثبت</span>
                  )}
                </div>
              </div>
            </div>
          </StationCard>

          {/* Station 3: 3-Fingerprint Enrollment Hardware Deck — Violet */}
          <StationCard
            accent="violet"
            step="۳"
            testId="biometrics"
            title="ثبت تا ۳ اثر انگشت (.۱۰۱ ورود و .۱۰۲ کمدها)"
            subtitle="امکان اسکن مستقیم از دستگاه، دریافت کد خودکار یا ثبت کد دستی"
            icon={<ScanLine className="w-5 h-5" />}
            accessory={
              <div className="flex items-center gap-1.5 px-3 py-1.5 rounded-full bg-club-surface2 border border-violet-500/30">
                {slots.map((s) => (
                  <span
                    key={s.slotIndex}
                    className={cn(
                      'w-2.5 h-2.5 rounded-full transition-all',
                      s.enrolled ? 'bg-violet-400 shadow-[0_0_8px_#8b5cf6]' : 'bg-zinc-600'
                    )}
                  />
                ))}
                <span className="text-[11px] font-black text-violet-500 mr-1 tnum">
                  {faNum(enrolledCount)} / ۳
                </span>
              </div>
            }
          >
            {fpNotice && (
              <div
                className={cn(
                  'rounded-xl border px-3.5 py-2.5 text-[11.5px] font-bold flex flex-wrap items-center justify-between gap-2',
                  fpNotice.kind === 'ok'
                    ? 'border-emerald-500/35 bg-emerald-500/10 text-club-ok'
                    : 'border-amber-500/40 bg-amber-500/10 text-club-warning'
                )}
              >
                <span>{fpNotice.text}</span>
                {fpNotice.kind === 'warn' && fpNotice.suggestedId && fpNotice.targetSlot && (
                  <button
                    type="button"
                    onClick={() => captureFingerSlot(fpNotice.targetSlot!, true)}
                    className="px-2.5 py-1 rounded-lg bg-amber-500/20 border border-amber-500/40 text-[11px] font-extrabold hover:bg-amber-500/30"
                  >
                    تخصیص کد پیشنهادی #{faNum(String(fpNotice.suggestedId))}
                  </button>
                )}
              </div>
            )}

            <div className="grid grid-cols-1 md:grid-cols-3 gap-3">
              {slots.map((slot) => {
                const isCapturing = capturingSlot === slot.slotIndex;
                return (
                  <div
                    key={slot.slotIndex}
                    data-finger-slot={slot.slotIndex}
                    className={cn(
                      'p-3.5 rounded-2xl border flex flex-col justify-between gap-3 transition-all',
                      slot.enrolled
                        ? 'bg-violet-500/10 border-violet-500/50 shadow-[0_0_0_1px_rgba(139,92,246,0.22)]'
                        : isCapturing
                        ? 'bg-sky-500/10 border-sky-400/60'
                        : 'bg-club-recessed border-club-border'
                    )}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2.5">
                        <div
                          className={cn(
                            'w-9 h-9 rounded-xl flex items-center justify-center border shrink-0 transition-all',
                            slot.enrolled
                              ? 'bg-violet-500/20 border-violet-500/50 text-violet-400'
                              : isCapturing
                              ? 'bg-sky-500/20 border-sky-400 text-sky-300 animate-pulse'
                              : 'bg-club-surface2 border-club-border text-club-muted'
                          )}
                        >
                          {isCapturing ? (
                            <Loader2 className="w-4 h-4 animate-spin text-sky-300" />
                          ) : slot.enrolled ? (
                            <Check className="w-4 h-4" />
                          ) : (
                            <Fingerprint className="w-4 h-4" />
                          )}
                        </div>
                        <div>
                          <div className="text-[12.5px] font-black tnum">انگشت {faNum(slot.slotIndex)}</div>
                          <div className="text-[10.5px] text-club-muted">{slot.fingerLabel}</div>
                        </div>
                      </div>

                      {slot.enrolled && slot.terminalFingerprintId && (
                        <span
                          dir="ltr"
                          className="px-2 py-0.5 rounded-lg bg-violet-500/15 border border-violet-500/35 font-mono text-[10.5px] font-black text-violet-300"
                        >
                          #{slot.terminalFingerprintId}
                        </span>
                      )}
                    </div>

                    <div className="flex flex-col gap-1.5">
                      <button
                        type="button"
                        data-enroll-wizard={slot.slotIndex}
                        disabled={capturingSlot !== null}
                        onClick={() => setWizardSlot({ slotIndex: slot.slotIndex, label: slot.fingerLabel })}
                        className="w-full h-8 px-2.5 rounded-lg bg-violet-500/20 border border-violet-500/45 text-violet-200 hover:bg-violet-500/30 text-[11px] font-extrabold inline-flex items-center justify-center gap-1.5 disabled:opacity-50"
                      >
                        <Fingerprint className="w-3.5 h-3.5" />
                        <span>ثبت ۳مرحله‌ای (سبک برنا)</span>
                      </button>

                      <div className="flex items-center gap-1.5">
                        <button
                          type="button"
                          data-enroll-scan={slot.slotIndex}
                          disabled={capturingSlot !== null}
                          onClick={() => captureFingerSlot(slot.slotIndex, false)}
                          className="hw-btn-primary flex-1 h-8 px-2.5 text-[11px] inline-flex items-center justify-center gap-1 disabled:opacity-50"
                        >
                          <Radio className={cn('w-3 h-3', isCapturing && 'animate-pulse')} />
                          <span>{isCapturing ? 'در حال اسکن...' : 'اسکن .۱۰۱'}</span>
                        </button>

                        {slot.enrolled ? (
                          <button
                            type="button"
                            onClick={() => clearFingerSlot(slot.slotIndex)}
                            title="حذف این انگشت"
                            className="h-8 px-2.5 rounded-lg border border-rose-500/35 bg-rose-500/10 text-club-danger hover:bg-rose-500/20"
                          >
                            <Trash2 className="w-3.5 h-3.5" />
                          </button>
                        ) : (
                          <button
                            type="button"
                            data-enroll-auto={slot.slotIndex}
                            disabled={capturingSlot !== null}
                            onClick={() => captureFingerSlot(slot.slotIndex, true)}
                            title="تخصیص خودکار شناسه اسکنر"
                            className="hw-btn-ghost h-8 px-2.5 text-[10.5px]"
                          >
                            کد خودکار
                          </button>
                        )}
                      </div>

                      <div className="flex items-center gap-1">
                        <input
                          type="number"
                          dir="ltr"
                          placeholder="کد دستی دستگاه..."
                          value={slot.manualIdText}
                          onChange={(e) =>
                            setSlots((prev) =>
                              prev.map((s) =>
                                s.slotIndex === slot.slotIndex ? { ...s, manualIdText: e.target.value } : s
                              )
                            )
                          }
                          className="hw-panel flex-1 min-w-0 h-7 px-2 rounded-lg text-[11px] font-mono outline-none"
                        />
                        <button
                          type="button"
                          onClick={() => applyManualFingerId(slot.slotIndex, slot.manualIdText)}
                          className="hw-btn-ghost h-7 px-2 text-[10.5px] inline-flex items-center gap-1 shrink-0"
                        >
                          <KeyRound className="w-3 h-3" />
                          <span>ثبت</span>
                        </button>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>
          </StationCard>
        </div>

        {/* Left: Metallic ALPHA VIP Member Pass + Submission Rail */}
        <div className="lg:col-span-4 flex flex-col gap-3.5 sticky top-[72px]">
          <div
            data-vip-pass
            className="rounded-2xl bg-gradient-to-br from-[#141821] via-[#0e1117] to-[#090b0f] text-white border border-white/15 ring-1 ring-club-primary/35 p-5 flex flex-col gap-4 shadow-2xl relative overflow-hidden"
          >
            {/* Subtle hardware hairline glow */}
            <div className="absolute -top-12 -left-12 w-40 h-40 rounded-full bg-club-primary/15 blur-2xl pointer-events-none" />
            <div className="absolute inset-x-0 top-0 h-[1px] bg-gradient-to-r from-transparent via-white/30 to-transparent" />

            <div className="flex items-center justify-between relative z-10">
              <div className="flex items-center gap-3 min-w-0">
                <div className="w-12 h-12 rounded-2xl border border-club-primary/50 bg-club-primary/15 flex items-center justify-center font-black text-[14px] text-club-primary shrink-0 shadow-inner">
                  {initials}
                </div>
                <div className="min-w-0">
                  <div className="text-[10px] font-mono font-bold text-club-primary tracking-widest flex items-center gap-1">
                    <Sparkles className="w-3 h-3" />
                    <span>ALPHA FITNESS GYM • PASS</span>
                  </div>
                  <div className="text-[16px] font-black mt-0.5 truncate">
                    {fullName.trim() || 'نام عضو جدید'}
                  </div>
                  <div className="text-[11px] text-zinc-400 mt-0.5 tnum flex items-center gap-1.5 flex-wrap">
                    <span>{gender}</span>
                    <span>•</span>
                    <span>{planName} ({faNum(planSessions)} جلسه)</span>
                  </div>
                </div>
              </div>
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-8 h-8 opacity-90 shrink-0" />
            </div>

            {/* Biometric & Insurance Status Badges inside VIP Card */}
            <div className="flex flex-wrap items-center justify-between gap-2 rounded-xl bg-white/[0.04] border border-white/10 px-3 py-2 relative z-10">
              <div className="flex items-center gap-1.5 text-[11px]">
                <span className="text-zinc-400 font-bold">بیومتریک:</span>
                {slots.map((s) => (
                  <span
                    key={s.slotIndex}
                    title={s.fingerLabel}
                    className={cn(
                      'inline-flex items-center gap-1 px-1.5 py-0.5 rounded text-[10px] font-mono font-bold',
                      s.enrolled
                        ? 'bg-emerald-500/20 text-emerald-300 border border-emerald-500/35'
                        : 'bg-white/5 text-zinc-500 border border-white/10'
                    )}
                  >
                    <span className={cn('w-1.5 h-1.5 rounded-full', s.enrolled ? 'bg-emerald-400' : 'bg-zinc-600')} />
                    {s.enrolled && s.terminalFingerprintId ? `#${s.terminalFingerprintId}` : `F${s.slotIndex}`}
                  </span>
                ))}
              </div>
              <span
                className={cn(
                  'px-2 py-0.5 rounded-full text-[10px] font-extrabold border',
                  hasInsurance
                    ? 'bg-sky-500/20 border-sky-400/40 text-sky-300'
                    : 'bg-white/5 border-white/10 text-zinc-500'
                )}
              >
                {hasInsurance ? 'بیمه ۱ ساله ✓' : 'بدون بیمه'}
              </span>
            </div>

            {/* Live Financial Ledger */}
            <div className="grid grid-cols-3 gap-2 rounded-xl bg-black/50 border border-white/10 p-3 text-center relative z-10">
              <div>
                <div className="text-[10px] text-zinc-400">جمع کل</div>
                <div className="text-[13.5px] font-black mt-0.5 tnum">{faNum(total)}</div>
              </div>
              <div>
                <div className="text-[10px] text-zinc-400">{asDiscount ? 'تخفیف' : 'بدهی'}</div>
                <div
                  className={cn(
                    'text-[13.5px] font-black mt-0.5 tnum',
                    asDiscount ? 'text-sky-400' : diff > 0 ? 'text-rose-400' : 'text-zinc-400'
                  )}
                >
                  {faNum(diff)}
                </div>
              </div>
              <div>
                <div className="text-[10px] text-zinc-400">پرداختی</div>
                <div className="text-[13.5px] font-black mt-0.5 text-emerald-400 tnum">
                  {faNum(paidAmount)}
                </div>
              </div>
            </div>

            <div className="flex items-center justify-between text-[11px] text-zinc-400 border-t border-white/10 pt-3 tnum relative z-10">
              <span dir="ltr" className="font-mono">{phone || '0912 --- ----'}</span>
              <span>کد ملی: {nationalCode || '—'}</span>
            </div>
          </div>

          {/* Itemized Quick Receipt */}
          <div
            data-quick-receipt
            className="relative overflow-hidden rounded-2xl bg-sky-500/[0.06] border-2 border-sky-500/25 shadow-[var(--club-shadow)] p-3.5 pl-4 flex flex-col gap-2 text-[11.5px] tnum"
          >
            <div className="absolute inset-y-0 left-0 w-[4px] bg-gradient-to-b from-sky-300 via-sky-500 to-blue-700" aria-hidden="true" />
            <div className="flex items-center justify-between text-club-muted">
              <span>شهریه {planName}:</span>
              <span className="font-bold text-club-text">{faNum(planPrice)} تومان</span>
            </div>
            <div className="flex items-center justify-between text-club-muted">
              <span>بیمه ورزشی ۱ ساله:</span>
              <span className={cn('font-bold', hasInsurance ? 'text-sky-400' : 'text-club-muted')}>
                {hasInsurance ? `${faNum(cfg.insurancePriceToman)} تومان` : 'ندارد'}
              </span>
            </div>
            <div className="border-t border-club-border pt-2 flex items-center justify-between font-black text-[12.5px]">
              <span>مبلغ نهایی فاکتور:</span>
              <span className="text-club-primary">{faNum(total)} تومان</span>
            </div>
          </div>

          <button
            type="button"
            disabled={submitting}
            onClick={submit}
            className="hw-btn-primary w-full py-3.5 text-[13.5px] inline-flex items-center justify-center gap-2 shadow-lg hover:brightness-110 transition-all"
          >
            <UserPlus className="w-4 h-4" />
            <span>{submitting ? 'در حال ثبت در هسته...' : 'ثبت نهایی عضو و فعال‌سازی اشتراک'}</span>
          </button>
        </div>
      </div>
      <FingerprintEnrollWizard
        open={Boolean(wizardSlot)}
        memberId={null}
        memberName={fullName.trim() || undefined}
        slotIndex={wizardSlot?.slotIndex ?? 1}
        fingerLabel={wizardSlot?.label ?? 'شست راست'}
        onClose={() => setWizardSlot(null)}
        onCompleted={(session) => {
          const assignedId = session.terminalFingerprintId ?? null;
          setSlots((prev) =>
            prev.map((s) =>
              s.slotIndex === session.slotIndex
                ? {
                    ...s,
                    enrolled: true,
                    terminalFingerprintId: assignedId,
                    manualIdText: assignedId ? String(assignedId) : s.manualIdText,
                  }
                : s
            )
          );
          setFpNotice({
            kind: 'ok',
            text: `اثرانگشت ${session.fingerLabel} با شناسه #${assignedId ?? '—'} در ۳ مرحله آماده ثبت شد.`,
          });
        }}
      />
    </div>
  );
};
