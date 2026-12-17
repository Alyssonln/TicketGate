import { useMutation, useQueryClient } from '@tanstack/react-query';
import { QRCodeSVG } from 'qrcode.react';
import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router';
import { cancelOrder, getGetOrderQueryKey, useGetOrder } from '../../api/generated/orders/orders';
import type { OrderDetails } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { formatBrl, formatEventDate, formatEventTime } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { subscribeToOrderChanges } from './orderChanges';
import { orderPollInterval } from './polling';

/** The time now, ticking every second. */
function useNow(): number {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => {
    const timer = setInterval(() => {
      setNow(Date.now());
    }, 1000);
    return () => {
      clearInterval(timer);
    };
  }, []);
  return now;
}

/** Whole seconds left until `until` at `now`; 0 once it passed. */
const secondsUntil = (until: string | undefined, now: number) =>
  until ? Math.max(0, Math.floor((new Date(until).getTime() - now) / 1000)) : 0;

const mmss = (seconds: number) =>
  `${String(Math.floor(seconds / 60)).padStart(2, '0')}:${String(seconds % 60).padStart(2, '0')}`;

/** The checkout of an Order: the Pix to pay (QR and copia e cola), the countdown of the Reservation, the summary. */
export function CheckoutPage() {
  const { id = '' } = useParams();
  const queryClient = useQueryClient();
  const order = useGetOrder(id, {
    query: {
      select: (response) => (response.status === 404 ? null : okBody(response)),
      // While it awaits payment, read it again now and then: the real-time news may never arrive.
      refetchInterval: (query) => {
        const response = query.state.data;
        return response?.status === 200 && response.data.status === 'AwaitingPayment'
          ? orderPollInterval
          : false;
      },
    },
  });

  // The platform says this Order changed (e.g. paid): read it again at once.
  useEffect(
    () =>
      subscribeToOrderChanges((changedId) => {
        if (changedId === id) {
          void queryClient.invalidateQueries({ queryKey: getGetOrderQueryKey(id) });
        }
      }),
    [id, queryClient],
  );

  if (order.isPending) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-8">
        <p role="status">Carregando o pedido…</p>
      </main>
    );
  }

  if (order.isError || order.data === null) {
    return (
      <main className="mx-auto max-w-6xl px-5 py-16 text-center">
        <h1 className="font-display-caps text-4xl">Pedido não encontrado</h1>
        <Button asChild className="mt-6">
          <Link to="/">Ver eventos</Link>
        </Button>
      </main>
    );
  }

  return <Checkout order={order.data} />;
}

function Checkout({ order }: { order: OrderDetails }) {
  const queryClient = useQueryClient();
  const secondsLeft = secondsUntil(order.charge?.expiresAt, useNow());
  const giveUp = useMutation({
    mutationFn: () => cancelOrder(order.id),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: getGetOrderQueryKey(order.id) });
    },
  });

  // The countdown reached zero before the API said so: the Charge can no longer be paid.
  const expired =
    order.status === 'Expired' ||
    (order.status === 'AwaitingPayment' && order.charge !== null && secondsLeft === 0);

  return (
    <>
      {order.status === 'AwaitingPayment' && !expired && (
        <div
          role="status"
          aria-label="Reserva"
          className="sticky top-0 z-10 border-b-2 border-border bg-accent px-5 py-3 text-center font-semibold"
        >
          Seus ingressos estão reservados por <span className="font-mono">{mmss(secondsLeft)}</span>
        </div>
      )}
      <main className="mx-auto grid max-w-6xl gap-8 px-5 py-8 md:grid-cols-3">
        <section className="md:col-span-2">
          {expired ? (
            <Ended
              title="O tempo da reserva acabou"
              text="Os ingressos voltaram para a venda. Se ainda quiser ir, escolha de novo."
              eventId={order.eventId}
              linkText="Ver os ingressos de novo"
            />
          ) : order.status === 'Cancelled' ? (
            <Ended
              title="Pedido cancelado"
              text="Você desistiu deste pedido e os ingressos voltaram para a venda."
              eventId={order.eventId}
              linkText="Voltar ao evento"
            />
          ) : order.status === 'Paid' ? (
            <>
              <h1 className="font-display-caps text-4xl">
                Pagamento <span className="highlight">confirmado</span>
              </h1>
              <p className="mt-3 text-muted-foreground">
                Seus ingressos já estão em “Meus ingressos”, cada um com seu QR code.
              </p>
              <Button asChild className="mt-6">
                <Link to="/meus-ingressos">Ver meus ingressos</Link>
              </Button>
            </>
          ) : (
            <ChargePanel
              order={order}
              onGiveUp={() => {
                giveUp.mutate();
              }}
              givingUp={giveUp.isPending}
            />
          )}
        </section>
        <Summary order={order} />
      </main>
    </>
  );
}

function ChargePanel({
  order,
  onGiveUp,
  givingUp,
}: {
  order: OrderDetails;
  onGiveUp: () => void;
  givingUp: boolean;
}) {
  const [copied, setCopied] = useState(false);
  const pix = order.charge?.pixCopiaECola;

  return (
    <>
      <h1 className="font-display-caps text-4xl">
        Pague com <span className="highlight">Pix</span>
      </h1>
      <ol aria-label="Como pagar" className="mt-4 ml-5 list-decimal space-y-1">
        <li>Abra o app do seu banco e escolha Pix → ler QR code.</li>
        <li>Escaneie o código ou use o Pix copia e cola.</li>
        <li>Confira o valor de {formatBrl(order.total)} e confirme.</li>
      </ol>
      {pix ? (
        <div className="mt-6 flex flex-col items-center gap-6 rounded-card border-2 border-border bg-card p-6 sm:flex-row">
          <QRCodeSVG value={pix} size={200} role="img" aria-label="QR code do Pix" className="shrink-0" />
          <div className="w-full">
            <label htmlFor="pix-copia-e-cola" className="block text-sm font-semibold">
              Pix copia e cola
            </label>
            <div className="mt-1 flex gap-2">
              <input
                id="pix-copia-e-cola"
                readOnly
                value={pix}
                className="h-11 min-w-0 flex-1 rounded-button border-2 border-border bg-card px-3 font-mono text-xs"
                onFocus={(focus) => {
                  focus.target.select();
                }}
              />
              <Button
                variant="accent"
                onClick={() => {
                  void navigator.clipboard.writeText(pix).then(() => {
                    setCopied(true);
                  });
                }}
              >
                {copied ? 'Copiado!' : 'Copiar'}
              </Button>
            </div>
          </div>
        </div>
      ) : (
        <p role="alert" className="mt-6">
          O Pix deste pedido não está disponível agora. Atualize a página em instantes.
        </p>
      )}
      <Button variant="ghost" className="mt-6" onClick={onGiveUp} disabled={givingUp}>
        Desistir do pedido
      </Button>
    </>
  );
}

function Ended({
  title,
  text,
  eventId,
  linkText,
}: {
  title: string;
  text: string;
  eventId: string;
  linkText: string;
}) {
  return (
    <>
      <h1 className="font-display-caps text-4xl">{title}</h1>
      <p className="mt-3 text-muted-foreground">{text}</p>
      <Button asChild className="mt-6">
        <Link to={`/eventos/${eventId}`}>{linkText}</Link>
      </Button>
    </>
  );
}

function Summary({ order }: { order: OrderDetails }) {
  return (
    <aside aria-label="Resumo do pedido" className="h-fit rounded-card border-2 border-border bg-card p-6">
      <p className="text-sm text-muted-foreground">Pedido</p>
      <p className="font-mono text-lg font-bold">{order.code}</p>
      <h2 className="mt-4 font-display-caps text-xl">{order.eventName}</h2>
      <p className="text-sm">
        {`${formatEventDate(order.eventStartsAt, order.timeZone)} · ${formatEventTime(order.eventStartsAt, order.timeZone)}`}
      </p>
      <p className="text-sm text-muted-foreground">{`${order.venue} · ${order.city} - ${order.state}`}</p>
      <ul className="mt-4 space-y-1 border-t-2 border-border pt-4 text-sm">
        {order.items.map((item) => (
          <li key={item.ticketTypeId} className="flex justify-between gap-4">
            <span>{`${String(item.quantity)} × ${item.ticketTypeName}`}</span>
            <span>{formatBrl(item.subtotal)}</span>
          </li>
        ))}
      </ul>
      <p className="mt-4 flex justify-between border-t-2 border-border pt-4 font-bold">
        <span>Total</span>
        <span>{formatBrl(order.total)}</span>
      </p>
    </aside>
  );
}
