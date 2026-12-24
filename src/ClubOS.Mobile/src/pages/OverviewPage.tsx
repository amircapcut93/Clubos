import { Activity, AlertTriangle, Cpu, Grid3X3, TrendingUp, Users } from 'lucide-react';
import type { DashboardSummaryDto, HardwareBoardDto, TabKey } from '../api/types';
import { fa, irrToToman, shortToman } from '../utils/format';

interface OverviewPageProps {
  summary: DashboardSummaryDto | null;
  boards: HardwareBoardDto[];
  loading: boolean;
  onNavigate: (tab: TabKey) => void;
}

export function OverviewPage({ summary, boards, loading, onNavigate }: OverviewPageProps) {
  if (loading && !summary) {
    return <div className="py-16 text-center text-sm text-[var(--ink-2)]">در حال دریافت نمای کلی باشگاه...</div>;
  }

  const s = summary;
  const revToman = Math.round((s?.todayRevenueIrr || 0) / 10);
  const occPct =
    s && s.totalEnabledLockersCount > 0
      ? Math.round((s.occupiedLockersCount / s.totalEnabledLockersCount) * 100)
      : 0;

  return (
    <div className="space-y-3.5">
      {/* Hero Revenue + Live Occupancy Chassis */}
      <div className="tac-chassis rounded-2xl p-4 space-y-3">
        <div className="flex items-center justify-between">
          <div>
            <div className="text-xs text-slate-400 font-bold">فروش امروز باشگاه</div>
            <div className="text-2xl font-black text-white mt-0.5 num">
              {irrToToman(s?.todayRevenueIrr)}{' '}
              <span className="text-xs font-bold text-orange-300">تومان</span>
            </div>
          </div>
          <div className="w-11 h-11 rounded-2xl bg-orange-500/20 border border-orange-500/35 flex items-center justify-center text-orange-300">
            <TrendingUp className="w-5 h-5" />
          </div>
        </div>

        <div className="space-y-1.5">
          <div className="flex items-center justify-between text-xs text-slate-300">
            <span>ظرفیت اشغال‌شده کمدها</span>
            <span className="font-extrabold num">
              {fa(s?.occupiedLockersCount ?? 0)} از {fa(s?.totalEnabledLockersCount ?? 84)} ({fa(occPct)}٪)
            </span>
          </div>
          <div className="h-2.5 rounded-full bg-black/45 p-0.5 overflow-hidden">
            <div
              className="h-full rounded-full bg-gradient-to-l from-orange-400 to-orange-600 shadow-[0_0_10px_#f97316] transition-all duration-300"
              style={{ width: `${Math.min(100, occPct)}%` }}
            />
          </div>
        </div>
      </div>

      {/* KPI 2x2 Grid */}
      <div className="grid grid-cols-2 gap-2.5">
        <button
          type="button"
          onClick={() => onNavigate('attendances')}
          className="tac-card rounded-2xl p-3.5 text-right active:scale-[0.98] transition"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-bold text-[var(--ink-2)]">تردد امروز</span>
            <Activity className="w-4 h-4 text-emerald-500" />
          </div>
          <div className="text-2xl font-black mt-1.5 num">{fa(s?.todayEntriesCount ?? 0)}</div>
          <div className="text-[11px] text-[var(--ink-3)] mt-0.5">حاضرین فعلی: {fa(s?.occupiedLockersCount ?? 0)}</div>
        </button>

        <button
          type="button"
          onClick={() => onNavigate('members')}
          className="tac-card rounded-2xl p-3.5 text-right active:scale-[0.98] transition"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-bold text-[var(--ink-2)]">اعضای فعال</span>
            <Users className="w-4 h-4 text-sky-500" />
          </div>
          <div className="text-2xl font-black mt-1.5 num">{fa(s?.activeMembersCount ?? 0)}</div>
          <div className="text-[11px] text-amber-500 font-bold mt-0.5">
            در آستانه انقضا: {fa(s?.expiringSoonMembersCount ?? 0)}
          </div>
        </button>

        <button
          type="button"
          onClick={() => onNavigate('lockers')}
          className="tac-card rounded-2xl p-3.5 text-right active:scale-[0.98] transition"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-bold text-[var(--ink-2)]">کمدهای معوق</span>
            <AlertTriangle className={`w-4 h-4 ${(s?.overdueLockersCount ?? 0) > 0 ? 'text-rose-500' : 'text-emerald-500'}`} />
          </div>
          <div className={`text-2xl font-black mt-1.5 num ${(s?.overdueLockersCount ?? 0) > 0 ? 'text-rose-500' : ''}`}>
            {fa(s?.overdueLockersCount ?? 0)}
          </div>
          <div className="text-[11px] text-[var(--ink-3)] mt-0.5">مشاهده دیوار ۸۴ کمد</div>
        </button>

        <button
          type="button"
          onClick={() => onNavigate('reports')}
          className="tac-card rounded-2xl p-3.5 text-right active:scale-[0.98] transition"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-bold text-[var(--ink-2)]">فروش خلاصه</span>
            <Grid3X3 className="w-4 h-4 text-orange-500" />
          </div>
          <div className="text-xl font-black mt-1.5 num">{shortToman(revToman)}</div>
          <div className="text-[11px] text-[var(--ink-3)] mt-0.5">تومان (امروز)</div>
        </button>
      </div>

      {/* 6 ESP8266 Hardware Boards Health Strip */}
      <div className="tac-chassis rounded-2xl p-3.5 space-y-2.5">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2 text-xs font-extrabold text-white">
            <Cpu className="w-4 h-4 text-orange-400" />
            <span>وضعیت ۶ برد کمد Wi-Fi (ESP8266)</span>
          </div>
          <span className="text-[11px] font-bold text-emerald-400 num">
            {fa(boards.length ? boards.filter((b) => b.online).length : s?.onlineBoardsCount ?? 0)} از{' '}
            {fa(boards.length || s?.totalBoardsCount || 6)} آنلاین
          </span>
        </div>

        <div className="grid grid-cols-3 gap-2">
          {(boards.length
            ? boards
            : [1, 2, 3, 4, 5, 6].map((id) => ({
                id,
                ip: `192.168.1.${200 + id}`,
                start: 0,
                end: 0,
                count: 0,
                online: true,
                pingMs: null,
                isVip: id === 6,
              }))
          ).map((b) => (
            <div
              key={b.id}
              className="rounded-xl bg-black/30 border border-white/10 px-2.5 py-2 flex items-center justify-between"
            >
              <div>
                <div className="text-[11.5px] font-extrabold text-white">
                  برد {fa(b.id)} {b.isVip ? 'VIP' : ''}
                </div>
                <div className="text-[10px] text-slate-400 ltr text-right">
                  .{200 + b.id}
                  {b.pingMs != null ? ` • ${b.pingMs}ms` : ''}
                </div>
              </div>
              <span className={`led ${b.online ? 'led-green' : 'led-red'}`} />
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
