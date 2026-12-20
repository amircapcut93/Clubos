import React, { useCallback, useEffect, useState } from 'react';
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Database,
  PlugZap,
  RefreshCw,
  RotateCcw,
  ShieldAlert,
  ShieldCheck,
  X,
  XCircle,
} from 'lucide-react';
import type { LiveTestConnectResponse, LiveTestStatus } from '../types/clubos';
import { connectLiveTest, disconnectLiveTest, faNum, fetchLiveTestStatus } from '../api/client';
import { cn } from '../utils/cn';

interface LiveTestControlProps {
  onNotify?: (msg: string, kind?: 'ok' | 'err') => void;
  onRefresh?: () => void;
}

export const LiveTestControl: React.FC<LiveTestControlProps> = ({ onNotify, onRefresh }) => {
  const [open, setOpen] = useState(false);
  const [status, setStatus] = useState<LiveTestStatus | null>(null);
  const [loading, setLoading] = useState(false);
  const [busy, setBusy] = useState<'connect' | 'disconnect' | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [lastResponse, setLastResponse] = useState<LiveTestConnectResponse | null>(null);

  const [connectHardware, setConnectHardware] = useState(true);
  const [testBornaReadOnly, setTestBornaReadOnly] = useState(true);
  const [configureFirewall, setConfigureFirewall] = useState(true);
  const [persistLocalConfig, setPersistLocalConfig] = useState(false);
  const [bornaConnectionString, setBornaConnectionString] = useState('');
  const [confirmLiveTest, setConfirmLiveTest] = useState(false);

  const loadStatus = useCallback(async () => {
    setLoading(true);
    setErrorMsg(null);
    try {
      const s = await fetchLiveTestStatus();
      setStatus(s);
    } catch (e: any) {
      setErrorMsg(e?.message || 'خطا در دریافت وضعیت اتصال زنده');
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadStatus();
  }, [loadStatus]);

  useEffect(() => {
    if (open) {
      loadStatus();
      setConfirmLiveTest(false);
    }
  }, [open, loadStatus]);

  const handleConnect = async () => {
    if (!confirmLiveTest || busy || (!connectHardware && !testBornaReadOnly)) return;
    setBusy('connect');
    setErrorMsg(null);
    try {
      const res = await connectLiveTest({
        confirmLiveTest: true,
        connectHardware,
        testBornaReadOnly,
        configureFirewall,
        persistLocalConfig,
        localBindIp: 'auto',
        bornaConnectionString: bornaConnectionString.trim() || undefined,
      });
      setLastResponse(res);
      onNotify?.(res.message || 'تست اتصال زنده انجام شد', res.ok ? 'ok' : 'err');
      await loadStatus();
      onRefresh?.();
    } catch (e: any) {
      const msg = e?.message || 'خطا در اجرای تست اتصال زنده';
      setErrorMsg(msg);
      onNotify?.(msg, 'err');
    } finally {
      setBusy(null);
    }
  };

  const handleDisconnect = async () => {
    if (busy) return;
    setBusy('disconnect');
    setErrorMsg(null);
    try {
      const res = await disconnectLiveTest(persistLocalConfig);
      setLastResponse(null);
      setConfirmLiveTest(false);
      onNotify?.(res.message || 'به حالت ایزوله امن برگشت', 'ok');
      await loadStatus();
      onRefresh?.();
    } catch (e: any) {
      const msg = e?.message || 'خطا در بازگشت به حالت ایزوله';
      setErrorMsg(msg);
      onNotify?.(msg, 'err');
    } finally {
      setBusy(null);
    }
  };

  const isLive = status?.hardwareLiveEnabled === true;

  const checklist = [
    {
      id: 'core',
      label: 'ارتباط با هسته محلی ClubOS (127.0.0.1:43880)',
      ok: Boolean(status?.ok),
      detail: status?.ok ? 'هسته پاسخ‌گو است' : 'وضعیت هسته نامشخص یا در حال خواندن',
    },
    {
      id: 'borna-ro',
      label: 'مسدود بودن نوشتن روی دیتابیس زنده برنا (فقط‌خواندنی)',
      ok: Boolean(status?.bornaReadOnlyEnforced && (status?.safety?.writeToBornaBlocked ?? false)),
      detail: 'فقط کوئری SELECT/خواندن مجاز است',
    },
    {
      id: 'isolated-db',
      label: 'قفل ایمنی دیتابیس تولیدی ClubOS',
      ok: status?.safety ? !(status.safety.allowProductionInstance ?? false) : false,
      detail: status?.safety?.expectedIsolatedInstance
        ? `نمونه ایزوله: ${status.safety.expectedIsolatedInstance}`
        : 'بررسی نمونه ایزوله',
    },
    {
      id: 'buzzer-safe',
      label: 'غیرفعال بودن فریم‌های فرضی بوق ترمینال',
      ok: status ? !status.useCustomBuzzerFrames : false,
      detail: 'UseCustomBuzzerFrames=false تا تأیید دیتاشیت واقعی',
    },
    {
      id: 'borna-cfg',
      label: 'پیکربندی رشته اتصال برنا برای تست خواندن',
      ok: Boolean(status?.bornaConnectionConfigured || bornaConnectionString.trim()),
      warn: !status?.bornaConnectionConfigured && !bornaConnectionString.trim(),
      detail: status?.bornaConnectionConfigured
        ? status.bornaTargetLabel || 'در تنظیمات محلی ثبت شده است'
        : 'می‌توانید پایین همین پنجره مقدار موقت وارد کنید',
    },
  ];

  const bornaResult = lastResponse?.borna ?? status?.lastBornaProbe ?? null;

  return (
    <>
      <button
        type="button"
        data-live-test-trigger
        onClick={() => setOpen(true)}
        className={cn(
          'inline-flex items-center gap-1.5 h-9 px-3 rounded-xl border text-[11.5px] font-extrabold transition-colors shrink-0',
          isLive
            ? 'bg-emerald-500/15 border-emerald-500/45 text-club-ok hover:bg-emerald-500/25'
            : 'bg-amber-500/10 border-amber-500/35 text-amber-300 hover:bg-amber-500/20'
        )}
        title="تست اتصال به دستگاه‌های زنده و دیتابیس زنده برنا (فقط‌خواندنی)"
      >
        <span
          className={cn(
            'w-2 h-2 rounded-full',
            isLive ? 'bg-emerald-400 animate-pulse shadow-[0_0_8px_#34d399]' : 'bg-amber-400'
          )}
        />
        <PlugZap className="w-3.5 h-3.5" />
        <span className="hidden md:inline">{isLive ? 'تست زنده فعال' : 'اتصال زنده (تست)'}</span>
      </button>

      {open && (
        <div
          className="fixed inset-0 z-50 bg-black/65 backdrop-blur-sm flex items-center justify-center p-4"
          onMouseDown={(e) => {
            if (e.target === e.currentTarget && !busy) setOpen(false);
          }}
        >
          <div
            dir="rtl"
            data-live-test-modal
            className="w-full max-w-2xl hw-panel border border-club-borderStrong shadow-2xl overflow-hidden flex flex-col max-h-[90vh]"
          >
            {/* Header */}
            <div className="px-5 py-4 border-b border-club-border flex items-center justify-between gap-3 bg-club-recessed/60">
              <div className="flex items-center gap-3">
                <div
                  className={cn(
                    'w-10 h-10 rounded-xl border flex items-center justify-center',
                    isLive
                      ? 'bg-emerald-500/15 border-emerald-500/40 text-club-ok'
                      : 'bg-amber-500/15 border-amber-500/40 text-amber-300'
                  )}
                >
                  {isLive ? <Activity className="w-5 h-5" /> : <ShieldAlert className="w-5 h-5" />}
                </div>
                <div>
                  <h3 className="text-[15px] font-black">
                    دکمه تست اتصال به دستگاه‌های زنده و دیتابیس برنا
                  </h3>
                  <p className="text-[11.5px] text-club-muted mt-0.5">
                    حالت فعلی: {isLive ? 'تست زنده سخت‌افزار فعال' : 'ایزوله امن (Loopback-Only)'}
                    {' • '}برنا: همیشه فقط‌خواندنی
                  </p>
                </div>
              </div>

              <div className="flex items-center gap-1.5">
                <button
                  type="button"
                  onClick={loadStatus}
                  disabled={loading || !!busy}
                  className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border hover:border-club-primary flex items-center justify-center"
                  title="به‌روزرسانی وضعیت"
                >
                  <RefreshCw className={cn('w-3.5 h-3.5', loading && 'animate-spin')} />
                </button>
                <button
                  type="button"
                  onClick={() => !busy && setOpen(false)}
                  className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border hover:border-rose-500/60 flex items-center justify-center"
                  aria-label="بستن"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>
            </div>

            {/* Body */}
            <div className="p-5 overflow-y-auto flex flex-col gap-4">
              {errorMsg && (
                <div className="rounded-xl border border-rose-500/40 bg-rose-500/10 px-3.5 py-2.5 text-[12px] font-bold text-club-danger flex items-center gap-2">
                  <XCircle className="w-4 h-4 shrink-0" />
                  <span>{errorMsg}</span>
                </div>
              )}

              {/* Pre-flight Safety Checklist */}
              <div className="rounded-xl border border-club-border bg-club-recessed/70 p-3.5 flex flex-col gap-2">
                <div className="flex items-center gap-2 text-[12.5px] font-black">
                  <ShieldCheck className="w-4 h-4 text-club-primary" />
                  <span>چک‌لیست امنیتی پیش‌استقرار (Pre-flight Checklist)</span>
                </div>
                <div className="flex flex-col gap-1.5 mt-1">
                  {checklist.map((item) => (
                    <div
                      key={item.id}
                      data-preflight-item={item.id}
                      className="flex items-start justify-between gap-3 rounded-lg bg-club-surface/70 border border-club-border/70 px-3 py-2 text-[11.5px]"
                    >
                      <div className="flex items-start gap-2">
                        {item.ok ? (
                          <CheckCircle2 className="w-4 h-4 text-club-ok shrink-0 mt-0.5" />
                        ) : item.warn ? (
                          <AlertTriangle className="w-4 h-4 text-amber-400 shrink-0 mt-0.5" />
                        ) : (
                          <XCircle className="w-4 h-4 text-club-danger shrink-0 mt-0.5" />
                        )}
                        <div>
                          <div className="font-bold">{item.label}</div>
                          <div className="text-[10.5px] text-club-muted mt-0.5">{item.detail}</div>
                        </div>
                      </div>
                    </div>
                  ))}
                </div>
              </div>

              {/* Options */}
              <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 text-[12px]">
                <label className="flex items-center gap-2 rounded-xl border border-club-border bg-club-surface/60 px-3 py-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    checked={connectHardware}
                    onChange={(e) => setConnectHardware(e.target.checked)}
                    className="w-4 h-4 accent-emerald-500"
                  />
                  <span className="font-bold">اتصال به سخت‌افزار (.101/.102 و .201-.206)</span>
                </label>

                <label className="flex items-center gap-2 rounded-xl border border-club-border bg-club-surface/60 px-3 py-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    checked={testBornaReadOnly}
                    onChange={(e) => setTestBornaReadOnly(e.target.checked)}
                    className="w-4 h-4 accent-sky-500"
                  />
                  <span className="font-bold">تست فقط‌خواندنی دیتابیس زنده برنا</span>
                </label>

                <label className="flex items-center gap-2 rounded-xl border border-club-border bg-club-surface/60 px-3 py-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    checked={configureFirewall}
                    onChange={(e) => setConfigureFirewall(e.target.checked)}
                    className="w-4 h-4 accent-emerald-500"
                  />
                  <span className="font-bold">بررسی قانون فایروال پورت‌های ۴۳۱۰۱/۴۳۱۰۲</span>
                </label>

                <label className="flex items-center gap-2 rounded-xl border border-club-border bg-club-surface/60 px-3 py-2.5 cursor-pointer select-none">
                  <input
                    type="checkbox"
                    checked={persistLocalConfig}
                    onChange={(e) => setPersistLocalConfig(e.target.checked)}
                    className="w-4 h-4 accent-amber-500"
                  />
                  <span className="font-bold">ذخیره در appsettings.Local.json (پیش‌فرض خاموش)</span>
                </label>
              </div>

              {testBornaReadOnly && !status?.bornaConnectionConfigured && (
                <div className="flex flex-col gap-1.5">
                  <label className="text-[11.5px] font-bold text-club-muted flex items-center gap-1.5">
                    <Database className="w-3.5 h-3.5" />
                    <span>رشته اتصال موقت برنا (اختیاری؛ فقط در حافظه همین درخواست ارسال می‌شود)</span>
                  </label>
                  <input
                    type="password"
                    dir="ltr"
                    value={bornaConnectionString}
                    onChange={(e) => setBornaConnectionString(e.target.value)}
                    placeholder="Server=...;Database=club;..."
                    className="hw-recessed h-9 px-3 rounded-xl border border-club-border text-[11.5px] font-mono outline-none focus:border-club-primary"
                  />
                </div>
              )}

              {/* Explicit Confirmation Gate */}
              <label className="flex items-start gap-2.5 rounded-xl border border-amber-500/40 bg-amber-500/10 px-3.5 py-2.5 cursor-pointer select-none text-[12px]">
                <input
                  type="checkbox"
                  data-live-test-confirm
                  checked={confirmLiveTest}
                  onChange={(e) => setConfirmLiveTest(e.target.checked)}
                  className="w-4 h-4 accent-amber-500 mt-0.5 shrink-0"
                />
                <span className="font-bold text-amber-200 leading-relaxed">
                  تأیید می‌کنم این درخواست فقط برای تست اتصال زنده به سخت‌افزار و خواندن فقط‌خواندنی دیتابیس برنا است.
                </span>
              </label>

              {/* Result Summary */}
              {(lastResponse || bornaResult) && (
                <div className="rounded-xl border border-club-border bg-club-recessed/70 p-3.5 flex flex-col gap-2 text-[11.5px]">
                  <div className="font-black text-[12px]">آخرین نتیجه تست:</div>
                  {lastResponse?.message && (
                    <div
                      className={cn(
                        'font-bold',
                        lastResponse.ok ? 'text-club-ok' : 'text-amber-300'
                      )}
                    >
                      {lastResponse.message}
                    </div>
                  )}
                  {lastResponse?.hardware && (
                    <div className="text-club-muted tnum">
                      سخت‌افزار: {lastResponse.hardware.listenerRunning ? 'لیسنر فعال' : 'لیسنر متوقف'} •{' '}
                      کارت شبکه: {lastResponse.hardware.localBindIp || '—'} • آنلاین:{' '}
                      {faNum(
                        (lastResponse.hardware.devices || []).filter(
                          (d) => d.tcpPortOpen || d.pingSucceeded
                        ).length
                      )}{' '}
                      از {faNum((lastResponse.hardware.devices || []).length)}
                    </div>
                  )}
                  {bornaResult && (
                    <div className={cn('tnum', bornaResult.ok ? 'text-club-ok' : 'text-club-danger')}>
                      برنا: {bornaResult.message || bornaResult.error || (bornaResult.ok ? 'متصل' : 'خطا')}
                      {typeof bornaResult.membersCount === 'number' &&
                        ` • اعضا: ${faNum(bornaResult.membersCount)}`}
                      {typeof bornaResult.fingerprintsCount === 'number' &&
                        ` • اثرانگشت: ${faNum(bornaResult.fingerprintsCount)}`}
                    </div>
                  )}
                </div>
              )}
            </div>

            {/* Footer */}
            <div className="px-5 py-3.5 border-t border-club-border bg-club-recessed/50 flex flex-wrap items-center justify-between gap-2">
              <button
                type="button"
                data-live-test-disconnect
                disabled={!!busy}
                onClick={handleDisconnect}
                className="h-9 px-3.5 rounded-xl border border-rose-500/40 bg-rose-500/10 hover:bg-rose-500/20 text-club-danger text-[12px] font-extrabold inline-flex items-center gap-1.5 disabled:opacity-50"
              >
                <RotateCcw className={cn('w-3.5 h-3.5', busy === 'disconnect' && 'animate-spin')} />
                <span>{busy === 'disconnect' ? 'در حال بازگشت...' : 'بازگشت به حالت ایزوله'}</span>
              </button>

              <button
                type="button"
                data-live-test-connect
                disabled={!confirmLiveTest || !!busy || (!connectHardware && !testBornaReadOnly)}
                onClick={handleConnect}
                className="hw-btn-primary h-9 px-4 text-[12px] inline-flex items-center gap-2 disabled:opacity-45"
              >
                <PlugZap className={cn('w-4 h-4', busy === 'connect' && 'animate-pulse')} />
                <span>{busy === 'connect' ? 'در حال تست اتصال...' : 'شروع تست اتصال زنده'}</span>
              </button>
            </div>
          </div>
        </div>
      )}
    </>
  );
};
