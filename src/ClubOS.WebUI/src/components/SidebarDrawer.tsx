import React, { useEffect } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  X,
  LayoutGrid,
  Users,
  UserPlus,
  BarChart3,
  Sparkles,
  Cpu,
  HardDrive,
  Palette,
  ShieldCheck,
} from 'lucide-react';
import type { RouteKey } from '../types/clubos';
import { faNum } from '../api/client';
import { cn } from '../utils/cn';

interface SidebarDrawerProps {
  open: boolean;
  onClose: () => void;
  route: RouteKey;
  onNavigate: (r: RouteKey) => void;
  occupiedCount: number;
  membersCount: number;
  enabledRoutes?: RouteKey[];
  clubTitle?: string;
  instagram?: string;
}

export const NAV_ITEMS: {
  key: RouteKey;
  label: string;
  sub: string;
  icon: React.ComponentType<{ className?: string }>;
}[] = [
  { key: 'dashboard', label: 'داشبورد و ۸۴ کمد', sub: 'پذیرش و کنترل زنده رله‌ها', icon: LayoutGrid },
  { key: 'members', label: 'مدیریت اعضا', sub: 'شهریه، تمدید، بدهی و مهلت', icon: Users },
  { key: 'newmember', label: 'ثبت‌نام عضو جدید', sub: 'کارت VIP و ۳ اثر انگشت', icon: UserPlus },
  { key: 'reports', label: 'گزارش‌ها و تحلیل‌ها', sub: 'نمودار درآمد، تردد و بردها', icon: BarChart3 },
  { key: 'assistant', label: 'دستیار هوشمند و MCP', sub: 'چت زنده و ۱۲ ابزار MCP', icon: Sparkles },
  { key: 'devices', label: 'دستگاه‌ها و سخت‌افزار', sub: '۶ برد رله و ترمینال ۱۰۱', icon: Cpu },
  { key: 'migration', label: 'پشتیبان‌گیری و بازیابی', sub: 'CHECKSUM + VERIFYONLY', icon: HardDrive },
  { key: 'settings', label: 'تنظیمات و اتصال سخت‌افزار', sub: 'اتصال خودکار، پوسته و آپدیت', icon: Palette },
];

export const SidebarDrawer: React.FC<SidebarDrawerProps> = ({
  open,
  onClose,
  route,
  onNavigate,
  occupiedCount,
  membersCount,
  enabledRoutes,
  clubTitle,
  instagram,
}) => {
  const visibleItems = enabledRoutes
    ? NAV_ITEMS.filter((it) => enabledRoutes.includes(it.key))
    : NAV_ITEMS;
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && open) onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  return (
    <AnimatePresence>
      {open && (
        <>
          <motion.div
            key="drawer-backdrop"
            initial={{ opacity: 0 }}
            animate={{ opacity: 1 }}
            exit={{ opacity: 0 }}
            transition={{ duration: 0.16 }}
            onClick={onClose}
            className="fixed inset-0 z-40 bg-black/65 backdrop-blur-[3px]"
          />

          <motion.aside
            key="drawer-panel"
            initial={{ x: '100%' }}
            animate={{ x: 0 }}
            exit={{ x: '100%' }}
            transition={{ type: 'spring', stiffness: 430, damping: 38, mass: 0.9 }}
            aria-label="منوی اصلی برنامه"
            className="fixed top-0 right-0 bottom-0 z-50 w-[300px] max-w-[86vw] bg-club-surface border-l border-club-borderStrong shadow-2xl flex flex-col justify-between"
          >
            <div className="flex flex-col min-h-0">
              {/* Brand Header */}
              <div className="px-4 py-4 border-b border-club-border flex items-center justify-between gap-2">
                <div className="flex items-center gap-3 min-w-0">
                  <div className="w-10 h-10 rounded-xl bg-[#0b0d12] border border-white/10 flex items-center justify-center shrink-0">
                    <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-6 h-6 object-contain" />
                  </div>
                  <div className="min-w-0">
                    <div className="font-black text-[13.5px] tracking-tight truncate">{clubTitle || 'ALPHA FITNESS GYM'}</div>
                    <div dir="ltr" className="text-[11px] font-bold text-club-primary font-mono text-right">{instagram || '@alpha_gymmmm'}</div>
                  </div>
                </div>
                <button
                  type="button"
                  onClick={onClose}
                  aria-label="بستن منو"
                  className="w-8 h-8 rounded-lg bg-club-surface2 border border-club-border text-club-muted hover:text-club-text hover:border-club-primary/50 flex items-center justify-center transition-colors"
                >
                  <X className="w-4 h-4" />
                </button>
              </div>

              {/* Navigation Items */}
              <nav className="p-3 flex flex-col gap-1 overflow-y-auto">
                {visibleItems.map((item) => {
                  const Icon = item.icon;
                  const active = route === item.key;
                  const badge =
                    item.key === 'dashboard'
                      ? occupiedCount
                      : item.key === 'members'
                      ? membersCount
                      : null;

                  return (
                    <button
                      key={item.key}
                      type="button"
                      data-route={item.key}
                      onClick={() => {
                        onNavigate(item.key);
                        onClose();
                      }}
                      className={cn(
                        'w-full flex items-center justify-between gap-2 px-3 py-2.5 rounded-xl text-right transition-all border',
                        active
                          ? 'bg-club-primary/14 text-club-primary border-club-primary/40 shadow-sm'
                          : 'text-club-text/85 hover:bg-club-surface2/70 border-transparent'
                      )}
                    >
                      <div className="flex items-center gap-3 min-w-0">
                        <div
                          className={cn(
                            'w-8 h-8 rounded-lg flex items-center justify-center shrink-0 border',
                            active
                              ? 'bg-club-primary/20 border-club-primary/30 text-club-primary'
                              : 'bg-club-recessed border-club-border text-club-muted'
                          )}
                        >
                          <Icon className="w-4 h-4" />
                        </div>
                        <div className="min-w-0">
                          <div className="text-[13px] font-extrabold truncate">{item.label}</div>
                          <div className="text-[10.5px] text-club-muted truncate">{item.sub}</div>
                        </div>
                      </div>

                      {badge !== null && (
                        <span
                          className={cn(
                            'tnum text-[11px] px-2 py-0.5 rounded-full font-extrabold shrink-0 border',
                            item.key === 'dashboard'
                              ? 'bg-club-danger/15 text-club-danger border-club-danger/30'
                              : 'bg-club-primary/15 text-club-primary border-club-primary/30'
                          )}
                        >
                          {faNum(badge)}
                        </span>
                      )}
                    </button>
                  );
                })}
              </nav>
            </div>

            {/* Hardware & Loopback Footer */}
            <div className="p-3.5 border-t border-club-border bg-club-recessed/70">
              <div className="flex items-center justify-between text-[11.5px]">
                <span className="flex items-center gap-2 font-bold text-club-primary">
                  <span className="w-2 h-2 rounded-full bg-club-primary animate-pulse" />
                  هسته .NET 8 آنلاین
                </span>
                <ShieldCheck className="w-4 h-4 text-club-secondary" />
              </div>
              <div dir="ltr" className="text-club-muted mt-1.5 font-mono text-[10.5px] flex items-center justify-between">
                <span>127.0.0.1:43880</span>
                <span>Loopback Guard</span>
              </div>
            </div>
          </motion.aside>
        </>
      )}
    </AnimatePresence>
  );
};
