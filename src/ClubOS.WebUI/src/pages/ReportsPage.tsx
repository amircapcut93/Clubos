import React, { useState } from 'react';
import {
  Download, TrendingUp, Wallet, AlertCircle, ShieldCheck, Activity, Clock, Layers, ArrowUpLeft
} from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { faNum } from '../api/client';
import { FinanceDailyClosePanel } from '../components/FinanceDailyClosePanel';

interface Props {
  data: BootstrapData;
  onExportCsv: () => void;
}

const REVENUE_BY_RANGE: Record<string, { label: string; value: number }[]> = {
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

const HOURLY_TRAFFIC = [
  { h: '۰۷', v: 18 }, { h: '۰۹', v: 32 }, { h: '۱۱', v: 26 },
  { h: '۱۳', v: 22 }, { h: '۱۵', v: 44 }, { h: '۱۷', v: 78 },
  { h: '۱۸', v: 96 }, { h: '۱۹', v: 92 }, { h: '۲۰', v: 74 },
  { h: '۲۱', v: 48 }, { h: '۲۲', v: 24 },
];

const PAYMENT_SEGMENTS = [
  { label: 'کارتخوان (POS)', pct: 58, color: '#ff4d2e' },
  { label: 'کارت‌به‌کارت', pct: 24, color: '#4f46e5' },
  { label: 'پرداخت آنلاین', pct: 12, color: '#059669' },
  { label: 'نقدی پذیرش', pct: 6, color: '#f59e0b' },
];

const Sparkline: React.FC<{ pts: number[]; color: string }> = ({ pts, color }) => {
  const max = Math.max(...pts);
  const min = Math.min(...pts);
  const span = max - min || 1;
  const d = pts
    .map((p, i) => {
      const x = (i / (pts.length - 1)) * 84;
      const y = 26 - ((p - min) / span) * 20;
      return `${i === 0 ? 'M' : 'L'}${x.toFixed(1)},${y.toFixed(1)}`;
    })
    .join(' ');
  return (
    <svg viewBox="0 0 86 30" className="w-20 h-7 shrink-0">
      <path d={d} fill="none" stroke={color} strokeWidth="2.5" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
};

export const ReportsPage: React.FC<Props> = ({ data, onExportCsv }) => {
  const [range, setRange] = useState<'۳۰ روز اخیر' | '۶ ماه اخیر' | 'امسال'>('۶ ماه اخیر');
  const [tab, setTab] = useState<'overview' | 'finance' | 'lockers'>('overview');

  const totalPaid = data.members.reduce((a, m) => a + m.paidAmount, 0);
  const totalDebt = data.members.reduce((a, m) => a + m.debtAmount, 0);
  const totalDisc = data.members.reduce((a, m) => a + m.discountAmount, 0);
  const insured = data.members.filter((m) => m.hasInsurance).length;
  const insuredPct = data.members.length ? Math.round((insured / data.members.length) * 100) : 0;

  const series = REVENUE_BY_RANGE[range];
  const maxV = Math.max(...series.map((s) => s.value), 1);

  const chartW = 560;
  const chartH = 225;
  const padX = 44;
  const baseY = 190;
  const plotH = 142;
  const stepX = series.length > 1 ? (chartW - padX * 2) / (series.length - 1) : 0;
  const points = series.map((s, i) => ({
    ...s,
    x: padX + i * stepX,
    y: baseY - (s.value / maxV) * plotH,
  }));
  const linePath = points.map((p, i) => `${i === 0 ? 'M' : 'L'}${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ');
  const areaPath = `${linePath} L${points[points.length - 1].x.toFixed(1)},${baseY} L${points[0].x.toFixed(1)},${baseY} Z`;

  const R = 58;
  const C = 2 * Math.PI * R;
  let accPct = 0;

  const insR = 36;
  const insC = 2 * Math.PI * insR;

  return (
    <div className="flex flex-col gap-5 max-w-[1640px] mx-auto">
      {/* Contrasting Obsidian Editorial Hero Strip */}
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
                onClick={() => setRange(r)}
                className={`px-3.5 py-1.5 rounded-full text-[12px] font-bold transition-all ${
                  range === r ? 'bg-white text-[#111113] shadow' : 'text-zinc-300 hover:text-white'
                }`}
              >
                {r}
              </button>
            ))}
          </div>

          <button
            onClick={onExportCsv}
            className="btn-coral-solid flex items-center gap-1.5 px-4 py-2.5 rounded-full text-[12.5px]"
          >
            <Download className="w-4 h-4" />
            <span>خروجی اکسل فارسی</span>
          </button>
        </div>
      </div>

      {/* Clean Editorial Tab Pills */}
      <div className="flex flex-wrap items-center gap-2">
        {([
          ['overview', 'نمای جامع مدیریتی'],
          ['finance', 'مالی، بدهی و تخفیف'],
          ['lockers', 'بهره‌وری کمدها و ساعات اوج'],
        ] as const).map(([k, lbl]) => (
          <button
            key={k}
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

      {/* 4 Sculptural Bento KPI Cards */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
        <div className="club-card p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <span className="text-[12px] font-bold text-club-muted">دریافتی کل ثبت‌شده</span>
            <div className="w-9 h-9 rounded-2xl bg-[#ff4d2e]/10 text-[#ff4d2e] flex items-center justify-center">
              <Wallet className="w-4 h-4" />
            </div>
          </div>
          <div className="flex items-end justify-between gap-2">
            <div>
              <div className="text-[24px] font-black tracking-tight tnum">{faNum(totalPaid)} <span className="text-[12px] text-club-muted font-bold">تومان</span></div>
              <span className="inline-flex items-center gap-0.5 mt-1 text-[11px] font-extrabold text-emerald-600 tnum">
                <ArrowUpLeft className="w-3.5 h-3.5" /> +۱۴.۶٪ رشد دوره
              </span>
            </div>
            <Sparkline pts={[28, 34, 31, 40, 44, 52]} color="#ff4d2e" />
          </div>
        </div>

        <div className="club-card p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <span className="text-[12px] font-bold text-club-muted">مانده بدهی و تخفیف</span>
            <div className="w-9 h-9 rounded-2xl bg-rose-500/10 text-rose-600 flex items-center justify-center">
              <AlertCircle className="w-4 h-4" />
            </div>
          </div>
          <div className="flex items-end justify-between gap-2">
            <div>
              <div className="text-[24px] font-black text-rose-600 tracking-tight tnum">{faNum(totalDebt)} <span className="text-[12px] text-club-muted font-bold">تومان</span></div>
              <div className="text-[11px] font-bold text-indigo-600 mt-1 tnum">کل تخفیف: {faNum(totalDisc)} تومان</div>
            </div>
            <Sparkline pts={[45, 42, 38, 35, 28, 22]} color="#e11d48" />
          </div>
        </div>

        <div className="club-card p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <span className="text-[12px] font-bold text-club-muted">تردد امروز باشگاه</span>
            <div className="w-9 h-9 rounded-2xl bg-indigo-500/10 text-indigo-600 flex items-center justify-center">
              <Activity className="w-4 h-4" />
            </div>
          </div>
          <div className="flex items-end justify-between gap-2">
            <div>
              <div className="text-[24px] font-black tracking-tight tnum">{faNum(data.todayCheckins)} <span className="text-[12px] text-club-muted font-bold">ورود</span></div>
              <div className="text-[11px] text-club-muted font-bold mt-1 tnum">پیک شلوغی: ۱۸:۰۰ تا ۲۰:۰۰</div>
            </div>
            <Sparkline pts={[18, 30, 52, 95, 88, 62]} color="#4f46e5" />
          </div>
        </div>

        <div className="club-card p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <span className="text-[12px] font-bold text-club-muted">پوشش بیمه ورزشی ۱ ساله</span>
            <div className="w-9 h-9 rounded-2xl bg-emerald-500/10 text-emerald-600 flex items-center justify-center">
              <ShieldCheck className="w-4 h-4" />
            </div>
          </div>
          <div className="flex items-end justify-between gap-2">
            <div>
              <div className="text-[24px] font-black tracking-tight tnum">
                {faNum(insured)} <span className="text-[13px] text-club-muted font-bold">از {faNum(data.members.length)} عضو</span>
              </div>
              <span className="inline-block mt-1 text-[11px] font-extrabold text-emerald-600 tnum">
                {faNum(insuredPct)}٪ اعتبار فعال
              </span>
            </div>
            <Sparkline pts={[60, 68, 72, 76, 80, insuredPct]} color="#059669" />
          </div>
        </div>
      </div>

      {/* Row 2: Coral Area+Bar Revenue Chart + 4-Color Donut */}
      {(tab === 'overview' || tab === 'finance') && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
          <div className="lg:col-span-7 club-card p-6 flex flex-col gap-4">
            <div className="flex items-center justify-between">
              <div>
                <h2 className="text-[16px] font-black">روند رشد درآمد باشگاه ({range})</h2>
                <p className="text-[12px] text-club-muted">مبالغ به میلیون تومان • مقایسه ستونی و خط روند</p>
              </div>
              <span className="px-3.5 py-1.5 rounded-full text-[11.5px] font-extrabold bg-[#ff4d2e]/10 text-[#ff4d2e] tnum">
                اوج: {faNum(maxV)} میلیون تومان
              </span>
            </div>

            <svg viewBox={`0 0 ${chartW} ${chartH}`} className="w-full h-60">
              <defs>
                <linearGradient id="coralAreaGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stopColor="#ff4d2e" stopOpacity="0.26" />
                  <stop offset="100%" stopColor="#ff4d2e" stopOpacity="0.01" />
                </linearGradient>
                <linearGradient id="coralBarGrad" x1="0" y1="0" x2="0" y2="1">
                  <stop offset="0%" stopColor="#ff4d2e" stopOpacity="0.22" />
                  <stop offset="100%" stopColor="#ff4d2e" stopOpacity="0.04" />
                </linearGradient>
              </defs>

              {[0.25, 0.5, 0.75, 1].map((g) => (
                <line
                  key={g}
                  x1="20"
                  x2={chartW - 20}
                  y1={baseY - g * plotH}
                  y2={baseY - g * plotH}
                  stroke="currentColor"
                  opacity="0.08"
                  strokeDasharray="4 4"
                />
              ))}

              {points.map((p) => (
                <rect
                  key={`bar-${p.label}`}
                  x={p.x - 18}
                  y={p.y}
                  width="36"
                  height={baseY - p.y}
                  rx="10"
                  fill="url(#coralBarGrad)"
                />
              ))}

              <path d={areaPath} fill="url(#coralAreaGrad)" />
              <path d={linePath} fill="none" stroke="#ff4d2e" strokeWidth="3.2" strokeLinecap="round" strokeLinejoin="round" />

              {points.map((p) => (
                <g key={p.label}>
                  <circle cx={p.x} cy={p.y} r="5.5" fill="var(--club-surface)" stroke="#ff4d2e" strokeWidth="3" />
                  <text x={p.x} y={p.y - 12} textAnchor="middle" fill="var(--club-text)" fontSize="12" fontWeight="900">
                    {faNum(p.value)}
                  </text>
                  <text x={p.x} y="213" textAnchor="middle" fill="var(--club-muted)" fontSize="11.5" fontWeight="700">
                    {p.label}
                  </text>
                </g>
              ))}
            </svg>
          </div>

          {/* 4-Color Editorial Donut */}
          <div className="lg:col-span-5 club-card p-6 flex flex-col justify-between gap-4">
            <div>
              <h2 className="text-[16px] font-black">تفکیک روش‌های پرداخت</h2>
              <p className="text-[12px] text-club-muted">سهم هر درگاه در تراکنش‌های پذیرش</p>
            </div>

            <div className="flex items-center justify-around gap-5 my-auto">
              <div className="relative w-44 h-44 shrink-0">
                <svg viewBox="0 0 150 150" className="w-full h-full -rotate-90">
                  <circle cx="75" cy="75" r={R} fill="none" stroke="currentColor" opacity="0.07" strokeWidth="17" />
                  {PAYMENT_SEGMENTS.map((seg) => {
                    const dash = (seg.pct / 100) * C;
                    const offset = -(accPct / 100) * C;
                    accPct += seg.pct;
                    return (
                      <circle
                        key={seg.label}
                        cx="75"
                        cy="75"
                        r={R}
                        fill="none"
                        stroke={seg.color}
                        strokeWidth="17"
                        strokeDasharray={`${dash - 4} ${C}`}
                        strokeDashoffset={offset}
                        strokeLinecap="round"
                      />
                    );
                  })}
                </svg>
                <div className="absolute inset-0 flex flex-col items-center justify-center text-center">
                  <span className="text-[10.5px] text-club-muted font-bold">سهم POS</span>
                  <span className="text-[26px] font-black text-club-text tnum">۵۸٪</span>
                </div>
              </div>

              <div className="flex-1 flex flex-col gap-3">
                {PAYMENT_SEGMENTS.map((seg) => (
                  <div key={seg.label} className="flex items-center justify-between text-[12.5px]">
                    <div className="flex items-center gap-2.5">
                      <span className="w-3 h-3 rounded-full shrink-0" style={{ background: seg.color }} />
                      <span className="font-bold">{seg.label}</span>
                    </div>
                    <span className="font-black tnum">{faNum(seg.pct)}٪</span>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Row 3: Peak Hours Capsules + 6-Board Utilization */}
      {(tab === 'overview' || tab === 'lockers') && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
          <div className="lg:col-span-6 club-card p-6 flex flex-col gap-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Clock className="w-4 h-4 text-indigo-600" />
                <h2 className="text-[15.5px] font-black">ساعات اوج شلوغی باشگاه</h2>
              </div>
              <span className="px-3 py-1 rounded-full text-[11px] font-extrabold bg-indigo-500/10 text-indigo-600 tnum">
                پیک تردد: ۱۸ تا ۲۰
              </span>
            </div>

            <div className="h-48 flex items-end justify-between gap-2 pt-3 px-1">
              {HOURLY_TRAFFIC.map((item) => {
                const isPeak = item.v >= 75;
                return (
                  <div key={item.h} className="flex-1 flex flex-col items-center gap-1.5 h-full justify-end">
                    <span className={`text-[10px] font-extrabold tnum ${isPeak ? 'text-[#ff4d2e]' : 'text-club-muted'}`}>
                      {faNum(item.v)}
                    </span>
                    <div className="w-full bg-club-bg rounded-full h-32 flex items-end overflow-hidden p-0.5">
                      <div
                        className="w-full rounded-full transition-all"
                        style={{
                          height: `${item.v}%`,
                          background: isPeak ? 'linear-gradient(180deg, #ff4d2e, #f97316)' : '#4f46e5',
                          opacity: isPeak ? 1 : 0.35,
                        }}
                      />
                    </div>
                    <span className="text-[10.5px] text-club-muted font-bold tnum">{item.h}</span>
                  </div>
                );
              })}
            </div>
          </div>

          <div className="lg:col-span-6 club-card p-6 flex flex-col gap-4">
            <div className="flex items-center justify-between">
              <div className="flex items-center gap-2">
                <Layers className="w-4 h-4 text-[#ff4d2e]" />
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
                    stroke="#059669"
                    strokeWidth="9"
                    strokeDasharray={`${(insuredPct / 100) * insC} ${insC}`}
                    strokeLinecap="round"
                  />
                </svg>
                <span className="text-[11.5px] font-black text-emerald-600 tnum">{faNum(insuredPct)}٪ بیمه</span>
              </div>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
              {REAL_BOARDS.map((b) => {
                const slice = data.lockers.filter((l) => l.number >= b.start && l.number <= b.end);
                const occ = slice.filter((l) => l.status === 'Occupied' || l.status === 'Overdue').length;
                const pct = Math.round((occ / b.count) * 100);
                return (
                  <div key={b.id} className="rounded-2xl bg-club-bg/85 border border-club-border p-3">
                    <div className="flex items-center justify-between text-[12px] font-extrabold tnum mb-2">
                      <span>{b.name} (.{b.ip.split('.').pop()})</span>
                      <span className="text-[#ff4d2e]">{faNum(occ)}/{faNum(b.count)}</span>
                    </div>
                    <div className="h-2 rounded-full bg-club-surface overflow-hidden">
                      <div
                        className="h-full rounded-full"
                        style={{
                          width: `${Math.max(pct, occ > 0 ? 10 : 0)}%`,
                          background: 'linear-gradient(90deg, #ff4d2e, #f97316)',
                        }}
                      />
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        </div>
      )}
      {(tab === 'overview' || tab === 'finance') && <FinanceDailyClosePanel />}
    </div>
  );
};
