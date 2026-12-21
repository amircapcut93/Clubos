import React, { useEffect, useState } from 'react';
import {
  ShieldCheck,
  Radio,
  Cpu,
  Fingerprint,
  Terminal,
  Network,
  AlertTriangle,
  RefreshCw,
  Zap,
} from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { apiGet, faNum } from '../api/client';
import { BridgeBiometricsPanel } from '../components/BridgeBiometricsPanel';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  onTestBoardRelay: (lockerNum: number) => void;
  onOpenAutoConnect?: () => void;
}

interface HardwareDiagnosticsDto {
  allowNonLoopbackHardware: boolean;
  configuredLocalBindIp: string;
  hasDualNicConflict: boolean;
  conflictWarning: string;
  nics: {
    name: string;
    interfaceType: string;
    ipAddress: string;
    subnetMask: string;
    isClubSubnet: boolean;
  }[];
  terminalListener: {
    isListening: boolean;
    boundAddress: string;
    port101: number;
    port102: number;
    lastError: string;
  };
  boards: {
    boardIp: string;
    reachable: boolean;
    roundtripMs: number | null;
    packetLossPercent: number;
  }[];
}

export const DevicesPage: React.FC<Props> = ({ data, onTestBoardRelay, onOpenAutoConnect }) => {
  const [diag, setDiag] = useState<HardwareDiagnosticsDto | null>(null);
  const [loadingDiag, setLoadingDiag] = useState(false);

  const loadDiagnostics = () => {
    setLoadingDiag(true);
    apiGet<HardwareDiagnosticsDto>('/api/hardware/diagnostics')
      .then(setDiag)
      .catch(() => {})
      .finally(() => setLoadingDiag(false));
  };

  useEffect(() => {
    loadDiagnostics();
  }, []);

  const isLive = diag?.allowNonLoopbackHardware === true;

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header & Legend */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <Cpu className="w-5 h-5 text-club-primary" />
            <span>شماتیک سخت‌افزار، ۶ برد کمد و ترمینال‌های ورودی</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            نظارت لحظه‌ای بر ۸۴ رله وای‌فای (.۲۰۱ تا .۲۰۶)، ترمینال‌های .۱۰۱ و .۱۰۲ و پایش کارت شبکه Dual-NIC
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-1.5 text-[11px] font-extrabold">
          {onOpenAutoConnect && (
            <button
              type="button"
              onClick={onOpenAutoConnect}
              className="hw-btn-primary px-3.5 py-1.5 text-[11.5px] inline-flex items-center gap-1.5 ml-1"
            >
              <Zap className="w-3.5 h-3.5" />
              <span>اتصال خودکار و عیب‌یابی در تنظیمات</span>
            </button>
          )}
          <button
            type="button"
            onClick={loadDiagnostics}
            disabled={loadingDiag}
            className="hw-btn-ghost px-3 py-1.5 text-[11px] inline-flex items-center gap-1.5 ml-2"
          >
            <RefreshCw className={cn('w-3.5 h-3.5', loadingDiag && 'animate-spin')} />
            <span>تست شبکه و دستگاه‌ها</span>
          </button>
          <span className="px-2.5 py-1 rounded-lg bg-emerald-500/12 text-emerald-400 border border-emerald-500/30">
            سبز: آزاد
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-rose-500/12 text-rose-400 border border-rose-500/30">
            قرمز: پر / معوق
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-amber-500/12 text-amber-400 border border-amber-500/30">
            کهربایی: رزروی
          </span>
          <span className="px-2.5 py-1 rounded-lg bg-zinc-500/15 text-zinc-400 border border-zinc-500/30">
            خاکستری: غیرفعال
          </span>
        </div>
      </div>

      {/* Hardware Safety Mode Banner */}
      <div
        className={cn(
          'rounded-xl border px-4 py-3 flex flex-wrap items-center justify-between gap-3',
          isLive
            ? 'bg-amber-500/10 border-amber-500/40 text-club-warning'
            : 'bg-emerald-500/10 border-emerald-500/35 text-club-ok'
        )}
      >
        <div className="flex items-center gap-2.5 text-[12px] font-extrabold">
          <ShieldCheck className="w-4 h-4 shrink-0" />
          <span>
            {isLive
              ? 'حالت سخت‌افزار زنده باشگاه (Live Hardware) فعال است: بسته‌ها به بردهای واقعی 192.168.1.* ارسال می‌شوند.'
              : 'حالت ایزوله ایمنی (Loopback-Only Guard) فعال است: هیچ بسته شبکه‌ای به تجهیزات زنده باشگاه (192.168.1.*) ارسال نمی‌شود. برای اتصال واقعی، دکمه «اتصال خودکار و عیب‌یابی در تنظیمات» را بزنید.'}
          </span>
        </div>
        <span
          dir="ltr"
          className="px-2.5 py-1 rounded-lg bg-club-recessed border border-current/30 font-mono text-[11px] font-bold"
        >
          {isLive ? 'LIVE: 192.168.1.*' : 'SAFE TARGET: 127.0.0.1 ONLY'}
        </span>
      </div>

      {/* Dual-NIC Conflict Warning */}
      {diag?.hasDualNicConflict && (
        <div className="rounded-xl bg-rose-500/12 border border-rose-500/40 px-4 py-3 flex items-center gap-2.5 text-[12px] font-extrabold text-rose-300">
          <AlertTriangle className="w-4 h-4 shrink-0 text-rose-400" />
          <span>{diag.conflictWarning}</span>
        </div>
      )}

      {/* 6 Schematic Wi-Fi Relay Board Cards */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3.5">
        {REAL_BOARDS.map((board) => {
          const slice = data.lockers.filter(
            (l) => l.number >= board.start && l.number <= board.end
          );
          const active = slice.filter(
            (l) => l.status === 'Occupied' || l.status === 'Overdue'
          ).length;
          const bDiag = diag?.boards?.find((b) => b.boardIp === board.ip);
          const reachable = bDiag?.reachable ?? false;

          return (
            <div key={board.id} className="hw-panel p-4 flex flex-col gap-3">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <div className="font-black text-[14px] flex items-center gap-2 tnum">
                    <span>{board.name}</span>
                    <span className="text-[11px] font-bold text-club-muted">
                      (شماره {faNum(board.start)} تا {faNum(board.end)} • {faNum(board.count)} کانال)
                    </span>
                  </div>
                  <div
                    dir="ltr"
                    className="text-[11px] text-club-muted font-mono mt-1 flex items-center gap-2"
                  >
                    <span>
                      {board.ip}:{board.port}
                    </span>
                    <span>•</span>
                    <span className="text-club-primary font-bold">
                      {active}/{board.count} ACTIVE
                    </span>
                  </div>
                </div>
                <span
                  className={cn(
                    'px-2.5 py-0.5 rounded-full text-[10.5px] font-extrabold border inline-flex items-center gap-1.5',
                    reachable
                      ? 'bg-emerald-500/15 text-emerald-400 border-emerald-500/30'
                      : 'bg-sky-500/15 text-sky-400 border-sky-500/30'
                  )}
                >
                  <span
                    className={cn(
                      'w-1.5 h-1.5 rounded-full',
                      reachable ? 'bg-emerald-400 animate-pulse' : 'bg-sky-400'
                    )}
                  />
                  {reachable
                    ? `متصل (${faNum(bDiag?.roundtripMs ?? 0)}ms)`
                    : isLive
                    ? 'عدم پاسخ'
                    : 'آماده (ایزوله)'}
                </span>
              </div>

              {/* Schematic PCB Relay Channel Array */}
              <div className="hw-recessed rounded-xl p-3 flex flex-col gap-2">
                <div className="flex items-center justify-between text-[10px] font-mono text-club-muted" dir="ltr">
                  <span>RELAY_BANK_{board.id}</span>
                  <span>TCP/80 • 1500ms</span>
                </div>
                <div className="grid grid-cols-8 gap-1.5">
                  {slice.map((l) => {
                    const color =
                      l.status === 'Occupied' || l.status === 'Overdue'
                        ? 'bg-rose-500 shadow-[0_0_8px_rgba(244,63,94,0.65)]'
                        : l.status === 'Reserved'
                        ? 'bg-amber-400 shadow-[0_0_8px_rgba(251,191,36,0.55)]'
                        : l.status === 'Disabled'
                        ? 'bg-zinc-600'
                        : 'bg-emerald-400 shadow-[0_0_8px_rgba(52,211,153,0.55)]';
                    return (
                      <button
                        key={l.number}
                        type="button"
                        onClick={() => onTestBoardRelay(l.number)}
                        title={`تست رله شماره ${l.number}`}
                        className="flex flex-col items-center gap-1 py-1.5 rounded-lg bg-club-surface2/60 hover:bg-club-surface2 border border-club-border transition-colors"
                      >
                        <span className={cn('w-3.5 h-2 rounded-sm', color)} />
                        <span className="text-[9.5px] font-bold text-club-muted tnum">
                          {faNum(l.number)}
                        </span>
                      </button>
                    );
                  })}
                </div>
              </div>

              <button
                type="button"
                onClick={() => onTestBoardRelay(board.start)}
                className="hw-btn-ghost w-full py-2 text-[11.5px]"
              >
                تست رله پورت ۱ ({board.shortIp} • {isLive ? 'Live' : 'Loopback Guard'})
              </button>
            </div>
          );
        })}
      </div>

      {/* Entry Terminals (.101 / .102), Active NICs & Live Driver Log */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        <div className="lg:col-span-5 hw-panel p-4 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <Fingerprint className="w-4 h-4 text-club-primary" />
              <span>ترمینال‌های بیومتریک (.۱۰۱ و .۱۰۲)</span>
            </div>
            <span
              className={cn(
                'px-2 py-0.5 rounded-full text-[10.5px] font-extrabold border inline-flex items-center gap-1',
                diag?.terminalListener?.isListening
                  ? 'bg-emerald-500/15 text-emerald-400 border-emerald-500/30'
                  : 'bg-zinc-500/15 text-zinc-400 border-zinc-500/30'
              )}
            >
              <Radio className="w-3 h-3" />
              {diag?.terminalListener?.isListening ? 'لیسنر فعال' : 'متوقف'}
            </span>
          </div>

          <div className="grid grid-cols-2 gap-2.5 text-[12px] tnum">
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">دستگاه ۱: ورود و خروج (.101)</div>
              <div dir="ltr" className="font-mono font-black text-club-text mt-1 text-left">
                192.168.1.101:{diag?.terminalListener?.port101 ?? 43101}
              </div>
              <div className="text-[10px] text-club-secondary font-bold mt-1">ثبت اثرانگشت + تردد ورود/خروج</div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">دستگاه ۲: کمدها (.102)</div>
              <div dir="ltr" className="font-mono font-black text-club-primary mt-1 text-left">
                192.168.1.102:{diag?.terminalListener?.port102 ?? 43102}
              </div>
              <div className="text-[10px] text-club-ok font-bold mt-1">باز کردن کمد فعلی بدون کسر جلسه</div>
            </div>
            <div className="rounded-xl hw-recessed p-3 col-span-2">
              <div className="text-[10.5px] text-club-muted font-bold flex items-center gap-1.5">
                <Network className="w-3.5 h-3.5 text-sky-400" />
                <span>آدرس بایند لیسنر و کارت‌های شبکه سیستم</span>
              </div>
              <div dir="ltr" className="font-mono text-[11px] text-sky-300 mt-1 text-left">
                Listener: {diag?.terminalListener?.boundAddress || '127.0.0.1 (43101, 43102)'}
              </div>
              {diag?.nics && diag.nics.length > 0 && (
                <div dir="ltr" className="mt-1.5 flex flex-wrap gap-1.5">
                  {diag.nics.map((nic, idx) => (
                    <span
                      key={idx}
                      className={cn(
                        'px-2 py-0.5 rounded text-[10px] font-mono border',
                        nic.isClubSubnet
                          ? 'bg-emerald-500/10 border-emerald-500/35 text-emerald-300'
                          : 'bg-club-surface2 border-club-border text-club-muted'
                      )}
                    >
                      {nic.name}: {nic.ipAddress}
                    </span>
                  ))}
                </div>
              )}
            </div>
          </div>
        </div>

        <div className="lg:col-span-7 hw-panel p-4 flex flex-col gap-2.5">
          <div className="flex items-center gap-2 font-black text-[14px]">
            <Terminal className="w-4 h-4 text-club-secondary" />
            <span>لاگ زنده درایور سخت‌افزار .NET 8</span>
          </div>
          <div
            dir="ltr"
            className="rounded-xl hw-recessed p-3.5 font-mono text-[11px] text-emerald-400 leading-relaxed space-y-1 text-left h-44 overflow-y-auto"
          >
            <div>
              [SAFETY-GUARD] AllowNonLoopbackHardware = {isLive ? 'true (LIVE)' : 'false (127.0.0.1 only)'}
            </div>
            <div>[DRIVER] ResilientWifiLockerController • 6 Boards (84 Relays) Mapped</div>
            <div>
              [TERMINALS] ResilientAccessTerminalListener • {diag?.terminalListener?.boundAddress || '127.0.0.1 (43101, 43102)'}
            </div>
            <div>[MCP-HTTP] Streamable JSON-RPC 2.0 active at http://127.0.0.1:43880/mcp</div>
            {(data.hardwareLogs || []).slice(-4).map((line, i) => (
              <div key={i} className="text-sky-300">
                {line}
              </div>
            ))}
          </div>
        </div>
      </div>

      {/* پنل پل سخت‌افزاری، بیومتریک و زون‌های کمد (PR #1) */}
      <BridgeBiometricsPanel />
    </div>
  );
};
