import React, { useState } from 'react';
import { Shield } from 'lucide-react';
import { faNum } from '@shared/lib/persian';
import { Badge, Card } from '@shared/ui';
import { FingerprintDeck } from './FingerprintDeck';
import { VipMemberPreviewCard } from './VipMemberPreviewCard';

const PLAN_OPTIONS = {
  daily: { name: 'بدنسازی هر روز', sessionsLabel: '۲۶ جلسه', price: 2_500_000 },
  '3days': { name: 'بدنسازی ۳ روز در هفته', sessionsLabel: '۱۲ جلسه', price: 2_000_000 },
} as const;

const INSURANCE_FEE = 210_000;

interface Props {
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
  }) => void;
}

const formatTomanEdit = (n: number) => (n <= 0 ? '0' : n.toLocaleString('en-US'));

const parseTomanEdit = (raw: string) => {
  const normalized = raw
    .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
    .replace(/[^0-9]/g, '');
  return normalized ? Math.min(999_999_999, Number(normalized)) : 0;
};

export const NewMemberPage: React.FC<Props> = ({ onCreateMember }) => {
  const [fullName, setFullName] = useState('');
  const [phone, setPhone] = useState('');
  const [nationalCode, setNationalCode] = useState('');
  const [gender, setGender] = useState<'آقا' | 'خانم'>('آقا');
  const [plan, setPlan] = useState<'daily' | '3days'>('daily');
  const [hasInsurance, setHasInsurance] = useState(false);
  const [paidAmount, setPaidAmount] = useState<number>(PLAN_OPTIONS.daily.price);
  const [asDiscount, setAsDiscount] = useState(false);
  const [fingers, setFingers] = useState([true, false, false]);

  const activePlan = PLAN_OPTIONS[plan];
  const total = activePlan.price + (hasInsurance ? INSURANCE_FEE : 0);
  const diff = Math.max(0, total - paidAmount);
  const enrolledCount = fingers.filter(Boolean).length;
  const canSubmit = Boolean(fullName.trim() && phone.trim());

  const selectPlan = (nextPlan: 'daily' | '3days') => {
    setPlan(nextPlan);
    setPaidAmount(PLAN_OPTIONS[nextPlan].price + (hasInsurance ? INSURANCE_FEE : 0));
    setAsDiscount(false);
  };

  const toggleInsurance = () => {
    setHasInsurance((prev) => {
      const next = !prev;
      setPaidAmount(activePlan.price + (next ? INSURANCE_FEE : 0));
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

  const submit = () => {
    if (!canSubmit) return;
    onCreateMember({
      fullName: fullName.trim(),
      phone: phone.trim(),
      nationalCode: nationalCode.trim(),
      gender,
      planName: activePlan.name,
      hasInsurance,
      paidAmount,
      treatRemainderAsDiscount: asDiscount,
      fingerprintsCount: enrolledCount,
    });
  };

  return (
    <div className="flex flex-col gap-4" data-enter-form>
      <Card
        padding="sm"
        className="p-4 bg-gradient-to-l from-club-primary/10 to-transparent flex items-center justify-between"
      >
        <div>
          <h1 className="text-[18px] font-black">ثبت عضو جدید در ALPHA FITNESS GYM</h1>
          <p className="text-[12px] text-club-muted mt-0.5">
            پرش سریع با Enter • پیش‌نمایش زنده کارت VIP • محاسبه آنی بیمه، تخفیف و مانده
          </p>
        </div>
        <Badge tone="secondary" className="px-3 py-1 text-[11.5px]">
          ثبت زیر ۱۵ ثانیه
        </Badge>
      </Card>

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        <div className="lg:col-span-8 flex flex-col gap-4">
          <Card padding="sm" className="p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">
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
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[13px] outline-none focus:border-club-primary"
                />
              </div>
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">شماره موبایل *</label>
                <input
                  data-step="2"
                  placeholder="0912..."
                  value={phone}
                  onChange={(e) => setPhone(e.target.value)}
                  onKeyDown={handleEnterNext}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[13px] tnum outline-none focus:border-club-primary"
                />
              </div>
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">کد ملی (اختیاری)</label>
                <input
                  data-step="3"
                  placeholder="اختیاری"
                  value={nationalCode}
                  onChange={(e) => setNationalCode(e.target.value)}
                  onKeyDown={handleEnterNext}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[13px] tnum outline-none focus:border-club-primary"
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
                      className={`py-2 rounded-xl text-[12.5px] font-bold border transition-all ${
                        gender === g
                          ? 'bg-club-primary/15 border-club-primary text-club-primary'
                          : 'bg-club-bg border-club-border text-club-muted'
                      }`}
                    >
                      {g}
                    </button>
                  ))}
                </div>
              </div>
            </div>
          </Card>

          <Card padding="sm" className="p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">
                ۲
              </span>
              <span>رشته ورزشی، بیمه ۱ ساله و پرداخت</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {(['daily', '3days'] as const).map((key) => {
                const opt = PLAN_OPTIONS[key];
                const selected = plan === key;
                return (
                  <button
                    key={key}
                    type="button"
                    onClick={() => selectPlan(key)}
                    className={`p-3.5 rounded-xl border text-right transition-all ${
                      selected ? 'bg-club-primary/10 border-club-primary' : 'bg-club-bg/70 border-club-border'
                    }`}
                  >
                    <div className="flex items-center justify-between">
                      <span className="font-black text-[13.5px]">{opt.name}</span>
                      <Badge tone={key === 'daily' ? 'primary' : 'neutral'}>{opt.sessionsLabel}</Badge>
                    </div>
                    <div
                      className={`text-[14px] font-black mt-1.5 tnum ${
                        key === 'daily' ? 'text-club-primary' : 'text-club-secondary'
                      }`}
                    >
                      {faNum(opt.price)} تومان
                    </div>
                  </button>
                );
              })}
            </div>

            <button
              type="button"
              onClick={toggleInsurance}
              className={`p-3 rounded-xl border flex items-center justify-between transition-all ${
                hasInsurance
                  ? 'bg-club-secondary/10 border-club-secondary/50'
                  : 'bg-club-bg/60 border-club-border'
              }`}
            >
              <div className="flex items-center gap-2.5 text-right">
                <Shield className="w-4 h-4 text-club-secondary" />
                <div>
                  <div className="text-[13px] font-bold text-club-secondary">
                    بیمه ورزشی ۱ ساله (+{faNum(INSURANCE_FEE)} تومان)
                  </div>
                  <div className="text-[11px] text-club-muted">اعتبار ۱ ساله ورزشی</div>
                </div>
              </div>
              <Badge tone={hasInsurance ? 'secondary' : 'neutral'}>
                {hasInsurance ? 'فعال' : 'غیرفعال'}
              </Badge>
            </button>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">مبلغ پرداختی (تومان)</label>
                <input
                  data-step="4"
                  type="text"
                  inputMode="numeric"
                  dir="ltr"
                  value={formatTomanEdit(paidAmount)}
                  onChange={(e) => setPaidAmount(parseTomanEdit(e.target.value))}
                  onKeyDown={handleEnterNext}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[13px] tnum text-left font-bold outline-none focus:border-club-primary"
                />
              </div>
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">
                  تکلیف مابقی ({faNum(diff)} تومان)
                </label>
                <button
                  type="button"
                  onClick={() => setAsDiscount((v) => !v)}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px] font-bold flex items-center justify-between"
                >
                  <span>{asDiscount ? 'ثبت به عنوان تخفیف' : 'ثبت به عنوان بدهی عضو'}</span>
                  <Badge tone={asDiscount ? 'secondary' : 'danger'}>
                    {asDiscount ? 'تخفیف' : 'بدهی'}
                  </Badge>
                </button>
              </div>
            </div>
          </Card>

          <FingerprintDeck
            fingers={fingers}
            onToggle={(idx) => setFingers((prev) => prev.map((v, i) => (i === idx ? !v : v)))}
          />
        </div>

        <VipMemberPreviewCard
          fullName={fullName}
          planName={activePlan.name}
          sessionsLabel={activePlan.sessionsLabel}
          hasInsurance={hasInsurance}
          total={total}
          diff={diff}
          paidAmount={paidAmount}
          asDiscount={asDiscount}
          canSubmit={canSubmit}
          onSubmit={submit}
        />
      </div>
    </div>
  );
};
