import { useMemo, useState } from 'react';
import { Search } from 'lucide-react';
import type { LockerTileDto } from '../api/types';
import { LockerCard3D } from '../components/LockerCard3D';
import { CABINETS, enDigits, fa, normalizeLockerVisual } from '../utils/format';

type LockerFilter = 'all' | 'free' | 'busy' | 'late' | 'vip' | 'off';

interface LockersPageProps {
  lockers: LockerTileDto[];
  openingLocker: number | null;
  highlightedLocker: number | null;
  onSelect: (locker: LockerTileDto) => void;
}

export function LockersPage({
  lockers,
  openingLocker,
  highlightedLocker,
  onSelect,
}: LockersPageProps) {
  const [filter, setFilter] = useState<LockerFilter>('all');
  const [query, setQuery] = useState('');

  const counts = useMemo(() => {
    const c = { all: lockers.length, free: 0, busy: 0, late: 0, vip: 0, off: 0 };
    for (const l of lockers) {
      const v = normalizeLockerVisual(l);
      c[v]++;
    }
    return c;
  }, [lockers]);

  const filtered = useMemo(() => {
    const q = enDigits(query).trim().toLowerCase();
    return lockers.filter((l) => {
      const v = normalizeLockerVisual(l);
      if (filter !== 'all' && v !== filter) return false;
      if (!q) return true;
      return (
        String(l.lockerNumber).includes(q) ||
        (l.assignedMemberName || '').toLowerCase().includes(q) ||
        (l.reservedForMemberName || '').toLowerCase().includes(q)
      );
    });
  }, [lockers, filter, query]);

  const chips: Array<{ key: LockerFilter; label: string; count: number; dot?: string }> = [
    { key: 'all', label: 'همه', count: counts.all },
    { key: 'free', label: 'آزاد', count: counts.free, dot: 'led-green' },
    { key: 'busy', label: 'پر', count: counts.busy, dot: 'led-orange' },
    { key: 'late', label: 'معوق', count: counts.late, dot: 'led-amber' },
    { key: 'vip', label: 'VIP', count: counts.vip, dot: 'led-blue' },
    { key: 'off', label: 'غیرفعال', count: counts.off, dot: 'led-off' },
  ];

  return (
    <div className="space-y-3">
      {/* Search + Filter Chips */}
      <div className="space-y-2">
        <div className="relative">
          <Search className="w-4 h-4 text-[var(--ink-3)] absolute right-3 top-1/2 -translate-y-1/2 pointer-events-none" />
          <input
            type="search"
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            placeholder="جستجوی شماره کمد یا نام ورزشکار..."
            className="tac-inp tac-inp-search py-2.5 text-xs"
          />
        </div>

        <div className="flex items-center gap-1.5 overflow-x-auto pb-1">
          {chips.map((ch) => {
            const active = filter === ch.key;
            return (
              <button
                key={ch.key}
                type="button"
                onClick={() => setFilter(ch.key)}
                className={`shrink-0 inline-flex items-center gap-1.5 px-3 py-1.5 rounded-full text-xs font-bold border transition ${
                  active
                    ? 'bg-orange-500 text-white border-orange-600 shadow-md shadow-orange-500/25'
                    : 'bg-[var(--surface)] text-[var(--ink-2)] border-[var(--line)]'
                }`}
              >
                {ch.dot && <span className={`led ${ch.dot}`} />}
                <span>{ch.label}</span>
                <span className={`num text-[11px] ${active ? 'text-white/90' : 'text-[var(--ink-3)]'}`}>
                  {fa(ch.count)}
                </span>
              </button>
            );
          })}
        </div>
      </div>

      {/* 6 Hardware Cabinets */}
      {filtered.length === 0 ? (
        <div className="tac-card rounded-2xl p-8 text-center text-sm text-[var(--ink-2)]">
          کمدی با این فیلتر یافت نشد.
        </div>
      ) : (
        <div className="space-y-3.5">
          {CABINETS.map((cab) => {
            const items = filtered.filter((l) => l.lockerNumber >= cab.start && l.lockerNumber <= cab.end);
            if (items.length === 0) return null;
            return (
              <section key={cab.id} className="space-y-2">
                <div className="flex items-center justify-between px-1">
                  <div className="flex items-center gap-2">
                    <span className={`led ${cab.vip ? 'led-blue' : 'led-orange'}`} />
                    <h2 className="text-xs font-extrabold">{cab.title}</h2>
                  </div>
                  <span className="text-[11px] text-[var(--ink-3)] num">
                    کمد {fa(cab.start)} تا {fa(cab.end)}
                  </span>
                </div>
                <div className="grid grid-cols-4 gap-2">
                  {items.map((l) => (
                    <LockerCard3D
                      key={l.lockerNumber}
                      locker={l}
                      isOpening={openingLocker === l.lockerNumber}
                      highlighted={highlightedLocker === l.lockerNumber}
                      onSelect={onSelect}
                    />
                  ))}
                </div>
              </section>
            );
          })}
        </div>
      )}
    </div>
  );
}
