import React, { useState } from 'react';
import { Fingerprint, Check, Shield } from 'lucide-react';
import { faNum } from '../api/client';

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

export const NewMemberPage: React.FC<Props> = ({ onCreateMember }) => {
  const [fullName, setFullName] = useState('');
  const [phone, setPhone] = useState('');
  const [nationalCode, setNationalCode] = useState('');
  const [gender, setGender] = useState<'آقا' | 'خانم'>('آقا');
  const [plan, setPlan] = useState<'daily' | '3days'>('daily');
  const [hasInsurance, setHasInsurance] = useState(false);
  const [paidAmount, setPaidAmount] = useState(2500000);
  const [asDiscount, setAsDiscount] = useState(false);
  const [fingers, setFingers] = useState([true, false, false]);

  const planPrice = plan === 'daily' ? 2500000 : 2000000;
  const planName = plan === 'daily' ? 'بدنسازی هر روز' : 'بدنسازی ۳ روز در هفته';
  const total = planPrice + (hasInsurance ? 210000 : 0);
  const diff = Math.max(0, total - paidAmount);
  const enrolledCount = fingers.filter(Boolean).length;
  const initials = (fullName.trim().slice(0, 2) || 'عض');

  const selectPlan = (nextPlan: 'daily' | '3days') => {
    setPlan(nextPlan);
    const nextTotal = (nextPlan === 'daily' ? 2500000 : 2000000) + (hasInsurance ? 210000 : 0);
    setPaidAmount(nextTotal);
    setAsDiscount(false);
  };

  const toggleInsurance = () => {
    setHasInsurance((prev) => {
      const next = !prev;
      setPaidAmount(planPrice + (next ? 210000 : 0));
      return next;
    });
  };

  const handleEnterNext = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key !== 'Enter') return;
    e.preventDefault();
    const form = e.currentTarget.closest('[data-enter-form]');
    if (!form) return;
    const inputs = Array.from(form.querySelectorAll<HTMLInputElement>('input[data-step]'))
      .sort((a, b) => Number(a.dataset.step) - Number(b.dataset.step));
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

  const submit = () => {
    if (!fullName.trim() || !phone.trim()) return;
    onCreateMember({
      fullName: fullName.trim(),
      phone: phone.trim(),
      nationalCode: nationalCode.trim(),
      gender,
      planName,
      hasInsurance,
      paidAmount,
      treatRemainderAsDiscount: asDiscount,
      fingerprintsCount: enrolledCount,
    });
  };

  return (
    <div className="flex flex-col gap-4" data-enter-form>
      <div className="club-card p-4 bg-gradient-to-l from-club-primary/10 to-transparent flex items-center justify-between">
        <div>
          <h1 className="text-[18px] font-black">ثبت عضو جدید در ALPHA FITNESS GYM</h1>
          <p className="text-[12px] text-club-muted mt-0.5">
            پرش سریع با Enter • پیش‌نمایش زنده کارت VIP • محاسبه آنی بیمه، تخفیف و مانده
          </p>
        </div>
        <span className="px-3 py-1 rounded-full text-[11.5px] font-bold bg-club-secondary/15 text-club-secondary border border-club-secondary/30">
          ثبت زیر ۱۵ ثانیه
        </span>
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        {/* Right Form Column */}
        <div className="lg:col-span-8 flex flex-col gap-4">
          {/* Step 1: Personal Info */}
          <div className="club-card p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">۱</span>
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
          </div>

          {/* Step 2: Plan, Insurance & Payment */}
          <div className="club-card p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">۲</span>
              <span>رشته ورزشی، بیمه ۱ ساله و پرداخت</span>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              <button
                type="button"
                onClick={() => selectPlan('daily')}
                className={`p-3.5 rounded-xl border text-right transition-all ${
                  plan === 'daily' ? 'bg-club-primary/10 border-club-primary' : 'bg-club-bg/70 border-club-border'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-black text-[13.5px]">بدنسازی هر روز</span>
                  <span className="text-[11px] px-2 py-0.5 rounded-full bg-club-primary/15 text-club-primary font-bold">۲۶ جلسه</span>
                </div>
                <div className="text-[14px] font-black text-club-primary mt-1.5 tnum">۲٬۵۰۰٬۰۰۰ تومان</div>
              </button>

              <button
                type="button"
                onClick={() => selectPlan('3days')}
                className={`p-3.5 rounded-xl border text-right transition-all ${
                  plan === '3days' ? 'bg-club-primary/10 border-club-primary' : 'bg-club-bg/70 border-club-border'
                }`}
              >
                <div className="flex items-center justify-between">
                  <span className="font-black text-[13.5px]">بدنسازی ۳ روز در هفته</span>
                  <span className="text-[11px] px-2 py-0.5 rounded-full bg-club-surface2 text-club-muted font-bold">۱۲ جلسه</span>
                </div>
                <div className="text-[14px] font-black text-club-secondary mt-1.5 tnum">۲٬۰۰۰٬۰۰۰ تومان</div>
              </button>
            </div>

            {/* Insurance Toggle */}
            <button
              type="button"
              onClick={toggleInsurance}
              className={`p-3 rounded-xl border flex items-center justify-between transition-all ${
                hasInsurance ? 'bg-club-secondary/10 border-club-secondary/50' : 'bg-club-bg/60 border-club-border'
              }`}
            >
              <div className="flex items-center gap-2.5 text-right">
                <Shield className="w-4 h-4 text-club-secondary" />
                <div>
                  <div className="text-[13px] font-bold text-club-secondary">بیمه ورزشی ۱ ساله (+۲۱۰٬۰۰۰ تومان)</div>
                  <div className="text-[11px] text-club-muted">اعتبار تا ۱۴۰۶/۰۹/۲۶</div>
                </div>
              </div>
              <span className={`px-3 py-1 rounded-full text-[11.5px] font-bold ${hasInsurance ? 'bg-club-secondary/20 text-club-secondary' : 'bg-club-surface2 text-club-muted'}`}>
                {hasInsurance ? 'فعال' : 'غیرفعال'}
              </span>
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
                <label className="text-[11.5px] text-club-muted font-bold">تکلیف مابقی ({faNum(diff)} تومان)</label>
                <button
                  type="button"
                  onClick={() => setAsDiscount((v) => !v)}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px] font-bold flex items-center justify-between"
                >
                  <span>{asDiscount ? 'ثبت به عنوان تخفیف' : 'ثبت به عنوان بدهی عضو'}</span>
                  <span className={`px-2 py-0.5 rounded-full text-[11px] ${asDiscount ? 'bg-purple-500/20 text-purple-300' : 'bg-club-danger/20 text-club-danger'}`}>
                    {asDiscount ? 'تخفیف' : 'بدهی'}
                  </span>
                </button>
              </div>
            </div>
          </div>

          {/* Step 3: 3-Fingerprint Enrollment Deck */}
          <div className="club-card p-4 flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2 font-black text-[14px]">
                <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">۳</span>
                <span>ثبت تا ۳ اثرانگشت پشتیبان</span>
              </div>
              <span className="text-[11.5px] px-2.5 py-0.5 rounded-full bg-club-primary/15 text-club-primary font-bold tnum">
                {faNum(enrolledCount)} از ۳ ثبت‌شده
              </span>
            </div>
            <div className="grid grid-cols-3 gap-2.5">
              {['شست راست', 'اشاره راست', 'اشاره چپ'].map((lbl, idx) => (
                <button
                  key={lbl}
                  type="button"
                  onClick={() => setFingers((prev) => prev.map((v, i) => (i === idx ? !v : v)))}
                  className={`p-3 rounded-xl border flex flex-col items-center gap-1.5 transition-all ${
                    fingers[idx] ? 'bg-club-primary/10 border-club-primary/60 text-club-primary' : 'bg-club-bg/70 border-club-border text-club-muted'
                  }`}
                >
                  {fingers[idx] ? <Check className="w-5 h-5" /> : <Fingerprint className="w-5 h-5" />}
                  <span className="text-[12px] font-bold">انگشت {faNum(idx + 1)}</span>
                  <span className="text-[10.5px] opacity-80">{lbl}</span>
                </button>
              ))}
            </div>
          </div>
        </div>

        {/* Left Sticky VIP Member Card + Submit CTA */}
        <div className="lg:col-span-4 flex flex-col gap-3 sticky top-4">
          <div className="rounded-2xl bg-gradient-to-br from-club-surface2 via-club-surface to-club-bg border border-club-primary/35 p-4 flex flex-col gap-4 shadow-xl">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-3">
                <div className="w-12 h-12 rounded-full border-2 border-club-primary bg-club-primary/15 flex items-center justify-center font-black text-[17px] text-club-primary">
                  {initials}
                </div>
                <div>
                  <div className="text-[10.5px] font-extrabold text-club-primary tracking-wider">ALPHA VIP MEMBER CARD</div>
                  <div className="text-[15px] font-black mt-0.5">{fullName || 'نام عضو جدید'}</div>
                  <div className="text-[11px] text-club-muted mt-0.5">
                    {planName} ({plan === 'daily' ? '۲۶ جلسه' : '۱۲ جلسه'}) • {hasInsurance ? 'بیمه ۱ ساله' : 'بدون بیمه'}
                  </div>
                </div>
              </div>
              <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-7 h-7 opacity-80" />
            </div>

            <div className="grid grid-cols-3 gap-2 rounded-xl bg-club-bg/75 border border-club-border p-3 text-center">
              <div>
                <div className="text-[10.5px] text-club-muted">جمع کل</div>
                <div className="text-[13px] font-black mt-0.5 tnum">{faNum(total)}</div>
              </div>
              <div>
                <div className="text-[10.5px] text-club-muted">{asDiscount ? 'تخفیف' : 'بدهی'}</div>
                <div className={`text-[13px] font-black mt-0.5 tnum ${asDiscount ? 'text-purple-400' : 'text-club-danger'}`}>
                  {faNum(diff)}
                </div>
              </div>
              <div>
                <div className="text-[10.5px] text-club-muted">پرداختی</div>
                <div className="text-[13px] font-black mt-0.5 text-club-primary tnum">{faNum(paidAmount)}</div>
              </div>
            </div>
          </div>

          <button
            type="button"
            onClick={submit}
            className="btn-primary-solid w-full py-3.5 rounded-xl text-[14px] shadow-lg"
          >
            ثبت نهایی عضو و فعال‌سازی اشتراک
          </button>
        </div>
      </div>
    </div>
  );
};
