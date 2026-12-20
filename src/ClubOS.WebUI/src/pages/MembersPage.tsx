import React, { useEffect, useMemo, useState } from 'react';
import {
  UserPlus,
  Download,
  Search,
  RefreshCw,
  KeyRound,
  CheckCircle2,
  Fingerprint,
  ShieldCheck,
  Clock,
  Wallet,
  XCircle,
  ShieldPlus,
  Radio,
  Trash2,
  ArrowUpDown,
  ArrowUp,
  ArrowDown,
  CreditCard,
  FolderOpen,
  X,
} from 'lucide-react';
import { AnimatePresence, motion } from 'framer-motion';
import type { BootstrapData, Member, RouteKey } from '../types/clubos';
import { apiGet, apiPost, faNum, normFa } from '../api/client';
import { fuzzyMatchMember, type FuzzyMatchResult } from '../utils/fuzzySearch';
import { cn } from '../utils/cn';
import { SubscriptionTimeline } from '../components/SubscriptionTimeline';
import { MemberCharts } from '../components/MemberCharts';
import { FingerprintEnrollWizard } from '../components/FingerprintEnrollWizard';

interface Props {
  data: BootstrapData;
  selectedMemberId: number | null;
  autoOpenDossierMemberId?: number | null;
  onDossierAutoOpened?: () => void;
  onSelectMember: (id: number) => void;
  onNavigate: (r: RouteKey) => void;
  onRenew: (id: number) => Promise<void>;
  onReserveLocker: (id: number, lockerNumber: number) => Promise<void>;
  onUnreserveLocker: (id: number) => Promise<void>;
  onToggleInsurance: (id: number, hasInsurance: boolean) => Promise<void>;
  onSettleDebt: (id: number, amountToman?: number) => Promise<void>;
  onGrantGrace: (id: number, days: number) => Promise<void>;
  onRefreshMemberData?: () => Promise<void>;
  onNotify?: (msg: string, kind?: 'ok' | 'err') => void;
  onExportCsv: () => void;
}

interface MemberFileDetails {
  cardNumber?: string;
  totalDebtToman?: number;
  totalDiscountToman?: number;
  insuranceValid?: boolean;
  nextFreeFingerprintId?: number;
  fingerprints?: {
    slotIndex: number;
    fingerLabel: string;
    terminalFingerprintId?: number | null;
    hasTemplate: boolean;
    enrolledAt?: string;
  }[];
  subscriptions?: {
    id: number;
    planTitle: string;
    startJalali: string;
    endJalali: string;
    totalSessions: number;
    remainingSessions: number;
    paidToman: number;
    discountToman: number;
    debtToman: number;
  }[];
  recentAttendances?: {
    lockerNumber?: number | null;
    enteredAt: string;
    exitedAt: string;
  }[];
}

export const MembersPage: React.FC<Props> = ({
  data,
  selectedMemberId,
  autoOpenDossierMemberId,
  onDossierAutoOpened,
  onSelectMember,
  onNavigate,
  onRenew,
  onReserveLocker,
  onUnreserveLocker,
  onToggleInsurance,
  onSettleDebt,
  onGrantGrace,
  onRefreshMemberData,
  onNotify,
  onExportCsv,
}) => {
  const [filter, setFilter] = useState<'all' | 'debt' | 'expiring' | 'noins' | 'expired' | 'reserved'>('all');
  const [search, setSearch] = useState('');
  const [customPayToman, setCustomPayToman] = useState('');
  const [reserveNum, setReserveNum] = useState<number>(77);
  const [memberFile, setMemberFile] = useState<MemberFileDetails | null>(null);
  const [dossierOpen, setDossierOpen] = useState(false);
  const [dossierTab, setDossierTab] = useState<'overview' | 'actions'>('overview');
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [manualFpId, setManualFpId] = useState('');
  const [wizardSlot, setWizardSlot] = useState<{ slotIndex: number; label: string } | null>(null);
  const [serverSearchMap, setServerSearchMap] = useState<Map<number, FuzzyMatchResult> | null>(null);
  const [sortKey, setSortKey] = useState<'id' | 'fullName' | 'sessionsRemaining' | 'fingerprintsCount' | 'hasInsurance' | 'debtAmount' | 'status'>('id');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('desc');

  const toggleSort = (key: typeof sortKey) => {
    if (sortKey === key) {
      setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    } else {
      setSortKey(key);
      setSortDir(key === 'fullName' ? 'asc' : 'desc');
    }
  };

  useEffect(() => {
    const trimmed = search.trim();
    if (!trimmed) {
      setServerSearchMap(null);
      return;
    }
    let cancelled = false;
    const timer = setTimeout(() => {
      apiGet<{ members?: Array<{ id: number; matchScore?: number; matchType?: string }> }>(
        `/api/members/search?q=${encodeURIComponent(trimmed)}&limit=80`
      )
        .then((res) => {
          if (cancelled || !res || !Array.isArray(res.members)) return;
          const map = new Map<number, FuzzyMatchResult>();
          for (const row of res.members) {
            const id = Number(row.id);
            if (!id) continue;
            const rawType = String(row.matchType || 'fuzzy').toLowerCase();
            const type: FuzzyMatchResult['type'] =
              rawType === 'exact' || rawType === 'prefix' || rawType === 'contains'
                ? rawType
                : 'fuzzy';
            map.set(id, { score: Number(row.matchScore ?? 60), type });
          }
          setServerSearchMap(map);
        })
        .catch(() => {
          if (!cancelled) setServerSearchMap(null);
        });
    }, 180);
    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  }, [search]);

  const matchMetaByMember = useMemo(() => {
    const q = search.trim();
    const map = new Map<number, FuzzyMatchResult>();
    if (!q) return map;
    for (const m of data.members) {
      const localMatch = fuzzyMatchMember(q, m);
      const srvMatch = serverSearchMap?.get(m.id);
      if (srvMatch && localMatch) {
        map.set(m.id, srvMatch.score >= localMatch.score ? srvMatch : localMatch);
      } else if (srvMatch) {
        map.set(m.id, srvMatch);
      } else if (localMatch) {
        map.set(m.id, localMatch);
      }
    }
    return map;
  }, [data.members, search, serverSearchMap]);

  const filtered = useMemo(() => {
    const q = normFa(search);
    const matches = data.members.filter((m) => {
      if (filter === 'debt' && m.debtAmount <= 0) return false;
      if (filter === 'expiring' && m.status !== 'ExpiringSoon') return false;
      if (filter === 'noins' && m.hasInsurance) return false;
      if (filter === 'expired' && m.status !== 'Expired') return false;
      if (filter === 'reserved' && !m.reservedLocker) return false;
      if (q && !matchMetaByMember.has(m.id)) {
        return false;
      }
      return true;
    });

    if (q) {
      return [...matches].sort((a, b) => {
        const sa = matchMetaByMember.get(a.id)?.score ?? 0;
        const sb = matchMetaByMember.get(b.id)?.score ?? 0;
        return sb - sa || a.id - b.id;
      });
    }

    const statusRank = { Active: 3, ExpiringSoon: 2, Expired: 1 } as const;
    const mult = sortDir === 'asc' ? 1 : -1;
    return [...matches].sort((a, b) => {
      let cmp = 0;
      switch (sortKey) {
        case 'id':
          cmp = a.id - b.id;
          break;
        case 'fullName':
          cmp = a.fullName.localeCompare(b.fullName, 'fa');
          break;
        case 'sessionsRemaining':
          cmp = a.sessionsRemaining - b.sessionsRemaining || a.planName.localeCompare(b.planName, 'fa');
          break;
        case 'fingerprintsCount':
          cmp =
            a.fingerprintsCount - b.fingerprintsCount ||
            ((a.fingerprintIds?.[0] ?? 0) - (b.fingerprintIds?.[0] ?? 0));
          break;
        case 'hasInsurance':
          cmp = Number(a.hasInsurance) - Number(b.hasInsurance);
          break;
        case 'debtAmount':
          cmp = a.debtAmount - b.debtAmount || a.graceDaysUsed - b.graceDaysUsed;
          break;
        case 'status':
          cmp = statusRank[a.status] - statusRank[b.status];
          break;
      }
      return cmp !== 0 ? cmp * mult : a.id - b.id;
    });
  }, [data.members, filter, search, sortKey, sortDir, matchMetaByMember]);

  const activeMember: Member | undefined =
    data.members.find((m) => m.id === selectedMemberId) || filtered[0] || data.members[0];

  const availableLockers = useMemo(
    () => data.lockers.filter((l) => l.status === 'Available' && l.isEnabled),
    [data.lockers]
  );

  useEffect(() => {
    if (availableLockers.length > 0 && !availableLockers.some((l) => l.number === reserveNum)) {
      const vipPref = availableLockers.find((l) => l.number >= 77) || availableLockers[0];
      setReserveNum(vipPref.number);
    }
  }, [availableLockers, reserveNum]);

  useEffect(() => {
    if (!activeMember) {
      setMemberFile(null);
      return;
    }
    setCustomPayToman(activeMember.debtAmount > 0 ? String(activeMember.debtAmount) : '');
    let cancelled = false;
    apiGet<MemberFileDetails>(`/api/members/${activeMember.id}/file`)
      .then((res) => {
        if (!cancelled && res) setMemberFile(res);
      })
      .catch(() => {
        if (!cancelled) setMemberFile(null);
      });
    return () => {
      cancelled = true;
    };
  }, [activeMember?.id, activeMember?.debtAmount, activeMember?.sessionsRemaining, activeMember?.hasInsurance]);

  useEffect(() => {
    if (!autoOpenDossierMemberId) return;
    onSelectMember(autoOpenDossierMemberId);
    setDossierOpen(true);
    onDossierAutoOpened?.();
  }, [autoOpenDossierMemberId, onSelectMember, onDossierAutoOpened]);

  useEffect(() => {
    if (!dossierOpen) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') setDossierOpen(false);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [dossierOpen]);

  const activeSub = memberFile?.subscriptions?.[0];

  const debtCount = data.members.filter((m) => m.debtAmount > 0).length;
  const expiringCount = data.members.filter((m) => m.status === 'ExpiringSoon').length;
  const noInsCount = data.members.filter((m) => !m.hasInsurance).length;

  const runAction = async (key: string, fn: () => Promise<void>) => {
    if (busyAction) return;
    setBusyAction(key);
    try {
      await fn();
    } finally {
      setBusyAction(null);
    }
  };

  const reloadMemberFile = async (memberId: number) => {
    try {
      const res = await apiGet<MemberFileDetails>(`/api/members/${memberId}/file`);
      setMemberFile(res);
    } catch {
      setMemberFile(null);
    }
  };

  const enrollFinger = async (slotIndex: number, fingerLabel: string, useLiveScan: boolean, explicitId?: number) => {
    if (!activeMember) return;
    await runAction(`fp-enroll-${slotIndex}`, async () => {
      let termId = explicitId;
      if (useLiveScan) {
        const cap = await apiPost<{
          ok: boolean;
          captured: boolean;
          terminalFingerprintId?: number | null;
          nextFreeFingerprintId?: number;
          message: string;
        }>('/api/hardware/fingerprint/capture', { timeoutSeconds: 10, allocateFallback: false });

        if (!cap.captured || !cap.terminalFingerprintId) {
          if (cap.nextFreeFingerprintId) {
            setManualFpId(String(cap.nextFreeFingerprintId));
          }
          onNotify?.(cap.message, 'err');
          return;
        }
        termId = cap.terminalFingerprintId;
      }

      const res = await apiPost<{ ok: boolean; message: string }>(
        `/api/members/${activeMember.id}/fingerprints/enroll`,
        {
          slotIndex,
          fingerLabel,
          terminalFingerprintId: termId || 0,
        }
      );
      onNotify?.(res.message, 'ok');
      setManualFpId('');
      await reloadMemberFile(activeMember.id);
      await onRefreshMemberData?.();
    });
  };

  const removeFinger = async (slotIndex: number) => {
    if (!activeMember) return;
    await runAction(`fp-rm-${slotIndex}`, async () => {
      const res = await apiPost<{ ok: boolean; message: string }>(
        `/api/members/${activeMember.id}/fingerprints/remove`,
        { slotIndex }
      );
      onNotify?.(res.message, res.ok ? 'ok' : 'err');
      await reloadMemberFile(activeMember.id);
      await onRefreshMemberData?.();
    });
  };

  const syncTerminals = () =>
    runAction('fp-sync-terminals', async () => {
      const res = await apiPost<{ ok: boolean; allowNonLoopbackHardware?: boolean; message: string }>(
        '/api/hardware/terminals/sync-fingerprints'
      );
      onNotify?.(res.message, res.allowNonLoopbackHardware && !res.ok ? 'err' : 'ok');
    });

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight">مدیریت اعضا، شهریه، بدهی و مهلت موقت</h1>
          <p className="text-[11.5px] text-club-muted mt-0.5 tnum">
            {faNum(data.members.length)} عضو ثبت‌شده • {faNum(debtCount)} دارای بدهی •{' '}
            {faNum(noInsCount)} بدون بیمه ورزشی
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button
            type="button"
            onClick={onExportCsv}
            className="hw-btn-ghost h-9 px-3.5 text-[12px] inline-flex items-center gap-1.5"
          >
            <Download className="w-3.5 h-3.5 text-club-secondary" />
            <span>خروجی CSV فارسی</span>
          </button>
          <button
            type="button"
            onClick={() => onNavigate('newmember')}
            className="hw-btn-primary h-9 px-4 text-[12px] inline-flex items-center gap-1.5"
          >
            <UserPlus className="w-3.5 h-3.5" />
            <span>ثبت عضو جدید</span>
          </button>
        </div>
      </div>

      {/* Filter & Search Bar */}
      <div className="hw-panel p-3 flex flex-wrap items-center justify-between gap-3">
        <div className="flex flex-wrap items-center gap-1.5">
          {(
            [
              ['all', `همه (${faNum(data.members.length)})`],
              ['debt', `بدهکار (${faNum(debtCount)})`],
              ['expiring', `نزدیک انقضا (${faNum(expiringCount)})`],
              ['noins', `بدون بیمه (${faNum(noInsCount)})`],
              ['expired', 'منقضی'],
              ['reserved', 'کمد رزروی'],
            ] as const
          ).map(([k, lbl]) => (
            <button
              key={k}
              type="button"
              onClick={() => setFilter(k)}
              className={cn(
                'h-8 px-3 rounded-lg text-[11.5px] font-extrabold tnum border transition-colors',
                filter === k
                  ? 'bg-club-text text-club-surface border-transparent'
                  : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
              )}
            >
              {lbl}
            </button>
          ))}
        </div>

        <div className="hw-recessed flex items-center gap-2 px-3 h-8 rounded-lg w-full sm:w-72">
          <Search className="w-3.5 h-3.5 text-club-muted shrink-0" />
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="جست‌وجوی نام (ی/ک)، موبایل یا کد..."
            className="w-full bg-transparent text-[12px] outline-none placeholder:text-club-muted"
          />
        </div>
      </div>

      {/* Main Split: High-Speed List + Member Dossier */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
        <div className="lg:col-span-8 hw-panel overflow-hidden">
          {filtered.length === 0 ? (
            <div className="p-10 text-center flex flex-col items-center gap-3">
              <div className="text-[13.5px] font-bold text-club-muted">
                {data.members.length === 0
                  ? 'هنوز هیچ عضوی در باشگاه ثبت نشده است.'
                  : 'عضوی با این فیلتر پیدا نشد.'}
              </div>
              {data.members.length === 0 && (
                <button
                  type="button"
                  onClick={() => onNavigate('newmember')}
                  className="hw-btn-primary px-4 py-2 text-[12.5px] inline-flex items-center gap-1.5"
                >
                  <UserPlus className="w-4 h-4" />
                  <span>ثبت اولین عضو باشگاه</span>
                </button>
              )}
            </div>
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full text-[12px]">
                <thead className="bg-club-recessed border-b border-club-border text-club-muted text-[11px]">
                  <tr>
                    {(
                      [
                        { key: 'id', label: 'کد', align: 'right' },
                        { key: 'fullName', label: 'مشخصات عضو', align: 'right' },
                        { key: 'sessionsRemaining', label: 'رشته و جلسات', align: 'right' },
                        { key: 'fingerprintsCount', label: 'اثرانگشت', align: 'center' },
                        { key: 'hasInsurance', label: 'بیمه ۱ ساله', align: 'center' },
                        { key: 'debtAmount', label: 'بدهی / مهلت', align: 'center' },
                        { key: 'status', label: 'وضعیت', align: 'center' },
                      ] as const
                    ).map((col) => {
                      const activeSort = sortKey === col.key;
                      return (
                        <th key={col.key} className="py-2 px-2.5">
                          <button
                            type="button"
                            data-sort-col={col.key}
                            onClick={() => toggleSort(col.key)}
                            className={cn(
                              'w-full inline-flex items-center gap-1 font-extrabold transition-colors hover:text-club-text select-none',
                              col.align === 'center' ? 'justify-center' : 'justify-start',
                              activeSort ? 'text-club-primary' : 'text-club-muted'
                            )}
                          >
                            <span>{col.label}</span>
                            {activeSort ? (
                              sortDir === 'asc' ? (
                                <ArrowUp className="w-3 h-3 shrink-0" />
                              ) : (
                                <ArrowDown className="w-3 h-3 shrink-0" />
                              )
                            ) : (
                              <ArrowUpDown className="w-3 h-3 opacity-45 shrink-0" />
                            )}
                          </button>
                        </th>
                      );
                    })}
                  </tr>
                </thead>
                <tbody className="divide-y divide-club-border/70">
                  {filtered.map((m) => {
                    const selected = activeMember?.id === m.id;
                    const fuzzyMeta = search.trim() ? matchMetaByMember.get(m.id) : undefined;
                    const sessionPct = Math.min(
                      100,
                      Math.round((m.sessionsRemaining / Math.max(1, m.sessionsTotal)) * 100)
                    );
                    return (
                      <tr
                        key={m.id}
                        data-member-row={m.id}
                        data-selected={selected ? 'true' : 'false'}
                        aria-selected={selected}
                        onClick={() => onSelectMember(m.id)}
                        className={cn(
                          'cursor-pointer transition-all',
                          selected
                            ? 'bg-club-primary/18 shadow-[inset_-4px_0_0_0_var(--club-primary)] ring-1 ring-inset ring-club-primary/40'
                            : 'hover:bg-club-surface2/60'
                        )}
                      >
                        <td className="py-2.5 px-2.5 font-mono font-bold tnum">
                          <div className="flex items-center gap-1.5">
                            <span
                              className={cn(
                                'w-2 h-2 rounded-full shrink-0 transition-all',
                                selected ? 'bg-club-primary scale-125 shadow-[0_0_8px_var(--club-primary)]' : 'bg-transparent'
                              )}
                            />
                            <span className={selected ? 'text-club-primary font-black' : 'text-club-muted'}>
                              {faNum(m.id)}
                            </span>
                          </div>
                        </td>
                        <td className="py-2.5 px-2.5 max-w-[230px]">
                          <div className="font-extrabold text-club-text flex items-center gap-1.5 min-w-0">
                            <span className={cn('truncate', selected && 'text-club-primary')} title={m.fullName}>
                              {m.fullName}
                            </span>
                            {fuzzyMeta?.type === 'fuzzy' && (
                              <span
                                data-fuzzy-match-badge={m.id}
                                className="px-1.5 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-300 text-[9px] font-extrabold shrink-0 tnum"
                              >
                                تقریبی {faNum(fuzzyMeta.score)}٪
                              </span>
                            )}
                            {selected && (
                              <>
                                <span className="px-1.5 py-0.5 rounded bg-club-primary text-slate-950 text-[9px] font-black shrink-0 inline-flex items-center gap-0.5">
                                  <CheckCircle2 className="w-2.5 h-2.5" />
                                  <span>انتخاب‌شده</span>
                                </span>
                                <button
                                  type="button"
                                  data-row-open-dossier={m.id}
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    onSelectMember(m.id);
                                    setDossierOpen(true);
                                  }}
                                  className="px-2 py-0.5 rounded-md bg-club-surface2 border border-club-primary/50 text-club-primary hover:bg-club-primary/15 text-[10px] font-extrabold shrink-0 inline-flex items-center gap-1 transition-colors"
                                >
                                  <FolderOpen className="w-3 h-3" />
                                  <span>باز کردن پرونده</span>
                                </button>
                              </>
                            )}
                            <span className="px-1.5 py-0.5 rounded bg-club-surface2 text-club-muted text-[9.5px] font-bold shrink-0">
                              {m.gender || 'آقا'}
                            </span>
                            {m.reservedLocker && (
                              <span className="px-1.5 py-0.5 rounded bg-amber-500/15 border border-amber-500/35 text-amber-400 text-[10px] font-black tnum shrink-0">
                                رزرو {faNum(m.reservedLocker)}
                              </span>
                            )}
                          </div>
                          <div className="text-[11px] text-club-muted tnum mt-0.5 flex items-center gap-2">
                            <span>{m.phone || 'بدون موبایل'}</span>
                            {m.cardNumber && (
                              <span className="inline-flex items-center gap-0.5 text-[10px] text-sky-400 font-mono">
                                <CreditCard className="w-3 h-3" />
                                {m.cardNumber}
                              </span>
                            )}
                          </div>
                        </td>
                        <td className="py-2.5 px-2.5 min-w-[135px]">
                          <div className="flex items-center justify-between text-[11px] font-bold">
                            <span className="truncate max-w-[120px]">{m.planName}</span>
                            <span className="text-club-primary tnum">
                              {faNum(m.sessionsRemaining)}/{faNum(m.sessionsTotal)}
                            </span>
                          </div>
                          <div className="h-1.5 rounded-full bg-club-recessed mt-1.5 overflow-hidden">
                            <div
                              className="h-full rounded-full bg-club-primary"
                              style={{ width: `${sessionPct}%` }}
                            />
                          </div>
                        </td>
                        <td className="py-2.5 px-2.5 text-center tnum">
                          {m.fingerprintsCount > 0 ? (
                            <div className="inline-flex flex-col items-center gap-0.5">
                              <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10.5px] font-extrabold bg-club-primary/15 text-club-primary border border-club-primary/30">
                                <Fingerprint className="w-3 h-3" />
                                <span>{faNum(m.fingerprintsCount)} انگشت</span>
                              </span>
                              {m.fingerprintIds && m.fingerprintIds.length > 0 && (
                                <span dir="ltr" className="text-[9.5px] font-mono text-club-muted">
                                  #{m.fingerprintIds.slice(0, 3).join(', #')}
                                </span>
                              )}
                            </div>
                          ) : (
                            <span className="text-[10.5px] text-club-muted">ثبت‌نشده</span>
                          )}
                        </td>
                        <td className="py-2.5 px-3 text-center">
                          {m.hasInsurance ? (
                            <span className="inline-flex items-center gap-1 px-2 py-0.5 rounded-full text-[10.5px] font-bold bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 tnum">
                              <ShieldCheck className="w-3 h-3" />
                              <span>{m.insuranceExpiry || 'معتبر'}</span>
                            </span>
                          ) : (
                            <span className="px-2 py-0.5 rounded-full text-[10.5px] font-bold bg-rose-500/15 text-rose-400 border border-rose-500/30">
                              بدون بیمه
                            </span>
                          )}
                        </td>
                        <td className="py-2.5 px-3 text-center tnum">
                          <div className="flex flex-col items-center gap-1">
                            {m.debtAmount > 0 ? (
                              <span className="px-2 py-0.5 rounded-full text-[10.5px] font-extrabold bg-rose-500/15 text-rose-400 border border-rose-500/30">
                                {faNum(m.debtAmount)} ت
                              </span>
                            ) : (
                              <span className="text-[11px] font-bold text-emerald-400">تسویه</span>
                            )}
                            {m.graceDaysUsed > 0 && (
                              <span className="text-[10px] font-bold text-amber-400">
                                +{faNum(m.graceDaysUsed)} روز مهلت
                              </span>
                            )}
                          </div>
                        </td>
                        <td className="py-2.5 px-3 text-center">
                          <span
                            className={cn(
                              'px-2.5 py-0.5 rounded-full text-[10.5px] font-extrabold border',
                              m.status === 'Active'
                                ? 'bg-emerald-500/15 text-emerald-400 border-emerald-500/30'
                                : m.status === 'ExpiringSoon'
                                ? 'bg-amber-500/15 text-amber-400 border-amber-500/30'
                                : 'bg-rose-500/15 text-rose-400 border-rose-500/30'
                            )}
                          >
                            {m.status === 'Active'
                              ? 'فعال'
                              : m.status === 'ExpiringSoon'
                              ? 'نزدیک انقضا'
                              : 'منقضی'}
                          </span>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>

        {/* Member Dossier Panel */}
        <div className="lg:col-span-4 hw-panel p-4 flex flex-col gap-3.5 sticky top-[72px]">
          {!activeMember ? (
            <div className="py-10 text-center text-club-muted text-[12.5px]">
              یک عضو را از لیست انتخاب کنید تا پرونده و اکشن‌های سریع نمایش داده شود.
            </div>
          ) : (
            <>
              <div className="flex items-start justify-between gap-2 pb-3 border-b border-club-border">
                <div className="min-w-0">
                  <div className="text-[10.5px] font-mono text-club-primary font-bold">
                    MEMBER DOSSIER • #{faNum(activeMember.id)} • {activeMember.gender || 'آقا'}
                  </div>
                  <h2 className="text-[16px] font-black mt-0.5 truncate" title={activeMember.fullName}>
                    {activeMember.fullName}
                  </h2>
                  <div className="text-[11px] text-club-muted mt-1 tnum flex flex-wrap items-center gap-2">
                    <span>پایان اشتراک: {activeMember.expiryShamsi}</span>
                    <span>•</span>
                    <span>{faNum(memberFile?.fingerprints?.length ?? activeMember.fingerprintsCount)} اثر انگشت</span>
                    {(memberFile?.cardNumber || activeMember.cardNumber) && (
                      <>
                        <span>•</span>
                        <span className="text-sky-400 font-mono" dir="ltr">
                          RFID: {memberFile?.cardNumber || activeMember.cardNumber}
                        </span>
                      </>
                    )}
                  </div>
                  {((memberFile?.fingerprints && memberFile.fingerprints.length > 0) ||
                    (activeMember.fingerprintIds && activeMember.fingerprintIds.length > 0)) && (
                    <div className="flex flex-wrap items-center gap-1 mt-2">
                      {(memberFile?.fingerprints && memberFile.fingerprints.length > 0
                        ? memberFile.fingerprints
                        : (activeMember.fingerprintIds || []).map((fid, i) => ({
                            slotIndex: i + 1,
                            fingerLabel: 'اثرانگشت برنا',
                            terminalFingerprintId: fid,
                            hasTemplate: true,
                          }))
                      ).map((fp) => (
                        <span
                          key={fp.slotIndex}
                          className="inline-flex items-center gap-1 px-2 py-0.5 rounded-md bg-emerald-500/12 border border-emerald-500/30 text-[10px] font-bold text-emerald-300 tnum"
                        >
                          <Fingerprint className="w-3 h-3" />
                          <span>{fp.fingerLabel}</span>
                          <span dir="ltr" className="font-mono text-emerald-400">
                            #{fp.terminalFingerprintId ?? '—'}
                          </span>
                        </span>
                      ))}
                    </div>
                  )}
                </div>
                <span
                  className={cn(
                    'px-2.5 py-1 rounded-full text-[11px] font-extrabold border shrink-0',
                    activeMember.status === 'Active'
                      ? 'bg-emerald-500/15 text-emerald-400 border-emerald-500/30'
                      : activeMember.status === 'ExpiringSoon'
                      ? 'bg-amber-500/15 text-amber-400 border-amber-500/30'
                      : 'bg-rose-500/15 text-rose-400 border-rose-500/30'
                  )}
                >
                  {activeMember.status === 'Active'
                    ? 'فعال'
                    : activeMember.status === 'ExpiringSoon'
                    ? 'نزدیک انقضا'
                    : 'منقضی'}
                </span>
              </div>

              {/* Financial & Attendance Summary */}
              <div className="grid grid-cols-3 gap-2 text-center">
                <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
                  <div className="text-[10px] text-club-muted font-bold">پرداختی کل</div>
                  <div className="text-[12.5px] font-black text-emerald-400 mt-1 tnum">
                    {faNum(activeMember.paidAmount)}
                  </div>
                </div>
                <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
                  <div className="text-[10px] text-club-muted font-bold">مانده بدهی</div>
                  <div className="text-[12.5px] font-black text-rose-400 mt-1 tnum">
                    {faNum(activeMember.debtAmount)}
                  </div>
                </div>
                <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
                  <div className="text-[10px] text-club-muted font-bold">تخفیف کل</div>
                  <div className="text-[12.5px] font-black text-sky-400 mt-1 tnum">
                    {faNum(activeMember.discountAmount)}
                  </div>
                </div>
              </div>

              {/* Single Primary Action: Open Full Dossier */}
              <button
                type="button"
                data-open-dossier-btn
                onClick={() => {
                  setDossierTab('overview');
                  setDossierOpen(true);
                }}
                className="hw-btn-primary w-full py-2.5 px-3 text-[12.5px] inline-flex items-center justify-center gap-2"
              >
                <FolderOpen className="w-4 h-4" />
                <span>باز کردن پرونده</span>
              </button>

              {/* Compact Subscription Timeline */}
              <SubscriptionTimeline
                compact
                startJalali={activeSub?.startJalali}
                endJalali={activeSub?.endJalali || activeMember.expiryShamsi}
              />

              {/* Individual Graphical Reports */}
              <MemberCharts
                member={activeMember}
                recentAttendances={memberFile?.recentAttendances}
                compact
              />
            </>
          )}
        </div>
      </div>

      {/* Full Member Dossier Modal */}
      <AnimatePresence>
        {dossierOpen && activeMember && (
          <motion.div
            data-member-dossier-modal
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.14 }}
            onClick={() => setDossierOpen(false)}
            className="fixed inset-0 z-50 bg-black/70 backdrop-blur-[4px] flex items-center justify-center p-4"
          >
            <motion.div
              initial={{ opacity: 0, scale: 0.95, y: 12 }}
              animate={{ opacity: 1, scale: 1, y: 0 }}
              exit={{ opacity: 0, scale: 0.96, y: 8 }}
              transition={{ type: 'spring', stiffness: 420, damping: 32 }}
              onClick={(e) => e.stopPropagation()}
              className="w-full max-w-[900px] max-h-[90vh] hw-panel border-2 border-club-primary/45 overflow-hidden flex flex-col shadow-2xl"
            >
              <div className="px-5 py-4 border-b border-club-border bg-club-recessed flex items-center justify-between gap-3">
                <div className="min-w-0">
                  <div className="text-[10.5px] font-mono text-club-primary font-bold">
                    پرونده کامل عضو • کد {faNum(activeMember.id)} • {activeMember.gender || 'آقا'}
                  </div>
                  <h2 className="text-[18px] font-black truncate mt-0.5">{activeMember.fullName}</h2>
                </div>
                <button
                  type="button"
                  onClick={() => setDossierOpen(false)}
                  aria-label="بستن پرونده عضو"
                  className="w-9 h-9 rounded-xl bg-club-surface2 border border-club-border text-club-muted hover:text-club-text flex items-center justify-center shrink-0"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              {/* Dossier Tabs */}
              <div className="px-5 py-2.5 border-b border-club-border bg-club-surface/70 flex items-center gap-2">
                <button
                  type="button"
                  data-dossier-tab="overview"
                  onClick={() => setDossierTab('overview')}
                  className={cn(
                    'h-8 px-3.5 rounded-lg text-[12px] font-extrabold border transition-colors',
                    dossierTab === 'overview'
                      ? 'bg-club-primary/15 border-club-primary/45 text-club-primary'
                      : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
                  )}
                >
                  گزارش گرافیکی و سوابق
                </button>
                <button
                  type="button"
                  data-dossier-tab="actions"
                  onClick={() => setDossierTab('actions')}
                  className={cn(
                    'h-8 px-3.5 rounded-lg text-[12px] font-extrabold border transition-colors',
                    dossierTab === 'actions'
                      ? 'bg-club-primary/15 border-club-primary/45 text-club-primary'
                      : 'bg-club-recessed border-club-border text-club-muted hover:text-club-text'
                  )}
                >
                  عملیات پرونده و اثرانگشت
                </button>
              </div>

              <div className="p-5 overflow-y-auto flex flex-col gap-4">
                {dossierTab === 'overview' ? (
                  <>
                    <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 text-[11.5px]">
                      <div className="rounded-xl bg-club-recessed border border-club-border p-3">
                        <div className="text-[10px] text-club-muted font-bold">موبایل</div>
                        <div className="font-black tnum mt-1" dir="ltr">{activeMember.phone || '—'}</div>
                      </div>
                      <div className="rounded-xl bg-club-recessed border border-club-border p-3">
                        <div className="text-[10px] text-club-muted font-bold">رشته / جلسات</div>
                        <div className="font-black tnum mt-1 truncate">
                          {faNum(activeMember.sessionsRemaining)} از {faNum(activeMember.sessionsTotal)}
                        </div>
                      </div>
                      <div className="rounded-xl bg-club-recessed border border-club-border p-3">
                        <div className="text-[10px] text-club-muted font-bold">بیمه ۱ ساله</div>
                        <div className={cn('font-black mt-1 tnum', activeMember.hasInsurance ? 'text-club-ok' : 'text-club-danger')}>
                          {activeMember.hasInsurance ? (activeMember.insuranceExpiry || 'معتبر') : 'بدون بیمه'}
                        </div>
                      </div>
                      <div className="rounded-xl bg-club-recessed border border-club-border p-3">
                        <div className="text-[10px] text-club-muted font-bold">مانده بدهی</div>
                        <div className={cn('font-black mt-1 tnum', activeMember.debtAmount > 0 ? 'text-club-danger' : 'text-club-ok')}>
                          {activeMember.debtAmount > 0 ? `${faNum(activeMember.debtAmount)} ت` : 'تسویه'}
                        </div>
                      </div>
                    </div>

                    <MemberCharts
                      member={activeMember}
                      recentAttendances={memberFile?.recentAttendances}
                    />

                    <SubscriptionTimeline
                      startJalali={activeSub?.startJalali}
                      endJalali={activeSub?.endJalali || activeMember.expiryShamsi}
                    />

                    {memberFile?.subscriptions && memberFile.subscriptions.length > 0 && (
                      <div className="rounded-xl bg-club-recessed border border-club-border overflow-hidden">
                        <div className="px-3.5 py-2 border-b border-club-border text-[11.5px] font-extrabold text-club-muted">
                          تاریخچه اشتراک‌ها ({faNum(memberFile.subscriptions.length)})
                        </div>
                        <div className="overflow-x-auto">
                          <table className="w-full text-[11.5px]">
                            <thead className="bg-club-surface2/50 text-club-muted text-[10.5px]">
                              <tr>
                                <th className="py-2 px-3 text-right">رشته</th>
                                <th className="py-2 px-3 text-center">شروع</th>
                                <th className="py-2 px-3 text-center">پایان</th>
                                <th className="py-2 px-3 text-center">جلسات</th>
                                <th className="py-2 px-3 text-center">پرداختی</th>
                                <th className="py-2 px-3 text-center">بدهی</th>
                              </tr>
                            </thead>
                            <tbody className="divide-y divide-club-border/60 tnum">
                              {memberFile.subscriptions.map((sub) => (
                                <tr key={sub.id}>
                                  <td className="py-2 px-3 font-bold">{sub.planTitle}</td>
                                  <td className="py-2 px-3 text-center">{faNum(sub.startJalali)}</td>
                                  <td className="py-2 px-3 text-center">{faNum(sub.endJalali)}</td>
                                  <td className="py-2 px-3 text-center font-bold text-club-primary">
                                    {faNum(sub.remainingSessions)}/{faNum(sub.totalSessions)}
                                  </td>
                                  <td className="py-2 px-3 text-center text-emerald-400">{faNum(sub.paidToman)}</td>
                                  <td className="py-2 px-3 text-center text-rose-400">{faNum(sub.debtToman)}</td>
                                </tr>
                              ))}
                            </tbody>
                          </table>
                        </div>
                      </div>
                    )}

                    {memberFile?.recentAttendances && memberFile.recentAttendances.length > 0 && (
                      <div className="rounded-xl bg-club-recessed border border-club-border p-3.5 flex flex-col gap-2">
                        <div className="text-[11.5px] font-extrabold text-club-muted">
                          ترددهای اخیر ({faNum(memberFile.recentAttendances.length)})
                        </div>
                        <div className="grid grid-cols-1 sm:grid-cols-2 gap-1.5">
                          {memberFile.recentAttendances.slice(0, 8).map((att, idx) => (
                            <div
                              key={idx}
                              className="flex items-center justify-between px-2.5 py-1.5 rounded-lg bg-club-surface2 border border-club-border text-[11px] tnum"
                            >
                              <span className="font-bold">کمد {att.lockerNumber ? faNum(att.lockerNumber) : '—'}</span>
                              <span className="text-club-muted">{att.enteredAt}</span>
                              <span className="text-emerald-400 font-bold">{att.exitedAt}</span>
                            </div>
                          ))}
                        </div>
                      </div>
                    )}
                  </>
                ) : (
                  <div className="flex flex-col gap-3">
                    {/* Renew Subscription */}
                    <button
                      type="button"
                      disabled={busyAction !== null}
                      onClick={() => runAction('renew', () => onRenew(activeMember.id))}
                      className="hw-btn-primary w-full py-2.5 px-3 text-[12.5px] inline-flex items-center justify-center gap-2"
                    >
                      <RefreshCw className={cn('w-4 h-4', busyAction === 'renew' && 'animate-spin')} />
                      <span>
                        تمدید سریع ({activeMember.planName} • +{faNum(activeMember.sessionsTotal)} جلسه)
                      </span>
                    </button>

                    {/* 1-Year Insurance Activation if missing */}
                    {!activeMember.hasInsurance && (
                      <button
                        type="button"
                        disabled={busyAction !== null}
                        onClick={() => runAction('ins', () => onToggleInsurance(activeMember.id, true))}
                        className="w-full py-2 px-3 rounded-xl bg-sky-500/12 border border-sky-500/35 hover:bg-sky-500/20 text-sky-300 text-[12px] font-extrabold inline-flex items-center justify-center gap-2"
                      >
                        <ShieldPlus className="w-4 h-4" />
                        <span>ثبت و فعال‌سازی بیمه ورزشی ۱ ساله</span>
                      </button>
                    )}

                    {/* Settle Debt */}
                    {activeMember.debtAmount > 0 && (
                      <div className="rounded-xl bg-rose-500/10 border border-rose-500/30 p-3 flex flex-col gap-2.5">
                        <div className="flex items-center justify-between">
                          <span className="text-[12px] font-extrabold flex items-center gap-1.5 text-rose-300">
                            <Wallet className="w-3.5 h-3.5" />
                            <span>تسویه بدهی عضو</span>
                          </span>
                          <span className="text-[11.5px] font-black text-rose-400 tnum">
                            {faNum(activeMember.debtAmount)} تومان
                          </span>
                        </div>
                        <div className="flex items-center gap-2">
                          <input
                            dir="ltr"
                            type="number"
                            value={customPayToman}
                            onChange={(e) => setCustomPayToman(e.target.value)}
                            className="w-36 px-2.5 py-1.5 rounded-lg bg-club-recessed border border-club-border text-[12px] font-mono text-left outline-none"
                          />
                          <button
                            type="button"
                            disabled={busyAction !== null}
                            onClick={() =>
                              runAction('debt', () =>
                                onSettleDebt(activeMember.id, Number(customPayToman) || undefined)
                              )
                            }
                            className="flex-1 py-1.5 px-3 rounded-lg bg-rose-500 hover:bg-rose-600 text-white text-[11.5px] font-extrabold inline-flex items-center justify-center gap-1"
                          >
                            <CheckCircle2 className="w-3.5 h-3.5" />
                            <span>ثبت تسویه</span>
                          </button>
                        </div>
                      </div>
                    )}

                    {/* Temporary Grace Extension */}
                    <div className="rounded-xl bg-amber-500/10 border border-amber-500/30 p-3 flex items-center justify-between gap-2">
                      <div>
                        <div className="text-[12px] font-extrabold flex items-center gap-1.5 text-amber-300">
                          <Clock className="w-3.5 h-3.5" />
                          <span>مهلت موقت ورود</span>
                        </div>
                        <div className="text-[10.5px] text-club-muted mt-0.5 tnum">
                          استفاده‌شده: {faNum(activeMember.graceDaysUsed)} روز (تسویه هنگام تمدید)
                        </div>
                      </div>
                      <div className="flex items-center gap-1">
                        {[1, 2, 3].map((d) => (
                          <button
                            key={d}
                            type="button"
                            disabled={busyAction !== null}
                            onClick={() => runAction(`grace-${d}`, () => onGrantGrace(activeMember.id, d))}
                            className="px-2.5 py-1.5 rounded-lg bg-club-recessed border border-amber-500/40 hover:bg-amber-500/20 text-amber-300 text-[11px] font-extrabold tnum"
                          >
                            +{faNum(d)}
                          </button>
                        ))}
                      </div>
                    </div>

                    {/* Reserved Locker Allocation & Unreserve */}
                    <div className="rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2">
                      <div className="flex items-center justify-between text-[12px] font-extrabold">
                        <span className="flex items-center gap-1.5">
                          <KeyRound className="w-3.5 h-3.5 text-amber-400" />
                          <span>تخصیص شماره رزروی دائمی</span>
                        </span>
                        {activeMember.reservedLocker && (
                          <div className="flex items-center gap-2">
                            <span className="text-amber-400 tnum">
                              فعلی: {faNum(activeMember.reservedLocker)}
                            </span>
                            <button
                              type="button"
                              disabled={busyAction !== null}
                              onClick={() => runAction('unreserve', () => onUnreserveLocker(activeMember.id))}
                              className="text-[10.5px] text-rose-400 hover:underline inline-flex items-center gap-0.5"
                            >
                              <XCircle className="w-3 h-3" />
                              <span>لغو رزرو</span>
                            </button>
                          </div>
                        )}
                      </div>
                      <div className="flex items-center gap-2">
                        <select
                          value={reserveNum}
                          onChange={(e) => setReserveNum(Number(e.target.value))}
                          className="flex-1 px-2.5 py-1.5 rounded-lg bg-club-surface2 border border-club-border text-[12px] font-bold tnum outline-none"
                        >
                          {availableLockers.map((l) => (
                            <option key={l.number} value={l.number}>
                              شماره {faNum(l.number)} ({l.boardIp || '.20x'})
                            </option>
                          ))}
                        </select>
                        <button
                          type="button"
                          disabled={busyAction !== null || availableLockers.length === 0}
                          onClick={() =>
                            runAction('reserve', () => onReserveLocker(activeMember.id, reserveNum))
                          }
                          className="hw-btn-ghost px-3 py-1.5 text-[11.5px]"
                        >
                          ثبت رزرو
                        </button>
                      </div>
                    </div>

                    {/* 3-Finger Biometric Registration & Terminal Sync (.101 / .102) */}
                    <div className="rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col gap-2">
                      <div className="flex items-center justify-between gap-2">
                        <span className="text-[12px] font-extrabold flex items-center gap-1.5">
                          <Fingerprint className="w-3.5 h-3.5 text-club-primary" />
                          <span>اثرانگشت (.۱۰۱ ورود و .۱۰۲ کمد)</span>
                        </span>
                        <button
                          type="button"
                          data-sync-terminals
                          disabled={busyAction !== null}
                          onClick={syncTerminals}
                          className="text-[10.5px] font-extrabold text-club-secondary hover:underline inline-flex items-center gap-1"
                        >
                          <Radio className="w-3 h-3" />
                          <span>همگام‌سازی .۱۰۱ ⇄ .۱۰۲</span>
                        </button>
                      </div>

                      <div className="flex flex-col gap-1.5">
                        {[
                          { slotIndex: 1, label: 'شست راست' },
                          { slotIndex: 2, label: 'اشاره راست' },
                          { slotIndex: 3, label: 'اشاره چپ' },
                        ].map((s) => {
                          const existing = memberFile?.fingerprints?.find((f) => f.slotIndex === s.slotIndex);
                          const isCapturing = busyAction === `fp-enroll-${s.slotIndex}`;
                          return (
                            <div
                              key={s.slotIndex}
                              className="flex items-center justify-between gap-2 px-2.5 py-1.5 rounded-lg bg-club-surface2 border border-club-border text-[11px]"
                            >
                              <div className="flex items-center gap-1.5 min-w-0">
                                <span className="font-extrabold tnum truncate">{existing?.fingerLabel || s.label}</span>
                                {existing ? (
                                  <span dir="ltr" className="font-mono text-[10px] px-1.5 py-0.5 rounded bg-emerald-500/15 text-club-ok font-bold shrink-0">
                                    #{existing.terminalFingerprintId ?? '—'}{existing.hasTemplate ? ' • 498B' : ''}
                                  </span>
                                ) : (
                                  <span className="text-[10px] text-club-muted">خالی</span>
                                )}
                              </div>

                              <div className="flex items-center gap-1 shrink-0">
                                <button
                                  type="button"
                                  data-member-fp-wizard={s.slotIndex}
                                  disabled={busyAction !== null}
                                  onClick={() => setWizardSlot({ slotIndex: s.slotIndex, label: s.label })}
                                  className="px-2 py-1 rounded bg-violet-500/20 border border-violet-500/45 text-violet-300 text-[10.5px] font-extrabold hover:bg-violet-500/30 disabled:opacity-50"
                                >
                                  ثبت ۳مرحله‌ای
                                </button>
                                <button
                                  type="button"
                                  data-member-fp-scan={s.slotIndex}
                                  disabled={busyAction !== null}
                                  onClick={() => enrollFinger(s.slotIndex, s.label, true)}
                                  className="px-2 py-1 rounded bg-club-primary/15 border border-club-primary/35 text-club-primary text-[10.5px] font-extrabold hover:bg-club-primary/25 disabled:opacity-50"
                                >
                                  {isCapturing ? 'در حال اسکن...' : 'اسکن .۱۰۱'}
                                </button>
                                <button
                                  type="button"
                                  data-member-fp-auto={s.slotIndex}
                                  disabled={busyAction !== null}
                                  onClick={() =>
                                    enrollFinger(
                                      s.slotIndex,
                                      s.label,
                                      false,
                                      Number(manualFpId) > 0 ? Number(manualFpId) : undefined
                                    )
                                  }
                                  className="px-2 py-1 rounded bg-club-recessed border border-club-border text-[10.5px] font-bold hover:border-club-borderStrong disabled:opacity-50"
                                >
                                  ثبت کد
                                </button>
                                {existing && (
                                  <button
                                    type="button"
                                    disabled={busyAction !== null}
                                    onClick={() => removeFinger(s.slotIndex)}
                                    title="حذف اثرانگشت"
                                    className="p-1 rounded text-club-danger hover:bg-rose-500/15"
                                  >
                                    <Trash2 className="w-3 h-3" />
                                  </button>
                                )}
                              </div>
                            </div>
                          );
                        })}
                      </div>

                      <div className="flex items-center gap-2 pt-0.5">
                        <input
                          type="number"
                          dir="ltr"
                          value={manualFpId}
                          onChange={(e) => setManualFpId(e.target.value)}
                          placeholder={`کد دلخواه دستگاه (پیشنهاد: ${memberFile?.nextFreeFingerprintId ?? 1001})`}
                          className="flex-1 min-w-0 px-2.5 py-1 rounded-lg bg-club-surface2 border border-club-border text-[11px] font-mono outline-none"
                        />
                      </div>
                    </div>
                  </div>
                )}
              </div>

              <div className="px-5 py-3 border-t border-club-border bg-club-recessed/70 flex flex-wrap items-center justify-between gap-2">
                <span className="text-[11px] text-club-muted font-bold">
                  {dossierTab === 'overview'
                    ? 'برای تمدید، تسویه بدهی، رزرو کمد یا ثبت اثرانگشت وارد تب «عملیات پرونده و اثرانگشت» شوید.'
                    : 'همه تغییرات بلافاصله در هسته محلی ClubOS ذخیره می‌شوند.'}
                </span>
                <button
                  type="button"
                  onClick={() => setDossierOpen(false)}
                  className="hw-btn-ghost h-9 px-4 text-[12px]"
                >
                  بستن
                </button>
              </div>
            </motion.div>
          </motion.div>
        )}
      </AnimatePresence>
      <FingerprintEnrollWizard
        open={Boolean(wizardSlot && activeMember)}
        memberId={activeMember?.id ?? null}
        memberName={activeMember?.fullName}
        slotIndex={wizardSlot?.slotIndex ?? 1}
        fingerLabel={wizardSlot?.label ?? 'شست راست'}
        initialTerminalFingerprintId={Number(manualFpId) > 0 ? Number(manualFpId) : null}
        onClose={() => setWizardSlot(null)}
        onCompleted={async (session) => {
          onNotify?.(
            `اثرانگشت ${session.fingerLabel} با شناسه #${session.terminalFingerprintId ?? '—'} در ۳ مرحله ثبت شد.`,
            'ok'
          );
          if (activeMember) {
            await reloadMemberFile(activeMember.id);
            await onRefreshMemberData?.();
          }
          setManualFpId('');
        }}
      />
    </div>
  );
};
