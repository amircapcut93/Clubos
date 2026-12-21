import React, { useEffect } from 'react';
import { AnimatePresence, motion } from 'framer-motion';
import {
  X,
  LayoutGrid,
  Users,
  BarChart3,
  SlidersHorizontal,
  ShieldCheck,
} from 'lucide-react';
import type { RouteKey } from '../types/clubos';
import { useThemePack } from '../themes/ThemePackContext';
import type { HubDefinition } from '../themes/types';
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

const HUB_ICONS: Record<HubDefinition['iconKey'], React.ComponentType<{ className?: string }>> = {
  reception: LayoutGrid,
  members: Users,
  reports: BarChart3,
  tech: SlidersHorizontal,
};

export const SidebarDrawer: React.FC<SidebarDrawerProps> = ({
  open,
  onClose,
  route,
  onNavigate,
  occupiedCount,
  membersCount,
  clubTitle,
  instagram,
}) => {
  const { activePack } = useThemePack();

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
            className="fixed inset-0 z-40 bg-black/55 backdrop-blur-[4px]"
          />

          <motion.aside
            key="drawer-panel"
            initial={{ x: '100%' }}
            animate={{ x: 0 }}
            exit={{ x: '100%' }}
            transition={{ type: 'spring', stiffness: 430, damping: 38, mass: 0.9 }}
            aria-label="منوی اصلی برنامه"
            className="sg-drawer fixed top-0 right-0 bottom-0 z-50 w-[300px] max-w-[86vw] border-l border-club-borderStrong shadow-2xl flex flex-col justify-between"
          >
            <div className="flex flex-col min-h-0">
              {/* Brand Header */}
              <div className="px-4 py-4 border-b border-club-border flex items-center justify-between gap-2">
                <div className="flex items-center gap-3 min-w-0">
                  <div className="w-10 h-10 rounded-xl bg-[#0b0d12] border border-white/10 flex items-center justify-center shrink-0">
                    <img src="branding/alpha-logo.svg" alt="ALPHA" className="w-6 h-6 object-contain" />
                  </div>
                  <div className="min-w-0">
                    <div className="font-black text-[13.5px] tracking-tight truncate">
                      {clubTitle || 'ALPHA FITNESS GYM'}
                    </div>
                    <div dir="ltr" className="text-[11px] font-bold text-club-primary font-mono text-right">
                      {instagram || '@alpha_gymmmm'}
                    </div>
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

              {/* 4 Clean Hub Navigation Items (Driven by active ThemePack manifest) */}
              <nav className="p-3 flex flex-col gap-1.5 overflow-y-auto" data-drawer-hubs>
                {activePack.layout.hubs.map((hub) => {
                  const Icon = HUB_ICONS[hub.iconKey] || LayoutGrid;
                  const active = hub.matchRoutes.includes(route);
                  const badge =
                    hub.id === 'reception'
                      ? occupiedCount
                      : hub.id === 'members'
                      ? membersCount
                      : null;

                  return (
                    <button
                      key={hub.id}
                      type="button"
                      data-hub={hub.id}
                      onClick={() => {
                        onNavigate(hub.targetRoute);
                        onClose();
                      }}
                      className={cn(
                        'w-full flex items-center justify-between gap-2 px-3 py-3 rounded-2xl text-right transition-all border',
                        active
                          ? 'bg-club-primary/14 text-club-primary border-club-primary/40 shadow-sm'
                          : 'text-club-text/85 hover:bg-club-surface2/70 border-transparent'
                      )}
                    >
                      <div className="flex items-center gap-3 min-w-0">
                        <div
                          className={cn(
                            'w-9 h-9 rounded-xl flex items-center justify-center shrink-0 border',
                            active
                              ? 'bg-club-primary/20 border-club-primary/30 text-club-primary'
                              : 'bg-club-recessed border-club-border text-club-muted'
                          )}
                        >
                          <Icon className="w-4 h-4" />
                        </div>
                        <div className="min-w-0">
                          <div className="text-[13px] font-extrabold truncate">{hub.label}</div>
                          <div className="text-[10.5px] text-club-muted truncate">{hub.sub}</div>
                        </div>
                      </div>

                      {badge !== null && (
                        <span className="px-2 py-0.5 rounded-full text-[10.5px] font-black bg-club-recessed border border-club-border tnum shrink-0">
                          {faNum(badge)}
                        </span>
                      )}
                    </button>
                  );
                })}
              </nav>
            </div>

            {/* Footer: Active Theme Pack Badge */}
            <div className="p-3.5 border-t border-club-border text-[11px] text-club-muted flex items-center justify-between gap-2">
              <span className="inline-flex items-center gap-1.5 font-bold">
                <ShieldCheck className="w-3.5 h-3.5 text-club-primary" />
                <span>بسته فعال: {activePack.name}</span>
              </span>
            </div>
          </motion.aside>
        </>
      )}
    </AnimatePresence>
  );
};
