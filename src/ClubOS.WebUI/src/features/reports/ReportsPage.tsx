import React, { useState } from 'react';
import {
  Download,
  TrendingUp,
  Wallet,
  AlertCircle,
  ShieldCheck,
  Activity,
  ArrowUpLeft,
} from 'lucide-react';
import type { BootstrapData } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';
import { Button, StatCard } from '@shared/ui';
import { Sparkline } from './Sparkline';
import { RevenueAnalyticsRow, type RevenuePoint } from './RevenueAnalyticsRow';
import { TrafficAndBoardsRow } from './TrafficAndBoardsRow';
import { FinanceDailyClosePanel } from './FinanceDailyClosePanel';

interface Props {
  data: BootstrapData;
  onExportCsv: () => void;
}

type RangeKey = '۳۰ روز اخیر' | '۶ ماه اخیر' | 'امسال';
type TabKey = 'overview' | 'finance' | 'lockers';

const REVENUE_BY_RANGE: Record<RangeKey, RevenuePoint[]> = {
  '۶ ماه اخیر': [
    { label: 'تیر', value: 310 },
    { label: 'مرداد', value: 355 },
    { label: 'شهریور', value: 380 },
    { label: 'مهر', value: 415 },
    { label: 'آبان', value: 448 },
    { label: 'آذر', value: 485 },
  ],
  '۳۰ روز اخیر': [
    { label: 'هفته ۱', value: 108 },
    { label: 'هفته ۲', value: 118 },
    { label: 'هفته ۳', value: 124 },
    { label: 'هفته ۴', value: 135 },
  ],
  'امسال': [
    { label: 'فروردین', value: 260 },
    { label: 'اردیبهشت', value: 285 },
    { label: 'خرداد', value: 302 },
    { label: 'تیر', value: 310 },
    { label: 'مرداد', value: 355 },
    { label: 'شهریور', value: 380 },
    { label: 'مهر', value: 415 },
    { label: 'آبان', value: 448 },
    { label: 'آذر', value: 485 },
  ],
};

export const ReportsPage: React.FC<Props> = ({ data, onExportCsv }) => {
  const [range, setRange] = useState<RangeKey>('۶ ماه اخیر');
  const [tab, setTab] = useState<TabKey>('overview');

  const totalPaid = data.members.reduce((a, m) => a + m.paidAmount, 0);
  const totalDebt = data.members.reduce((a, m) => a + m.debtAmount, 0);
  const totalDisc = data.members.reduce((a, m) => a + m.discountAmount, 0);
  const insured = data.members.filter((m) => m.hasInsurance).length;
  const insuredPct = data.members.length ? Math.round((insured / data.members.length) * 100) : 0;

  return (
    <div className="flex flex-col gap-5 max-w-[1640px] mx-auto">
      <div className="club-ink-banner p-6 flex flex-wrap items-center justify-between gap-4 relative overflow-hidden">
        <div className="relative z-10">
          <div className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-full bg-white/10 text-[11px] font-bold text-[#ff785c] mb-2">
            <TrendingUp className="w-3.5 h-3.5" />
            <span>گزارش هوشمند مدیریتی • ALPHA STUDIO</span>
          </div>
          <h1 className="text-[22px] font-black tracking-tight text-white">
            عملکرد مالی، بیمه و تردد باشگاه
          </h1>
          <p className="text-[12.5px] text-zinc-400 mt-1">
            تحلیل زنده دریافتی‌ها، مانده بدهی، ساعات پیک و بهره‌وری ۶ برد وای‌فای کمدها
          </p>
        </div>

        <div className="relative z-10 flex flex-wrap items-center gap-2.5">
          <div className="flex items-center p-1 rounded-full bg-white/10 border border-white/10">
            {(['۳۰ روز اخیر', '۶ ماه اخیر', 'امسال'] as const).map((r) => (
              <button
                key={r}
                type="button"
                onClick={() => setRange(r)}
                className={`px-3.5 py-1.5 rounded-full text-[12px] font-bold transition-all ${
                  range === r ? 'bg-white text-[#111113] shadow' : 'text-zinc-300 hover:text-white'
                }`}
              >
                {r}
              </button>
            ))}
          </div>

          <Button
            variant="coral"
            className="rounded-full px-4 py-2.5"
            icon={<Download className="w-4 h-4" />}
            onClick={onExportCsv}
          >
            خروجی اکسل فارسی
          </Button>
        </div>
      </div>

      <div className="flex flex-wrap items-center gap-2">
        {(
          [
            ['overview', 'نمای جامع مدیریتی'],
            ['finance', 'مالی، بدهی و تخفیف'],
            ['lockers', 'بهره‌وری کمدها و ساعات اوج'],
          ] as const
        ).map(([k, lbl]) => (
          <button
            key={k}
            type="button"
            onClick={() => setTab(k)}
            className={`px-4 py-2 rounded-full text-[12.5px] font-extrabold transition-all ${
              tab === k
                ? 'bg-club-text text-club-surface shadow-sm'
                : 'bg-club-surface border border-club-border text-club-muted hover:text-club-text'
            }`}
          >
            {lbl}
          </button>
        ))}
      </div>

      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <StatCard
          label="دریافتی کل ثبت‌شده"
          value={faNum(totalPaid)}
          unit="تومان"
          icon={<Wallet className="w-4 h-4" />}
          iconClassName="bg-club-primary/10 text-club-primary"
          meta={
            <span className="inline-flex items-center gap-0.5 text-[11px] font-extrabold text-emerald-500 tnum">
              <ArrowUpLeft className="w-3.5 h-3.5" /> +۱۴.۶٪ رشد دوره
            </span>
          }
          trailing={<Sparkline pts={[28, 34, 31, 40, 44, 52]} color="var(--club-primary)" />}
        />

        <StatCard
          label="مانده بدهی و تخفیف"
          value={faNum(totalDebt)}
          unit="تومان"
          valueClassName="text-rose-500"
          icon={<AlertCircle className="w-4 h-4" />}
          iconClassName="bg-rose-500/10 text-rose-500"
          meta={
            <div className="text-[11px] font-bold text-club-secondary tnum">
              کل تخفیف: {faNum(totalDisc)} تومان
            </div>
          }
          trailing={<Sparkline pts={[45, 42, 38, 35, 28, 22]} color="var(--club-danger)" />}
        />

        <StatCard
          label="تردد امروز باشگاه"
          value={faNum(data.todayCheckins)}
          unit="ورود"
          icon={<Activity className="w-4 h-4" />}
          iconClassName="bg-club-secondary/10 text-club-secondary"
          meta={<div className="text-[11px] text-club-muted font-bold tnum">پیک شلوغی: ۱۸:۰۰ تا ۲۰:۰۰</div>}
          trailing={<Sparkline pts={[18, 30, 52, 95, 88, 62]} color="var(--club-secondary)" />}
        />

        <StatCard
          label="پوشش بیمه ورزشی ۱ ساله"
          value={faNum(insured)}
          unit={`از ${faNum(data.members.length)} عضو`}
          icon={<ShieldCheck className="w-4 h-4" />}
          iconClassName="bg-emerald-500/10 text-emerald-500"
          meta={
            <span className="text-[11px] font-extrabold text-emerald-500 tnum">
              {faNum(insuredPct)}٪ اعتبار فعال
            </span>
          }
          trailing={<Sparkline pts={[60, 68, 72, 76, 80, insuredPct]} color="var(--club-ok)" />}
        />
      </div>

      {(tab === 'overview' || tab === 'finance') && (
        <RevenueAnalyticsRow rangeLabel={range} series={REVENUE_BY_RANGE[range]} />
      )}

      {(tab === 'overview' || tab === 'lockers') && (
        <TrafficAndBoardsRow lockers={data.lockers} insuredPct={insuredPct} />
      )}

      {(tab === 'overview' || tab === 'finance') && <FinanceDailyClosePanel />}
    </div>
  );
};
