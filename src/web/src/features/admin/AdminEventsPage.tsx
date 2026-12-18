import { Link } from 'react-router';
import { useListAdminEvents } from '../../api/generated/admin-events/admin-events';
import { Button } from '../../components/ui/button';
import { categories } from '../catalog/categories';
import { formatEventDate, formatEventTime } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { statusLabels } from './labels';

/** Every Event, drafts included, latest start first. */
export function AdminEventsPage() {
  const events = useListAdminEvents({ query: { select: okBody } });

  return (
    <>
      <div className="flex items-center justify-between gap-4">
        <h1 className="text-2xl font-semibold tracking-tight">Eventos</h1>
        <Button asChild size="sm" className={adminButton}>
          <Link to="/admin/eventos/novo">Novo evento</Link>
        </Button>
      </div>
      <section className="mt-6 rounded-card border border-border">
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
                  <th className="px-4 py-2 font-medium">
                    <span className="sr-only">Ações</span>
                  </th>
                </tr>
              </thead>
              <tbody>
                {events.data.map((event) => (
                  <tr key={event.id} className="border-t border-border">
                    <td className="px-4 py-2 font-medium">
                      <Link to={`/admin/eventos/${event.id}`} className="hover:underline">
                        {event.name}
                      </Link>
                    </td>
                    <td className="px-4 py-2">{categories[event.category].label}</td>
                    <td className="px-4 py-2">{`${event.city} - ${event.state}`}</td>
                    <td className="px-4 py-2">
                      {`${formatEventDate(event.startsAt, event.timeZone)}, ${formatEventTime(event.startsAt, event.timeZone)}`}
                    </td>
                    <td className="px-4 py-2">{statusLabels[event.status]}</td>
                    <td className="px-4 py-2 text-right">
                      {event.status === 'Published' && (
                        <Link
                          to={`/admin/eventos/${event.id}/vendas`}
                          aria-label={`Vendas de ${event.name}`}
                          className="underline"
                        >
                          Vendas
                        </Link>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          ))}
      </section>
    </>
  );
}
