import React from 'react';
import {
  LayoutGrid, Users, UserPlus, BarChart3, Sparkles, Cpu, HardDrive, Palette
} from 'lucide-react';
import type { RouteKey } from '../types/clubos';
import { faNum } from '../api/client';

interface SidebarProps {
  route: RouteKey;
  onNavigate: (r: RouteKey) => void;
  occupiedCount: number;
  membersCount: number;
}

const NAV_ITEMS: { key: RouteKey; label: string; icon: React.ComponentType<{ className?: string }> }[] = [
  { key: 'dashboard', label: 'داشبورد و ۸۴ کمد', icon: LayoutGrid },
  { key: 'members', label: 'اعضا و شهریه', icon: Users },
  { key: 'newmember', label: 'ثبت عضو جدید', icon: UserPlus },
  { key: 'reports', label: 'گزارش‌های جامع', icon: BarChart3 },
  { key: 'assistant', label: 'دستیار هوشمند و MCP', icon: Sparkles },
  { key: 'devices', label: 'سخت‌افزار و ۶ برد', icon: Cpu },
  { key: 'migration', label: 'پشتیبان‌گیری تاییدشده', icon: HardDrive },
  { key: 'settings', label: 'برندینگ و ۷ پوسته', icon: Palette },
];

export const Sidebar: React.FC<SidebarProps> = ({ route, onNavigate, occupiedCount, membersCount }) => {
  return (
    <aside className="w-[244px] shrink-0 border-l border-club-border bg-club-surface/95 flex flex-col justify-between select-none">
      <div>
        <div className="px-4 py-4 border-b border-club-border flex items-center gap-3">
          <div className="w-10 h-10 rounded-xl bg-club-surface2 border border-club-border flex items-center justify-center shrink-0">
            <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-7 h-7 object-contain" />
          </div>
          <div className="min-w-0">
            <div className="font-black text-[13.5px] tracking-wide text-club-text truncate">ALPHA FITNESS GYM</div>
            <div className="text-[11px] font-bold text-club-primary">ClubOS Tauri + Rust v2.2</div>
          </div>
        </div>

        <nav className="p-2.5 flex flex-col gap-1">
          {NAV_ITEMS.map((item) => {
            const Icon = item.icon;
            const active = route === item.key;
            const badge =
              item.key === 'dashboard' ? occupiedCount :
              item.key === 'members' ? membersCount : null;
            return (
              <button
                key={item.key}
                data-route={item.key}
                onClick={() => onNavigate(item.key)}
                className={`w-full flex items-center justify-between px-3 py-2.5 rounded-xl text-[13px] font-bold transition-all ${
                  active
                    ? 'bg-club-primary/15 text-club-primary border border-club-primary/35'
                    : 'text-club-muted hover:text-club-text hover:bg-club-surface2/70 border border-transparent'
                }`}
              >
                <span className="flex items-center gap-2.5 truncate">
                  <Icon className="w-4 h-4 shrink-0" />
                  <span className="truncate">{item.label}</span>
                </span>
                {badge !== null && (
                  <span
                    className={`tnum text-[11px] px-2 py-0.5 rounded-full font-extrabold ${
                      item.key === 'dashboard'
                        ? 'bg-club-danger/15 text-club-danger border border-club-danger/30'
                        : 'bg-club-primary/15 text-club-primary border border-club-primary/30'
                    }`}
                  >
                    {faNum(badge)}
                  </span>
                )}
              </button>
            );
          })}
        </nav>
      </div>

      <div className="p-3.5 border-t border-club-border text-[11px]">
        <div className="flex items-center gap-2 font-bold text-club-primary">
          <span className="w-2 h-2 rounded-full bg-club-primary animate-pulse" />
          <span>هسته Rust + Tauri آنلاین</span>
        </div>
        <div className="text-club-muted mt-1 font-mono text-[10.5px] dir-ltr text-left">
          127.0.0.1:43880 • MCP
        </div>
      </div>
    </aside>
  );
};
