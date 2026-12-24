import { Activity, BarChart3, Grid3X3, LayoutDashboard, Users } from 'lucide-react';
import type { MobileRole, TabKey } from '../api/types';
import { fa } from '../utils/format';

interface BottomNavProps {
  role: MobileRole;
  active: TabKey;
  insideCount: number;
  overdueCount: number;
  onChange: (tab: TabKey) => void;
}

export function BottomNav({ role, active, insideCount, overdueCount, onChange }: BottomNavProps) {
  const items: Array<{ key: TabKey; label: string; icon: typeof Grid3X3; badge?: number; danger?: boolean }> =
    role === 'manager'
      ? [
          { key: 'overview', label: 'نمای کلی', icon: LayoutDashboard },
          { key: 'lockers', label: 'کمدها', icon: Grid3X3, badge: overdueCount > 0 ? overdueCount : undefined, danger: true },
          { key: 'attendances', label: 'ترددها', icon: Activity, badge: insideCount > 0 ? insideCount : undefined },
          { key: 'members', label: 'اعضا', icon: Users },
          { key: 'reports', label: 'گزارش', icon: BarChart3 },
        ]
      : [
          { key: 'lockers', label: 'دیوار ۸۴ کمد', icon: Grid3X3, badge: overdueCount > 0 ? overdueCount : undefined, danger: true },
          { key: 'attendances', label: 'حاضرین سالن', icon: Activity, badge: insideCount > 0 ? insideCount : undefined },
        ];

  return (
    <nav
      aria-label="ناوبری اصلی موبایل"
      className="tac-chassis fixed bottom-0 inset-x-0 z-30 border-t border-white/10"
      style={{ paddingBottom: 'calc(var(--safe-bot) + 6px)' }}
    >
      <div
        className="grid gap-1 px-2 pt-1.5"
        style={{ gridTemplateColumns: `repeat(${items.length}, minmax(0, 1fr))` }}
      >
        {items.map((item) => {
          const Icon = item.icon;
          const isCur = active === item.key;
          return (
            <button
              key={item.key}
              type="button"
              onClick={() => onChange(item.key)}
              aria-current={isCur ? 'page' : undefined}
              className={`relative flex flex-col items-center justify-center gap-0.5 py-2 rounded-xl transition ${
                isCur
                  ? 'bg-orange-500/20 text-orange-300 shadow-inner border border-orange-500/40'
                  : 'text-slate-400 hover:text-slate-200 border border-transparent'
              }`}
            >
              <div className="relative">
                <Icon className="w-5 h-5" />
                {item.badge !== undefined && (
                  <span
                    className={`absolute -top-1.5 -left-2.5 min-w-[17px] h-[17px] px-1 rounded-full text-[10px] font-extrabold flex items-center justify-center text-white ${
                      item.danger ? 'bg-rose-600' : 'bg-orange-600'
                    }`}
                  >
                    {fa(item.badge)}
                  </span>
                )}
              </div>
              <span className="text-[11px] font-bold">{item.label}</span>
              {isCur && (
                <span className="w-5 h-0.5 rounded-full bg-orange-400 shadow-[0_0_8px_#fb923c]" />
              )}
            </button>
          );
        })}
      </div>
    </nav>
  );
}
