import { useState, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useSearchAdminTickets } from '../../api/generated/admin-tickets/admin-tickets';
import { Button } from '../../components/ui/button';
import { Input } from '../../components/ui/input';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { formatInstant, ticketStatusLabels } from './labels';

/** Finds Tickets by the Order's code or the Buyer's e-mail, to help someone at the door. */
export function TicketSearchPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const search = searchParams.get('busca') ?? '';
  const [draft, setDraft] = useState(search);
  const tickets = useSearchAdminTickets({ search }, { query: { enabled: search !== '', select: okBody } });

  function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    const trimmed = draft.trim();
    setSearchParams(trimmed ? { busca: trimmed } : {});
  }

  return (
    <>
      <h1 className="text-2xl font-semibold tracking-tight">Ingressos</h1>
      <form onSubmit={submit} className="mt-6 flex flex-wrap items-end gap-3 text-sm">
        <label className="grid gap-1">
          <span className="font-medium">Código do pedido ou e-mail do comprador</span>
          <Input
            className="h-9 w-80"
            value={draft}
            placeholder="TG-7K3Q9X ou ana@exemplo.com"
            onChange={(event) => {
              setDraft(event.target.value);
            }}
          />
        </label>
        <Button type="submit" size="sm" className={adminButton}>
          Buscar
        </Button>
      </form>

      {search !== '' && (
        <section className="mt-6 rounded-card border border-border">
          {tickets.isPending && (
            <p role="status" className="p-4">
              Buscando ingressos…
            </p>
          )}
          {tickets.isError && (
            <p role="alert" className="p-4">
              Não foi possível buscar os ingressos.
            </p>
          )}
          {tickets.isSuccess &&
            (tickets.data.length === 0 ? (
              <p className="p-4 text-muted-foreground">Nenhum ingresso encontrado.</p>
            ) : (
              <table className="w-full text-left text-sm">
                <thead className="text-muted-foreground">
                  <tr>
                    <th className="px-4 py-2 font-medium">Pedido</th>
                    <th className="px-4 py-2 font-medium">Evento</th>
                    <th className="px-4 py-2 font-medium">Tipo</th>
                    <th className="px-4 py-2 font-medium">Comprador</th>
                    <th className="px-4 py-2 font-medium">Titular</th>
                    <th className="px-4 py-2 font-medium">Situação</th>
                  </tr>
                </thead>
                <tbody>
                  {tickets.data.map((ticket) => (
                    <tr key={ticket.id} className="border-t border-border">
                      <td className="px-4 py-2 font-mono">
                        <Link to={`/admin/pedidos/${ticket.orderId}`} className="hover:underline">
                          {ticket.orderCode}
                        </Link>
                      </td>
                      <td className="px-4 py-2">{ticket.eventName}</td>
                      <td className="px-4 py-2">{ticket.ticketTypeName}</td>
                      <td className="px-4 py-2">
                        {ticket.buyerName}
                        <span className="block text-xs text-muted-foreground">{ticket.buyerEmail}</span>
                      </td>
                      <td className="px-4 py-2">
                        {ticket.holderName ?? <span className="text-muted-foreground">Não informado</span>}
                        {ticket.holderCpf && (
                          <span className="block font-mono text-xs text-muted-foreground">
                            {ticket.holderCpf}
                          </span>
                        )}
                      </td>
                      <td className="px-4 py-2">
                        {ticketStatusLabels[ticket.status]}
                        {ticket.checkedInAt && (
                          <span className="block text-xs text-muted-foreground">
                            {formatInstant(ticket.checkedInAt)}
                          </span>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            ))}
        </section>
      )}
    </>
  );
}
