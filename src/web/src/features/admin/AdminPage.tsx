import { Link } from 'react-router';
import { useListAdminEvents } from '../../api/generated/admin-events/admin-events';
import type { EventStatus } from '../../api/generated/model';
import { categories } from '../catalog/categories';
import { formatEventDate, formatEventTime } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { useSession } from '../account/session';

const statusLabels: Record<EventStatus, string> = { Draft: 'Rascunho', Published: 'Publicado' };

/**
 * The Administrator's panel: a neutral dashboard (shadcn defaults), apart from the public identity.
 * Loaded on demand, so Buyers never download it.
 */
export function AdminPage() {
  const session = useSession();
  const events = useListAdminEvents({ query: { select: okBody } });

  return (
    <div className="admin-theme min-h-screen bg-background text-foreground">
      <header className="border-b border-border">
        <div className="mx-auto flex h-14 max-w-6xl items-center gap-4 px-5 text-sm">
          <span className="font-semibold">TicketGate · Administração</span>
          <span className="ml-auto text-muted-foreground">{session.account?.name}</span>
          <Link to="/" className="underline">
            Ver o site
          </Link>
        </div>
      </header>
      <main className="mx-auto max-w-6xl px-5 py-8">
        <h1 className="text-2xl font-semibold tracking-tight">Painel do Administrador</h1>
        <section className="mt-6 rounded-card border border-border">
          <h2 className="border-b border-border px-4 py-3 font-semibold">Eventos</h2>
          {events.isPending && (
            <p role="status" className="p-4">
              Carregando eventos…
            </p>
          )}
          {events.isError && (
            <p role="alert" className="p-4">
              Não foi possível carregar os eventos.
            </p>
          )}
          {events.isSuccess &&
            (events.data.length === 0 ? (
              <p className="p-4 text-muted-foreground">Nenhum evento cadastrado.</p>
            ) : (
              <table className="w-full text-left text-sm">
                <thead className="text-muted-foreground">
                  <tr>
                    <th className="px-4 py-2 font-medium">Evento</th>
                    <th className="px-4 py-2 font-medium">Categoria</th>
                    <th className="px-4 py-2 font-medium">Local</th>
                    <th className="px-4 py-2 font-medium">Início (no local)</th>
                    <th className="px-4 py-2 font-medium">Situação</th>
                  </tr>
                </thead>
                <tbody>
                  {events.data.map((event) => (
                    <tr key={event.id} className="border-t border-border">
                      <td className="px-4 py-2 font-medium">{event.name}</td>
                      <td className="px-4 py-2">{categories[event.category].label}</td>
                      <td className="px-4 py-2">{`${event.city} - ${event.state}`}</td>
                      <td className="px-4 py-2">
                        {`${formatEventDate(event.startsAt, event.timeZone)}, ${formatEventTime(event.startsAt, event.timeZone)}`}
                      </td>
                      <td className="px-4 py-2">{statusLabels[event.status]}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            ))}
        </section>
      </main>
    </div>
  );
}
