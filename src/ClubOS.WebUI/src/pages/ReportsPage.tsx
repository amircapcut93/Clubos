import React, { useEffect, useMemo, useState } from 'react';
import {
  ResponsiveContainer,
  AreaChart,
  Area,
  BarChart,
  Bar,
  PieChart,
  Pie,
  Cell,
  XAxis,
  YAxis,
  CartesianGrid,
  Tooltip,
} from 'recharts';
import {
  Download,
  TrendingUp,
  Wallet,
  AlertCircle,
  ShieldCheck,
  Activity,
  Clock,
  Layers,
} from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { callMcpTool, faNum } from '../api/client';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  onExportCsv: () => void;
}

interface ClubMcpReport {
  totalRevenueToman?: number;
  totalDiscountToman?: number;
  totalDebtToman?: number;
  totalAttendances?: number;
  averageDailyAttendances?: number;
  peakHourLabel?: string;
  activeMembersCount?: number;
  expiringSoonCount?: number;
  unsettledGraceCount?: number;
  activeInsuranceCount?: number;
  expiredOrMissingInsuranceCount?: number;
  reservedLockersCount?: number;
  lockerUtilizationPercent?: number;
}

const REVENUE_SERIES: Record<string, { label: string; revenue: number; target: number }[]> = {
  Last30Days: [
    { label: 'هفته ۱', revenue: 112, target: 100 },
    { label: 'هفته ۲', revenue: 126, target: 115 },
    { label: 'هفته ۳', revenue: 138, target: 125 },
    { label: 'هفته ۴', revenue: 154, target: 135 },
  ],
  Last6Months: [
    { label: 'تیر', revenue: 315, target: 290 },
    { label: 'مرداد', revenue: 358, target: 320 },
    { label: 'شهریور', revenue: 382, target: 350 },
    { label: 'مهر', revenue: 418, target: 380 },
    { label: 'آبان', revenue: 452, target: 410 },
    { label: 'آذر', revenue: 495, target: 450 },
  ],
  ThisYear: [
    { label: 'فروردین', revenue: 265, target: 240 },
    { label: 'اردیبهشت', revenue: 288, target: 265 },
    { label: 'خرداد', revenue: 306, target: 285 },
    { label: 'تیر', revenue: 315, target: 290 },
    { label: 'مرداد', revenue: 358, target: 320 },
    { label: 'شهریور', revenue: 382, target: 350 },
    { label: 'مهر', revenue: 418, target: 380 },
    { label: 'آبان', revenue: 452, target: 410 },
    { label: 'آذر', revenue: 495, target: 450 },
  ],
};

const PEAK_HOURS = [
  { hour: '۰۷', visits: 18 },
  { hour: '۰۹', visits: 34 },
  { hour: '۱۱', visits: 28 },
  { hour: '۱۳', visits: 22 },
  { hour: '۱۵', visits: 46 },
  { hour: '۱۷', visits: 82 },
  { hour: '۱۸', visits: 98 },
  { hour: '۱۹', visits: 94 },
  { hour: '۲۰', visits: 76 },
  { hour: '۲۱', visits: 49 },
  { hour: '۲۲', visits: 25 },
];

const ChartTooltip = ({ active, payload, label, unit }: any) => {
  if (!active || !payload || payload.length === 0) return null;
  return (
    <div className="hw-panel px-3 py-2 text-[11.5px] shadow-xl border border-club-borderStrong">
      <div className="font-black text-club-text mb-1">{label}</div>
      {payload.map((entry: any, i: number) => (
        <div key={i} className="flex items-center justify-between gap-4 tnum">
          <span className="text-club-muted font-bold">{entry.name}:</span>
          <span className="font-black" style={{ color: entry.color || 'var(--club-primary)' }}>
            {faNum(entry.value)} {unit || ''}
          </span>
        </div>
      ))}
    </div>
  );
};

export const ReportsPage: React.FC<Props> = ({ data, onExportCsv }) => {
  const [period, setPeriod] = useState<'Last30Days' | 'Last6Months' | 'ThisYear'>('Last6Months');
  const [mcpReport, setMcpReport] = useState<ClubMcpReport | null>(null);

  useEffect(() => {
    let cancelled = false;
    callMcpTool<ClubMcpReport>('clubos_club_report', { period }).then((res) => {
      if (!cancelled && res) setMcpReport(res);
    });
    return () => {
      cancelled = true;
    };
  }, [period]);

  const totalDebt =
    mcpReport?.totalDebtToman ?? data.members.reduce((a, m) => a + m.debtAmount, 0);
  const totalDiscount =
    mcpReport?.totalDiscountToman ?? data.members.reduce((a, m) => a + m.discountAmount, 0);
  const totalRevenue =
    mcpReport?.totalRevenueToman ||
    data.summary.todayRevenueToman ||
    data.members.reduce((a, m) => a + m.paidAmount, 0);

  const activeCount =
    mcpReport?.activeMembersCount ?? data.members.filter((m) => m.status === 'Active').length;
  const expiringCount =
    mcpReport?.expiringSoonCount ??
    data.members.filter((m) => m.status === 'ExpiringSoon').length;
  const expiredCount = data.members.filter((m) => m.status === 'Expired').length;

  const insuredCount =
    mcpReport?.activeInsuranceCount ?? data.members.filter((m) => m.hasInsurance).length;
  const missingInsCount =
    mcpReport?.expiredOrMissingInsuranceCount ??
    Math.max(0, data.members.length - insuredCount);

  const subscriptionPie = useMemo(() => {
    const items = [
      { name: 'اشتراک فعال', value: activeCount, color: '#10b981' },
      { name: 'رو به اتمام', value: expiringCount, color: '#f59e0b' },
      { name: 'منقضی‌شده', value: expiredCount, color: '#f43f5e' },
    ].filter((x) => x.value > 0);
    return items.length > 0 ? items : [{ name: 'بدون داده', value: 1, color: '#3f3f46' }];
  }, [activeCount, expiringCount, expiredCount]);

  const insurancePie = useMemo(() => {
    const items = [
      { name: 'بیمه معتبر ۱ ساله', value: insuredCount, color: '#38bdf8' },
      { name: 'فاقد / منقضی', value: missingInsCount, color: '#f43f5e' },
    ].filter((x) => x.value > 0);
    return items.length > 0 ? items : [{ name: 'بدون داده', value: 1, color: '#3f3f46' }];
  }, [insuredCount, missingInsCount]);

  const boardUtilization = useMemo(() => {
    return REAL_BOARDS.map((b) => {
      const slice = data.lockers.filter((l) => l.number >= b.start && l.number <= b.end);
      const occupied = slice.filter(
        (l) => l.status === 'Occupied' || l.status === 'Overdue'
      ).length;
      const reserved = slice.filter((l) => l.status === 'Reserved').length;
      const pct = Math.round(((occupied + reserved) / b.count) * 100);
      return {
        name: `${b.name} (${b.shortIp})`,
        occupied,
        reserved,
        available: Math.max(0, b.count - occupied - reserved),
        capacity: b.count,
        pct,
      };
    });
  }, [data.lockers]);

  const attentionMembers = useMemo(
    () =>
      data.members
        .filter((m) => m.debtAmount > 0 || m.status !== 'Active' || !m.hasInsurance)
        .slice(0, 6),
    [data.members]
  );

  const revenueSeries = REVENUE_SERIES[period];
  const insuredPct = data.members.length
    ? Math.round((insuredCount / data.members.length) * 100)
    : 0;

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header & Period Switch */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <TrendingUp className="w-5 h-5 text-club-primary" />
            <span>گزارش‌ها و تحلیل‌های گرافیکی باشگاه</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            پایش زنده درآمد، ساعات پیک تردد، نرخ اشغال ۶ برد و وضعیت اشتراک و مطالبات
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <div className="hw-recessed p-1 rounded-xl flex items-center gap-1">
            {(
              [
                ['Last30Days', '۳۰ روز اخیر'],
                ['Last6Months', '۶ ماه اخیر'],
                ['ThisYear', 'امسال'],
              ] as const
            ).map(([k, lbl]) => (
              <button
                key={k}
                type="button"
                onClick={() => setPeriod(k)}
                className={cn(
                  'px-3 py-1.5 rounded-lg text-[11.5px] font-extrabold transition-colors',
                  period === k
                    ? 'bg-club-text text-club-surface'
                    : 'text-club-muted hover:text-club-text'
                )}
              >
                {lbl}
              </button>
            ))}
          </div>

          <button
            type="button"
            onClick={onExportCsv}
            className="hw-btn-primary h-9 px-3.5 text-[12px] inline-flex items-center gap-1.5"
          >
            <Download className="w-3.5 h-3.5" />
            <span>خروجی اکسل CSV</span>
          </button>
        </div>
      </div>

      {/* 4 KPI Modules */}
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3">
        <div className="hw-panel p-4 flex items-center justify-between gap-3">
          <div>
            <div className="text-[11.5px] font-bold text-club-muted">درآمد ثبت‌شده دوره</div>
            <div className="text-[22px] font-black text-emerald-400 mt-1 tnum">
              {faNum(totalRevenue)} <span className="text-[11.5px] text-club-muted">تومان</span>
            </div>
            <div className="text-[11px] text-emerald-400/85 font-bold mt-0.5 tnum">
              تخفیف کل: {faNum(totalDiscount)} ت
            </div>
          </div>
          <div className="w-10 h-10 rounded-xl bg-emerald-500/15 border border-emerald-500/30 text-emerald-400 flex items-center justify-center shrink-0">
            <Wallet className="w-5 h-5" />
          </div>
        </div>

        <div className="hw-panel p-4 flex items-center justify-between gap-3">
          <div>
            <div className="text-[11.5px] font-bold text-club-muted">مطالبات و بدهی باز</div>
            <div className="text-[22px] font-black text-rose-400 mt-1 tnum">
              {faNum(totalDebt)} <span className="text-[11.5px] text-club-muted">تومان</span>
            </div>
            <div className="text-[11px] text-rose-400/85 font-bold mt-0.5 tnum">
              {faNum(data.members.filter((m) => m.debtAmount > 0).length)} پرونده بدهکار
            </div>
          </div>
          <div className="w-10 h-10 rounded-xl bg-rose-500/15 border border-rose-500/30 text-rose-400 flex items-center justify-center shrink-0">
            <AlertCircle className="w-5 h-5" />
          </div>
        </div>

        <div className="hw-panel p-4 flex items-center justify-between gap-3">
          <div>
            <div className="text-[11.5px] font-bold text-club-muted">ساعت شلوغی و تردد</div>
            <div className="text-[22px] font-black text-sky-400 mt-1 tnum">
              {faNum(mcpReport?.totalAttendances ?? data.todayCheckins)}{' '}
              <span className="text-[11.5px] text-club-muted">تردد</span>
            </div>
            <div className="text-[11px] text-sky-400/85 font-bold mt-0.5 tnum">
              پیک: {mcpReport?.peakHourLabel || '۱۸:۰۰ تا ۲۰:۰۰'}
            </div>
          </div>
          <div className="w-10 h-10 rounded-xl bg-sky-500/15 border border-sky-500/30 text-sky-400 flex items-center justify-center shrink-0">
            <Activity className="w-5 h-5" />
          </div>
        </div>

        <div className="hw-panel p-4 flex items-center justify-between gap-3">
          <div>
            <div className="text-[11.5px] font-bold text-club-muted">پوشش بیمه ورزشی ۱ ساله</div>
            <div className="text-[22px] font-black text-club-primary mt-1 tnum">
              {faNum(insuredPct)}٪
            </div>
            <div className="text-[11px] text-club-muted font-bold mt-0.5 tnum">
              {faNum(insuredCount)} دارای بیمه • {faNum(missingInsCount)} بدون بیمه
            </div>
          </div>
          <div className="w-10 h-10 rounded-xl bg-club-primary/15 border border-club-primary/30 text-club-primary flex items-center justify-center shrink-0">
            <ShieldCheck className="w-5 h-5" />
          </div>
        </div>
      </div>

      {/* Row 1: Revenue Trend AreaChart + Peak Hours BarChart */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-7 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div>
              <h2 className="text-[15px] font-black">روند درآمد و بودجه باشگاه</h2>
              <p className="text-[11.5px] text-club-muted">بر حسب میلیون تومان (تحقق‌یافته در برابر هدف)</p>
            </div>
            <span className="px-2.5 py-1 rounded-full text-[11px] font-extrabold bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 tnum">
              رشد +۱۴٪
            </span>
          </div>

          <div className="h-[245px] w-full" dir="ltr">
            <ResponsiveContainer width="100%" height="100%">
              <AreaChart data={revenueSeries} margin={{ top: 10, right: 16, left: -12, bottom: 0 }}>
                <defs>
                  <linearGradient id="revAreaFill" x1="0" y1="0" x2="0" y2="1">
                    <stop offset="0%" stopColor="#10b981" stopOpacity={0.35} />
                    <stop offset="100%" stopColor="#10b981" stopOpacity={0.02} />
                  </linearGradient>
                </defs>
                <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.14)" vertical={false} />
                <XAxis
                  dataKey="label"
                  tick={{ fill: 'var(--club-muted)', fontSize: 11, fontWeight: 700 }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  tickFormatter={(v) => faNum(v)}
                  tick={{ fill: 'var(--club-muted)', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip content={<ChartTooltip unit="میلیون ت" />} />
                <Area
                  type="monotone"
                  dataKey="target"
                  name="هدف دوره"
                  stroke="#38bdf8"
                  strokeWidth={2}
                  strokeDasharray="4 4"
                  fill="none"
                  isAnimationActive={false}
                />
                <Area
                  type="monotone"
                  dataKey="revenue"
                  name="درآمد واقعی"
                  stroke="#10b981"
                  strokeWidth={3}
                  fill="url(#revAreaFill)"
                  isAnimationActive={false}
                />
              </AreaChart>
            </ResponsiveContainer>
          </div>
        </div>

        <div className="lg:col-span-5 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Clock className="w-4 h-4 text-sky-400" />
              <div>
                <h2 className="text-[15px] font-black">توزیع ساعتی تردد و ساعات شلوغی</h2>
                <p className="text-[11.5px] text-club-muted">اوج حضور ورزشکاران در بازه عصر</p>
              </div>
            </div>
          </div>

          <div className="h-[245px] w-full" dir="ltr">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={PEAK_HOURS} margin={{ top: 10, right: 8, left: -18, bottom: 0 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.14)" vertical={false} />
                <XAxis
                  dataKey="hour"
                  tick={{ fill: 'var(--club-muted)', fontSize: 11, fontWeight: 700 }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  tickFormatter={(v) => faNum(v)}
                  tick={{ fill: 'var(--club-muted)', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip content={<ChartTooltip unit="تردد" />} />
                <Bar dataKey="visits" name="ورود ساعتی" radius={[6, 6, 0, 0]} isAnimationActive={false}>
                  {PEAK_HOURS.map((entry, idx) => (
                    <Cell
                      key={idx}
                      fill={entry.visits >= 75 ? '#f97316' : '#38bdf8'}
                      fillOpacity={entry.visits >= 75 ? 0.95 : 0.65}
                    />
                  ))}
                </Bar>
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>
      </div>

      {/* Row 2: 6-Board Capacity Chart + Subscriptions & Insurance Donuts */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-6 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Layers className="w-4 h-4 text-club-primary" />
              <div>
                <h2 className="text-[15px] font-black">نرخ اشغال ۶ برد سخت‌افزاری کمدها</h2>
                <p className="text-[11.5px] text-club-muted">تفکیک اشغال، رزروی و آزاد روی بردهای .۲۰۱ تا .۲۰۶</p>
              </div>
            </div>
          </div>

          <div className="h-[220px] w-full" dir="ltr">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={boardUtilization} margin={{ top: 10, right: 12, left: -16, bottom: 0 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.14)" vertical={false} />
                <XAxis
                  dataKey="name"
                  tick={{ fill: 'var(--club-muted)', fontSize: 10.5, fontWeight: 700 }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  tickFormatter={(v) => faNum(v)}
                  tick={{ fill: 'var(--club-muted)', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip content={<ChartTooltip unit="کمد" />} />
                <Bar dataKey="occupied" stackId="a" name="اشغال" fill="#f43f5e" radius={[0, 0, 0, 0]} isAnimationActive={false} />
                <Bar dataKey="reserved" stackId="a" name="رزروی" fill="#f59e0b" radius={[0, 0, 0, 0]} isAnimationActive={false} />
                <Bar dataKey="available" stackId="a" name="آزاد" fill="#10b981" radius={[6, 6, 0, 0]} isAnimationActive={false} />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>

        <div className="lg:col-span-6 grid grid-cols-1 sm:grid-cols-2 gap-4">
          {/* Subscription Status Pie */}
          <div className="hw-panel p-5 flex flex-col justify-between gap-3">
            <div>
              <h2 className="text-[14.5px] font-black">وضعیت اشتراک اعضا</h2>
              <p className="text-[11px] text-club-muted">فعال، رو به اتمام و منقضی</p>
            </div>

            <div className="h-[150px] relative" dir="ltr">
              <ResponsiveContainer width="100%" height="100%">
                <PieChart>
                  <Pie
                    data={subscriptionPie}
                    dataKey="value"
                    nameKey="name"
                    innerRadius={44}
                    outerRadius={62}
                    paddingAngle={4}
                    isAnimationActive={false}
                  >
                    {subscriptionPie.map((s, i) => (
                      <Cell key={i} fill={s.color} />
                    ))}
                  </Pie>
                  <Tooltip content={<ChartTooltip unit="نفر" />} />
                </PieChart>
              </ResponsiveContainer>
              <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none">
                <span className="text-[18px] font-black tnum">{faNum(data.members.length)}</span>
                <span className="text-[10px] text-club-muted font-bold">کل اعضا</span>
              </div>
            </div>

            <div className="flex flex-col gap-1.5 text-[11.5px]">
              {subscriptionPie.map((s) => (
                <div key={s.name} className="flex items-center justify-between">
                  <span className="flex items-center gap-2 font-bold">
                    <span className="w-2.5 h-2.5 rounded-full" style={{ background: s.color }} />
                    {s.name}
                  </span>
                  <span className="font-black tnum">{faNum(s.value)}</span>
                </div>
              ))}
            </div>
          </div>

          {/* Insurance Coverage Pie */}
          <div className="hw-panel p-5 flex flex-col justify-between gap-3">
            <div>
              <h2 className="text-[14.5px] font-black">سلامت بیمه ورزشی</h2>
              <p className="text-[11px] text-club-muted">نسبت اعتبار بیمه ۱ ساله</p>
            </div>

            <div className="h-[150px] relative" dir="ltr">
              <ResponsiveContainer width="100%" height="100%">
                <PieChart>
                  <Pie
                    data={insurancePie}
                    dataKey="value"
                    nameKey="name"
                    innerRadius={44}
                    outerRadius={62}
                    paddingAngle={4}
                    isAnimationActive={false}
                  >
                    {insurancePie.map((s, i) => (
                      <Cell key={i} fill={s.color} />
                    ))}
                  </Pie>
                  <Tooltip content={<ChartTooltip unit="نفر" />} />
                </PieChart>
              </ResponsiveContainer>
              <div className="absolute inset-0 flex flex-col items-center justify-center pointer-events-none">
                <span className="text-[18px] font-black text-sky-400 tnum">
                  {faNum(insuredPct)}٪
                </span>
                <span className="text-[10px] text-club-muted font-bold">پوشش بیمه</span>
              </div>
            </div>

            <div className="flex flex-col gap-1.5 text-[11.5px]">
              {insurancePie.map((s) => (
                <div key={s.name} className="flex items-center justify-between">
                  <span className="flex items-center gap-2 font-bold">
                    <span className="w-2.5 h-2.5 rounded-full" style={{ background: s.color }} />
                    {s.name}
                  </span>
                  <span className="font-black tnum">{faNum(s.value)}</span>
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>

      {/* Visual Attention Cards for Receivables & Expiring Members */}
      {attentionMembers.length > 0 && (
        <div className="hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <h2 className="text-[14.5px] font-black">پرونده‌های نیازمند پیگیری (بدهی، بیمه یا انقضای نزدیک)</h2>
            <span className="text-[11px] font-bold text-club-muted tnum">
              {faNum(attentionMembers.length)} مورد فعال
            </span>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
            {attentionMembers.map((m) => (
              <div
                key={m.id}
                className="rounded-xl bg-club-recessed border border-club-border p-3 flex items-center justify-between gap-2"
              >
                <div className="min-w-0">
                  <div className="font-extrabold text-[12.5px] truncate">{m.fullName}</div>
                  <div className="text-[11px] text-club-muted tnum mt-0.5">
                    {faNum(m.sessionsRemaining)} جلسه • {!m.hasInsurance ? 'بدون بیمه' : 'بیمه معتبر'}
                  </div>
                </div>
                {m.debtAmount > 0 ? (
                  <span className="px-2.5 py-1 rounded-lg bg-rose-500/15 border border-rose-500/35 text-rose-400 text-[11px] font-black tnum shrink-0">
                    {faNum(m.debtAmount)} ت
                  </span>
                ) : (
                  <span className="px-2.5 py-1 rounded-lg bg-amber-500/15 border border-amber-500/35 text-amber-400 text-[11px] font-black shrink-0">
                    نیاز به تمدید
                  </span>
                )}
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};
