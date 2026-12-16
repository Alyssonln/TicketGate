import { cva, type VariantProps } from 'class-variance-authority';
import { Slot } from 'radix-ui';
import type { ComponentProps } from 'react';
import { cn } from '../../lib/cn';

const buttonVariants = cva(
  'inline-flex items-center justify-center gap-2 rounded-button font-bold whitespace-nowrap transition-colors focus-visible:outline-3 focus-visible:outline-offset-2 focus-visible:outline-ring disabled:pointer-events-none disabled:opacity-50',
  {
    variants: {
      variant: {
        default: 'bg-primary text-primary-foreground uppercase tracking-wider hover:bg-primary/85',
        accent:
          'border-2 border-border bg-accent text-accent-foreground uppercase tracking-wider hover:bg-accent-soft',
        outline: 'border-2 border-border bg-card text-card-foreground hover:bg-accent-soft',
        ghost: 'hover:bg-accent-soft',
      },
      size: {
        default: 'h-11 px-5 text-xs',
        sm: 'h-9 px-3 text-xs',
        lg: 'h-13 px-7 text-sm',
        icon: 'size-11',
      },
    },
    defaultVariants: { variant: 'default', size: 'default' },
  },
);

/** shadcn/ui button, dressed in the public identity (ink CTA, lime secondary). */
export function Button({
  className,
  variant,
  size,
  asChild = false,
  ...props
}: ComponentProps<'button'> & VariantProps<typeof buttonVariants> & { asChild?: boolean }) {
  const Component = asChild ? Slot.Root : 'button';
  return <Component className={cn(buttonVariants({ variant, size, className }))} {...props} />;
}
