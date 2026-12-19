import { Link, NavLink, Route, Routes, useLocation } from 'react-router';
import { cn } from '../../lib/cn';
import { useSession } from '../account/session';
import { AdminCancellationsPage } from './AdminCancellationsPage';
import { CheckInPage } from './CheckInPage';
import { AdminEventsPage } from './AdminEventsPage';
import { AdminOrderPage } from './AdminOrderPage';
import { AdminOrdersPage } from './AdminOrdersPage';
import { EventEditorPage } from './EventEditorPage';
import { EventSalesPage } from './EventSalesPage';
import { TicketSearchPage } from './TicketSearchPage';
import { DemoBanner } from '../demo/DemoBanner';

const navItem = (isActive: boolean) =>
  cn('block rounded-button px-3 py-2 hover:bg-accent', isActive && 'bg-accent font-medium');

/**
 * The Administrator's panel: a neutral dashboard (shadcn defaults, sidebar + tables), apart from the public
 * identity. Loaded on demand (see App), so Buyers never download it.
 */
export function AdminArea() {
  const session = useSession();
  const { pathname } = useLocation();
  // "/admin" itself is the list of Events; everything under /admin/eventos belongs to it too.
  const onEvents = pathname === '/admin' || pathname === '/admin/' || pathname.startsWith('/admin/eventos');

  return (
    <div className="admin-theme flex min-h-screen bg-background text-foreground">
      <aside className="hidden w-56 shrink-0 border-r border-border bg-muted/40 md:block">
        <div className="flex h-14 items-center border-b border-border px-4 text-sm font-semibold">
          TicketGate · Admin
        </div>
        <nav aria-label="Painel" className="grid gap-1 p-2 text-sm">
          <NavLink to="/admin" className={() => navItem(onEvents)}>
            Eventos
          </NavLink>
          <NavLink to="/admin/pedidos" className={({ isActive }) => navItem(isActive)}>
            Pedidos
          </NavLink>
          <NavLink to="/admin/ingressos" className={({ isActive }) => navItem(isActive)}>
            Ingressos
          </NavLink>
          <NavLink to="/admin/cancelamentos" className={({ isActive }) => navItem(isActive)}>
            Cancelamentos
          </NavLink>
          <NavLink to="/admin/checkin" className={({ isActive }) => navItem(isActive)}>
            Check-in
          </NavLink>
        </nav>
      </aside>
      <div className="flex min-w-0 flex-1 flex-col">
        <DemoBanner />
        <header className="flex h-14 items-center gap-4 border-b border-border px-6 text-sm">
          <span className="font-semibold md:hidden">TicketGate · Admin</span>
          <nav aria-label="Painel (celular)" className="flex gap-3 md:hidden">
            <Link to="/admin">Eventos</Link>
            <Link to="/admin/pedidos">Pedidos</Link>
            <Link to="/admin/ingressos">Ingressos</Link>
            <Link to="/admin/cancelamentos">Cancelamentos</Link>
            <Link to="/admin/checkin">Check-in</Link>
          </nav>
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
            <Route path="eventos/:id/vendas" element={<EventSalesPage />} />
            <Route path="pedidos" element={<AdminOrdersPage />} />
            <Route path="pedidos/:id" element={<AdminOrderPage />} />
            <Route path="ingressos" element={<TicketSearchPage />} />
            <Route path="cancelamentos" element={<AdminCancellationsPage />} />
            <Route path="checkin" element={<CheckInPage />} />
          </Routes>
        </main>
      </div>
    </div>
  );
}
