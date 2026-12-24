import { LogOut, Moon, RefreshCw, Sun, Wifi, WifiOff, Globe } from 'lucide-react';
import type { ConnectionMode, MobileRole } from '../api/types';

interface TopBarProps {
  deviceLabel: string;
  role: MobileRole;
  mode: ConnectionMode;
  sseLive: boolean;
  theme: 'dark' | 'light';
  refreshing: boolean;
  onToggleTheme: () => void;
  onRefresh: () => void;
  onDisconnect: () => void;
}

export function TopBar({
  deviceLabel,
  role,
  mode,
  sseLive,
  theme,
  refreshing,
  onToggleTheme,
  onRefresh,
  onDisconnect,
}: TopBarProps) {
  const modeLabel = mode === 'lan' ? 'Wi-Fi' : mode === 'tailscale' ? 'Tailscale' : 'آفلاین';
  const ledClass = mode === 'lan' ? 'led-green' : mode === 'tailscale' ? 'led-blue' : 'led-red';

  return (
    <header
      className="tac-chassis sticky top-0 z-30 px-3.5 pb-2.5"
      style={{ paddingTop: 'calc(var(--safe-top) + 10px)' }}
    >
      <div className="flex items-center justify-between gap-2">
        <div className="flex items-center gap-2.5 min-w-0">
          <div className="w-9 h-9 rounded-xl bg-gradient-to-br from-orange-400 to-orange-600 flex items-center justify-center shadow-lg shadow-orange-600/30 shrink-0 font-black text-white text-lg">
            A
          </div>
          <div className="min-w-0">
            <div className="flex items-center gap-1.5">
              <span className="font-extrabold text-[14px] tracking-tight text-white truncate">
                ALPHA ClubOS
              </span>
              <span
                className={`text-[10px] font-bold px-1.5 py-0.5 rounded-full ${
                  role === 'manager'
                    ? 'bg-orange-500/20 text-orange-300 border border-orange-500/35'
                    : 'bg-emerald-500/20 text-emerald-300 border border-emerald-500/35'
                }`}
              >
                {role === 'manager' ? 'مدیر' : 'پذیرش'}
              </span>
            </div>
            <div className="flex items-center gap-1.5 text-[11px] text-slate-300 mt-0.5 whitespace-nowrap">
              <span className={`led ${ledClass}`} />
              <span className="inline-flex items-center gap-1 shrink-0">
                {mode === 'lan' ? (
                  <Wifi className="w-3 h-3 text-emerald-400" />
                ) : mode === 'tailscale' ? (
                  <Globe className="w-3 h-3 text-sky-400" />
                ) : (
                  <WifiOff className="w-3 h-3 text-rose-400" />
                )}
                {modeLabel}
              </span>
              <span className="opacity-40">•</span>
              <span className="truncate max-w-[110px]">{deviceLabel}</span>
              {sseLive && <span className="text-[10px] text-emerald-400 font-bold">زنده</span>}
            </div>
          </div>
        </div>

        <div className="flex items-center gap-1.5 shrink-0">
          <button
            type="button"
            onClick={onRefresh}
            aria-label="بروزرسانی"
            className="w-9 h-9 rounded-xl bg-white/10 hover:bg-white/15 active:scale-95 flex items-center justify-center text-slate-100 border border-white/10 transition"
          >
            <RefreshCw className={`w-4 h-4 ${refreshing ? 'animate-spin text-orange-400' : ''}`} />
          </button>
          <button
            type="button"
            onClick={onToggleTheme}
            aria-label="تغییر تم روشن و تیره"
            className="w-9 h-9 rounded-xl bg-white/10 hover:bg-white/15 active:scale-95 flex items-center justify-center text-slate-100 border border-white/10 transition"
          >
            {theme === 'dark' ? <Sun className="w-4 h-4 text-amber-300" /> : <Moon className="w-4 h-4 text-sky-300" />}
          </button>
          <button
            type="button"
            onClick={onDisconnect}
            aria-label="تغییر اتصال یا خروج"
            className="w-9 h-9 rounded-xl bg-rose-500/15 hover:bg-rose-500/25 active:scale-95 flex items-center justify-center text-rose-300 border border-rose-500/25 transition"
          >
            <LogOut className="w-4 h-4" />
          </button>
        </div>
      </div>
    </header>
  );
}
