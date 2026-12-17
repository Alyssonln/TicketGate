import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useGetEvent } from '../../api/generated/events/events';
import type { EventDetails } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { categories } from './categories';
import { EventCover } from './EventCover';
import { formatEventDate, formatEventTime } from './format';
import { QuantityDialog } from './QuantityDialog';
import { okBody } from './responses';
import { usePlaceOrder } from '../orders/usePlaceOrder';
import { salesNotice } from './salesStatus';
import { TicketTypeList, type PriceOrder } from './TicketTypeList';

/** An Event's page: what, when (at the venue) and where, then "Quantos ingressos?" and the Ticket Types. */
export function EventPage() {
  const { id = '' } = useParams();
  const event = useGetEvent(id, {
    query: { select: (response) => (response.status === 404 ? null : okBody(response)) },
  });

  if (event.isPending) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-8">
        <p role="status">Carregando evento…</p>
      </main>
    );
  }

  if (event.isError) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-8">
        <p role="alert">Não foi possível carregar o evento. Tente de novo em instantes.</p>
      </main>
    );
  }

  if (event.data === null) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-16 text-center">
        <h1 className="font-display-caps text-4xl">Evento não encontrado</h1>
        <p className="mt-3 text-muted-foreground">Ele pode ter saído do ar ou o endereço está errado.</p>
        <Button asChild className="mt-6">
          <Link to="/">Ver todos os eventos</Link>
        </Button>
      </main>
    );
  }

  // Keyed by id so choosing a quantity starts over on another Event.
  return <EventView key={event.data.id} event={event.data} />;
}

function EventView({ event }: { event: EventDetails }) {
  const salesOpen = event.salesStatus === 'Open';
  const [quantity, setQuantity] = useState<number | null>(null);
  // The question comes first: the dialog opens on arrival while sales are open.
  const [dialogOpen, setDialogOpen] = useState(salesOpen);
  const [order, setOrder] = useState<PriceOrder>('asc');
  const placing = usePlaceOrder(event.id, quantity);
  const notice = salesNotice(event);
  const words = event.name.split(' ');
  const lastWord = words.pop();

  return (
    <main className="mx-auto max-w-6xl px-5 py-8">
      <Link to="/" className="text-sm font-semibold hover:underline">
        ← Voltar
      </Link>

      <article className="mt-4 grid overflow-hidden rounded-card border-2 border-border bg-card md:grid-cols-5">
        <div className="p-8 md:col-span-3">
          <span className="rounded-full border-2 border-border px-3 py-1 text-sm font-semibold">
            {categories[event.category].label}
          </span>
          <h1 className="mt-5 font-display-caps text-5xl">
            {words.length > 0 && `${words.join(' ')} `}
            <span className="highlight">{lastWord}</span>
          </h1>
          <p className="mt-5 font-semibold">
            {`${formatEventDate(event.startsAt, event.timeZone)} · ${formatEventTime(event.startsAt, event.timeZone)}`}
          </p>
          <p className="text-muted-foreground">{`${event.venue} · ${event.city} - ${event.state}`}</p>
          {event.description && <p className="mt-5 whitespace-pre-line">{event.description}</p>}
          <p className="mt-5 text-sm font-semibold">Limite de {event.purchaseLimit} ingressos por pessoa</p>
        </div>
        <EventCover
          eventId={event.id}
          category={event.category}
          coverImageId={event.coverImageId}
          alt={`Capa de ${event.name}`}
          className="min-h-56 md:col-span-2"
        />
      </article>

      <section className="mt-10">
        <h2 className="font-display-caps text-2xl">
          <span className="wavy-underline">Ingressos</span>
        </h2>

        {notice ? (
          <p className="mt-6 rounded-card border-2 border-border bg-accent-soft p-6 text-center font-display-caps text-xl">
            {notice}
          </p>
        ) : (
          <>
            <div className="mt-6 flex flex-wrap items-center gap-3">
              <Button
                variant="outline"
                onClick={() => {
                  setDialogOpen(true);
                }}
              >
                {quantity === null
                  ? 'Quantidade'
                  : `${String(quantity)} ${quantity === 1 ? 'ingresso' : 'ingressos'}`}
                <span aria-hidden="true">▾</span>
              </Button>
              <select
                aria-label="Ordenar por"
                value={order}
                onChange={(change) => {
                  setOrder(change.target.value as PriceOrder);
                }}
                className="h-11 rounded-button border-2 border-border bg-card px-3 text-sm font-semibold"
              >
                <option value="asc">Menor preço</option>
                <option value="desc">Maior preço</option>
              </select>
            </div>
            <div className="mt-6">
              {placing.refusal && (
                <p
                  role="alert"
                  className="mb-4 rounded-card border-2 border-destructive bg-card p-4 font-semibold"
                >
                  {placing.refusal}
                </p>
              )}
              <TicketTypeList
                ticketTypes={event.ticketTypes}
                quantity={quantity}
                order={order}
                buying={placing.buying}
                onBuy={(ticketType) => void placing.buy(ticketType)}
              />
            </div>
            <QuantityDialog
              open={dialogOpen}
              onOpenChange={setDialogOpen}
              limit={event.purchaseLimit}
              selected={quantity}
              onSelect={(chosen) => {
                setQuantity(chosen);
                setDialogOpen(false);
              }}
            />
          </>
        )}
      </section>
    </main>
  );
}
