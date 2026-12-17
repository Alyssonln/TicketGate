import type { ComponentProps } from 'react';
import { cn } from '../../lib/cn';

const field =
  'w-full min-w-0 rounded-button border border-input bg-card px-3 text-sm shadow-xs outline-none transition-colors placeholder:text-muted-foreground focus-visible:ring-3 focus-visible:ring-ring/50 disabled:opacity-50 aria-invalid:border-destructive';

/** shadcn/ui input. */
export function Input({ className, ...props }: ComponentProps<'input'>) {
  return <input className={cn(field, 'h-9 py-1', className)} {...props} />;
}

/** shadcn/ui textarea. */
export function Textarea({ className, ...props }: ComponentProps<'textarea'>) {
  return <textarea className={cn(field, 'min-h-24 py-2', className)} {...props} />;
}

/** A native select dressed like shadcn/ui's inputs: keyboard and screen readers work as the browser does. */
export function NativeSelect({ className, ...props }: ComponentProps<'select'>) {
  return <select className={cn(field, 'h-9 py-1', className)} {...props} />;
}

/** shadcn/ui label. */
export function Label({ className, ...props }: ComponentProps<'label'>) {
  return <label className={cn('text-sm leading-none font-medium', className)} {...props} />;
}
