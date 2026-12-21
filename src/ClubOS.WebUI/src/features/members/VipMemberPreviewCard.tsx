import React from 'react';
import { faNum } from '@shared/lib/persian';
import { Button } from '@shared/ui';

interface Props {
  fullName: string;
  planName: string;
  sessionsLabel: string;
  hasInsurance: boolean;
  total: number;
  diff: number;
  paidAmount: number;
  asDiscount: boolean;
  canSubmit: boolean;
  onSubmit: () => void;
}

export const VipMemberPreviewCard: React.FC<Props> = ({
  fullName,
  planName,
  sessionsLabel,
  hasInsurance,
  total,
  diff,
  paidAmount,
  asDiscount,
  canSubmit,
  onSubmit,
}) => {
  const initials = fullName.trim().slice(0, 2) || 'عض';

  return (
    <div className="lg:col-span-4 flex flex-col gap-3 sticky top-4">
      <div className="rounded-2xl bg-gradient-to-br from-club-surface2 via-club-surface to-club-bg border border-club-primary/35 p-4 flex flex-col gap-4 shadow-xl">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-3">
            <div className="w-12 h-12 rounded-full border-2 border-club-primary bg-club-primary/15 flex items-center justify-center font-black text-[17px] text-club-primary">
              {initials}
            </div>
            <div>
              <div className="text-[10.5px] font-extrabold text-club-primary tracking-wider">
                ALPHA VIP MEMBER CARD
              </div>
              <div className="text-[15px] font-black mt-0.5">{fullName || 'نام عضو جدید'}</div>
              <div className="text-[11px] text-club-muted mt-0.5">
                {planName} ({sessionsLabel}) • {hasInsurance ? 'بیمه ۱ ساله' : 'بدون بیمه'}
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
            <div
              className={`text-[13px] font-black mt-0.5 tnum ${
                asDiscount ? 'text-purple-400' : 'text-club-danger'
              }`}
            >
              {faNum(diff)}
            </div>
          </div>
          <div>
            <div className="text-[10.5px] text-club-muted">پرداختی</div>
            <div className="text-[13px] font-black mt-0.5 text-club-primary tnum">
              {faNum(paidAmount)}
            </div>
          </div>
        </div>
      </div>

      <Button
        variant="primary"
        size="lg"
        disabled={!canSubmit}
        onClick={onSubmit}
        className="w-full py-3.5 text-[14px] shadow-lg"
      >
        ثبت نهایی عضو و فعال‌سازی اشتراک
      </Button>
    </div>
  );
};
