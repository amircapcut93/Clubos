import React from 'react';

export type BadgeTone = 'primary' | 'secondary' | 'ok' | 'warning' | 'danger' | 'neutral';

const TONE_CLASSES: Record<BadgeTone, string> = {
  primary: 'bg-club-primary/15 text-club-primary border-club-primary/25',
  secondary: 'bg-club-secondary/15 text-club-secondary border-club-secondary/25',
  ok: 'bg-emerald-500/15 text-emerald-500 border-emerald-500/25',
  warning: 'bg-amber-500/15 text-amber-500 border-amber-500/25',
  danger: 'bg-rose-500/15 text-rose-500 border-rose-500/25',
  neutral: 'bg-club-surface2 text-club-muted border-club-border',
};

interface BadgeProps {
  children: React.ReactNode;
  tone?: BadgeTone;
  className?: string;
}

export const Badge: React.FC<BadgeProps> = ({ children, tone = 'neutral', className = '' }) => (
  <span
    className={`inline-flex items-center gap-1 px-2.5 py-0.5 rounded-full text-[11px] font-bold border tnum ${TONE_CLASSES[tone]} ${className}`}
  >
    {children}
  </span>
);
