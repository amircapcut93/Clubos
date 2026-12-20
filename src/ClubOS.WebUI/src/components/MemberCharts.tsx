import React, { useMemo } from 'react';
import {
  Bar,
  BarChart,
  Cell,
  Pie,
  PieChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { BarChart3, PieChart as PieChartIcon, Activity } from 'lucide-react';
import type { Member } from '../types/clubos';
import { faNum } from '../api/client';

export interface MemberAttendanceEntry {
  lockerNumber?: number | null;
  enteredAt: string;
  exitedAt: string;
}

interface MemberChartsProps {
  member: Member;
  recentAttendances?: MemberAttendanceEntry[];
  compact?: boolean;
}

export const MemberCharts: React.FC<MemberChartsProps> = ({
  member,
  recentAttendances = [],
  compact = false,
}) => {
  const totalSessions = Math.max(0, member.sessionsTotal || 0);
  const remainingSessions = Math.max(0, Math.min(totalSessions || member.sessionsRemaining, member.sessionsRemaining || 0));
  const usedSessions = Math.max(0, totalSessions - remainingSessions);
  const remainingPct = totalSessions > 0 ? Math.round((remainingSessions / totalSessions) * 100) : 0;

  const sessionData = useMemo(() => {
    if (totalSessions === 0) return [];
    return [
      { name: 'باقی‌مانده', value: remainingSessions, color: '#10b981' },
      { name: 'مصرف‌شده', value: usedSessions, color: '#334155' },
    ];
  }, [totalSessions, remainingSessions, usedSessions]);

  const financeData = useMemo(
    () => [
      { name: 'پرداختی', value: Math.max(0, member.paidAmount || 0), color: '#10b981' },
      { name: 'تخفیف', value: Math.max(0, member.discountAmount || 0), color: '#38bdf8' },
      { name: 'بدهی', value: Math.max(0, member.debtAmount || 0), color: '#f43f5e' },
    ],
    [member.paidAmount, member.discountAmount, member.debtAmount]
  );

  const hasFinanceValues = financeData.some((d) => d.value > 0);

  const attendanceByLocker = useMemo(() => {
    const counts = new Map<string, number>();
    for (const att of recentAttendances) {
      const label = att.lockerNumber ? `کمد ${faNum(att.lockerNumber)}` : 'بدون کمد';
      counts.set(label, (counts.get(label) || 0) + 1);
    }
    return Array.from(counts.entries())
      .map(([name, count]) => ({ name, count }))
      .sort((a, b) => b.count - a.count)
      .slice(0, 6);
  }, [recentAttendances]);

  return (
    <div
      data-member-charts
      className={compact ? 'flex flex-col gap-3' : 'grid grid-cols-1 md:grid-cols-2 gap-3'}
    >
      {/* Sessions Donut */}
      <div className="rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2">
        <div className="flex items-center justify-between text-[11px] font-extrabold text-club-muted">
          <span className="inline-flex items-center gap-1.5">
            <PieChartIcon className="w-3.5 h-3.5 text-club-primary" />
            <span>مصرف جلسات اشتراک</span>
          </span>
          <span className="text-club-primary tnum">
            {faNum(remainingSessions)}/{faNum(totalSessions)}
          </span>
        </div>

        {totalSessions === 0 ? (
          <div className="h-[130px] flex items-center justify-center text-[11px] text-club-muted">
            جلسه‌ای برای نمایش نمودار ثبت نشده است
          </div>
        ) : (
          <div className="relative h-[130px] flex items-center">
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                <Pie
                  data={sessionData}
                  dataKey="value"
                  nameKey="name"
                  cx="50%"
                  cy="50%"
                  innerRadius={38}
                  outerRadius={54}
                  paddingAngle={2}
                  stroke="none"
                >
                  {sessionData.map((entry, idx) => (
                    <Cell key={idx} fill={entry.color} />
                  ))}
                </Pie>
                <Tooltip
                  formatter={(value: unknown, name: unknown) => [`${faNum(Number(value ?? 0))} جلسه`, String(name ?? '')]}
                  contentStyle={{
                    background: '#0f172a',
                    border: '1px solid #334155',
                    borderRadius: 10,
                    fontSize: 11,
                    color: '#f8fafc',
                    direction: 'rtl',
                  }}
                />
              </PieChart>
            </ResponsiveContainer>
            <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center tnum">
              <span className="text-[16px] font-black text-club-primary">{faNum(remainingPct)}٪</span>
              <span className="text-[9.5px] font-bold text-club-muted">باقی‌مانده</span>
            </div>
          </div>
        )}

        <div className="flex items-center justify-center gap-4 text-[10.5px] font-bold tnum">
          <span className="inline-flex items-center gap-1.5 text-emerald-400">
            <span className="w-2 h-2 rounded-full bg-emerald-500" />
            باقی‌مانده: {faNum(remainingSessions)}
          </span>
          <span className="inline-flex items-center gap-1.5 text-club-muted">
            <span className="w-2 h-2 rounded-full bg-slate-600" />
            مصرف‌شده: {faNum(usedSessions)}
          </span>
        </div>
      </div>

      {/* Financial Bar Chart */}
      <div className="rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2">
        <div className="flex items-center justify-between text-[11px] font-extrabold text-club-muted">
          <span className="inline-flex items-center gap-1.5">
            <BarChart3 className="w-3.5 h-3.5 text-sky-400" />
            <span>نمای مالی عضو (تومان)</span>
          </span>
          <span className="text-[10px] tnum">
            {member.debtAmount > 0 ? 'دارای بدهی' : 'تسویه'}
          </span>
        </div>

        {!hasFinanceValues ? (
          <div className="h-[130px] flex items-center justify-center text-[11px] text-club-muted">
            تراکنش مالی ثبت‌شده‌ای وجود ندارد
          </div>
        ) : (
          <div className="h-[130px]">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={financeData} margin={{ top: 8, right: 6, left: 6, bottom: 0 }}>
                <XAxis
                  dataKey="name"
                  tick={{ fill: '#94a3b8', fontSize: 10.5, fontWeight: 700 }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis hide />
                <Tooltip
                  formatter={(value: unknown) => [`${faNum(Number(value ?? 0))} تومان`, 'مبلغ']}
                  cursor={{ fill: 'rgba(148,163,184,0.08)' }}
                  contentStyle={{
                    background: '#0f172a',
                    border: '1px solid #334155',
                    borderRadius: 10,
                    fontSize: 11,
                    color: '#f8fafc',
                    direction: 'rtl',
                  }}
                />
                <Bar dataKey="value" radius={[6, 6, 0, 0]} maxBarSize={42}>
                  {financeData.map((entry, idx) => (
                    <Cell key={idx} fill={entry.color} />
                  ))}
                </Bar>
              </BarChart>
            </ResponsiveContainer>
          </div>
        )}

        <div className="grid grid-cols-3 gap-1 text-center text-[10px] font-bold tnum">
          <span className="text-emerald-400 truncate" title={faNum(member.paidAmount)}>
            {faNum(member.paidAmount)}
          </span>
          <span className="text-sky-400 truncate" title={faNum(member.discountAmount)}>
            {faNum(member.discountAmount)}
          </span>
          <span className="text-rose-400 truncate" title={faNum(member.debtAmount)}>
            {faNum(member.debtAmount)}
          </span>
        </div>
      </div>

      {/* Attendance Distribution (shown in full mode or when attendances exist) */}
      {(!compact || attendanceByLocker.length > 0) && (
        <div
          className={
            compact
              ? 'rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2'
              : 'md:col-span-2 rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2'
          }
        >
          <div className="flex items-center justify-between text-[11px] font-extrabold text-club-muted">
            <span className="inline-flex items-center gap-1.5">
              <Activity className="w-3.5 h-3.5 text-amber-400" />
              <span>توزیع ترددهای اخیر به تفکیک کمد</span>
            </span>
            <span className="tnum">{faNum(recentAttendances.length)} تردد</span>
          </div>

          {attendanceByLocker.length === 0 ? (
            <div className="h-[110px] flex items-center justify-center text-[11px] text-club-muted">
              هنوز ترددی برای نمایش گزارش گرافیکی ثبت نشده است
            </div>
          ) : (
            <div className="h-[120px]">
              <ResponsiveContainer width="100%" height="100%">
                <BarChart data={attendanceByLocker} margin={{ top: 6, right: 6, left: 6, bottom: 0 }}>
                  <XAxis
                    dataKey="name"
                    tick={{ fill: '#94a3b8', fontSize: 10.5, fontWeight: 700 }}
                    axisLine={false}
                    tickLine={false}
                  />
                  <YAxis hide allowDecimals={false} />
                  <Tooltip
                    formatter={(value: unknown) => [`${faNum(Number(value ?? 0))} بار`, 'تعداد تردد']}
                    cursor={{ fill: 'rgba(148,163,184,0.08)' }}
                    contentStyle={{
                      background: '#0f172a',
                      border: '1px solid #334155',
                      borderRadius: 10,
                      fontSize: 11,
                      color: '#f8fafc',
                      direction: 'rtl',
                    }}
                  />
                  <Bar dataKey="count" fill="#f59e0b" radius={[6, 6, 0, 0]} maxBarSize={36} />
                </BarChart>
              </ResponsiveContainer>
            </div>
          )}
        </div>
      )}
    </div>
  );
};
