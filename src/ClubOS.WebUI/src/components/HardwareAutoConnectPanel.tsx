import React, { useCallback, useEffect, useState } from 'react';
import {
  Zap,
  Stethoscope,
  ShieldCheck,
  ShieldAlert,
  Wifi,
  Network,
  Flame,
  Radio,
  CheckCircle2,
  AlertTriangle,
  XCircle,
  Lock,
  Unlock,
  RefreshCw,
  Terminal,
  Save,
  RotateCcw,
} from 'lucide-react';
import type { HardwareAutoDiagnosticReport } from '../types/clubos';
import { apiGet, apiPost, faNum } from '../api/client';
import { cn } from '../utils/cn';

interface Props {
  onTestBoardRelay: (lockerNum: number) => Promise<void> | void;
  onNotify?: (msg: string) => void;
}

const BOARD_FIRST_LOCKER: Record<string, number> = {
  '192.168.1.201': 1,
  '192.168.1.202': 17,
  '192.168.1.203': 33,
  '192.168.1.204': 45,
  '192.168.1.205': 61,
  '192.168.1.206': 77,
};

export const HardwareAutoConnectPanel: React.FC<Props> = ({ onTestBoardRelay, onNotify }) => {
  const [report, setReport] = useState<HardwareAutoDiagnosticReport | null>(null);
  const [loading, setLoading] = useState(false);
  const [busyAction, setBusyAction] = useState<string | null>(null);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);

  const [selectedNic, setSelectedNic] = useState<string>('auto');
  const [port101, setPort101] = useState<number>(43101);
  const [port102, setPort102] = useState<number>(43102);
  const [boardPort, setBoardPort] = useState<number>(80);
  const [openDurationSec, setOpenDurationSec] = useState<number>(30);
  const [configureFirewall, setConfigureFirewall] = useState<boolean>(true);

  const syncFormFromReport = useCallback((r: HardwareAutoDiagnosticReport) => {
    setReport(r);
    setSelectedNic(r.localBindIp ? r.localBindIp : 'auto');
    setPort101(r.port101 || 43101);
    setPort102(r.port102 || 43102);
    setBoardPort(r.lockerBoardPort || 80);
    setOpenDurationSec(r.openDurationSeconds || 30);
  }, []);

  const loadStatus = useCallback(async () => {
    setLoading(true);
    setErrorMsg(null);
    try {
      const r = await apiGet<HardwareAutoDiagnosticReport>('/api/hardware/auto-setup/status');
      syncFormFromReport(r);
    } catch (e: any) {
      setErrorMsg(e?.message || 'خطا در خواندن وضعیت سخت‌افزار');
    } finally {
      setLoading(false);
    }
  }, [syncFormFromReport]);

  useEffect(() => {
    loadStatus();
  }, [loadStatus]);

  const runAction = async (key: string, fn: () => Promise<void>) => {
    if (busyAction) return;
    setBusyAction(key);
    setErrorMsg(null);
    try {
      await fn();
    } catch (e: any) {
      setErrorMsg(e?.message || 'خطا در اجرای عملیات سخت‌افزاری');
    } finally {
      setBusyAction(null);
    }
  };

  const handleAutoConnect = (mode: 'live' | 'isolated') =>
    runAction(mode === 'live' ? 'connect-live' : 'revert-isolated', async () => {
      const res = await apiPost<HardwareAutoDiagnosticReport>('/api/hardware/auto-setup/apply', {
        mode,
        localBindIp: selectedNic,
        port101,
        port102,
        lockerBoardPort: boardPort,
        openDurationSeconds: openDurationSec,
        configureFirewall: mode === 'live' ? configureFirewall : false,
        elevateFirewall: false,
        persistConfig: true,
        probeDevices: mode === 'live',
        runLoopbackSelfTest: true,
      });
      syncFormFromReport(res);
      onNotify?.(
        mode === 'live'
          ? 'پیکربندی خودکار سخت‌افزار باشگاه اعمال و عیب‌یابی اجرا شد'
          : 'حالت ایزوله امن (Loopback-Only) فعال شد'
      );
    });

  const handleFullDiagnose = () =>
    runAction('diagnose', async () => {
      const res = await apiPost<HardwareAutoDiagnosticReport>('/api/hardware/auto-setup/diagnose', {
        probeDevices: report?.allowNonLoopbackHardware ?? false,
        runLoopbackSelfTest: true,
      });
      syncFormFromReport(res);
      onNotify?.('عیب‌یابی کامل سخت‌افزار و شبکه به‌روزرسانی شد');
    });

  const handleSelfTest = () =>
    runAction('selftest', async () => {
      const res = await apiPost<{ ok: boolean; elapsedMs: number; message: string }>(
        '/api/hardware/auto-setup/selftest',
        { port: port101 }
      );
      onNotify?.(res.message);
      await loadStatus();
    });

  const handleFirewallElevate = () =>
    runAction('firewall', async () => {
      const fw = await apiPost<{ ok?: boolean; message: string }>(
        '/api/hardware/auto-setup/firewall',
        { port101, port102, allowElevation: true }
      );
      onNotify?.(fw.message);
      await loadStatus();
    });

  const isLive = report?.allowNonLoopbackHardware === true;

  return (
    <div className="flex flex-col gap-4">
      {/* Command Header Deck */}
      <div className="hw-panel p-5 flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <div className="flex items-start gap-3.5">
            <div
              className={cn(
                'w-12 h-12 rounded-2xl border flex items-center justify-center shrink-0',
                isLive
                  ? 'bg-emerald-500/15 border-emerald-500/40 text-club-ok'
                  : 'bg-club-secondary/15 border-club-secondary/35 text-club-secondary'
              )}
            >
              {isLive ? <Wifi className="w-6 h-6" /> : <ShieldCheck className="w-6 h-6" />}
            </div>
            <div>
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="text-[16px] font-black tracking-tight">
                  اتصال خودکار و عیب‌یابی سخت‌افزار باشگاه
                </h2>
                <span
                  className={cn(
                    'px-2.5 py-0.5 rounded-full text-[11px] font-extrabold border inline-flex items-center gap-1.5',
                    isLive
                      ? 'bg-emerald-500/15 border-emerald-500/40 text-club-ok'
                      : 'bg-club-secondary/15 border-club-secondary/35 text-club-secondary'
                  )}
                >
                  <span
                    className={cn(
                      'w-1.5 h-1.5 rounded-full',
                      isLive ? 'bg-club-ok animate-pulse' : 'bg-club-secondary'
                    )}
                  />
                  {isLive ? 'LIVE HARDWARE (192.168.1.*)' : 'SAFE LOOPBACK GUARD (127.0.0.1)'}
                </span>
              </div>
              <p className="text-[12px] text-club-muted mt-1 leading-relaxed">
                {report?.overallMessage ||
                  'نرم‌افزار به‌صورت خودکار کارت شبکه کابلی، فایروال ویندوز، سرویس شنود (.۱۰۱ / .۱۰۲) و سلامت ۶ برد کمد را تنظیم و بررسی می‌کند.'}
              </p>
            </div>
          </div>

          {/* Primary 1-Click Actions */}
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-hw-auto-connect
              disabled={!!busyAction || loading}
              onClick={() => handleAutoConnect('live')}
              className="hw-btn-primary h-10 px-4 text-[12.5px] inline-flex items-center gap-2 disabled:opacity-50"
            >
              <Zap className={cn('w-4 h-4', busyAction === 'connect-live' && 'animate-pulse')} />
              <span>
                {busyAction === 'connect-live'
                  ? 'در حال اتصال خودکار...'
                  : 'اتصال خودکار به سخت‌افزار باشگاه'}
              </span>
            </button>

            <button
              type="button"
              data-hw-diagnose
              disabled={!!busyAction || loading}
              onClick={handleFullDiagnose}
              className="hw-btn-ghost h-10 px-3.5 text-[12px] inline-flex items-center gap-1.5 disabled:opacity-50"
            >
              <Stethoscope className={cn('w-4 h-4', busyAction === 'diagnose' && 'animate-spin')} />
              <span>اجرای عیب‌یابی کامل</span>
            </button>

            <button
              type="button"
              data-hw-selftest
              disabled={!!busyAction || loading}
              onClick={handleSelfTest}
              className="hw-btn-ghost h-10 px-3.5 text-[12px] inline-flex items-center gap-1.5 disabled:opacity-50"
            >
              <RefreshCw className={cn('w-3.5 h-3.5', busyAction === 'selftest' && 'animate-spin')} />
              <span>تست داخلی لیسنر</span>
            </button>

            {isLive && (
              <button
                type="button"
                data-hw-revert
                disabled={!!busyAction || loading}
                onClick={() => handleAutoConnect('isolated')}
                className="h-10 px-3.5 rounded-xl border border-amber-500/40 bg-amber-500/10 text-club-warning hover:bg-amber-500/20 text-[12px] font-extrabold inline-flex items-center gap-1.5 transition-colors disabled:opacity-50"
              >
                <RotateCcw className="w-3.5 h-3.5" />
                <span>بازگشت به ایزوله</span>
              </button>
            )}
          </div>
        </div>

        {errorMsg && (
          <div className="rounded-xl border border-rose-500/40 bg-rose-500/10 px-4 py-2.5 text-[12px] font-extrabold text-club-danger flex items-center gap-2">
            <XCircle className="w-4 h-4 shrink-0" />
            <span>{errorMsg}</span>
          </div>
        )}

        {/* Dual-NIC / Dual-Modem / VPN Alerts */}
        {report?.hasDualModemSetup && report.dualModemSummary && (
          <div className="rounded-xl border border-sky-500/35 bg-sky-500/10 px-4 py-2.5 text-[12px] font-bold text-sky-300 flex items-center justify-between gap-3 flex-wrap">
            <div className="flex items-center gap-2">
              <Wifi className="w-4 h-4 text-sky-400 shrink-0" />
              <span>{report.dualModemSummary}</span>
            </div>
            <div className="flex items-center gap-1.5 text-[11px] font-black tnum" dir="ltr">
              <span className="px-2 py-0.5 rounded-full bg-sky-500/15 border border-sky-500/30">
                AI/Internet: {report.internetModemNic || 'Wi-Fi'}
              </span>
              <span className="px-2 py-0.5 rounded-full bg-emerald-500/15 border border-emerald-500/30 text-emerald-300">
                Hardware LAN: {report.hardwareModemNic || 'Ethernet'}
              </span>
            </div>
          </div>
        )}
        {report?.hasDualNicConflict && (
          <div className="rounded-xl border border-rose-500/45 bg-rose-500/10 px-4 py-3 text-[12px] font-bold text-club-danger flex items-start gap-2.5">
            <AlertTriangle className="w-4 h-4 shrink-0 mt-0.5" />
            <span>{report.conflictWarning}</span>
          </div>
        )}
        {report?.hasVpnWarning && report.vpnWarning && (
          <div className="rounded-xl border border-amber-500/40 bg-amber-500/10 px-4 py-2.5 text-[12px] font-bold text-club-warning flex items-start gap-2.5">
            <ShieldAlert className="w-4 h-4 shrink-0 mt-0.5" />
            <span>{report.vpnWarning}</span>
          </div>
        )}
      </div>

      {/* Step-by-Step Self-Diagnostics Pipeline */}
      <div className="hw-panel p-5 flex flex-col gap-3">
        <div className="flex items-center justify-between gap-2">
          <div className="flex items-center gap-2 text-[14.5px] font-black">
            <Stethoscope className="w-4 h-4 text-club-primary" />
            <span>چک‌لیست مراحل اتصال خودکار و عیب‌یابی سیستم</span>
          </div>
          <span className="text-[11.5px] font-bold text-club-muted tnum">
            {report?.databaseSummary ? faNum(report.databaseSummary) : 'در حال بررسی...'}
          </span>
        </div>

        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-5 gap-2.5">
          {(report?.steps || []).map((st) => {
            const isOk = st.status === 'ok';
            const isWarn = st.status === 'warn';
            const isErr = st.status === 'err';
            return (
              <div
                key={st.id}
                className={cn(
                  'rounded-xl border p-3.5 flex flex-col justify-between gap-2.5',
                  isOk
                    ? 'border-emerald-500/35 bg-emerald-500/8'
                    : isWarn
                    ? 'border-amber-500/40 bg-amber-500/8'
                    : isErr
                    ? 'border-rose-500/45 bg-rose-500/10'
                    : 'border-club-border bg-club-recessed'
                )}
              >
                <div className="flex items-start justify-between gap-2">
                  <div className="text-[12.5px] font-black leading-snug">{st.title}</div>
                  {isOk ? (
                    <CheckCircle2 className="w-4 h-4 text-club-ok shrink-0" />
                  ) : isWarn ? (
                    <AlertTriangle className="w-4 h-4 text-club-warning shrink-0" />
                  ) : isErr ? (
                    <XCircle className="w-4 h-4 text-club-danger shrink-0" />
                  ) : (
                    <Lock className="w-4 h-4 text-club-secondary shrink-0" />
                  )}
                </div>

                <div className="text-[11px] text-club-text/90 leading-relaxed tnum">{st.detail}</div>

                {st.actionHint && (
                  <div className="text-[10.5px] text-club-muted border-t border-club-border/70 pt-2 leading-relaxed">
                    {st.actionHint}
                  </div>
                )}

                {st.id === 'firewall' && report?.firewall.elevationNeeded && (
                  <button
                    type="button"
                    onClick={handleFirewallElevate}
                    disabled={!!busyAction}
                    className="mt-1 px-2.5 py-1.5 rounded-lg bg-amber-500/20 border border-amber-500/40 text-club-warning text-[11px] font-extrabold inline-flex items-center justify-center gap-1.5 hover:bg-amber-500/30 transition-colors"
                  >
                    <Flame className="w-3.5 h-3.5" />
                    <span>تنظیم خودکار فایروال (مجوز ادمین)</span>
                  </button>
                )}
              </div>
            );
          })}
        </div>
      </div>

      {/* Network Binding & Terminal Port Overrides */}
      <div className="hw-panel p-5 flex flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div className="flex items-center gap-2 text-[14.5px] font-black">
            <Network className="w-4 h-4 text-club-secondary" />
            <span>تنظیم کارت شبکه خروجی (Dual-NIC) و پورت‌ها</span>
          </div>
          <span dir="ltr" className="text-[10.5px] font-mono text-club-muted truncate max-w-full">
            {report?.configFilePath || 'appsettings.Local.json'}
          </span>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-5 gap-3">
          <div className="sm:col-span-2 flex flex-col gap-1.5">
            <label className="text-[11.5px] font-extrabold text-club-muted">
              کارت شبکه اتصال به کمدها و ترمینال‌ها
            </label>
            <select
              value={selectedNic}
              onChange={(e) => setSelectedNic(e.target.value)}
              dir="rtl"
              className="hw-recessed h-10 px-3 rounded-xl text-[12px] font-bold border border-club-border outline-none focus:border-club-primary tnum"
            >
              <option value="auto">
                خودکار • پیشنهاد سیستم: {report?.recommendedLocalBindIp || 'تشخیص خودکار'}
              </option>
              {(report?.nics || []).map((n, i) => (
                <option key={i} value={n.ipAddress}>
                  {n.ipAddress} — {n.name}
                  {n.isWiredEthernet ? ' (کابلی Ethernet)' : n.isVirtualOrVpn ? ' (VPN / مجازی)' : ' (وای‌فای Wi-Fi)'}
                </option>
              ))}
            </select>
          </div>

          <div className="flex flex-col gap-1.5">
            <label className="text-[11.5px] font-extrabold text-club-muted">پورت ترمینال ورودی (.۱۰۱)</label>
            <input
              type="number"
              dir="ltr"
              value={port101}
              onChange={(e) => setPort101(Number(e.target.value) || 43101)}
              className="hw-recessed h-10 px-3 rounded-xl text-[12.5px] font-mono border border-club-border outline-none focus:border-club-primary tnum"
            />
          </div>

          <div className="flex flex-col gap-1.5">
            <label className="text-[11.5px] font-extrabold text-club-muted">پورت ترمینال کمد (.۱۰۲)</label>
            <input
              type="number"
              dir="ltr"
              value={port102}
              onChange={(e) => setPort102(Number(e.target.value) || 43102)}
              className="hw-recessed h-10 px-3 rounded-xl text-[12.5px] font-mono border border-club-border outline-none focus:border-club-primary tnum"
            />
          </div>

          <div className="flex flex-col gap-1.5">
            <label className="text-[11.5px] font-extrabold text-club-muted">پورت برد کمد / زمان قفل (ثانیه)</label>
            <div className="grid grid-cols-2 gap-2">
              <input
                type="number"
                dir="ltr"
                value={boardPort}
                onChange={(e) => setBoardPort(Number(e.target.value) || 80)}
                title="پورت TCP برد کمد"
                className="hw-recessed h-10 px-2.5 rounded-xl text-[12px] font-mono border border-club-border outline-none focus:border-club-primary tnum"
              />
              <input
                type="number"
                dir="ltr"
                value={openDurationSec}
                onChange={(e) => setOpenDurationSec(Number(e.target.value) || 30)}
                title="مدت بازماندن قفل (ثانیه)"
                className="hw-recessed h-10 px-2.5 rounded-xl text-[12px] font-mono border border-club-border outline-none focus:border-club-primary tnum"
              />
            </div>
          </div>
        </div>

        <div className="flex flex-wrap items-center justify-between gap-3 pt-1">
          <label className="inline-flex items-center gap-2 text-[12px] font-bold cursor-pointer select-none">
            <input
              type="checkbox"
              checked={configureFirewall}
              onChange={(e) => setConfigureFirewall(e.target.checked)}
              className="w-4 h-4 accent-emerald-500 rounded"
            />
            <span>ایجاد خودکار قانون فایروال ویندوز برای پورت‌های ترمینال هنگام اتصال</span>
          </label>

          <button
            type="button"
            disabled={!!busyAction}
            onClick={() => handleAutoConnect(isLive ? 'live' : 'isolated')}
            className="hw-btn-ghost h-9 px-4 text-[12px] inline-flex items-center gap-2"
          >
            <Save className="w-3.5 h-3.5" />
            <span>ذخیره و اعمال تنظیمات فعلی ({isLive ? 'Live' : 'ایزوله'})</span>
          </button>
        </div>
      </div>

      {/* 8-Device Matrix + Live Scan Stream */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-4">
        <div className="lg:col-span-8 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-[14.5px] font-black">
              <Radio className="w-4 h-4 text-club-primary" />
              <span>ماتریس عیب‌یابی ۸ سخت‌افزار باشگاه (۶ برد کمد + ۲ ترمینال)</span>
            </div>
            <span className="text-[11px] font-bold text-club-muted tnum">
              {faNum((report?.devices || []).filter((d) => d.tcpPortOpen || d.pingSucceeded).length)} از{' '}
              {faNum((report?.devices || []).length)} آنلاین
            </span>
          </div>

          <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
            {(report?.devices || []).map((dev) => {
              const firstLocker = BOARD_FIRST_LOCKER[dev.ipAddress];
              return (
                <div
                  key={`${dev.ipAddress}-${dev.name}`}
                  className={cn(
                    'rounded-xl border p-3 flex flex-col justify-between gap-2',
                    dev.blockedByLoopbackGuard
                      ? 'border-club-border bg-club-recessed'
                      : dev.tcpPortOpen
                      ? 'border-emerald-500/35 bg-emerald-500/8'
                      : dev.pingSucceeded
                      ? 'border-amber-500/40 bg-amber-500/8'
                      : 'border-rose-500/40 bg-rose-500/8'
                  )}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="font-black text-[12.5px] truncate">{dev.name}</div>
                      <div dir="ltr" className="text-[11px] font-mono text-club-muted text-left mt-0.5">
                        {dev.ipAddress}:{dev.tcpPort}
                        {dev.pingMs !== null ? ` • ping ${dev.pingMs}ms` : ''}
                      </div>
                    </div>
                    {firstLocker && (
                      <button
                        type="button"
                        onClick={() => onTestBoardRelay(firstLocker)}
                        className="px-2.5 py-1 rounded-lg bg-club-surface2 border border-club-border hover:border-club-primary text-[10.5px] font-extrabold inline-flex items-center gap-1 shrink-0"
                      >
                        <Unlock className="w-3 h-3" />
                        <span>تست کمد {faNum(firstLocker)}</span>
                      </button>
                    )}
                  </div>

                  <div className="text-[11px] font-bold tnum">{dev.statusSummary}</div>
                  {dev.remediationHint && (
                    <div className="text-[10.5px] text-club-muted leading-relaxed">
                      {dev.remediationHint}
                    </div>
                  )}
                </div>
              );
            })}
          </div>
        </div>

        {/* Live Listener & Recent Biometric Scan Traffic */}
        <div className="lg:col-span-4 hw-panel p-5 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 text-[14px] font-black">
              <Terminal className="w-4 h-4 text-club-secondary" />
              <span>لاگ زنده اسکنرهای ورودی</span>
            </div>
            <span
              className={cn(
                'px-2 py-0.5 rounded-full text-[10.5px] font-extrabold border',
                report?.listenerRunning
                  ? 'bg-emerald-500/15 border-emerald-500/35 text-club-ok'
                  : 'bg-rose-500/15 border-rose-500/35 text-club-danger'
              )}
            >
              {report?.listenerRunning ? 'فعال' : 'متوقف'}
            </span>
          </div>

          <div dir="ltr" className="rounded-xl hw-recessed p-3 font-mono text-[11px] text-left space-y-1">
            <div className="text-club-ok font-bold">
              Bind: {report?.listenerBoundAddress || '127.0.0.1 (43101, 43102)'}
            </div>
            {report?.listenerLastError && (
              <div className="text-club-danger">Error: {report.listenerLastError}</div>
            )}
          </div>

          <div className="flex-1 rounded-xl hw-recessed p-3 flex flex-col gap-1.5 max-h-64 overflow-y-auto text-[11px]">
            {(report?.recentScans || []).length === 0 ? (
              <div className="text-club-muted text-center py-6 leading-relaxed">
                هنوز اسکن زنده‌ای از ترمینال‌های .۱۰۱ یا .۱۰۲ دریافت نشده است.
              </div>
            ) : (
              report!.recentScans.map((sc, idx) => (
                <div
                  key={idx}
                  className={cn(
                    'rounded-lg px-2.5 py-1.5 border text-[11px]',
                    sc.allowed
                      ? 'border-emerald-500/30 bg-emerald-500/8'
                      : 'border-rose-500/30 bg-rose-500/8'
                  )}
                >
                  <div className="flex items-center justify-between font-bold">
                    <span>{sc.deviceName}</span>
                    <span dir="ltr" className="font-mono text-[10px] text-club-muted">
                      {sc.remoteIp}:{sc.listenPort}
                    </span>
                  </div>
                  <div className="text-club-muted mt-0.5">{sc.summary}</div>
                </div>
              ))
            )}
          </div>
        </div>
      </div>
    </div>
  );
};
