import { Link, NavLink, Route, Routes } from 'react-router';
import { cn } from '../../lib/cn';
import { useSession } from '../account/session';
import { AdminEventsPage } from './AdminEventsPage';
import { EventEditorPage } from './EventEditorPage';

/**
 * The Administrator's panel: a neutral dashboard (shadcn defaults, sidebar + tables), apart from the public
 * identity. Loaded on demand (see App), so Buyers never download it.
 */
export function AdminArea() {
  const session = useSession();

  return (
    <div className="admin-theme flex min-h-screen bg-background text-foreground">
      <aside className="hidden w-56 shrink-0 border-r border-border bg-muted/40 md:block">
        <div className="flex h-14 items-center border-b border-border px-4 text-sm font-semibold">
          TicketGate · Admin
        </div>
        <nav aria-label="Painel" className="p-2 text-sm">
          <NavLink
            to="/admin"
            end={false}
            className={({ isActive }) =>
              cn('block rounded-button px-3 py-2 hover:bg-accent', isActive && 'bg-accent font-medium')
            }
          >
            Eventos
          </NavLink>
        </nav>
      </aside>
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-14 items-center gap-4 border-b border-border px-6 text-sm">
          <span className="font-semibold md:hidden">TicketGate · Admin</span>
          <span className="ml-auto text-muted-foreground">{session.account?.name}</span>
          <Link to="/" className="underline">
            Ver o site
          </Link>
        </header>
        <main className="mx-auto w-full max-w-5xl px-6 py-8">
          <Routes>
            <Route index element={<AdminEventsPage />} />
            <Route path="eventos/novo" element={<EventEditorPage />} />
            <Route path="eventos/:id" element={<EventEditorPage />} />
          </Routes>
        </main>
      </div>
    </div>
  );
}
