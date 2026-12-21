import React, { useCallback, useEffect, useState } from 'react';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Eye,
  EyeOff,
  Pause,
  Play,
  RefreshCw,
  ShieldCheck,
  Trash2,
} from 'lucide-react';
import type { BornaRealtimeSyncStatus } from '../types/clubos';
import {
  configureBornaSync,
  faNum,
  fetchBornaSyncStatus,
  runBornaSyncNow,
  startBornaSync,
  stopBornaSync,
} from '../api/client';
import { cn } from '../utils/cn';

interface Props {
  onSynced?: () => Promise<void> | void;
}

const DEFAULT_ISOLATED_HINT =
  'Server=127.0.0.1,49733;Database=club_compat160;Trusted_Connection=True;TrustServerCertificate=True;';

export const BornaRealtimeSyncPanel: React.FC<Props> = ({ onSynced }) => {
  const [status, setStatus] = useState<BornaRealtimeSyncStatus | null>(null);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState<'save' | 'start' | 'stop' | 'now' | 'rescan' | 'clear' | null>(null);
  const [notice, setNotice] = useState<{ text: string; kind: 'ok' | 'err' | 'warn' } | null>(null);

  const [connInput, setConnInput] = useState('');
  const [showConn, setShowConn] = useState(false);
  const [intervalSec, setIntervalSec] = useState(5);
  const [syncPlans, setSyncPlans] = useState(true);
  const [syncMembers, setSyncMembers] = useState(true);
  const [syncFingerprints, setSyncFingerprints] = useState(true);
  const [syncFees, setSyncFees] = useState(true);
  const [syncAttendance, setSyncAttendance] = useState(true);
  const [syncLockers, setSyncLockers] = useState(true);
  const [confirmLive, setConfirmLive] = useState(false);

  const applyServerStatus = useCallback(
    (st: BornaRealtimeSyncStatus, hydrateInputs = false) => {
      setStatus(st);
      if (hydrateInputs) {
        setIntervalSec(st.intervalSeconds);
        setSyncPlans(st.syncPlans);
        setSyncMembers(st.syncMembers);
        setSyncFingerprints(st.syncFingerprints);
        setSyncFees(st.syncFees);
        setSyncAttendance(st.syncAttendance);
        setSyncLockers(st.syncLockers);
      }
    },
    []
  );

  const loadStatus = useCallback(
    async (hydrateInputs = false) => {
      setLoading(true);
      try {
        const res = await fetchBornaSyncStatus();
        if (res.ok && res.status) {
          applyServerStatus(res.status, hydrateInputs);
        }
      } catch (e: any) {
        setNotice({ text: e?.message || 'خطا در دریافت وضعیت سینک برنا', kind: 'err' });
      } finally {
        setLoading(false);
      }
    },
    [applyServerStatus]
  );

  useEffect(() => {
    loadStatus(true);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    const t = setInterval(() => {
      if (document.visibilityState === 'visible') {
        loadStatus(false);
      }
    }, 3000);
    return () => clearInterval(t);
  }, [loadStatus]);

  const inputLooksProd =
    /\bclub\b/i.test(connInput) || /sqlexpress2022/i.test(connInput);
  const needsConfirm = inputLooksProd || (Boolean(status?.requiresLiveConfirmation) && !connInput.trim());

  const handleSave = async (andStart = false) => {
    if (busy) return;
    if (andStart && needsConfirm && !confirmLive) {
      setNotice({
        text: 'برای فعال‌سازی روی دیتابیس زنده برنا، تیک تأیید فقط‌خواندنی را بزنید.',
        kind: 'warn',
      });
      return;
    }

    setBusy(andStart ? 'start' : 'save');
    setNotice(null);
    try {
      const res = await configureBornaSync({
        sourceConnectionString: connInput.trim() || undefined,
        intervalSeconds: Math.max(2, Math.min(300, Number(intervalSec) || 5)),
        syncPlans,
        syncMembers,
        syncFingerprints,
        syncFees,
        syncAttendance,
        syncLockers,
        enabled: andStart ? true : undefined,
        confirmLiveSync: confirmLive,
      });
      applyServerStatus(res.status, true);
      setConnInput('');
      setNotice({ text: res.message, kind: res.ok ? 'ok' : 'err' });
      if (res.ok && andStart) {
        await onSynced?.();
      }
    } catch (e: any) {
      setNotice({ text: e?.message || 'خطا در ذخیره تنظیمات سینک برنا', kind: 'err' });
    } finally {
      setBusy(null);
    }
  };

  const handleStart = async () => {
    if (busy) return;
    if (connInput.trim()) {
      await handleSave(true);
      return;
    }
    if (needsConfirm && !confirmLive) {
      setNotice({
        text: 'برای شروع سینک لحظه‌ای روی دیتابیس زنده برنا، تیک تأیید فقط‌خواندنی را بزنید.',
        kind: 'warn',
      });
      return;
    }
    setBusy('start');
    setNotice(null);
    try {
      const res = await startBornaSync(confirmLive);
      applyServerStatus(res.status, true);
      setNotice({ text: res.message, kind: res.ok ? 'ok' : 'err' });
      if (res.ok) await onSynced?.();
    } catch (e: any) {
      setNotice({ text: e?.message || 'خطا در شروع سینک لحظه‌ای', kind: 'err' });
    } finally {
      setBusy(null);
    }
  };

  const handleStop = async () => {
    if (busy) return;
    setBusy('stop');
    setNotice(null);
    try {
      const res = await stopBornaSync();
      applyServerStatus(res.status, true);
      setNotice({ text: res.message, kind: 'ok' });
    } catch (e: any) {
      setNotice({ text: e?.message || 'خطا در توقف سینک لحظه‌ای', kind: 'err' });
    } finally {
      setBusy(null);
    }
  };

  const handleRunNow = async (forceFullRescan = false) => {
    if (busy) return;
    setBusy(forceFullRescan ? 'rescan' : 'now');
    setNotice(null);
    try {
      const res = await runBornaSyncNow(confirmLive, forceFullRescan);
      applyServerStatus(res.status, false);
      setNotice({ text: res.message, kind: res.ok ? 'ok' : 'err' });
      if (res.ok) {
        await onSynced?.();
      }
    } catch (e: any) {
      setNotice({ text: e?.message || 'خطا در اجرای همگام‌سازی فوری', kind: 'err' });
    } finally {
      setBusy(null);
    }
  };

  const handleClear = async () => {
    if (busy) return;
    setBusy('clear');
    setNotice(null);
    try {
      const res = await configureBornaSync({ clearConnectionString: true, enabled: false });
      applyServerStatus(res.status, true);
      setConnInput('');
      setConfirmLive(false);
      setNotice({ text: 'اتصال ذخیره‌شده پاک و سینک متوقف شد.', kind: 'ok' });
    } catch (e: any) {
      setNotice({ text: e?.message || 'خطا در پاک‌کردن اتصال', kind: 'err' });
    } finally {
      setBusy(null);
    }
  };

  const running = status?.isRunning === true;
  const state = status?.lastState || 'stopped';
  const badgeTone =
    state === 'error'
      ? 'bg-rose-500/15 border-rose-500/40 text-rose-300'
      : running
        ? 'bg-emerald-500/15 border-emerald-500/40 text-emerald-300'
        : state === 'paused-guard'
          ? 'bg-amber-500/15 border-amber-500/40 text-amber-300'
          : 'bg-club-recessed border-club-border text-club-muted';

  const stateLabel =
    state === 'syncing'
      ? 'در حال همگام‌سازی...'
      : state === 'synced'
        ? 'زنده • تغییر همگام شد'
        : state === 'idle' && running
          ? 'زنده • به‌روز'
          : state === 'error'
            ? `خطا (تلاش مجدد ${faNum(status?.nextDelaySeconds ?? 5)}ث)`
            : state === 'paused-guard'
              ? 'منتظر تنظیم/تأیید'
              : 'متوقف';

  const lastSuccessText = status?.lastSuccessUtc
    ? new Intl.DateTimeFormat('fa-IR', { hour: '2-digit', minute: '2-digit', second: '2-digit', hour12: false }).format(
        new Date(status.lastSuccessUtc)
      )
    : '—';

  return (
    <div className="hw-panel p-5 flex flex-col gap-4 border-club-primary/25">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-3">
          <div
            className={cn(
              'w-10 h-10 rounded-xl border flex items-center justify-center shrink-0',
              running
                ? 'bg-emerald-500/15 border-emerald-500/40 text-emerald-400'
                : 'bg-sky-500/15 border-sky-500/35 text-sky-400'
            )}
          >
            <Activity className={cn('w-5 h-5', running && 'animate-pulse')} />
          </div>
          <div>
            <div className="flex flex-wrap items-center gap-2">
              <h2 className="text-[15px] font-black">سینک لحظه‌ای خودکار با برنا (فقط‌خواندنی)</h2>
              <span className={cn('px-2 py-0.5 rounded-full border text-[10.5px] font-extrabold', badgeTone)}>
                {stateLabel}
              </span>
              <span className="px-2 py-0.5 rounded-full bg-emerald-500/10 border border-emerald-500/30 text-emerald-300 text-[10px] font-bold inline-flex items-center gap-1">
                <ShieldCheck className="w-3 h-3" />
                <span>بدون هیچ نوشتنی در برنا</span>
              </span>
            </div>
            <p className="text-[11.5px] text-club-muted mt-0.5">
              هر {faNum(status?.intervalSeconds ?? intervalSec)} ثانیه فقط تغییرات جدید اعضا، اثرانگشت، شهریه، تردد، خروج و کمد را از برنا می‌خواند (Read-Only + ROLLBACK).
            </p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            disabled={busy !== null}
            onClick={() => handleRunNow(false)}
            className="hw-btn-ghost h-9 px-3 text-[11.5px] inline-flex items-center gap-1.5"
          >
            <RefreshCw className={cn('w-3.5 h-3.5', (busy === 'now' || loading) && 'animate-spin')} />
            <span>{busy === 'now' ? 'در حال سینک...' : 'سینک فوری'}</span>
          </button>

          {running ? (
            <button
              type="button"
              disabled={busy !== null}
              onClick={handleStop}
              className="h-9 px-3.5 rounded-xl bg-rose-500/15 border border-rose-500/40 text-rose-300 hover:bg-rose-500/25 text-[11.5px] font-extrabold inline-flex items-center gap-1.5 transition-colors"
            >
              <Pause className="w-3.5 h-3.5" />
              <span>{busy === 'stop' ? 'در حال توقف...' : 'توقف سینک'}</span>
            </button>
          ) : (
            <button
              type="button"
              disabled={busy !== null}
              onClick={handleStart}
              className="hw-btn-primary h-9 px-3.5 text-[11.5px] inline-flex items-center gap-1.5"
            >
              <Play className="w-3.5 h-3.5" />
              <span>{busy === 'start' ? 'در حال شروع...' : 'شروع سینک لحظه‌ای'}</span>
            </button>
          )}
        </div>
      </div>

      {/* Live Telemetry Cards */}
      <div className="grid grid-cols-2 sm:grid-cols-4 gap-2.5 text-center tnum">
        <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
          <div className="text-[10.5px] text-club-muted">منبع متصل</div>
          <div className="font-mono font-bold text-[11.5px] mt-1 truncate" dir="ltr" title={status?.sourceLabel}>
            {status?.sourceLabel || '(تنظیم نشده)'}
          </div>
        </div>
        <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
          <div className="text-[10.5px] text-club-muted">تغییرات همگام‌شده</div>
          <div className="font-black text-[15px] text-club-primary mt-0.5">
            {faNum(status?.totalChangesSynced ?? 0)}
          </div>
        </div>
        <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
          <div className="text-[10.5px] text-club-muted">آخرین بررسی موفق</div>
          <div className="font-black text-[13.5px] mt-0.5">{lastSuccessText}</div>
        </div>
        <div className="rounded-xl bg-club-recessed border border-club-border p-2.5">
          <div className="text-[10.5px] text-club-muted">زمان آخرین چرخه</div>
          <div className="font-black text-[13.5px] mt-0.5">
            {faNum(status?.lastElapsedMs ?? 0)} ms
          </div>
        </div>
      </div>

      {/* Configuration Row */}
      <div className="rounded-xl bg-club-recessed/70 border border-club-border p-3.5 flex flex-col gap-3">
        <div className="flex flex-wrap items-center gap-2">
          <div className="relative flex-1 min-w-[260px]">
            <input
              dir="ltr"
              type={showConn ? 'text' : 'password'}
              autoComplete="off"
              value={connInput}
              onChange={(e) => setConnInput(e.target.value)}
              placeholder={
                status?.hasSourceConnection
                  ? `منبع فعلی ذخیره شده (${status.sourceLabel}) — برای تغییر وارد کنید`
                  : DEFAULT_ISOLATED_HINT
              }
              className="hw-recessed w-full h-9 pl-9 pr-3 rounded-lg font-mono text-[11.5px] text-left outline-none"
            />
            <button
              type="button"
              onClick={() => setShowConn((v) => !v)}
              title={showConn ? 'مخفی کردن رشته اتصال' : 'نمایش رشته اتصال'}
              className="absolute left-2 top-1/2 -translate-y-1/2 text-club-muted hover:text-club-text"
            >
              {showConn ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
            </button>
          </div>
          <label className="inline-flex items-center gap-1.5 text-[11.5px] font-bold text-club-muted shrink-0">
            <span>بازه (ثانیه):</span>
            <input
              type="number"
              min={2}
              max={300}
              value={intervalSec}
              onChange={(e) => setIntervalSec(Math.max(2, Math.min(300, Number(e.target.value) || 5)))}
              className="hw-recessed w-16 h-9 px-2 rounded-lg text-center font-mono text-[12px] outline-none"
            />
          </label>
          <button
            type="button"
            disabled={busy !== null}
            onClick={() => handleSave(false)}
            className="hw-btn-ghost h-9 px-3 text-[11.5px]"
          >
            {busy === 'save' ? 'ذخیره...' : 'ذخیره تنظیمات'}
          </button>
          {status?.hasSourceConnection && (
            <button
              type="button"
              disabled={busy !== null}
              onClick={handleClear}
              title="پاک‌کردن رشته اتصال ذخیره‌شده (DPAPI)"
              className="h-9 px-2.5 rounded-lg border border-rose-500/35 text-rose-300 hover:bg-rose-500/10 inline-flex items-center gap-1 text-[11px]"
            >
              <Trash2 className="w-3.5 h-3.5" />
            </button>
          )}
        </div>

        {/* Entity Toggles */}
        <div className="flex flex-wrap items-center gap-x-4 gap-y-2 text-[11.5px] font-bold text-club-muted">
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncPlans} onChange={(e) => setSyncPlans(e.target.checked)} className="accent-emerald-500" />
            <span>پلن‌ها</span>
          </label>
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncMembers} onChange={(e) => setSyncMembers(e.target.checked)} className="accent-emerald-500" />
            <span>اعضا</span>
          </label>
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncFingerprints} onChange={(e) => setSyncFingerprints(e.target.checked)} className="accent-emerald-500" />
            <span>اثرانگشت ۴۹۸ بایتی</span>
          </label>
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncFees} onChange={(e) => setSyncFees(e.target.checked)} className="accent-emerald-500" />
            <span>شهریه و بدهی</span>
          </label>
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncAttendance} onChange={(e) => setSyncAttendance(e.target.checked)} className="accent-emerald-500" />
            <span>تردد و خروج</span>
          </label>
          <label className="inline-flex items-center gap-1.5 cursor-pointer">
            <input type="checkbox" checked={syncLockers} onChange={(e) => setSyncLockers(e.target.checked)} className="accent-emerald-500" />
            <span>کمدها (آینه دیتابیس)</span>
          </label>

          <button
            type="button"
            disabled={busy !== null}
            onClick={() => handleRunNow(true)}
            className="ms-auto text-[11px] font-bold text-sky-400 hover:text-sky-300 underline-offset-2 hover:underline"
          >
            {busy === 'rescan' ? 'در حال بازخوانی...' : 'بازخوانی کامل (Full Rescan)'}
          </button>
        </div>

        {/* Explicit Guard Confirmation when targeting live Borna */}
        {needsConfirm && (
          <label className="rounded-lg bg-amber-500/10 border border-amber-500/35 p-2.5 flex items-start gap-2 text-[11.5px] text-amber-200 cursor-pointer">
            <input
              type="checkbox"
              checked={confirmLive}
              onChange={(e) => setConfirmLive(e.target.checked)}
              className="mt-0.5 accent-amber-500"
            />
            <span>
              تأیید می‌کنم اتصال به دیتابیس زنده برنا صرفاً <strong>فقط‌خواندنی</strong> (ApplicationIntent=ReadOnly + READ UNCOMMITTED + ROLLBACK) باشد و هیچ داده‌ای در برنا نوشته نشود.
            </span>
          </label>
        )}
      </div>

      {/* Notice / Last Status */}
      {(notice || status?.lastMessage) && (
        <div
          className={cn(
            'rounded-xl border px-3 py-2 text-[11.5px] font-bold flex items-center gap-2',
            notice?.kind === 'err' || (!notice && state === 'error')
              ? 'bg-rose-500/10 border-rose-500/35 text-rose-300'
              : notice?.kind === 'warn' || (!notice && state === 'paused-guard')
                ? 'bg-amber-500/10 border-amber-500/35 text-amber-200'
                : 'bg-emerald-500/10 border-emerald-500/30 text-emerald-300'
          )}
        >
          {notice?.kind === 'err' || (!notice && state === 'error') ? (
            <AlertTriangle className="w-4 h-4 shrink-0" />
          ) : (
            <CheckCircle2 className="w-4 h-4 shrink-0" />
          )}
          <span className="truncate">{notice?.text || status?.lastMessage}</span>
        </div>
      )}

      {/* Recent Sync Events */}
      {status?.recentEvents && status.recentEvents.length > 0 && (
        <div className="rounded-xl border border-club-border bg-club-recessed/50 p-3">
          <div className="text-[11px] font-extrabold text-club-muted mb-2">رویدادهای اخیر همگام‌سازی</div>
          <div className="max-h-36 overflow-y-auto flex flex-col gap-1.5 text-[11px]">
            {status.recentEvents.slice(0, 8).map((ev, i) => (
              <div
                key={`${ev.atUtc}-${i}`}
                className="flex items-center justify-between gap-2 px-2 py-1 rounded bg-black/20"
              >
                <span
                  className={cn(
                    'font-bold truncate',
                    ev.kind === 'error'
                      ? 'text-rose-300'
                      : ev.kind === 'sync'
                        ? 'text-emerald-300'
                        : ev.kind === 'guard'
                          ? 'text-amber-300'
                          : 'text-club-muted'
                  )}
                >
                  {ev.summary}
                </span>
                <span className="font-mono text-[10px] text-club-muted shrink-0">
                  {new Intl.DateTimeFormat('fa-IR', {
                    hour: '2-digit',
                    minute: '2-digit',
                    second: '2-digit',
                    hour12: false,
                  }).format(new Date(ev.atUtc))}
                </span>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};
