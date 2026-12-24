import { useEffect, useState } from 'react';
import { ChevronLeft, Fingerprint, Search, ShieldCheck } from 'lucide-react';
import type { ClubOsMobileClient } from '../api/client';
import type { MemberDetailDto, MemberListItemDto } from '../api/types';
import { MemberDetailSheet } from '../components/MemberDetailSheet';
import { fa, formatJalaliDate, irrToToman } from '../utils/format';

interface MembersPageProps {
  client: ClubOsMobileClient;
}

export function MembersPage({ client }: MembersPageProps) {
  const [query, setQuery] = useState('');
  const [members, setMembers] = useState<MemberListItemDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [detail, setDetail] = useState<MemberDetailDto | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);

  useEffect(() => {
    let cancelled = false;
    const timer = setTimeout(async () => {
      setLoading(true);
      setError('');
      try {
        const res = await client.searchMembers(query, 60);
        if (!cancelled) setMembers(res.members || []);
      } catch (err) {
        if (!cancelled) setError(err instanceof Error ? err.message : 'خطا در دریافت لیست اعضا');
      } finally {
        if (!cancelled) setLoading(false);
      }
    }, query ? 260 : 0);

    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [client, query]);

  const openMember = async (id: number) => {
    setDetailLoading(true);
    setDetail(null);
    try {
      const res = await client.getMemberDetail(id);
      setDetail(res.member);
    } catch {
      setDetailLoading(false);
    } finally {
      setDetailLoading(false);
    }
  };

  return (
    <div className="space-y-3">
      <div className="relative">
        <Search className="w-4 h-4 text-[var(--ink-3)] absolute right-3 top-1/2 -translate-y-1/2 pointer-events-none" />
        <input
          type="search"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
          placeholder="جستجوی نام، موبایل یا کد عضویت..."
          className="tac-inp tac-inp-search py-2.5 text-xs"
        />
      </div>

      {error && (
        <div className="rounded-xl p-3 bg-rose-500/15 border border-rose-500/40 text-rose-500 text-xs font-bold">
          {error}
        </div>
      )}

      {loading ? (
        <div className="py-12 text-center text-xs text-[var(--ink-2)]">در حال جستجوی اعضا...</div>
      ) : members.length === 0 ? (
        <div className="tac-card rounded-2xl p-8 text-center text-xs text-[var(--ink-2)]">
          عضوی یافت نشد.
        </div>
      ) : (
        <div className="space-y-2">
          {members.map((m) => {
            const debtToman = Math.round((m.debtAmountIrr || 0) / 10);
            const expired = m.isSubscriptionExpired;
            return (
              <button
                key={m.id}
                type="button"
                onClick={() => openMember(m.id)}
                className="tac-card w-full rounded-2xl p-3 text-right flex items-center justify-between gap-2 active:scale-[0.99] transition"
              >
                <div className="min-w-0 space-y-1">
                  <div className="flex items-center gap-1.5">
                    <span className={`led ${expired ? 'led-red' : 'led-green'}`} />
                    <span className="font-extrabold text-sm truncate">{m.fullName}</span>
                    {m.hasFingerprint && <Fingerprint className="w-3.5 h-3.5 text-emerald-500 shrink-0" />}
                    {m.hasInsurance && <ShieldCheck className="w-3.5 h-3.5 text-sky-500 shrink-0" />}
                  </div>
                  <div className="flex flex-wrap items-center gap-2 text-[11px] text-[var(--ink-2)]">
                    <span className="num">کد {fa(m.memberCode)}</span>
                    {m.phoneNumber && <span className="ltr num">{fa(m.phoneNumber)}</span>}
                    <span>•</span>
                    <span className={expired ? 'text-rose-500 font-bold' : ''}>
                      {expired ? 'منقضی' : `${fa(m.remainingSessions)} جلسه`}
                    </span>
                    {m.subscriptionEndDate && (
                      <span className="num">تا {formatJalaliDate(m.subscriptionEndDate)}</span>
                    )}
                  </div>
                  {debtToman > 0 && (
                    <div className="text-[11px] font-extrabold text-rose-500 num">
                      بدهی: {irrToToman(m.debtAmountIrr)} تومان
                    </div>
                  )}
                </div>
                <ChevronLeft className="w-4 h-4 text-[var(--ink-3)] shrink-0" />
              </button>
            );
          })}
        </div>
      )}

      <MemberDetailSheet
        member={detail}
        loading={detailLoading}
        onClose={() => {
          setDetail(null);
          setDetailLoading(false);
        }}
      />
    </div>
  );
}
