import type { ComponentProps } from 'react';
import { cn } from '../../lib/cn';

/** A labelled input with its error message below, wired for screen readers. */
export function FormField({
  id,
  label,
  error,
  className,
  ...input
}: ComponentProps<'input'> & { id: string; label: string; error?: string }) {
  const errorId = `${id}-erro`;
  return (
    <div className={className}>
      <label htmlFor={id} className="block text-sm font-semibold">
        {label}
      </label>
      <input
        id={id}
        aria-invalid={error ? true : undefined}
        aria-describedby={error ? errorId : undefined}
        className={cn(
          'mt-1 h-12 w-full rounded-button border-2 border-border bg-card px-4 outline-none focus-visible:bg-accent-soft',
          error && 'border-destructive',
        )}
        {...input}
      />
      {error && (
        <p id={errorId} className="mt-1 text-sm font-semibold text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}
