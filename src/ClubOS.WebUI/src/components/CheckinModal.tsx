import React from 'react';
import { X, ShieldCheck, ShieldX } from 'lucide-react';

interface CheckinModalProps {
  mode: 'allowed' | 'blocked' | null;
  onClose: () => void;
}

export const CheckinModal: React.FC<CheckinModalProps> = ({ mode, onClose }) => {
  if (!mode) return null;
  const blocked = mode === 'blocked';
  return (
    <div
      className="fixed inset-0 z-50 bg-black/70 backdrop-blur-sm flex items-center justify-center p-4"
      onClick={onClose}
    >
      <div
        onClick={(e) => e.stopPropagation()}
        className={`w-full max-w-md rounded-2xl bg-club-surface border-2 p-5 shadow-2xl ${
          blocked ? 'border-club-danger/70' : 'border-club-primary/70'
        }`}
      >
        <div className="flex items-center justify-between mb-4">
          <div className={`flex items-center gap-2 font-black text-[15px] ${blocked ? 'text-club-danger' : 'text-club-primary'}`}>
            {blocked ? <ShieldX className="w-5 h-5" /> : <ShieldCheck className="w-5 h-5" />}
            <span>{blocked ? 'ورود مسدود — شهریه منقضی شده است' : 'ورود مجاز — کمد ۱۲ باز شد'}</span>
          </div>
          <button onClick={onClose} className="p-1 rounded-lg hover:bg-club-surface2 text-club-muted">
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="grid grid-cols-2 gap-3 mb-4">
          <div className="rounded-xl bg-club-bg/70 border border-club-border p-3 text-center">
            <div className="text-[11px] text-club-muted">وضعیت کمد</div>
            <div className={`text-[18px] font-black mt-1 ${blocked ? 'text-club-danger' : 'text-club-primary'}`}>
              {blocked ? 'کمد باز نشد' : 'کمد ۱۲'}
            </div>
          </div>
          <div className="rounded-xl bg-club-bg/70 border border-club-border p-3 text-center">
            <div className="text-[11px] text-club-muted">جلسات باقی‌مانده</div>
            <div className="text-[18px] font-black mt-1 tnum">
              {blocked ? '۰ جلسه' : '۱۸ از ۲۶'}
            </div>
          </div>
        </div>

        <button onClick={onClose} className="w-full py-2.5 rounded-xl bg-club-surface2 border border-club-border font-bold text-[13px] hover:border-club-primary/50">
          بستن پنجره
        </button>
      </div>
    </div>
  );
};
