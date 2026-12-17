import { cva, type VariantProps } from 'class-variance-authority';
import type { ButtonHTMLAttributes, ReactNode } from 'react';

import { cn } from '@/shared/utils/cn';

// shadcn/ui's Button (registry new-york-v4, read 2026-12-17) under the
// product's variant names: 36px, 16px sides, the md radius, `body` at 500 in
// sentence case, 8px icon gap, a lucide icon at 16px. Primary is shadcn's
// default, outline carries shadcn's shadow-xs, and hover on outline and ghost
// is the translucent `hover-fill` overlay (theme.css); danger hovers on
// `negative-hover`, a fill on which the label keeps AA in both themes.
// Exported for links that look like buttons (the sign-in screen's Entra ID link).
export const buttonVariants = cva(
  'inline-flex shrink-0 items-center justify-center gap-2 rounded-control border text-body font-medium whitespace-nowrap transition-colors disabled:cursor-not-allowed disabled:opacity-50 [&_svg]:pointer-events-none [&_svg]:size-4 [&_svg]:shrink-0',
  {
    variants: {
      variant: {
        primary: 'border-button bg-button text-on-button shadow-xs enabled:hover:bg-button/90',
        outline: 'border-line-control bg-surface text-fg shadow-xs enabled:hover:hover-fill',
        ghost: 'border-transparent bg-transparent text-fg enabled:hover:hover-fill',
        danger: 'border-line-control bg-surface text-negative shadow-xs enabled:hover:bg-negative-hover',
      },
      size: {
        default: 'h-9 px-4',
        small: 'h-8 px-3',
      },
    },
    defaultVariants: { variant: 'primary', size: 'default' },
  },
);

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement>, VariantProps<typeof buttonVariants> {
  children: ReactNode;
}

export function Button({ variant, size, className, type = 'button', children, ...rest }: ButtonProps) {
  return (
    <button type={type} className={cn(buttonVariants({ variant, size }), className)} {...rest}>
      {children}
    </button>
  );
}

// Prototype `.bar`: actions on the right; on phones two buttons share one
// row, never stacked, the primary last in DOM order and so on the right
// (playbook 6.8).
export function ButtonBar({ children, className }: { children: ReactNode; className?: string }) {
  return <div className={cn('mt-4 flex flex-nowrap items-center justify-end gap-2', className)}>{children}</div>;
}
