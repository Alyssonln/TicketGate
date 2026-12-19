import { useQueryClient } from '@tanstack/react-query';
import { Link, Outlet, useNavigate } from 'react-router';
import { useLogout } from '../../api/generated/account/account';
import { categoryList } from '../../features/catalog/categories';
import { DemoBanner } from '../../features/demo/DemoBanner';
import { useDemo } from '../../features/demo/demo';
import { isAdmin, useSession } from '../../features/account/session';
import { SystemStatus } from '../../features/health/SystemStatus';
import { Button } from '../ui/button';

function Logo() {
  return (
    <span className="font-display-caps text-2xl">
      Ticket<span className="highlight">Gate</span>
    </span>
  );
}

/** Sign-in link, or the signed-in account's links and "Sair". */
function SessionMenu() {
  const session = useSession();
  const logout = useLogout();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const demo = useDemo();

  if (session.isPending) {
    return null;
  }

  if (!session.account) {
    return (
      <Button asChild size="sm">
        <Link to="/entrar">Entrar</Link>
      </Button>
    );
  }

  const signOut = async () => {
    await logout.mutateAsync();
    // Nothing cached for the previous user survives.
    await queryClient.resetQueries();
    await navigate('/');
  };

  return (
    <div className="flex items-center gap-4 text-sm font-semibold">
      {isAdmin(session.account) && (
        <Link to="/admin" className="hover:underline">
          Painel
        </Link>
      )}
      <Link to="/meus-ingressos" className="hidden hover:underline sm:inline">
        Meus ingressos
      </Link>
      {demo && (
        <Link to="/emails-recebidos" className="hidden hover:underline sm:inline">
          E-mails (demo)
        </Link>
      )}
      <span className="hidden md:inline">Olá, {session.account.name.split(' ')[0]}</span>
      <Button variant="outline" size="sm" onClick={() => void signOut()}>
        Sair
      </Button>
    </div>
  );
}

/** The public (Buyer) area: header with the categories and the session, the page, and the ink footer. */
export function PublicLayout() {
  return (
    <div className="flex min-h-screen flex-col">
      <DemoBanner />
      <header className="sticky top-0 z-30 border-b-2 border-border bg-background/95 backdrop-blur">
        <div className="mx-auto flex h-16 max-w-6xl items-center gap-6 px-5">
          <Link to="/" aria-label="TicketGate, página inicial">
            <Logo />
          </Link>
          <nav aria-label="Categorias" className="hidden gap-5 text-sm font-semibold lg:flex">
            {categoryList.map(([, info]) => (
              <Link
                key={info.slug}
                to={`/?categoria=${info.slug}#proximos-eventos`}
                className="hover:underline"
              >
                {info.label}
              </Link>
            ))}
          </nav>
          <div className="ml-auto">
            <SessionMenu />
          </div>
        </div>
      </header>

      <div className="flex-1">
        <Outlet />
      </div>

      <footer className="bg-foreground text-background">
        <div className="mx-auto flex max-w-6xl flex-wrap items-start justify-between gap-6 px-5 py-10">
          <div>
            <Logo />
            <p className="mt-3 text-sm opacity-70">
              Projeto de portfólio · dados fictícios · pagamentos simulados
            </p>
          </div>
          <div className="text-xs opacity-70">
            <SystemStatus />
          </div>
        </div>
      </footer>
    </div>
  );
}
