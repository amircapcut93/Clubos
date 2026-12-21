import React from 'react';

export type ButtonVariant = 'primary' | 'coral' | 'soft' | 'ghost' | 'danger';
export type ButtonSize = 'sm' | 'md' | 'lg';

const VARIANT_CLASSES: Record<ButtonVariant, string> = {
  primary: 'btn-primary-solid',
  coral: 'btn-coral-solid',
  soft: 'btn-soft-accent rounded-xl',
  ghost:
    'bg-club-surface border border-club-border text-club-text hover:border-club-primary/40 hover:text-club-primary rounded-xl font-bold transition-colors',
  danger:
    'bg-rose-500/15 text-rose-500 border border-rose-500/30 hover:bg-rose-500 hover:text-white rounded-xl font-bold transition-colors',
};

const SIZE_CLASSES: Record<ButtonSize, string> = {
  sm: 'px-3 py-1.5 text-[11.5px]',
  md: 'px-4 py-2 text-[12.5px]',
  lg: 'px-5 py-3 text-[13.5px]',
};

interface ButtonProps extends React.ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: ButtonSize;
  icon?: React.ReactNode;
}

export const Button: React.FC<ButtonProps> = ({
  variant = 'ghost',
  size = 'md',
  icon,
  children,
  className = '',
  type = 'button',
  ...rest
}) => (
  <button
    type={type}
    className={`inline-flex items-center justify-center gap-1.5 disabled:opacity-40 disabled:cursor-not-allowed ${VARIANT_CLASSES[variant]} ${SIZE_CLASSES[size]} ${className}`}
    {...rest}
  >
    {icon}
    {children}
  </button>
);
