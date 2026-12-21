import React from 'react';
import { Cpu, HardDrive, Palette, Sparkles } from 'lucide-react';
import type { RouteKey } from '../types/clubos';
import { cn } from '../utils/cn';

interface TechHubSubNavProps {
  route: RouteKey;
  enabledRoutes?: RouteKey[];
  onNavigate: (r: RouteKey) => void;
}

const TECH_TABS: {
  key: RouteKey;
  label: string;
  desc: string;
  icon: React.ComponentType<{ className?: string }>;
}[] = [
  { key: 'devices', label: 'سخت‌افزار و بردها', desc: '۶ برد رله و ترمینال‌ها', icon: Cpu },
  { key: 'settings', label: 'پوسته‌ها و اتصال', desc: 'تم AAA، بازر و بروزرسانی', icon: Palette },
  { key: 'assistant', label: 'دستیار هوشمند و MCP', desc: 'چت محلی و ابزارهای سیستم', icon: Sparkles },
  { key: 'migration', label: 'پشتیبان‌گیری و بازیابی', desc: 'CHECKSUM و تاریخچه بکاپ', icon: HardDrive },
];

export const TECH_HUB_ROUTES: RouteKey[] = ['devices', 'settings', 'assistant', 'migration'];

export const TechHubSubNav: React.FC<TechHubSubNavProps> = ({
  route,
  enabledRoutes,
  onNavigate,
}) => {
  const items = enabledRoutes
    ? TECH_TABS.filter((t) => enabledRoutes.includes(t.key))
    : TECH_TABS;

  if (items.length <= 1) return null;

  return (
    <div
      data-tech-hub-nav
      className="max-w-[1800px] mx-auto mb-3.5 v4-panel p-2 flex flex-wrap items-center gap-1.5"
    >
      {items.map((item) => {
        const Icon = item.icon;
        const active = route === item.key;
        return (
          <button
            key={item.key}
            type="button"
            data-tech-tab={item.key}
            onClick={() => onNavigate(item.key)}
            className={cn(
              'v4-nav-pill px-3.5 py-2 flex items-center gap-2 text-start text-[12px] font-extrabold',
              active && 'v4-nav-pill--active'
            )}
          >
            <Icon className="w-4 h-4 shrink-0" />
            <div className="flex flex-col leading-tight">
              <span>{item.label}</span>
              <span className="text-[10px] font-semibold opacity-75 hidden sm:inline">
                {item.desc}
              </span>
            </div>
          </button>
        );
      })}
    </div>
  );
};
