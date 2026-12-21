import React, { useMemo, useState } from 'react';
import { UserPlus, Download, Search, RefreshCw, KeyRound, CheckCircle2 } from 'lucide-react';
import type { BootstrapData, Member, RouteKey } from '@shared/types/clubos';
import { faNum, normFa } from '@shared/lib/persian';

interface Props {
  data: BootstrapData;
  selectedMemberId: number | null;
  onSelectMember: (id: number) => void;
  onNavigate: (r: RouteKey) => void;
  onRenew: (id: number) => void;
  onReserveLocker: (id: number) => void;
  onSettleDebt: (id: number) => void;
  onGrantGrace: (id: number, days: number) => void;
  onExportCsv: () => void;
}

export const MembersPage: React.FC<Props> = ({
  data, selectedMemberId, onSelectMember, onNavigate, onRenew, onReserveLocker, onSettleDebt, onGrantGrace, onExportCsv
}) => {
  const [filter, setFilter] = useState<'all' | 'debt' | 'expiring' | 'noins' | 'expired'>('all');
  const [search, setSearch] = useState('');

  const filtered = useMemo(() => {
    const q = normFa(search);
    return data.members.filter((m) => {
      if (filter === 'debt' && m.debtAmount <= 0) return false;
      if (filter === 'expiring' && m.status !== 'ExpiringSoon') return false;
      if (filter === 'noins' && m.hasInsurance) return false;
      if (filter === 'expired' && m.status !== 'Expired') return false;
      if (q && !normFa(m.fullName).includes(q) && !normFa(m.phone).includes(q) && !String(m.id).includes(q)) return false;
      return true;
    });
  }, [data.members, filter, search]);

  const activeMember: Member | undefined =
    data.members.find((m) => m.id === selectedMemberId) || filtered[0] || data.members[0];

  const debtCount = data.members.filter((m) => m.debtAmount > 0).length;

  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-[19px] font-black">مدیریت اعضا، شهریه، تمدید و مهلت موقت</h1>
        <div className="flex items-center gap-2">
          <button
            onClick={onExportCsv}
            className="flex items-center gap-1.5 px-3 py-2 rounded-xl bg-club-surface border border-club-secondary/40 text-club-secondary text-[12px] font-bold hover:bg-club-secondary/10"
          >
            <Download className="w-3.5 h-3.5" />
            <span>خروجی اکسل فارسی (CSV)</span>
          </button>
          <button
            onClick={() => onNavigate('newmember')}
            className="btn-primary-solid flex items-center gap-1.5 px-4 py-2 rounded-xl text-[12.5px]"
          >
            <UserPlus className="w-3.5 h-3.5" />
            <span>ثبت عضو جدید</span>
          </button>
        </div>
      </div>

      {/* Filter & Search Bar */}
      <div className="club-card p-3 flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-1.5">
          {([
            ['all', `همه (${faNum(data.members.length)})`],
            ['debt', `بدهکار (${faNum(debtCount)})`],
            ['expiring', 'نزدیک انقضا'],
            ['noins', 'بدون بیمه'],
            ['expired', 'منقضی'],
          ] as const).map(([k, lbl]) => (
            <button
              key={k}
              onClick={() => setFilter(k)}
              className={`px-3 py-1.5 rounded-full text-[12px] font-bold tnum ${
                filter === k ? 'btn-primary-solid' : 'bg-club-bg/70 border border-club-border text-club-muted hover:text-club-text'
              }`}
            >
              {lbl}
            </button>
          ))}
        </div>
        <div className="flex items-center gap-2 px-3 py-1.5 rounded-xl bg-club-bg/80 border border-club-border w-full sm:w-72">
          <Search className="w-3.5 h-3.5 text-club-muted" />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="جست‌وجوی نام (ی/ک)، موبایل یا کد..."
            className="w-full bg-transparent text-[12px] outline-none placeholder:text-club-muted"
          />
        </div>
      </div>

      {/* Main Split: Table + Member File */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        <div className="lg:col-span-8 club-card overflow-hidden">
          <table className="w-full text-[12.5px]">
            <thead className="bg-club-bg/60 border-b border-club-border text-club-muted text-[11.5px]">
              <tr>
                <th className="py-3 px-3 text-right">کد</th>
                <th className="py-3 px-3 text-right">نام عضو</th>
                <th className="py-3 px-3 text-right">رشته و جلسات</th>
                <th className="py-3 px-3 text-center">بیمه ۱ ساله</th>
                <th className="py-3 px-3 text-center">مانده بدهی</th>
                <th className="py-3 px-3 text-center">وضعیت</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-club-border/60">
              {filtered.map((m) => {
                const selected = activeMember?.id === m.id;
                return (
                  <tr
                    key={m.id}
                    onClick={() => onSelectMember(m.id)}
                    className={`cursor-pointer transition-colors ${
                      selected ? 'bg-club-primary/10' : 'hover:bg-club-surface2/50'
                    }`}
                  >
                    <td className="py-3 px-3 font-bold tnum text-club-muted">{faNum(m.id)}</td>
                    <td className="py-3 px-3">
                      <div className="font-bold text-club-text">{m.fullName}</div>
                      <div className="text-[11px] text-club-muted tnum">
                        {m.phone}{m.reservedLocker ? ` • کمد رزروی ${faNum(m.reservedLocker)}` : ''}
                      </div>
                    </td>
                    <td className="py-3 px-3">
                      <div className="font-semibold">{m.planName}</div>
                      <div className="text-[11.5px] font-bold text-club-primary tnum">
                        {faNum(m.sessionsRemaining)} از {faNum(m.sessionsTotal)}
                      </div>
                    </td>
                    <td className="py-3 px-3 text-center">
                      {m.hasInsurance ? (
                        <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-secondary/15 text-club-secondary border border-club-secondary/30 tnum">
                          {m.insuranceExpiry || 'معتبر'}
                        </span>
                      ) : (
                        <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-danger/15 text-club-danger border border-club-danger/30">
                          بدون بیمه
                        </span>
                      )}
                    </td>
                    <td className="py-3 px-3 text-center tnum">
                      {m.debtAmount > 0 ? (
                        <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-danger/15 text-club-danger border border-club-danger/30">
                          {faNum(m.debtAmount)} تومان
                        </span>
                      ) : (
                        <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-primary/15 text-club-primary">
                          تسویه
                        </span>
                      )}
                    </td>
                    <td className="py-3 px-3 text-center">
                      <span
                        className={`px-2.5 py-1 rounded-full text-[11px] font-bold ${
                          m.status === 'Active'
                            ? 'bg-club-primary/15 text-club-primary'
                            : m.status === 'ExpiringSoon'
                            ? 'bg-club-warning/20 text-club-warning'
                            : 'bg-club-danger/20 text-club-danger'
                        }`}
                      >
                        {m.status === 'Active' ? 'فعال' : m.status === 'ExpiringSoon' ? 'نزدیک انقضا' : 'منقضی'}
                      </span>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>

        {/* Member Side File Panel */}
        {activeMember && (
          <div className="lg:col-span-4 club-card p-4 flex flex-col gap-3.5">
            <div className="flex items-start justify-between gap-2">
              <div>
                <h2 className="text-[15px] font-black">پرونده عضو: {activeMember.fullName}</h2>
                <div className="text-[11.5px] text-club-muted mt-0.5 tnum">
                  کد {faNum(activeMember.id)} • {faNum(activeMember.fingerprintsCount)} اثرانگشت • مهلت موقت: {faNum(activeMember.graceDaysUsed)} روز
                </div>
              </div>
              <span className="px-2.5 py-1 rounded-full text-[11px] font-bold bg-club-primary/15 text-club-primary">
                {activeMember.status === 'Active' ? 'فعال' : activeMember.status === 'ExpiringSoon' ? 'نزدیک انقضا' : 'منقضی'}
              </span>
            </div>

            <div className="grid grid-cols-3 gap-2 text-center">
              <div className="rounded-xl bg-club-primary/10 border border-club-primary/25 p-2.5">
                <div className="text-[10.5px] text-club-muted">پرداختی</div>
                <div className="text-[12.5px] font-black mt-1 tnum">{faNum(activeMember.paidAmount)}</div>
              </div>
              <div className="rounded-xl bg-club-danger/10 border border-club-danger/25 p-2.5">
                <div className="text-[10.5px] text-club-muted">بدهی</div>
                <div className="text-[12.5px] font-black mt-1 text-club-danger tnum">{faNum(activeMember.debtAmount)}</div>
              </div>
              <div className="rounded-xl bg-club-surface2 border border-club-border p-2.5">
                <div className="text-[10.5px] text-club-muted">تخفیف</div>
                <div className="text-[12.5px] font-black mt-1 tnum">{faNum(activeMember.discountAmount)}</div>
              </div>
            </div>

            {/* 1-Click Quick Renew & Reserve Locker */}
            <div className="flex items-center gap-2">
              <button
                onClick={() => onRenew(activeMember.id)}
                className="btn-primary-solid flex-1 py-2.5 px-3 rounded-xl text-[12.5px] flex items-center justify-center gap-1.5"
              >
                <RefreshCw className="w-3.5 h-3.5" />
                <span>تمدید سریع اشتراک (+{faNum(activeMember.sessionsTotal)} جلسه)</span>
              </button>
              <button
                onClick={() => onReserveLocker(activeMember.id)}
                className="px-3 py-2.5 rounded-xl bg-club-surface2 border border-club-secondary/40 text-club-secondary text-[12px] font-bold hover:bg-club-secondary/10 flex items-center gap-1"
              >
                <KeyRound className="w-3.5 h-3.5" />
                <span>کمد رزروی</span>
              </button>
            </div>

            {activeMember.debtAmount > 0 && (
              <div className="rounded-xl bg-club-danger/10 border border-club-danger/30 p-3 flex items-center justify-between">
                <div>
                  <div className="text-[12.5px] font-bold text-club-text">مانده بدهی فعال</div>
                  <div className="text-[11.5px] text-club-danger font-bold tnum">{faNum(activeMember.debtAmount)} تومان</div>
                </div>
                <button
                  onClick={() => onSettleDebt(activeMember.id)}
                  className="btn-soft-accent px-3 py-1.5 rounded-lg text-[12px] flex items-center gap-1"
                >
                  <CheckCircle2 className="w-3.5 h-3.5" />
                  <span>تسویه بدهی</span>
                </button>
              </div>
            )}

            <div className="rounded-xl bg-club-warning/10 border border-club-warning/30 p-3 flex items-center justify-between">
              <div>
                <div className="text-[12.5px] font-bold">مهلت موقت ورود</div>
                <div className="text-[11px] text-club-muted">ثبت دائم و تسویه خودکار هنگام تمدید</div>
              </div>
              <div className="flex items-center gap-1.5">
                <button onClick={() => onGrantGrace(activeMember.id, 1)} className="px-2.5 py-1.5 rounded-lg bg-club-bg/70 border border-club-warning/50 text-club-warning text-[11.5px] font-bold">
                  +۱ روز
                </button>
                <button onClick={() => onGrantGrace(activeMember.id, 2)} className="px-2.5 py-1.5 rounded-lg bg-club-bg/70 border border-club-warning/50 text-club-warning text-[11.5px] font-bold">
                  +۲ روز
                </button>
              </div>
            </div>
          </div>
        )}
      </div>
    </div>
  );
};
