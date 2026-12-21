import React from 'react';
import type { Locker } from '../types/clubos';
import { REAL_BOARDS } from '../types/clubos';
import { faNum } from '../api/client';
import { LockerCard } from './LockerCard';
import { cn } from '../utils/cn';

interface BoardsLockerMapProps {
  lockers: Locker[];
  activeBoardFilter: number;
  compact: boolean;
  highlightLocker: number | null;
  busyLocker?: number | null;
  hwLive: boolean;
  onOpenRelay: (num: number) => void;
  onToggleCheckin: (locker: Locker) => void;
  onToggleEnable: (num: number) => void;
  onSelectForCheckin: (locker: Locker) => void;
}

export const BoardsLockerMap: React.FC<BoardsLockerMapProps> = ({
  lockers,
  activeBoardFilter,
  compact,
  highlightLocker,
  busyLocker,
  hwLive,
  onOpenRelay,
  onToggleCheckin,
  onToggleEnable,
  onSelectForCheckin,
}) => {
  const boards =
    activeBoardFilter > 0
      ? REAL_BOARDS.filter((b) => b.id === activeBoardFilter)
      : REAL_BOARDS;

  return (
    <div
      data-boards-map
      className={cn(
        'grid gap-3',
        boards.length === 1 ? 'grid-cols-1' : 'grid-cols-1 xl:grid-cols-2'
      )}
    >
      {boards.map((board, idx) => {
        const boardLockers = lockers.filter(
          (l) => l.number >= board.start && l.number <= board.end
        );
        const occCount = boardLockers.filter(
          (l) => l.status === 'Occupied' || l.status === 'Overdue'
        ).length;
        const overdueCount = boardLockers.filter((l) => l.status === 'Overdue').length;

        return (
          <section
            key={board.id}
            data-board-panel={board.id}
            className="v4-board-panel p-3 flex flex-col gap-2.5"
          >
            <header className="flex items-center justify-between gap-2 pb-2 border-b border-club-border/70">
              <div className="flex items-center gap-2 min-w-0">
                <span
                  className={cn(
                    'w-2.5 h-2.5 rounded-full shrink-0',
                    overdueCount > 0
                      ? 'bg-club-danger animate-pulse'
                      : hwLive
                      ? 'bg-emerald-400'
                      : 'bg-amber-400'
                  )}
                />
                <h2 className="text-[12.5px] font-black text-club-text truncate">
                  ردیف {faNum(idx + 1)} ({board.name}{' '}
                  <bdi dir="ltr" className="font-mono text-[11px] text-club-primary inline-block">
                    {board.shortIp}
                  </bdi>
                  )
                </h2>
                <span className="text-[10.5px] font-bold text-club-muted tnum shrink-0">
                  ({faNum(board.start)} تا {faNum(board.end)})
                </span>
              </div>

              <div className="flex items-center gap-1.5 shrink-0 tnum">
                {overdueCount > 0 && (
                  <span className="px-2 py-0.5 rounded-md bg-club-danger/15 border border-club-danger/35 text-club-danger text-[10.5px] font-extrabold">
                    {faNum(overdueCount)} معوق
                  </span>
                )}
                <span className="px-2 py-0.5 rounded-md bg-club-surface2 border border-club-border text-club-muted text-[11px] font-extrabold">
                  {faNum(occCount)} / {faNum(board.count)} پر
                </span>
              </div>
            </header>

            {boardLockers.length === 0 ? (
              <div className="py-6 text-center text-[11.5px] font-bold text-club-muted">
                موردی با این فیلتر در این ردیف نیست.
              </div>
            ) : (
              <div
                className={cn(
                  'grid gap-2',
                  compact
                    ? 'grid-cols-2 sm:grid-cols-4 md:grid-cols-4'
                    : 'grid-cols-2 sm:grid-cols-3 md:grid-cols-4'
                )}
              >
                {boardLockers.map((locker) => (
                  <LockerCard
                    key={locker.number}
                    locker={locker}
                    compact={compact}
                    highlighted={highlightLocker === locker.number}
                    busy={busyLocker === locker.number}
                    onOpenRelay={onOpenRelay}
                    onToggleCheckin={onToggleCheckin}
                    onToggleEnable={onToggleEnable}
                    onSelectForCheckin={onSelectForCheckin}
                  />
                ))}
              </div>
            )}
          </section>
        );
      })}
    </div>
  );
};
