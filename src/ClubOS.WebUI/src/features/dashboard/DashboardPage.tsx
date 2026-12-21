import React, { useMemo, useState } from 'react';
import { RefreshCw, UserPlus, Search, SlidersHorizontal, Users, Activity, Lock, Unlock } from 'lucide-react';
import type { BootstrapData, Locker, RouteKey } from '@shared/types/clubos';
import { REAL_BOARDS } from '@shared/types/clubos';
import { faNum, normFa } from '@shared/lib/persian';
import { LockerCard } from './LockerCard';

interface Props {
  data: BootstrapData;
  highlightLocker: number | null;
  onRefresh: () => void;
  onNavigate: (r: RouteKey) => void;
  onOpenRelay: (num: number) => void;
  onToggleCheckin: (l: Locker) => void;
  onToggleEnable: (num: number) => void;
}

export const DashboardPage: React.FC<Props> = ({
  data, highlightLocker, onRefresh, onNavigate, onOpenRelay, onToggleCheckin, onToggleEnable
}) => {
  const [statusFilter, setStatusFilter] = useState<'all' | 'Available' | 'Occupied' | 'Reserved' | 'Disabled'>('all');
  const [boardFilter, setBoardFilter] = useState<number>(0);
  const [search, setSearch] = useState('');
  const [compact, setCompact] = useState(false);

  const counts = useMemo(() => {
    const c = { all: data.lockers.length, Available: 0, Occupied: 0, Overdue: 0, Reserved: 0, Disabled: 0 };
    for (const l of data.lockers) {
      if (l.status === 'Occupied') c.Occupied++;
      else if (l.status === 'Overdue') { c.Occupied++; c.Overdue++; }
      else if (l.status === 'Available') c.Available++;
      else if (l.status === 'Reserved') c.Reserved++;
      else if (l.status === 'Disabled') c.Disabled++;
    }
    return c;
  }, [data.lockers]);

  const activeMembers = data.members.filter((m) => m.status !== 'Expired').length;
  const expiringMembers = data.members.filter((m) => m.status === 'ExpiringSoon').length;
  const occPct = Math.round((counts.Occupied / Math.max(1, counts.all - counts.Disabled)) * 100);

  const visibleLockers = useMemo(() => {
    const q = normFa(search);
    const board = REAL_BOARDS.find((b) => b.id === boardFilter);
    return data.lockers.filter((l) => {
      if (board && (l.number < board.start || l.number > board.end)) return false;
      if (statusFilter === 'Occupied' && l.status !== 'Occupied' && l.status !== 'Overdue') return false;
      if (statusFilter !== 'all' && statusFilter !== 'Occupied' && l.status !== statusFilter) return false;
      if (q && !String(l.number).includes(q) && !normFa(l.memberName || l.reservedOwner || '').includes(q)) return false;
      return true;
    });
  }, [data.lockers, boardFilter, statusFilter, search]);

  return (
    <div className="flex flex-col gap-4 max-w-[1640px] mx-auto">
      {/* Top Action Row */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[20px] font-black tracking-tight">داشبورد پذیرش و مدیریت زنده ۸۴ کمد</h1>
        </div>
        <div className="flex items-center gap-2">
          <button
            onClick={() => setCompact((v) => !v)}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-club-surface border border-club-border text-[12px] font-bold hover:border-club-primary/50"
          >
            <SlidersHorizontal className="w-3.5 h-3.5 text-club-muted" />
            <span>تراکم کمد: {compact ? 'فشرده' : 'استاندارد'}</span>
          </button>
          <button
            onClick={() => onNavigate('newmember')}
            className="flex items-center gap-1.5 px-3.5 py-2 rounded-xl bg-club-surface border border-club-primary/40 text-club-primary text-[12px] font-bold hover:bg-club-primary/10"
          >
            <UserPlus className="w-3.5 h-3.5" />
            <span>عضو جدید</span>
          </button>
          <button
            onClick={onRefresh}
            className="btn-primary-solid flex items-center gap-1.5 px-4 py-2 rounded-xl text-[12.5px]"
          >
            <RefreshCw className="w-3.5 h-3.5" />
            <span>بروزرسانی زنده</span>
          </button>
        </div>
      </div>

      {/* 4 Graphical KPI Cards */}
      <div className="grid grid-cols-2 lg:grid-cols-4 gap-3.5">
        <div className="club-card p-4 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-club-primary/12 border border-club-primary/25 text-club-primary flex items-center justify-center">
              <Users className="w-5 h-5" />
            </div>
            <div>
              <div className="text-[12px] text-club-muted font-bold">اعضای فعال</div>
              <div className="text-[11px] text-club-warning mt-0.5 font-bold">{faNum(expiringMembers)} نزدیک انقضا</div>
            </div>
          </div>
          <div className="text-[28px] font-black text-club-primary tnum">{faNum(activeMembers)}</div>
        </div>

        <div className="club-card p-4 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-club-secondary/12 border border-club-secondary/25 text-club-secondary flex items-center justify-center">
              <Activity className="w-5 h-5" />
            </div>
            <div>
              <div className="text-[12px] text-club-muted font-bold">تردد امروز</div>
              <div className="text-[11px] text-club-muted mt-0.5">دابل‌اسکن فعال</div>
            </div>
          </div>
          <div className="text-[28px] font-black text-club-secondary tnum">{faNum(data.todayCheckins)}</div>
        </div>

        <div className="club-card p-4 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-club-danger/12 border border-club-danger/25 text-club-danger flex items-center justify-center">
              <Lock className="w-5 h-5" />
            </div>
            <div>
              <div className="text-[12px] text-club-muted font-bold">کمدهای اشغال ({faNum(occPct)}٪)</div>
              <div className="text-[11px] text-club-danger mt-0.5 font-bold">{faNum(counts.Overdue)} معوق</div>
            </div>
          </div>
          <div className="text-[26px] font-black text-club-text tnum">
            {faNum(counts.Occupied)}/{faNum(counts.all - counts.Disabled)}
          </div>
        </div>

        <div className="club-card p-4 flex items-center justify-between gap-3">
          <div className="flex items-center gap-3">
            <div className="w-10 h-10 rounded-xl bg-club-warning/12 border border-club-warning/25 text-club-warning flex items-center justify-center">
              <Unlock className="w-5 h-5" />
            </div>
            <div>
              <div className="text-[12px] text-club-muted font-bold">آزاد / رزروی</div>
              <div className="text-[11px] text-club-warning mt-0.5 font-bold">
                {faNum(counts.Reserved)} رزروی • {faNum(counts.Disabled)} غیرفعال
              </div>
            </div>
          </div>
          <div className="text-[28px] font-black text-club-primary tnum">{faNum(counts.Available)}</div>
        </div>
      </div>

      {/* Status + 6-Board Filter Bar */}
      <div className="club-card p-3 flex flex-col gap-2.5">
        <div className="flex flex-wrap items-center justify-between gap-2.5">
          <div className="flex flex-wrap items-center gap-1.5">
            {([
              ['all', `همه (${faNum(counts.all)})`],
              ['Available', `آزاد (${faNum(counts.Available)})`],
              ['Occupied', `پر (${faNum(counts.Occupied)})`],
              ['Reserved', `رزروی (${faNum(counts.Reserved)})`],
              ['Disabled', `غیرفعال (${faNum(counts.Disabled)})`],
            ] as const).map(([k, lbl]) => (
              <button
                key={k}
                onClick={() => setStatusFilter(k)}
                className={`px-3 py-1.5 rounded-full text-[12px] font-bold transition-all tnum ${
                  statusFilter === k
                    ? 'btn-primary-solid'
                    : 'bg-club-bg/70 border border-club-border text-club-muted hover:text-club-text'
                }`}
              >
                {lbl}
              </button>
            ))}
          </div>
          <div className="flex items-center gap-2 px-3 py-1.5 rounded-xl bg-club-bg/80 border border-club-border w-full sm:w-64">
            <Search className="w-3.5 h-3.5 text-club-muted" />
            <input
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              placeholder="فیلتر شماره کمد یا عضو..."
              className="w-full bg-transparent text-[12px] outline-none placeholder:text-club-muted"
            />
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-1.5 pt-2 border-t border-club-border/60 text-[11.5px]">
          <span className="text-club-muted font-bold ml-1">فیلتر برد:</span>
          <button
            onClick={() => setBoardFilter(0)}
            className={`px-2.5 py-1 rounded-full font-bold ${
              boardFilter === 0 ? 'btn-primary-solid' : 'bg-club-bg/60 border border-club-border text-club-muted hover:text-club-text'
            }`}
          >
            همه ۶ برد
          </button>
          {REAL_BOARDS.map((b) => (
            <button
              key={b.id}
              onClick={() => setBoardFilter(b.id)}
              className={`px-2.5 py-1 rounded-full font-bold tnum ${
                boardFilter === b.id
                  ? 'btn-primary-solid'
                  : 'bg-club-bg/60 border border-club-border text-club-muted hover:text-club-text'
              }`}
            >
              {b.name} ({faNum(b.start)}-{faNum(b.end)})
            </button>
          ))}
        </div>
      </div>

      {/* Full-Width 7-Column (8-Column Compact) Locker Grid */}
      <div className={`grid gap-2.5 ${compact ? 'grid-cols-2 sm:grid-cols-4 lg:grid-cols-8' : 'grid-cols-2 sm:grid-cols-4 lg:grid-cols-7'}`}>
        {visibleLockers.map((locker) => (
          <LockerCard
            key={locker.number}
            locker={locker}
            compact={compact}
            highlighted={highlightLocker === locker.number}
            onOpenRelay={onOpenRelay}
            onToggleCheckin={onToggleCheckin}
            onToggleEnable={onToggleEnable}
          />
        ))}
      </div>
    </div>
  );
};
