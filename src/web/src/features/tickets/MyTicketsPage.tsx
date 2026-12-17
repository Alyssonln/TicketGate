import { QRCodeSVG } from 'qrcode.react';
import { Link } from 'react-router';
import { useListMyTickets } from '../../api/generated/tickets/tickets';
import type { TicketStatus, TicketView } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { formatEventDate, formatEventTime } from '../catalog/format';
import { okBody } from '../catalog/responses';

const statusLabels: Record<TicketStatus, string> = {
  Valid: 'Válido',
  CheckedIn: 'Utilizado',
  CancellationRequested: 'Cancelamento pendente',
  Cancelled: 'Cancelado',
};

/** "Meus ingressos": every Ticket of the Buyer, each with its own QR while it is valid. */
export function MyTicketsPage() {
  const tickets = useListMyTickets({ query: { select: okBody } });

  return (
    <main className="mx-auto max-w-6xl px-5 py-10">
      <h1 className="font-display-caps text-4xl">Meus ingressos</h1>
      {tickets.isPending ? (
        <p role="status" className="mt-4">
          Carregando seus ingressos…
        </p>
      ) : tickets.isError ? (
        <p role="alert" className="mt-4">
          Não foi possível carregar seus ingressos. Atualize a página em instantes.
        </p>
      ) : tickets.data.length === 0 ? (
        <>
          <p className="mt-4 text-muted-foreground">
            Você ainda não tem ingressos. Eles aparecem aqui assim que o pagamento é confirmado.
          </p>
          <Button asChild className="mt-6">
            <Link to="/">Ver eventos</Link>
          </Button>
        </>
      ) : (
        <ul className="mt-6 grid gap-6 md:grid-cols-2">
          {tickets.data.map((ticket) => (
            <li key={ticket.id}>
              <TicketCard ticket={ticket} />
            </li>
          ))}
        </ul>
      )}
    </main>
  );
}

function TicketCard({ ticket }: { ticket: TicketView }) {
  const headingId = `ingresso-${ticket.id}`;
  return (
    <article
      aria-labelledby={headingId}
      className="flex flex-col gap-4 rounded-card border-2 border-border bg-card p-6 sm:flex-row"
    >
      <div className="flex-1">
        <h2 id={headingId} className="font-display-caps text-xl">
          {ticket.eventName}
        </h2>
        <p className="text-sm">
          {`${formatEventDate(ticket.eventStartsAt, ticket.timeZone)} · ${formatEventTime(ticket.eventStartsAt, ticket.timeZone)}`}
        </p>
        <p className="text-sm text-muted-foreground">{`${ticket.venue} · ${ticket.city} - ${ticket.state}`}</p>
        <p className="mt-3 font-semibold">{ticket.ticketTypeName}</p>
        <p className="font-mono text-sm">{`Pedido ${ticket.orderCode}`}</p>
        <p className="mt-3 inline-block rounded-button border-2 border-border px-2 py-0.5 text-sm font-semibold">
          {statusLabels[ticket.status]}
        </p>
      </div>
      {ticket.status === 'Valid' && ticket.qrCode && (
        <QRCodeSVG
          value={ticket.qrCode}
          size={160}
          role="img"
          aria-label="QR code do ingresso"
          className="shrink-0 self-center"
        />
      )}
    </article>
  );
}
