import React from 'react';

interface CardProps {
  children: React.ReactNode;
  className?: string;
  padding?: 'none' | 'sm' | 'md' | 'lg';
}

const PAD_MAP = {
  none: '',
  sm: 'p-3.5',
  md: 'p-5',
  lg: 'p-6',
};

export const Card: React.FC<CardProps> = ({ children, className = '', padding = 'md' }) => (
  <div className={`club-card ${PAD_MAP[padding]} ${className}`}>{children}</div>
);

interface SectionHeaderProps {
  title: string;
  subtitle?: string;
  icon?: React.ReactNode;
  action?: React.ReactNode;
  className?: string;
}

export const SectionHeader: React.FC<SectionHeaderProps> = ({
  title,
  subtitle,
  icon,
  action,
  className = '',
}) => (
  <div className={`flex flex-wrap items-center justify-between gap-3 ${className}`}>
    <div className="flex items-center gap-2.5">
      {icon}
      <div>
        <h2 className="text-[15.5px] font-black tracking-tight">{title}</h2>
        {subtitle && <p className="text-[11.5px] text-club-muted mt-0.5">{subtitle}</p>}
      </div>
    </div>
    {action && <div className="flex items-center gap-2">{action}</div>}
  </div>
);

interface StatCardProps {
  label: string;
  value: React.ReactNode;
  unit?: string;
  meta?: React.ReactNode;
  icon: React.ReactNode;
  iconClassName?: string;
  valueClassName?: string;
  trailing?: React.ReactNode;
}

export const StatCard: React.FC<StatCardProps> = ({
  label,
  value,
  unit,
  meta,
  icon,
  iconClassName = 'bg-club-primary/10 text-club-primary',
  valueClassName = '',
  trailing,
}) => (
  <Card className="flex flex-col gap-3">
    <div className="flex items-center justify-between">
      <span className="text-[12px] font-bold text-club-muted">{label}</span>
      <div className={`w-9 h-9 rounded-2xl flex items-center justify-center ${iconClassName}`}>
        {icon}
      </div>
    </div>
    <div className="flex items-end justify-between gap-2">
      <div>
        <div className={`text-[24px] font-black tracking-tight tnum ${valueClassName}`}>
          {value}{' '}
          {unit && <span className="text-[12px] text-club-muted font-bold">{unit}</span>}
        </div>
        {meta && <div className="mt-1">{meta}</div>}
      </div>
      {trailing}
    </div>
  </Card>
);
