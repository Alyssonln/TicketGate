import { Link, Outlet } from 'react-router';
import { SystemStatus } from '../../features/health/SystemStatus';
import { categoryList } from '../../features/catalog/categories';

function Logo() {
  return (
    <span className="font-display-caps text-2xl">
      Ticket<span className="highlight">Gate</span>
    </span>
  );
}

/** The public (Buyer) area: header with the categories, the page, and the ink footer. */
export function PublicLayout() {
  return (
    <div className="flex min-h-screen flex-col">
      <header className="sticky top-0 z-30 border-b-2 border-border bg-background/95 backdrop-blur">
        <div className="mx-auto flex h-16 max-w-6xl items-center gap-6 px-5">
          <Link to="/" aria-label="TicketGate, página inicial">
            <Logo />
          </Link>
          <nav aria-label="Categorias" className="hidden gap-5 text-sm font-semibold md:flex">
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
