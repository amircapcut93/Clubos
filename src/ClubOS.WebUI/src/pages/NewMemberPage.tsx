import React, { useState } from 'react';
import { Fingerprint, Check, Shield, UserPlus, Sparkles, Radio, Trash2, KeyRound, Loader2 } from 'lucide-react';
import type { RuntimeModulesConfig } from '../types/clubos';
import { DEFAULT_MODULES_CONFIG } from '../types/clubos';
import { apiPost, faNum } from '../api/client';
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
  const [fpNotice, setFpNotice] = useState<{ kind: 'ok' | 'warn'; text: string; suggestedId?: number | null; targetSlot?: number } | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const [errorMsg, setErrorMsg] = useState('');

  const planPrice = plan === 'daily' ? cfg.dailyPriceToman : cfg.threeDaysPriceToman;
  const planName = plan === 'daily' ? cfg.dailyTitle : cfg.threeDaysTitle;
  const total = planPrice + (hasInsurance ? cfg.insurancePriceToman : 0);
  const diff = Math.max(0, total - paidAmount);
  const enrolledCount = slots.filter((s) => s.enrolled).length;
  const initials = fullName.trim().slice(0, 2) || 'آلفا';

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
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight">ثبت‌نام عضو جدید — پذیرش سریع</h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            پرش فیلدها با کلید Enter • محاسبه آنی شهریه، بیمه ۱ ساله، تخفیف/بدهی و ثبت ۳ اثر انگشت
          </p>
        </div>
        <span className="px-3 py-1 rounded-full text-[11px] font-extrabold bg-club-primary/15 text-club-primary border border-club-primary/30 inline-flex items-center gap-1.5">
          <Sparkles className="w-3.5 h-3.5" />
          <span>ثبت استاندارد زیر ۱۵ ثانیه</span>
        </span>
      </div>

      {errorMsg && (
        <div className="rounded-xl bg-rose-500/12 border border-rose-500/40 px-4 py-2.5 text-[12px] font-bold text-rose-400">
          {errorMsg}
        </div>
      )}

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        {/* Right: 3-Step Registration Deck */}
        <div className="lg:col-span-8 flex flex-col gap-4">
          {/* Step 1: Identity */}
          <div className="hw-panel p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[13.5px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center text-[11.5px] tnum">
                ۱
              </span>
              <span>مشخصات فردی عضو</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">نام و نام خانوادگی *</label>
                <input
                  data-step="1"
                  placeholder="مثلاً آرش رضایی"
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  onKeyDown={handleEnterNext}
                  className="hw-recessed mt-1 w-full px-3 h-10 rounded-xl text-[13px] outline-none focus:border-club-primary"
                />
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">شماره موبایل *</label>
                <input
                  data-step="2"
                  dir="ltr"
                  placeholder="0912..."
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                  onKeyDown={handleEnterNext}
                  className="hw-recessed mt-1 w-full px-3 h-10 rounded-xl text-[13px] font-mono text-left tnum outline-none focus:border-club-primary"
                />
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">کد ملی (اختیاری)</label>
                <input
                  data-step="3"
                  dir="ltr"
                  placeholder="اختیاری"
                  value={nationalCode}
                  onChange={(e) => setNationalCode(e.target.value)}
                  onKeyDown={handleEnterNext}
                  className="hw-recessed mt-1 w-full px-3 h-10 rounded-xl text-[13px] font-mono text-left tnum outline-none focus:border-club-primary"
                />
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold">جنسیت</label>
                <div className="mt-1 grid grid-cols-2 gap-2">
                  {(['آقا', 'خانم'] as const).map((g) => (
                    <button
                      key={g}
                      type="button"
                      onClick={() => setGender(g)}
                      className={cn(
                        'h-10 rounded-xl text-[12.5px] font-extrabold border transition-all',
                        gender === g
                          ? 'bg-club-primary/15 border-club-primary text-club-primary'
                          : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
                      )}
                    >
                      {g}
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </div>

          {/* Step 2: Plan, Insurance & Toman Calculator */}
          <div className="hw-panel p-4 flex flex-col gap-3.5">
            <div className="flex items-center gap-2 font-black text-[13.5px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center text-[11.5px] tnum">
                ۲
              </span>
              <span>تعرفه ورزشی، بیمه ۱ ساله و محاسبه پرداخت</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <button
                type="button"
                onClick={() => selectPlan('daily')}
                className={cn(
                  'p-3.5 rounded-xl border text-right transition-all',
                  plan === 'daily'
                    ? 'bg-club-primary/12 border-club-primary'
                    : 'bg-club-recessed border-club-border hover:border-club-borderStrong'
                )}
              >
                <div className="flex items-center justify-between">
                  <span className="font-black text-[13.5px]">{cfg.dailyTitle}</span>
                  <span className="text-[11px] px-2 py-0.5 rounded-full bg-club-primary/15 text-club-primary font-bold tnum">
                    {faNum(cfg.dailySessions)} جلسه
                  </span>
                </div>
                <div className="text-[15px] font-black text-club-primary mt-2 tnum">
                  {faNum(cfg.dailyPriceToman)} تومان
                </div>
              </button>

              <button
                type="button"
                onClick={() => selectPlan('3days')}
                className={cn(
                  'p-3.5 rounded-xl border text-right transition-all',
                  plan === '3days'
                    ? 'bg-club-primary/12 border-club-primary'
                    : 'bg-club-recessed border-club-border hover:border-club-borderStrong'
                )}
              >
                <div className="flex items-center justify-between">
                  <span className="font-black text-[13.5px]">{cfg.threeDaysTitle}</span>
                  <span className="text-[11px] px-2 py-0.5 rounded-full bg-club-surface2 text-club-muted font-bold tnum">
                    {faNum(cfg.threeDaysSessions)} جلسه
                  </span>
                </div>
                <div className="text-[15px] font-black text-club-secondary mt-2 tnum">
                  {faNum(cfg.threeDaysPriceToman)} تومان
                </div>
              </button>
            </div>

            {/* 1-Year Insurance Toggle */}
            <button
              type="button"
              onClick={toggleInsurance}
              className={cn(
                'p-3 rounded-xl border flex items-center justify-between transition-all',
                hasInsurance
                  ? 'bg-sky-500/12 border-sky-500/50'
                  : 'bg-club-recessed border-club-border hover:border-club-borderStrong'
              )}
            >
              <div className="flex items-center gap-2.5 text-right">
                <Shield className="w-4 h-4 text-sky-400 shrink-0" />
                <div>
                  <div className="text-[12.5px] font-extrabold text-sky-400 tnum">
                    بیمه ورزشی ۱ ساله (+{faNum(cfg.insurancePriceToman)} تومان)
                  </div>
                  <div className="text-[11px] text-club-muted">
                    ثبت تاریخ شروع امروز با اعتبار ۱۲ ماهه خودکار
                  </div>
                </div>
              </div>
              <span
                className={cn(
                  'px-3 py-1 rounded-full text-[11px] font-extrabold border',
                  hasInsurance
                    ? 'bg-sky-500/20 border-sky-500/40 text-sky-300'
                    : 'bg-club-surface2 border-club-border text-club-muted'
                )}
              >
                {hasInsurance ? 'فعال شد' : 'افزودن بیمه'}
              </span>
            </button>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <div className="flex items-center justify-between">
                  <label className="text-[11.5px] text-club-muted font-bold">مبلغ پرداختی (تومان)</label>
                  <div className="flex items-center gap-1">
                    <button
                      type="button"
                      onClick={() => setPaidAmount(total)}
                      className="text-[10px] font-bold px-2 py-0.5 rounded bg-club-surface2 text-club-primary hover:underline"
                    >
                      کامل
                    </button>
                    <button
                      type="button"
                      onClick={() => setPaidAmount(1000000)}
                      className="text-[10px] font-bold px-2 py-0.5 rounded bg-club-surface2 text-club-muted hover:text-club-text"
                    >
                      ۱ میلیون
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
                  className="hw-recessed mt-1 w-full px-3 h-10 rounded-xl text-[13.5px] font-mono tnum text-left font-black outline-none focus:border-club-primary"
                />
              </div>

              <div>
                <label className="text-[11.5px] text-club-muted font-bold tnum">
                  تکلیف مابقی ({faNum(diff)} تومان)
                </label>
                <button
                  type="button"
                  onClick={() => setAsDiscount((v) => !v)}
                  className="hw-recessed mt-1 w-full px-3 h-10 rounded-xl text-[12px] font-extrabold flex items-center justify-between hover:border-club-borderStrong"
                >
                  <span>{asDiscount ? 'ثبت به‌عنوان تخفیف' : 'ثبت به‌عنوان بدهی عضو'}</span>
                  <span
                    className={cn(
                      'px-2.5 py-0.5 rounded-full text-[10.5px] font-black border',
                      asDiscount
                        ? 'bg-sky-500/15 border-sky-500/35 text-sky-400'
                        : 'bg-rose-500/15 border-rose-500/35 text-rose-400'
                    )}
                  >
                    {asDiscount ? 'تخفیف' : 'بدهی'}
                  </span>
                </button>
              </div>
            </div>
          </div>

          {/* Step 3: 3-Fingerprint Enrollment Hardware Deck */}
          <div className="hw-panel p-4 flex flex-col gap-3">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <div className="flex items-center gap-2 font-black text-[13.5px]">
                <span className="w-6 h-6 rounded-lg bg-club-primary/15 border border-club-primary/35 text-club-primary flex items-center justify-center text-[11.5px] tnum">
                  ۳
                </span>
                <span>ثبت تا ۳ اثر انگشت (اسکنر ورود/خروج .۱۰۱ ⇄ دستگاه کمدها .۱۰۲)</span>
              </div>
              <span className="text-[11px] px-2.5 py-0.5 rounded-full bg-club-primary/15 border border-club-primary/30 text-club-primary font-extrabold tnum">
                {faNum(enrolledCount)} از ۳ ثبت‌شده
              </span>
            </div>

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

            <div className="grid grid-cols-1 md:grid-cols-3 gap-2.5">
              {slots.map((slot) => {
                const isCapturing = capturingSlot === slot.slotIndex;
                return (
                  <div
                    key={slot.slotIndex}
                    data-finger-slot={slot.slotIndex}
                    className={cn(
                      'p-3 rounded-xl border flex flex-col justify-between gap-2.5 transition-all',
                      slot.enrolled
                        ? 'bg-club-primary/10 border-club-primary/55'
                        : 'bg-club-recessed border-club-border'
                    )}
                  >
                    <div className="flex items-center justify-between gap-2">
                      <div className="flex items-center gap-2">
                        <div
                          className={cn(
                            'w-8 h-8 rounded-full flex items-center justify-center border shrink-0',
                            slot.enrolled
                              ? 'bg-club-primary/20 border-club-primary/50 text-club-primary'
                              : 'bg-club-surface2 border-club-border text-club-muted'
                          )}
                        >
                          {isCapturing ? (
                            <Loader2 className="w-4 h-4 animate-spin text-club-secondary" />
                          ) : slot.enrolled ? (
                            <Check className="w-4 h-4" />
                          ) : (
                            <Fingerprint className="w-4 h-4" />
                          )}
                        </div>
                        <div>
                          <div className="text-[12px] font-black tnum">انگشت {faNum(slot.slotIndex)}</div>
                          <div className="text-[10.5px] text-club-muted">{slot.fingerLabel}</div>
                        </div>
                      </div>

                      {slot.enrolled && slot.terminalFingerprintId && (
                        <span dir="ltr" className="px-2 py-0.5 rounded bg-club-surface2 border border-club-border font-mono text-[10.5px] font-black text-club-ok">
                          #{slot.terminalFingerprintId}
                        </span>
                      )}
                    </div>

                    <div className="flex flex-col gap-1.5">
                      <div className="flex items-center gap-1.5">
                        <button
                          type="button"
                          data-enroll-scan={slot.slotIndex}
                          disabled={capturingSlot !== null}
                          onClick={() => captureFingerSlot(slot.slotIndex, false)}
                          className="hw-btn-primary flex-1 h-8 px-2.5 text-[11px] inline-flex items-center justify-center gap-1 disabled:opacity-50"
                        >
                          <Radio className={cn('w-3 h-3', isCapturing && 'animate-pulse')} />
                          <span>{isCapturing ? 'در حال اسکن...' : 'اسکن از دستگاه (.۱۰۱)'}</span>
                        </button>

                        {slot.enrolled ? (
                          <button
                            type="button"
                            onClick={() => clearFingerSlot(slot.slotIndex)}
                            title="حذف این انگشت"
                            className="h-8 px-2 rounded-lg border border-rose-500/35 bg-rose-500/10 text-club-danger hover:bg-rose-500/20"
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
                          className="hw-recessed flex-1 min-w-0 h-7 px-2 rounded-lg text-[11px] font-mono border border-club-border outline-none"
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
          </div>
        </div>

        {/* Left: Metallic ALPHA VIP Card Live Preview */}
        <div className="lg:col-span-4 flex flex-col gap-3 sticky top-[72px]">
          <div className="rounded-2xl bg-[#101218] text-white border border-white/15 p-5 flex flex-col gap-4 shadow-2xl relative overflow-hidden">
            <div className="flex items-center justify-between relative z-10">
              <div className="flex items-center gap-3 min-w-0">
                <div className="w-12 h-12 rounded-xl border border-club-primary/50 bg-club-primary/15 flex items-center justify-center font-black text-[15px] text-club-primary shrink-0">
                  {initials}
                </div>
                <div className="min-w-0">
                  <div className="text-[10px] font-mono font-bold text-club-primary tracking-widest">
                    ALPHA FITNESS GYM • VIP PASS
                  </div>
                  <div className="text-[15.5px] font-black mt-0.5 truncate">
                    {fullName.trim() || 'نام عضو جدید'}
                  </div>
                  <div className="text-[11px] text-zinc-400 mt-0.5 tnum">
                    {planName} ({faNum(plan === 'daily' ? cfg.dailySessions : cfg.threeDaysSessions)} جلسه) •{' '}
                    {hasInsurance ? 'بیمه ۱ ساله' : 'بدون بیمه'}
                  </div>
                </div>
              </div>
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-7 h-7 opacity-85 shrink-0" />
            </div>

            <div className="grid grid-cols-3 gap-2 rounded-xl bg-black/45 border border-white/10 p-3 text-center relative z-10">
              <div>
                <div className="text-[10px] text-zinc-400">جمع کل</div>
                <div className="text-[13px] font-black mt-0.5 tnum">{faNum(total)}</div>
              </div>
              <div>
                <div className="text-[10px] text-zinc-400">{asDiscount ? 'تخفیف' : 'بدهی'}</div>
                <div
                  className={cn(
                    'text-[13px] font-black mt-0.5 tnum',
                    asDiscount ? 'text-sky-400' : diff > 0 ? 'text-rose-400' : 'text-zinc-400'
                  )}
                >
                  {faNum(diff)}
                </div>
              </div>
              <div>
                <div className="text-[10px] text-zinc-400">پرداختی</div>
                <div className="text-[13px] font-black mt-0.5 text-emerald-400 tnum">
                  {faNum(paidAmount)}
                </div>
              </div>
            </div>

            <div className="flex items-center justify-between text-[11px] text-zinc-400 border-t border-white/10 pt-3 tnum">
              <span>موبایل: {phone || '—'}</span>
              <span>اثر انگشت: {faNum(enrolledCount)} / ۳</span>
            </div>
          </div>

          <button
            type="button"
            disabled={submitting}
            onClick={submit}
            className="hw-btn-primary w-full py-3.5 text-[13.5px] inline-flex items-center justify-center gap-2 shadow-lg"
          >
            <UserPlus className="w-4 h-4" />
            <span>{submitting ? 'در حال ثبت در هسته...' : 'ثبت نهایی عضو و فعال‌سازی اشتراک'}</span>
          </button>
        </div>
      </div>
    </div>
  );
};
