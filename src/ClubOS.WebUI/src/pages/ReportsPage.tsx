import React, { useEffect, useMemo, useState } from 'react';
import { FinanceDailyClosePanel } from '../components/FinanceDailyClosePanel';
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
  Info,
} from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { apiGet, faNum } from '../api/client';
import { ShiftCloseCard } from '../components/ShiftCloseCard';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  onExportCsv: () => void;
  onNotify?: (text: string, kind?: 'ok' | 'err') => void;
}

interface LiveReportPayload {
  period: string;
  hasData: boolean;
  totalRevenueToman: number;
  totalDiscountToman: number;
  totalDebtToman: number;
  totalAttendances: number;
  averageDailyAttendances: number;
  peakHourLabel: string;
  activeMembersCount: number;
  expiringSoonCount: number;
  unsettledGraceCount: number;
  activeInsuranceCount: number;
  expiredOrMissingInsuranceCount: number;
  reservedLockersCount: number;
  disabledLockersCount: number;
  lockerUtilizationPercent: number;
  revenueTrend: { label: string; revenueToman: number; formattedValue: string }[];
  hourlyTraffic: { hour: string; visits: number; subLabel?: string }[];
  paymentMethodSlices: { name: string; value: number; percent: number; color: string }[];
  memberStatusSlices: { name: string; value: number; percent: number; color: string }[];
  insuranceStatusSlices: { name: string; value: number; percent: number; color: string }[];
  sportPlanSlices: { name: string; value: number; percent: number; color: string }[];
  attentionMembers: {
    memberId: number;
    fullName: string;
    memberCode: string;
    issueLabel: string;
    issueDetail: string;
    isCritical: boolean;
  }[];
}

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

export const ReportsPage: React.FC<Props> = ({ data, onExportCsv, onNotify }) => {
  const [period, setPeriod] = useState<'Last30Days' | 'Last6Months' | 'ThisYear'>('Last30Days');
  const [liveReport, setLiveReport] = useState<LiveReportPayload | null>(null);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    apiGet<LiveReportPayload>(`/api/reports?period=${period}`)
      .then((res) => {
        if (!cancelled) setLiveReport(res);
      })
      .catch(() => {
        if (!cancelled) setLiveReport(null);
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [period, data.members.length, data.todayCheckins]);

  const totalDebt = liveReport?.totalDebtToman ?? data.members.reduce((a, m) => a + m.debtAmount, 0);
  const totalDiscount =
    liveReport?.totalDiscountToman ?? data.members.reduce((a, m) => a + m.discountAmount, 0);
  const totalRevenue =
    liveReport?.totalRevenueToman ?? data.members.reduce((a, m) => a + m.paidAmount, 0);
  const totalAttendances = liveReport?.totalAttendances ?? data.todayCheckins;

  const activeCount =
    liveReport?.activeMembersCount ?? data.members.filter((m) => m.status === 'Active').length;
  const expiringCount =
    liveReport?.expiringSoonCount ??
    data.members.filter((m) => m.status === 'ExpiringSoon').length;
  const expiredCount = data.members.filter((m) => m.status === 'Expired').length;

  const insuredCount =
    liveReport?.activeInsuranceCount ?? data.members.filter((m) => m.hasInsurance).length;
  const missingInsCount =
    liveReport?.expiredOrMissingInsuranceCount ??
    Math.max(0, data.members.length - insuredCount);

  const hasAnyData = Boolean(liveReport?.hasData || data.members.length > 0 || data.todayCheckins > 0);

  const revenueSeries = useMemo(() => {
    if (liveReport?.revenueTrend && liveReport.revenueTrend.length > 0) {
      return liveReport.revenueTrend.map((pt) => ({
        label: pt.label,
        revenue: Math.round(pt.revenueToman / 1000) / 1000, // Million Toman
        rawToman: pt.revenueToman,
      }));
    }
    return [{ label: 'دوره جاری', revenue: 0, rawToman: 0 }];
  }, [liveReport]);

  const hourlySeries = useMemo(() => {
    if (liveReport?.hourlyTraffic && liveReport.hourlyTraffic.length > 0) {
      return liveReport.hourlyTraffic;
    }
    return ['۰۸', '۱۰', '۱۲', '۱۴', '۱۶', '۱۸', '۲۰', '۲۲'].map((h) => ({ hour: h, visits: 0 }));
  }, [liveReport]);

  const subscriptionPie = useMemo(() => {
    const items = [
      { name: 'اشتراک فعال', value: activeCount, color: '#10b981' },
      { name: 'رو به اتمام / مهلت', value: expiringCount, color: '#f59e0b' },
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
      return {
        name: `${b.name} (${b.shortIp})`,
        occupied,
        reserved,
        available: Math.max(0, b.count - occupied - reserved),
      };
    });
  }, [data.lockers]);

  const insuredPct = data.members.length
    ? Math.round((insuredCount / data.members.length) * 100)
    : 0;

  const maxVisits = Math.max(...hourlySeries.map((x) => x.visits), 1);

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
            داده واقعی مستقیم از هسته .NET 8: درآمد، تردد ساعتی، نرخ اشغال ۶ برد، بیمه و مطالبات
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

      {/* Empty State Notice when database has no activity yet */}
      {!loading && !hasAnyData && (
        <div
          data-reports-empty
          className="rounded-xl bg-sky-500/10 border border-sky-500/35 px-4 py-3 flex items-center gap-2.5 text-[12px] font-bold text-sky-300"
        >
          <Info className="w-4 h-4 shrink-0 text-sky-400" />
          <span>
            هنوز تراکنش مالی یا ترددی در این بازه ثبت نشده است؛ نمودارها به‌محض ثبت عضو و ورود روی کمدها به‌صورت زنده پر می‌شوند.
          </span>
        </div>
      )}

      {/* Shift Close (Blind) & Nightly Owner Report (v4) */}
      <ShiftCloseCard onNotify={onNotify} />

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
            <div className="text-[11.5px] font-bold text-club-muted">تردد ثبت‌شده دوره</div>
            <div className="text-[22px] font-black text-sky-400 mt-1 tnum">
              {faNum(totalAttendances)} <span className="text-[11.5px] text-club-muted">ورود</span>
            </div>
            <div className="text-[11px] text-sky-400/85 font-bold mt-0.5 tnum">
              پیک: {liveReport?.peakHourLabel || '—'}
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

      {/* Row 1: Revenue Trend AreaChart + Hourly Traffic BarChart */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-7 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div>
              <h2 className="text-[15px] font-black">روند دریافتی و درآمد واقعی</h2>
              <p className="text-[11.5px] text-club-muted">بر حسب میلیون تومان در بازه انتخابی</p>
            </div>
            <span className="px-2.5 py-1 rounded-full text-[11px] font-extrabold bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 tnum">
              جمع: {faNum(totalRevenue)} ت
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
                <h2 className="text-[15px] font-black">توزیع ساعتی تردد واقعی</h2>
                <p className="text-[11.5px] text-club-muted">ساعت ورود ورزشکاران (تهران)</p>
              </div>
            </div>
          </div>

          <div className="h-[245px] w-full" dir="ltr">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={hourlySeries} margin={{ top: 10, right: 8, left: -18, bottom: 0 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="rgba(148,163,184,0.14)" vertical={false} />
                <XAxis
                  dataKey="hour"
                  tick={{ fill: 'var(--club-muted)', fontSize: 11, fontWeight: 700 }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  allowDecimals={false}
                  tickFormatter={(v) => faNum(v)}
                  tick={{ fill: 'var(--club-muted)', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip content={<ChartTooltip unit="تردد" />} />
                <Bar dataKey="visits" name="ورود ساعتی" radius={[6, 6, 0, 0]} isAnimationActive={false}>
                  {hourlySeries.map((entry, idx) => (
                    <Cell
                      key={idx}
                      fill={entry.visits > 0 && entry.visits >= maxVisits * 0.75 ? '#f97316' : '#38bdf8'}
                      fillOpacity={entry.visits > 0 ? 0.9 : 0.25}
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
          <div className="flex items-center gap-2">
            <Layers className="w-4 h-4 text-club-primary" />
            <div>
              <h2 className="text-[15px] font-black">نرخ اشغال ۶ برد سخت‌افزاری کمدها</h2>
              <p className="text-[11.5px] text-club-muted">تفکیک اشغال، رزروی و آزاد روی بردهای .۲۰۱ تا .۲۰۶</p>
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
                  allowDecimals={false}
                  tickFormatter={(v) => faNum(v)}
                  tick={{ fill: 'var(--club-muted)', fontSize: 11 }}
                  axisLine={false}
                  tickLine={false}
                />
                <Tooltip content={<ChartTooltip unit="کمد" />} />
                <Bar dataKey="occupied" stackId="a" name="اشغال" fill="#f43f5e" isAnimationActive={false} />
                <Bar dataKey="reserved" stackId="a" name="رزروی" fill="#f59e0b" isAnimationActive={false} />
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

      {/* Attention Members */}
      {liveReport?.attentionMembers && liveReport.attentionMembers.length > 0 && (
        <div className="hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <h2 className="text-[14.5px] font-black">پرونده‌های نیازمند پیگیری (بدهی، بیمه یا انقضای نزدیک)</h2>
            <span className="text-[11px] font-bold text-club-muted tnum">
              {faNum(liveReport.attentionMembers.length)} مورد فعال
            </span>
          </div>
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
            {liveReport.attentionMembers.slice(0, 6).map((m, idx) => (
              <div
                key={`${m.memberId}-${idx}`}
                className="rounded-xl bg-club-recessed border border-club-border p-3 flex items-center justify-between gap-2"
              >
                <div className="min-w-0">
                  <div className="font-extrabold text-[12.5px] truncate">{m.fullName}</div>
                  <div className="text-[11px] text-club-muted tnum mt-0.5">{m.issueDetail}</div>
                </div>
                <span
                  className={cn(
                    'px-2.5 py-1 rounded-lg border text-[11px] font-black shrink-0',
                    m.isCritical
                      ? 'bg-rose-500/15 border-rose-500/35 text-rose-400'
                      : 'bg-amber-500/15 border-amber-500/35 text-amber-400'
                  )}
                >
                  {m.issueLabel}
                </span>
              </div>
            ))}
          </div>
        </div>
      )}

      {/* پنل بستن صندوق روزانه و پرداخت‌های ترکیبی (PR #1) */}
      <FinanceDailyClosePanel />
    </div>
  );
};
