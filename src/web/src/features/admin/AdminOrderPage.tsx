import { Link, useParams } from 'react-router';
import { useGetAdminOrder } from '../../api/generated/admin-orders/admin-orders';
import type { AdminOrderDetails, TimelineEntry } from '../../api/generated/model';
import { formatBrl } from '../catalog/format';
import { formatInstant, orderStatusLabels, timelineLabels } from './labels';

/** Any Buyer's Order, and everything that happened to it, oldest first. */
export function AdminOrderPage() {
  const { id = '' } = useParams();
  const order = useGetAdminOrder(id);

  if (order.isPending) {
    return <p role="status">Carregando pedido…</p>;
  }

  if (order.isError || order.data.status !== 200) {
    return (
      <p role="alert">
        {order.data?.status === 404 ? 'Pedido não encontrado.' : 'Não foi possível carregar o pedido.'}
      </p>
    );
  }

  return <OrderDetails order={order.data.data} />;
}

function OrderDetails({ order }: { order: AdminOrderDetails }) {
  return (
    <>
      <Link to="/admin/pedidos" className="text-sm text-muted-foreground hover:underline">
        ← Pedidos
      </Link>
      <div className="mt-2 flex flex-wrap items-baseline gap-3">
        <h1 className="font-mono text-2xl font-semibold tracking-tight">{`Pedido ${order.code}`}</h1>
        <span className="rounded-button border border-border px-2 py-0.5 text-sm">
          {orderStatusLabels[order.status]}
        </span>
      </div>

      <dl className="mt-6 grid gap-4 rounded-card border border-border p-4 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-muted-foreground">Evento</dt>
          <dd>{order.eventName}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">Comprador</dt>
          <dd>{`${order.buyerName} · ${order.buyerEmail}`}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">Itens</dt>
          <dd>
            {order.items.map((item) => (
              <span key={item.ticketTypeName} className="block">
                {`${String(item.quantity)} × ${item.ticketTypeName} (${formatBrl(item.unitPrice)})`}
              </span>
            ))}
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">Total</dt>
          <dd className="tabular-nums">{formatBrl(order.total)}</dd>
        </div>
      </dl>

      <section className="mt-8">
        <h2 id="timeline-title" className="text-lg font-semibold">
          Linha do tempo
        </h2>
        <ol aria-labelledby="timeline-title" className="mt-4 border-l border-border">
          {order.timeline.map((entry, index) => (
            <TimelineItem key={`${entry.kind}-${String(index)}`} entry={entry} />
          ))}
        </ol>
      </section>
    </>
  );
}

function TimelineItem({ entry }: { entry: TimelineEntry }) {
  const detail = entry.actorName ? `${entry.detail ?? ''} · ${entry.actorName}` : entry.detail;
  const muted = entry.kind === 'DuplicatePixIgnored';

  return (
    <li className="relative pb-5 pl-5 text-sm last:pb-0">
      <span
        aria-hidden
        className={`absolute top-1.5 -left-[5px] size-2.5 rounded-full ${muted ? 'border border-muted-foreground bg-background' : 'bg-foreground'}`}
      />
      <time dateTime={entry.at} className="block text-xs text-muted-foreground tabular-nums">
        {formatInstant(entry.at)}
      </time>
      <strong className={muted ? 'font-medium text-muted-foreground' : 'font-medium'}>
        {timelineLabels[entry.kind]}
      </strong>
      {detail && <span className="block text-muted-foreground">{detail}</span>}
    </li>
  );
}
