import React from 'react';
import { ShieldAlert, Radio } from 'lucide-react';
import type { BootstrapData } from '@shared/types/clubos';
import { REAL_BOARDS } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';
import { BridgeBiometricsPanel } from './BridgeBiometricsPanel';

interface Props {
  data: BootstrapData;
  onTestBoardRelay: (lockerNum: number) => void;
}

export const DevicesPage: React.FC<Props> = ({ data, onTestBoardRelay }) => {
  return (
    <div className="flex flex-col gap-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-[19px] font-black">پیکربندی سخت‌افزارها و مانیتور زنده رله‌های ۶ برد</h1>
        <div className="flex flex-wrap items-center gap-1.5 text-[11px] font-bold">
          <span className="px-2.5 py-1 rounded-full bg-club-primary/15 text-club-primary border border-club-primary/30">سبز: آزاد</span>
          <span className="px-2.5 py-1 rounded-full bg-club-danger/15 text-club-danger border border-club-danger/30">قرمز: پر</span>
          <span className="px-2.5 py-1 rounded-full bg-club-warning/15 text-club-warning border border-club-warning/30">زرد: رزروی</span>
          <span className="px-2.5 py-1 rounded-full bg-club-surface2 text-club-muted border border-club-border">خاکستری: غیرفعال</span>
        </div>
      </div>

      {/* Loopback Safety Banner */}
      <div className="rounded-xl bg-club-secondary/10 border border-club-secondary/35 px-4 py-2.5 flex items-center gap-2.5 text-[12px] font-bold text-club-secondary">
        <ShieldAlert className="w-4 h-4 shrink-0" />
        <span>حالت محافظت‌شده توسعه فعال است: هیچ بسته شبکه‌ای به تجهیزات زنده باشگاه (192.168.1.*) ارسال نمی‌شود و فقط 127.0.0.1 مجاز است.</span>
      </div>

      {/* 6 Real Board Cards (16, 16, 12, 16, 16, 8) */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-3.5">
        {REAL_BOARDS.map((board) => {
          const slice = data.lockers.filter((l) => l.number >= board.start && l.number <= board.end);
          const active = slice.filter((l) => l.status === 'Occupied' || l.status === 'Overdue').length;
          return (
            <div key={board.id} className="club-card p-4 flex flex-col gap-3">
              <div className="flex items-start justify-between gap-2">
                <div>
                  <div className="font-black text-[14px]">
                    {board.name} — کمد {faNum(board.start)} تا {faNum(board.end)} ({faNum(board.count)} رله)
                  </div>
                  <div className="text-[11.5px] text-club-muted font-mono mt-0.5">
                    {board.ip}:{board.port} • {active}/{board.count} Active
                  </div>
                </div>
                <span className="px-2.5 py-0.5 rounded-full text-[11px] font-bold bg-club-primary/15 text-club-primary border border-club-primary/30">
                  آنلاین
                </span>
              </div>

              {/* Live LED Relay Strip */}
              <div className="flex flex-wrap gap-1.5 bg-club-bg/65 border border-club-border rounded-xl p-2.5">
                {slice.map((l) => {
                  const color =
                    l.status === 'Occupied' || l.status === 'Overdue'
                      ? 'bg-club-danger'
                      : l.status === 'Reserved'
                      ? 'bg-club-warning'
                      : l.status === 'Disabled'
                      ? 'bg-club-muted/40'
                      : 'bg-club-primary';
                  return (
                    <div key={l.number} className="flex flex-col items-center gap-0.5" title={`کمد ${l.number}: ${l.status}`}>
                      <span className={`w-4 h-2.5 rounded-sm ${color}`} />
                      <span className="text-[9px] text-club-muted tnum">{faNum(l.number)}</span>
                    </div>
                  );
                })}
              </div>

              <button
                onClick={() => onTestBoardRelay(board.start)}
                className="btn-soft-accent w-full py-2 rounded-xl text-[12px]"
              >
                تست رله پورت ۱ (Loopback)
              </button>
            </div>
          );
        })}
      </div>

      {/* Gate & Fingerprint Terminal (.101) + Hardware Log */}
      <div className="grid grid-cols-1 lg:grid-cols-12 gap-3.5">
        <div className="lg:col-span-5 club-card p-4 flex flex-col gap-2">
          <div className="flex items-center gap-2 font-black text-[14px]">
            <Radio className="w-4 h-4 text-club-primary" />
            <span>ترمینال ورودی و اثرانگشت (.101)</span>
          </div>
          <div className="text-[12px] text-club-muted grid grid-cols-2 gap-2 mt-1 tnum">
            <div className="rounded-lg bg-club-bg/70 border border-club-border p-2.5">
              <div className="text-[10.5px]">آدرس IP</div>
              <div className="font-mono font-bold text-club-text mt-0.5">192.168.1.101</div>
            </div>
            <div className="rounded-lg bg-club-bg/70 border border-club-border p-2.5">
              <div className="text-[10.5px]">پورت شنود / فرمان</div>
              <div className="font-mono font-bold text-club-primary mt-0.5">43101 / 80</div>
            </div>
          </div>
        </div>

        <div className="lg:col-span-7 club-card p-4 flex flex-col gap-2">
          <div className="font-black text-[14px]">لاگ زنده درایور سخت‌افزار Rust</div>
          <div className="rounded-xl bg-club-bg/80 border border-club-border p-3 font-mono text-[11.5px] text-club-primary/90 leading-relaxed">
            <div>[LOOPBACK-GUARD] حالت محافظت سخت‌افزار فعال است (127.0.0.1 فقط)</div>
            <div>[MCP] سرور محلی JSON-RPC 2.0 روی پورت 43880 آماده است</div>
            {(data.hardwareLogs || []).slice(-2).map((line, i) => (
              <div key={i}>{line}</div>
            ))}
          </div>
        </div>
      </div>
      <BridgeBiometricsPanel />
    </div>
  );
};
