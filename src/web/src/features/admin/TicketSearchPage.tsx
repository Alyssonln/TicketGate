import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import {
  cancelAdminTicket,
  getSearchAdminTicketsQueryKey,
  useSearchAdminTickets,
} from '../../api/generated/admin-tickets/admin-tickets';
import { Button } from '../../components/ui/button';
import { Input } from '../../components/ui/input';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { DecisionDialog } from './DecisionDialog';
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
                    <th className="px-4 py-2 font-medium">
                      <span className="sr-only">Ações</span>
                    </th>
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
                      <td className="px-4 py-2 text-right">
                        {ticket.status === 'Valid' && <CancelTicket ticketId={ticket.id} />}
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

/** Cancels a Valid Ticket directly (e.g. fraud), with the reason the Administrator must give. */
function CancelTicket({ ticketId }: { ticketId: string }) {
  const queryClient = useQueryClient();
  const [open, setOpen] = useState(false);
  const [failure, setFailure] = useState<string | null>(null);
  const cancel = useMutation({
    mutationFn: (reason: string) => cancelAdminTicket(ticketId, { reason }),
    onSuccess: async (response) => {
      if (response.status !== 204) {
        setFailure(
          response.status === 409
            ? 'Este ingresso não está mais válido (ou tem uma solicitação pendente na fila).'
            : 'Não foi possível cancelar o ingresso. Tente de novo.',
        );
        return;
      }
      setOpen(false);
      await queryClient.invalidateQueries({ queryKey: getSearchAdminTicketsQueryKey() });
    },
    onError: () => {
      setFailure('Não foi possível cancelar o ingresso. Tente de novo.');
    },
  });

  return (
    <>
      <Button
        size="sm"
        variant="outline"
        className={adminButton}
        onClick={() => {
          setFailure(null);
          setOpen(true);
        }}
      >
        Cancelar ingresso
      </Button>
      <DecisionDialog
        open={open}
        onOpenChange={setOpen}
        title="Cancelar este ingresso?"
        description="Use em casos como fraude. A unidade volta à venda e o preço do ingresso volta ao comprador via Pix."
        confirmLabel="Cancelar e devolver"
        reasonLabel="Motivo"
        pending={cancel.isPending}
        failure={failure}
        onConfirm={(reason) => {
          cancel.mutate(reason);
        }}
      />
    </>
  );
}
