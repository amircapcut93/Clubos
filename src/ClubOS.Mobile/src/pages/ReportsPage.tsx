import { useEffect, useState } from 'react';
import { BarChart3, Cpu, FileText } from 'lucide-react';
import type { ClubOsMobileClient } from '../api/client';
import type { ComprehensiveReportDto, HardwareBoardDto, MobileAuditEntry } from '../api/types';
import { fa, irrToToman, shortToman } from '../utils/format';

interface ReportsPageProps {
  client: ClubOsMobileClient;
}

type SubTab = 'finance' | 'hardware' | 'audit';

const PERIODS = [
  { key: 'Today', label: 'امروز' },
  { key: 'Last7Days', label: '۷ روز' },
  { key: 'Last30Days', label: '۳۰ روز' },
  { key: 'Last6Months', label: '۶ ماه' },
  { key: 'ThisYear', label: 'امسال' },
] as const;

export function ReportsPage({ client }: ReportsPageProps) {
  const [sub, setSub] = useState<SubTab>('finance');
  const [period, setPeriod] = useState<string>('Last30Days');
  const [report, setReport] = useState<ComprehensiveReportDto | null>(null);
  const [boards, setBoards] = useState<HardwareBoardDto[]>([]);
  const [activeClients, setActiveClients] = useState(0);
  const [audit, setAudit] = useState<MobileAuditEntry[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    let cancelled = false;
    const load = async () => {
      setLoading(true);
      setError('');
      try {
        if (sub === 'finance') {
          const res = await client.getReports(period);
          if (!cancelled) setReport(res.report);
        } else if (sub === 'hardware') {
          const res = await client.getHardware();
          if (!cancelled) {
            setBoards(res.boards || []);
            setActiveClients(res.activeMobileClients || 0);
          }
        } else {
          const res = await client.getAudit(100);
          if (!cancelled) setAudit(res.entries || []);
        }
      } catch (err) {
        if (!cancelled) setError(err instanceof Error ? err.message : 'خطا در بارگذاری گزارش');
      } finally {
        if (!cancelled) setLoading(false);
      }
    };
    load();
    return () => {
      cancelled = true;
    };
  }, [client, sub, period]);

  const maxTrend = Math.max(1, ...(report?.revenueTrend || []).map((p) => p.value));

  return (
    <div className="space-y-3">
      {/* Sub-tabs */}
      <div className="tac-chassis rounded-2xl p-1.5 grid grid-cols-3 gap-1">
        {(
          [
            { key: 'finance', label: 'مالی و آمار', icon: BarChart3 },
            { key: 'hardware', label: 'بردهای ESP', icon: Cpu },
            { key: 'audit', label: 'لاگ موبایل', icon: FileText },
          ] as const
        ).map((t) => {
          const Icon = t.icon;
          const active = sub === t.key;
          return (
            <button
              key={t.key}
              type="button"
              onClick={() => setSub(t.key)}
              className={`py-2 rounded-xl text-xs font-extrabold flex items-center justify-center gap-1.5 transition ${
                active ? 'bg-orange-500 text-white shadow' : 'text-slate-300'
              }`}
            >
              <Icon className="w-3.5 h-3.5" />
              <span>{t.label}</span>
            </button>
          );
        })}
      </div>

      {error && (
        <div className="rounded-xl p-3 bg-rose-500/15 border border-rose-500/40 text-rose-500 text-xs font-bold">
          {error}
        </div>
      )}

      {sub === 'finance' && (
        <div className="space-y-3">
          <div className="flex items-center gap-1.5 overflow-x-auto pb-1">
            {PERIODS.map((p) => (
              <button
                key={p.key}
                type="button"
                onClick={() => setPeriod(p.key)}
                className={`shrink-0 px-3 py-1.5 rounded-full text-xs font-bold border ${
                  period === p.key
                    ? 'bg-orange-500 text-white border-orange-600'
                    : 'bg-[var(--surface)] text-[var(--ink-2)] border-[var(--line)]'
                }`}
              >
                {p.label}
              </button>
            ))}
          </div>

          {loading || !report ? (
            <div className="py-12 text-center text-xs text-[var(--ink-2)]">در حال تهیه گزارش مالی...</div>
          ) : (
            <div className="space-y-3">
              <div className="grid grid-cols-2 gap-2.5">
                <div className="tac-chassis rounded-2xl p-3.5">
                  <div className="text-[11px] text-slate-400">درآمد دوره</div>
                  <div className="text-lg font-black text-white mt-1 num">
                    {shortToman(Math.round(report.totalRevenueIrr / 10))} ت
                  </div>
                  <div className="text-[10.5px] text-orange-300 mt-0.5 num">
                    دقیق: {irrToToman(report.totalRevenueIrr)}
                  </div>
                </div>
                <div className="tac-card rounded-2xl p-3.5">
                  <div className="text-[11px] text-[var(--ink-2)]">کل ترددها</div>
                  <div className="text-lg font-black mt-1 num">{fa(report.totalAttendances)}</div>
                  <div className="text-[10.5px] text-[var(--ink-3)] mt-0.5">
                    ساعت اوج: {fa(report.peakHourLabel)}
                  </div>
                </div>
                <div className="tac-card rounded-2xl p-3.5">
                  <div className="text-[11px] text-[var(--ink-2)]">بدهی باز اعضا</div>
                  <div className="text-base font-black text-rose-500 mt-1 num">
                    {irrToToman(report.totalDebtIrr)} ت
                  </div>
                </div>
                <div className="tac-card rounded-2xl p-3.5">
                  <div className="text-[11px] text-[var(--ink-2)]">بهره‌وری کمدها</div>
                  <div className="text-base font-black text-emerald-500 mt-1 num">
                    {fa(Math.round(report.lockerUtilizationPercent))}٪
                  </div>
                </div>
              </div>

              {report.revenueTrend?.length > 0 && (
                <div className="tac-chassis rounded-2xl p-3.5 space-y-2.5">
                  <div className="text-xs font-extrabold text-white">روند درآمد دوره</div>
                  <div className="grid gap-1.5 items-end h-28 pt-3" style={{ gridTemplateColumns: `repeat(${Math.min(report.revenueTrend.length, 12)}, minmax(0, 1fr))` }}>
                    {report.revenueTrend.slice(-12).map((pt, idx) => {
                      const h = Math.max(8, Math.round((pt.value / maxTrend) * 100));
                      return (
                        <div key={idx} className="flex flex-col items-center justify-end h-full gap-1">
                          <div className="w-full max-w-[20px] h-full rounded bg-black/50 flex items-end p-0.5">
                            <div
                              className="w-full rounded-sm bg-gradient-to-t from-orange-600 to-orange-400 shadow-[0_0_8px_#f97316]"
                              style={{ height: `${h}%` }}
                            />
                          </div>
                          <span className="text-[9px] text-slate-400 truncate max-w-full">{fa(pt.label)}</span>
                        </div>
                      );
                    })}
                  </div>
                </div>
              )}
            </div>
          )}
        </div>
      )}

      {sub === 'hardware' && (
        <div className="space-y-2.5">
          <div className="tac-chassis rounded-2xl p-3.5 flex items-center justify-between text-xs">
            <span className="text-slate-300 font-bold">گوشی‌های متصل زنده (SSE)</span>
            <span className="px-2.5 py-1 rounded-full bg-emerald-500/20 text-emerald-300 font-black num">
              {fa(activeClients)} دستگاه
            </span>
          </div>
          {loading ? (
            <div className="py-10 text-center text-xs text-[var(--ink-2)]">در حال بررسی بردها...</div>
          ) : (
            boards.map((b) => (
              <div key={b.id} className="tac-card rounded-2xl p-3.5 flex items-center justify-between">
                <div>
                  <div className="flex items-center gap-2">
                    <span className={`led ${b.online ? 'led-green' : 'led-red'}`} />
                    <span className="font-extrabold text-sm">
                      برد شماره {fa(b.id)} {b.isVip ? '(VIP)' : ''}
                    </span>
                  </div>
                  <div className="text-xs text-[var(--ink-2)] mt-1">
                    کمد {fa(b.start)} تا {fa(b.end)} ({fa(b.count)} رله) •{' '}
                    <span className="ltr font-mono">{b.ip}</span>
                  </div>
                </div>
                <div className="text-left">
                  <div className={`text-xs font-extrabold ${b.online ? 'text-emerald-500' : 'text-rose-500'}`}>
                    {b.online ? 'آنلاین' : 'قطع'}
                  </div>
                  {b.pingMs != null && <div className="text-[11px] text-[var(--ink-3)] ltr">{b.pingMs}ms</div>}
                </div>
              </div>
            ))
          )}
        </div>
      )}

      {sub === 'audit' && (
        <div className="space-y-2">
          {loading ? (
            <div className="py-10 text-center text-xs text-[var(--ink-2)]">در حال دریافت لاگ عملیات...</div>
          ) : audit.length === 0 ? (
            <div className="tac-card rounded-2xl p-8 text-center text-xs text-[var(--ink-2)]">
              هنوز هیچ عملیاتی از موبایل ثبت نشده است.
            </div>
          ) : (
            audit.map((a) => (
              <div key={a.id} className="tac-card rounded-2xl p-3 space-y-1">
                <div className="flex items-center justify-between text-xs">
                  <span className="font-extrabold">{a.deviceLabel}</span>
                  <span className="text-[11px] text-[var(--ink-3)] num">{fa(a.timestampTehran)}</span>
                </div>
                <div className="text-xs text-[var(--ink-2)]">{a.details}</div>
                <div className="flex items-center gap-2 text-[10.5px] text-[var(--ink-3)]">
                  <span className="px-1.5 py-0.5 rounded bg-[var(--surface-2)] font-mono ltr">{a.action}</span>
                  {a.targetLockerNumber && <span>کمد {fa(a.targetLockerNumber)}</span>}
                  <span className="ltr font-mono">{a.clientIp}</span>
                </div>
              </div>
            ))
          )}
        </div>
      )}
    </div>
  );
}
