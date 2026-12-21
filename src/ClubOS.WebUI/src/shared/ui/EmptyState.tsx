import React from 'react';

interface EmptyStateProps {
  icon?: React.ReactNode;
  title: string;
  description?: string;
  action?: React.ReactNode;
  className?: string;
}

export const EmptyState: React.FC<EmptyStateProps> = ({
  icon,
  title,
  description,
  action,
  className = '',
}) => (
  <div
    className={`club-card p-8 flex flex-col items-center justify-center text-center gap-2.5 ${className}`}
  >
    {icon && (
      <div className="w-11 h-11 rounded-2xl bg-club-surface2 text-club-muted flex items-center justify-center">
        {icon}
      </div>
    )}
    <div className="text-[14px] font-black">{title}</div>
    {description && <p className="text-[12px] text-club-muted max-w-md">{description}</p>}
    {action && <div className="mt-1">{action}</div>}
  </div>
);
