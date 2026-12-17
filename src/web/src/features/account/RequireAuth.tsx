import { Link, Navigate, Outlet, useLocation } from 'react-router';
import { Button } from '../../components/ui/button';
import { signInPath, useSession } from './session';

/**
 * Guards the routes inside it: nobody signed in → sign in and come back; signed in without the
 * role → "Acesso restrito". The API enforces the same rules; this only spares a useless page.
 */
export function RequireAuth({ role }: { role?: 'Admin' | 'Buyer' }) {
  const session = useSession();
  const location = useLocation();

  if (session.isPending) {
    return (
      <p role="status" className="px-5 py-8">
        Carregando…
      </p>
    );
  }

  if (!session.account) {
    return <Navigate to={signInPath(location)} replace />;
  }

  if (role && !session.account.roles.includes(role)) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-16 text-center">
        <h1 className="font-display-caps text-4xl">Acesso restrito</h1>
        <p className="mt-3 text-muted-foreground">Esta área é só para a equipe do TicketGate.</p>
        <Button asChild className="mt-6">
          <Link to="/">Ver eventos</Link>
        </Button>
      </main>
    );
  }

  return <Outlet />;
}
