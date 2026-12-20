import { lazy, Suspense } from 'react';
import { Link, Route, Routes } from 'react-router';
import { PublicLayout } from './components/layout/PublicLayout';
import { Button } from './components/ui/button';
import { LoginPage } from './features/account/LoginPage';
import { RegisterPage } from './features/account/RegisterPage';
import { RequireAuth } from './features/account/RequireAuth';
import { SessionExpiryWatcher } from './features/account/SessionExpiryWatcher';
import { EventPage } from './features/catalog/EventPage';
import { HomePage } from './features/catalog/HomePage';
import { ColdStart } from './features/coldStart/ColdStart';
import { DemoInboxPage } from './features/demo/DemoInboxPage';
import { CheckoutPage } from './features/orders/CheckoutPage';
import { MyTicketsPage } from './features/tickets/MyTicketsPage';

// The Administrator's area is a separate chunk: Buyers never download it.
const AdminArea = lazy(() =>
  import('./features/admin/AdminArea').then((module) => ({ default: module.AdminArea })),
);

const adminArea = (
  <Suspense fallback={<p role="status">Carregando o painel…</p>}>
    <AdminArea />
  </Suspense>
);

export function App() {
  return (
    <>
      <SessionExpiryWatcher />
      <ColdStart />
      <Routes>
        <Route element={<PublicLayout />}>
          <Route index element={<HomePage />} />
          <Route path="eventos/:id" element={<EventPage />} />
          <Route path="entrar" element={<LoginPage />} />
          <Route path="cadastro" element={<RegisterPage />} />
          <Route element={<RequireAuth />}>
            <Route path="meus-ingressos" element={<MyTicketsPage />} />
            <Route path="pedidos/:id" element={<CheckoutPage />} />
            <Route path="emails-recebidos" element={<DemoInboxPage />} />
          </Route>
          <Route path="*" element={<NotFound />} />
        </Route>
        <Route path="admin" element={<RequireAuth role="Admin" />}>
          {/* The panel has its own routes (AdminArea); both "/admin" and what lies below it open it. */}
          <Route index element={adminArea} />
          <Route path="*" element={adminArea} />
        </Route>
      </Routes>
    </>
  );
}

function NotFound() {
  return (
    <main className="mx-auto max-w-6xl px-5 py-16 text-center">
      <h1 className="font-display-caps text-4xl">Página não encontrada</h1>
      <Button asChild className="mt-6">
        <Link to="/">Ver eventos</Link>
      </Button>
    </main>
  );
}
