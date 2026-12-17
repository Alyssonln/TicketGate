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
import { MyTicketsPage } from './features/tickets/MyTicketsPage';

// The Administrator's area is a separate chunk: Buyers never download it.
const AdminPage = lazy(() =>
  import('./features/admin/AdminPage').then((module) => ({ default: module.AdminPage })),
);

export function App() {
  return (
    <>
      <SessionExpiryWatcher />
      <Routes>
        <Route element={<PublicLayout />}>
          <Route index element={<HomePage />} />
          <Route path="eventos/:id" element={<EventPage />} />
          <Route path="entrar" element={<LoginPage />} />
          <Route path="cadastro" element={<RegisterPage />} />
          <Route element={<RequireAuth />}>
            <Route path="meus-ingressos" element={<MyTicketsPage />} />
          </Route>
          <Route path="*" element={<NotFound />} />
        </Route>
        <Route path="admin" element={<RequireAuth role="Admin" />}>
          <Route
            index
            element={
              <Suspense fallback={<p role="status">Carregando o painel…</p>}>
                <AdminPage />
              </Suspense>
            }
          />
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
