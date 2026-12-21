import React from 'react';
import { Clock, Layers } from 'lucide-react';
import type { Locker } from '@shared/types/clubos';
import { REAL_BOARDS } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';
import { Card, Badge } from '@shared/ui';

const HOURLY_TRAFFIC = [
  { h: '۰۷', v: 18 },
  { h: '۰۹', v: 32 },
  { h: '۱۱', v: 26 },
  { h: '۱۳', v: 22 },
  { h: '۱۵', v: 44 },
  { h: '۱۷', v: 78 },
  { h: '۱۸', v: 96 },
  { h: '۱۹', v: 92 },
  { h: '۲۰', v: 74 },
  { h: '۲۱', v: 48 },
  { h: '۲۲', v: 24 },
];

interface Props {
  lockers: Locker[];
  insuredPct: number;
}

export const TrafficAndBoardsRow: React.FC<Props> = ({ lockers, insuredPct }) => {
  const insR = 36;
  const insC = 2 * Math.PI * insR;

  return (
    <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
      <Card padding="lg" className="lg:col-span-6 flex flex-col gap-4">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Clock className="w-4 h-4 text-club-secondary" />
            <h2 className="text-[15.5px] font-black">ساعات اوج شلوغی باشگاه</h2>
          </div>
          <Badge tone="secondary">پیک تردد: ۱۸ تا ۲۰</Badge>
        </div>

        <div className="h-48 flex items-end justify-between gap-2 pt-3 px-1">
          {HOURLY_TRAFFIC.map((item) => {
            const isPeak = item.v >= 75;
            return (
              <div key={item.h} className="flex-1 flex flex-col items-center gap-1.5 h-full justify-end">
                <span className={`text-[10px] font-extrabold tnum ${isPeak ? 'text-club-primary' : 'text-club-muted'}`}>
                  {faNum(item.v)}
                </span>
                <div className="w-full bg-club-bg rounded-full h-32 flex items-end overflow-hidden p-0.5">
                  <div
                    className="w-full rounded-full transition-all"
                    style={{
                      height: `${item.v}%`,
                      background: isPeak
                        ? 'linear-gradient(180deg, var(--club-primary), #f97316)'
                        : 'var(--club-secondary)',
                      opacity: isPeak ? 1 : 0.35,
                    }}
                  />
                </div>
                <span className="text-[10.5px] text-club-muted font-bold tnum">{item.h}</span>
              </div>
            );
          })}
        </div>
      </Card>

      <Card padding="lg" className="lg:col-span-6 flex flex-col gap-4">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Layers className="w-4 h-4 text-club-primary" />
            <h2 className="text-[15.5px] font-black">بهره‌وری ۶ برد و سلامت بیمه</h2>
          </div>
          <div className="flex items-center gap-2 bg-club-bg border border-club-border rounded-full px-3 py-1">
            <svg viewBox="0 0 84 84" className="w-7 h-7 -rotate-90">
              <circle cx="42" cy="42" r={insR} fill="none" stroke="currentColor" opacity="0.1" strokeWidth="9" />
              <circle
                cx="42"
                cy="42"
                r={insR}
                fill="none"
                stroke="var(--club-ok)"
                strokeWidth="9"
                strokeDasharray={`${(insuredPct / 100) * insC} ${insC}`}
                strokeLinecap="round"
              />
            </svg>
            <span className="text-[11.5px] font-black text-emerald-500 tnum">{faNum(insuredPct)}٪ بیمه</span>
          </div>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          {REAL_BOARDS.map((b) => {
            const slice = lockers.filter((l) => l.number >= b.start && l.number <= b.end);
            const occ = slice.filter((l) => l.status === 'Occupied' || l.status === 'Overdue').length;
            const pct = Math.round((occ / b.count) * 100);
            return (
              <div key={b.id} className="rounded-2xl bg-club-bg/85 border border-club-border p-3">
                <div className="flex items-center justify-between text-[12px] font-extrabold tnum mb-2">
                  <span>
                    {b.name} (.{b.ip.split('.').pop()})
                  </span>
                  <span className="text-club-primary">
                    {faNum(occ)}/{faNum(b.count)}
                  </span>
                </div>
                <div className="h-2 rounded-full bg-club-surface overflow-hidden">
                  <div
                    className="h-full rounded-full"
                    style={{
                      width: `${Math.max(pct, occ > 0 ? 10 : 0)}%`,
                      background: 'linear-gradient(90deg, var(--club-primary), #f97316)',
                    }}
                  />
                </div>
              </div>
            );
          })}
        </div>
      </Card>
    </div>
  );
};
