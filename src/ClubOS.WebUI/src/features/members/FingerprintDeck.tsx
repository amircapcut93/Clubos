import React from 'react';
import { Fingerprint, Check } from 'lucide-react';
import { faNum } from '@shared/lib/persian';
import { Badge, Card } from '@shared/ui';

const FINGER_LABELS = ['شست راست', 'اشاره راست', 'اشاره چپ'] as const;

interface Props {
  fingers: boolean[];
  onToggle: (index: number) => void;
}

export const FingerprintDeck: React.FC<Props> = ({ fingers, onToggle }) => {
  const enrolledCount = fingers.filter(Boolean).length;

  return (
    <Card padding="sm" className="p-4 flex flex-col gap-3">
      <div className="flex items-center justify-between">
        <div className="flex items-center gap-2 font-black text-[14px]">
          <span className="w-6 h-6 rounded-lg bg-club-primary/15 text-club-primary flex items-center justify-center text-[12px]">
            ۳
          </span>
          <span>ثبت تا ۳ اثرانگشت پشتیبان</span>
        </div>
        <Badge tone="primary">{faNum(enrolledCount)} از ۳ ثبت‌شده</Badge>
      </div>

      <div className="grid grid-cols-3 gap-2.5">
        {FINGER_LABELS.map((lbl, idx) => (
          <button
            key={lbl}
            type="button"
            onClick={() => onToggle(idx)}
            className={`p-3 rounded-xl border flex flex-col items-center gap-1.5 transition-all ${
              fingers[idx]
                ? 'bg-club-primary/10 border-club-primary/60 text-club-primary'
                : 'bg-club-bg/70 border-club-border text-club-muted'
            }`}
          >
            {fingers[idx] ? <Check className="w-5 h-5" /> : <Fingerprint className="w-5 h-5" />}
            <span className="text-[12px] font-bold">انگشت {faNum(idx + 1)}</span>
            <span className="text-[10.5px] opacity-80">{lbl}</span>
          </button>
        ))}
      </div>
    </Card>
  );
};
