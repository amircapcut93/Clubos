import React from 'react';
import { ShieldCheck, Radio, Cpu, Fingerprint, Terminal } from 'lucide-react';
import type { BootstrapData } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { faNum } from '../api/client';
import { cn } from '../utils/cn';

interface Props {
  data: BootstrapData;
  onTestBoardRelay: (lockerNum: number) => void;
}

export const DevicesPage: React.FC<Props> = ({ data, onTestBoardRelay }) => {
  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header & Legend */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <Cpu className="w-5 h-5 text-club-primary" />
            <span>شماتیک سخت‌افزار و پایش زنده ۶ برد رله</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            نظارت لحظه‌ای بر ۸۴ رله وای‌فای و ترمینال‌های ورودی اثرانگشت با محافظ ایزوله‌سازی شبکه
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-1.5 text-[11px] font-extrabold">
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

      {/* Loopback Safety Guard Bar */}
      <div className="rounded-xl bg-emerald-500/10 border border-emerald-500/35 px-4 py-3 flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-2.5 text-[12px] font-extrabold text-emerald-300">
          <ShieldCheck className="w-4 h-4 shrink-0 text-emerald-400" />
          <span>
            محافظ ایمنی سخت‌افزار (Loopback-Only Guard) فعال است: هیچ بسته شبکه‌ای به تجهیزات زنده باشگاه (
            <span className="font-mono" dir="ltr">
              192.168.1.*
            </span>
            ) ارسال نمی‌شود.
          </span>
        </div>
        <span
          dir="ltr"
          className="px-2.5 py-1 rounded-lg bg-black/35 border border-emerald-500/35 font-mono text-[11px] font-bold text-emerald-300"
        >
          SAFE TARGET: 127.0.0.1 ONLY
        </span>
      </div>

      {/* 6 Schematic Wi-Fi Relay Board Cards */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3.5">
        {REAL_BOARDS.map((board) => {
          const slice = data.lockers.filter(
            (l) => l.number >= board.start && l.number <= board.end
          );
          const active = slice.filter(
            (l) => l.status === 'Occupied' || l.status === 'Overdue'
          ).length;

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
                <span className="px-2.5 py-0.5 rounded-full text-[10.5px] font-extrabold bg-emerald-500/15 text-emerald-400 border border-emerald-500/30 inline-flex items-center gap-1.5">
                  <span className="w-1.5 h-1.5 rounded-full bg-emerald-400 animate-pulse" />
                  آماده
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
                تست رله پورت ۱ ({board.shortIp} • Loopback Guard)
              </button>
            </div>
          );
        })}
      </div>

      {/* Entry Terminal .101 & Live .NET 8 Driver Log */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        <div className="lg:col-span-5 hw-panel p-4 flex flex-col gap-3">
          <div className="flex items-center justify-between">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <Fingerprint className="w-4 h-4 text-club-primary" />
              <span>ترمینال ورودی و اثرانگشت (.101)</span>
            </div>
            <span className="px-2 py-0.5 rounded-full text-[10.5px] font-extrabold bg-sky-500/15 text-sky-400 border border-sky-500/30 inline-flex items-center gap-1">
              <Radio className="w-3 h-3" />
              Gate Listener
            </span>
          </div>

          <div className="grid grid-cols-2 gap-2.5 text-[12px] tnum">
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">آدرس دستگاه</div>
              <div dir="ltr" className="font-mono font-black text-club-text mt-1 text-left">
                192.168.1.101
              </div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">پورت شنود / فرمان</div>
              <div dir="ltr" className="font-mono font-black text-club-primary mt-1 text-left">
                43101 / 80
              </div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">پورت ترمینال سمت کمد (.102)</div>
              <div dir="ltr" className="font-mono font-bold text-club-muted mt-1 text-left">
                43102 / 80
              </div>
            </div>
            <div className="rounded-xl hw-recessed p-3">
              <div className="text-[10.5px] text-club-muted font-bold">تایم‌اوت و صف</div>
              <div dir="ltr" className="font-mono font-bold text-sky-400 mt-1 text-left">
                1500ms • Per-IP Queue
              </div>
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
            className="rounded-xl hw-recessed p-3.5 font-mono text-[11px] text-emerald-400 leading-relaxed space-y-1 text-left h-40 overflow-y-auto"
          >
            <div>[LOOPBACK-GUARD] Safety:AllowNonLoopbackHardware = false (127.0.0.1 only)</div>
            <div>[DRIVER] ResilientWifiLockerController • 6 Boards (84 Relays) Mapped</div>
            <div>[GATE-101] TCP Listener ready on 43101 / Control Port 80</div>
            <div>[MCP-HTTP] Streamable JSON-RPC 2.0 active at http://127.0.0.1:43880/mcp</div>
            {(data.hardwareLogs || []).slice(-4).map((line, i) => (
              <div key={i} className="text-sky-300">
                {line}
              </div>
            ))}
          </div>
        </div>
      </div>
    </div>
  );
};
