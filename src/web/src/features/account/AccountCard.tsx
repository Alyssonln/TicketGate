import type { ReactNode } from 'react';

/** The frame of the sign-in and sign-up pages, in the public identity. `highlight` ends the title. */
export function AccountCard({
  title,
  highlight,
  children,
}: {
  title: string;
  highlight: string;
  children: ReactNode;
}) {
  return (
    <main className="mx-auto max-w-md px-5 py-12">
      <div className="rounded-card border-2 border-border bg-card p-8">
        <h1 className="font-display-caps text-4xl">
          {title.slice(0, title.lastIndexOf(highlight))}
          <span className="highlight">{highlight}</span>
        </h1>
        {children}
      </div>
    </main>
  );
}
