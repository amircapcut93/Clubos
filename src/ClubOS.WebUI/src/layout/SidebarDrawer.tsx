import React, { useEffect } from 'react';
import {
  X, LayoutGrid, Users, UserPlus, BarChart3, Sparkles, Cpu, HardDrive, Palette, ShieldCheck
} from 'lucide-react';
import type { RouteKey } from '@shared/types/clubos';
import { faNum } from '@shared/lib/persian';

interface SidebarDrawerProps {
  open: boolean;
  onClose: () => void;
  route: RouteKey;
  onNavigate: (r: RouteKey) => void;
  occupiedCount: number;
  membersCount: number;
}

export const NAV_ITEMS: { key: RouteKey; label: string; sub: string; icon: React.ComponentType<{ className?: string }> }[] = [
  { key: 'dashboard', label: 'داشبورد و ۸۴ کمد', sub: 'پذیرش و کنترل زنده رله‌ها', icon: LayoutGrid },
  { key: 'members', label: 'اعضا و شهریه', sub: 'پرونده، تمدید، بدهی و مهلت', icon: Users },
  { key: 'newmember', label: 'ثبت عضو جدید', sub: 'کارت VIP و ۳ اثرانگشت', icon: UserPlus },
  { key: 'reports', label: 'گزارش‌ها و آمار', sub: 'نمودار درآمد، اوج تردد و بیمه', icon: BarChart3 },
  { key: 'assistant', label: 'دستیار هوشمند و MCP', sub: 'چت زنده و ۱۲ ابزار MCP', icon: Sparkles },
  { key: 'devices', label: 'سخت‌افزار و ۶ برد', sub: 'مانیتور رله‌ها و ترمینال ۱۰۱', icon: Cpu },
  { key: 'migration', label: 'پشتیبان‌گیری .bak', sub: 'امضای SHA-256 و VERIFYONLY', icon: HardDrive },
  { key: 'settings', label: 'برندینگ و ۷ پوسته', sub: 'شخصی‌سازی رنگ و تم ظاهری', icon: Palette },
];

export const SidebarDrawer: React.FC<SidebarDrawerProps> = ({
  open, onClose, route, onNavigate, occupiedCount, membersCount
}) => {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape' && open) onClose(); };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  return (
    <>
      {/* Backdrop */}
      <div
        onClick={onClose}
        className={`fixed inset-0 z-40 bg-black/60 backdrop-blur-[3px] transition-opacity duration-200 ${
          open ? 'opacity-100 pointer-events-auto' : 'opacity-0 pointer-events-none'
        }`}
      />

      {/* Slide-Over Right Drawer */}
      <aside
        aria-hidden={!open}
        className={`fixed top-0 right-0 bottom-0 z-50 w-[290px] max-w-[85vw] bg-club-surface border-l border-club-border shadow-2xl flex flex-col justify-between transition-transform duration-250 ease-out ${
          open ? 'translate-x-0' : 'translate-x-full'
        }`}
      >
        <div className="flex flex-col min-h-0">
          {/* Brand Header */}
          <div className="px-4 py-4 border-b border-club-border flex items-center justify-between gap-2">
            <div className="flex items-center gap-3 min-w-0">
              <div className="w-10 h-10 rounded-xl bg-[#121215] flex items-center justify-center shrink-0 shadow-inner">
                <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-7 h-7 object-contain" />
              </div>
              <div className="min-w-0">
                <div className="font-black text-[13.5px] tracking-wide truncate">ALPHA FITNESS GYM</div>
                <div className="text-[11px] font-bold text-club-primary">ClubOS Tauri + Rust v2.2</div>
              </div>
            </div>
            <button
              onClick={onClose}
              aria-label="بستن منو"
              className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border text-club-muted hover:text-club-text hover:border-club-primary/50 flex items-center justify-center transition-colors"
            >
              <X className="w-4 h-4" />
            </button>
          </div>

          {/* Nav Links */}
          <nav className="p-3 flex flex-col gap-1.5 overflow-y-auto">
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
                  onClick={() => { onNavigate(item.key); onClose(); }}
                  className={`w-full flex items-center justify-between gap-2 px-3 py-2.5 rounded-xl text-right transition-all ${
                    active
                      ? 'bg-club-primary/14 text-club-primary border border-club-primary/40 shadow-sm'
                      : 'text-club-text/85 hover:bg-club-bg border border-transparent'
                  }`}
                >
                  <div className="flex items-center gap-3 min-w-0">
                    <div className={`w-8 h-8 rounded-lg flex items-center justify-center shrink-0 ${
                      active ? 'bg-club-primary/20 text-club-primary' : 'bg-club-bg/70 text-club-muted'
                    }`}>
                      <Icon className="w-4 h-4" />
                    </div>
                    <div className="min-w-0">
                      <div className="text-[13px] font-bold truncate">{item.label}</div>
                      <div className="text-[10.5px] text-club-muted truncate">{item.sub}</div>
                    </div>
                  </div>
                  {badge !== null && (
                    <span className={`tnum text-[11px] px-2 py-0.5 rounded-full font-extrabold shrink-0 ${
                      item.key === 'dashboard'
                        ? 'bg-club-danger/15 text-club-danger border border-club-danger/30'
                        : 'bg-club-primary/15 text-club-primary border border-club-primary/30'
                    }`}>
                      {faNum(badge)}
                    </span>
                  )}
                </button>
              );
            })}
          </nav>
        </div>

        {/* Footer Status */}
        <div className="p-3.5 border-t border-club-border bg-club-bg">
          <div className="flex items-center justify-between text-[11.5px]">
            <span className="flex items-center gap-2 font-bold text-club-primary">
              <span className="w-2 h-2 rounded-full bg-club-primary animate-pulse" />
              هسته Rust + Tauri آنلاین
            </span>
            <ShieldCheck className="w-4 h-4 text-club-secondary" />
          </div>
          <div className="text-club-muted mt-1 font-mono text-[10.5px] text-left">
            127.0.0.1:43880 • Loopback Guard
          </div>
        </div>
      </aside>
    </>
  );
};
