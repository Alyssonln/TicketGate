import { useState, type SubmitEvent } from 'react';
import { Link, useSearchParams } from 'react-router';
import { useListAdminEvents } from '../../api/generated/admin-events/admin-events';
import { useListAdminOrders } from '../../api/generated/admin-orders/admin-orders';
import type { ListAdminOrdersParams, OrderStatus } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { Input } from '../../components/ui/input';
import { formatBrl } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { formatInstant, orderStatusLabels } from './labels';

const statuses = Object.keys(orderStatusLabels) as OrderStatus[];

const selectClass = 'h-9 rounded-button border border-input bg-background px-2 text-sm';

/**
 * Every Buyer's Orders, newest first, narrowed by Event, status and part of the code. The filters live in the URL,
 * so a filtered list can be linked to (the dashboard links to its Event's Orders).
 */
export function AdminOrdersPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const filter: ListAdminOrdersParams = {
    eventId: searchParams.get('eventId') ?? undefined,
    status: (searchParams.get('status') as OrderStatus | null) ?? undefined,
    code: searchParams.get('code') ?? undefined,
  };
  const [code, setCode] = useState(filter.code ?? '');
  const events = useListAdminEvents({ query: { select: okBody } });
  const orders = useListAdminOrders(withoutBlanks(filter), { query: { select: okBody } });

  function apply(changes: Partial<ListAdminOrdersParams>) {
    const next = withoutBlanks({ ...filter, ...changes });
    setSearchParams(new URLSearchParams(next));
  }

  function submit(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault();
    apply({ code: code.trim() });
  }

  return (
    <>
      <h1 className="text-2xl font-semibold tracking-tight">Pedidos</h1>
      <form onSubmit={submit} className="mt-6 flex flex-wrap items-end gap-3 text-sm">
        <label className="grid gap-1">
          <span className="font-medium">Evento</span>
          <select
            className={selectClass}
            value={filter.eventId ?? ''}
            onChange={(event) => {
              apply({ eventId: event.target.value });
            }}
          >
            <option value="">Todos</option>
            {events.data?.map((event) => (
              <option key={event.id} value={event.id}>
                {event.name}
              </option>
            ))}
          </select>
        </label>
        <label className="grid gap-1">
          <span className="font-medium">Situação</span>
          <select
            className={selectClass}
            value={filter.status ?? ''}
            onChange={(event) => {
              apply({ status: (event.target.value || undefined) as OrderStatus | undefined });
            }}
          >
            <option value="">Todas</option>
            {statuses.map((status) => (
              <option key={status} value={status}>
                {orderStatusLabels[status]}
              </option>
            ))}
          </select>
        </label>
        <label className="grid gap-1">
          <span className="font-medium">Código</span>
          <Input
            className="h-9 w-40"
            value={code}
            placeholder="TG-…"
            onChange={(event) => {
              setCode(event.target.value);
            }}
          />
        </label>
        <Button type="submit" size="sm" variant="outline" className={adminButton}>
          Filtrar
        </Button>
      </form>

      <section className="mt-6 rounded-card border border-border">
        {orders.isPending && (
          <p role="status" className="p-4">
            Carregando pedidos…
          </p>
        )}
        {orders.isError && (
          <p role="alert" className="p-4">
            Não foi possível carregar os pedidos.
          </p>
        )}
        {orders.isSuccess &&
          (orders.data.length === 0 ? (
            <p className="p-4 text-muted-foreground">Nenhum pedido encontrado.</p>
          ) : (
            <table className="w-full text-left text-sm">
              <thead className="text-muted-foreground">
                <tr>
                  <th className="px-4 py-2 font-medium">Código</th>
                  <th className="px-4 py-2 font-medium">Evento</th>
                  <th className="px-4 py-2 font-medium">Comprador</th>
                  <th className="px-4 py-2 text-right font-medium">Ingressos</th>
                  <th className="px-4 py-2 text-right font-medium">Total</th>
                  <th className="px-4 py-2 font-medium">Criado em</th>
                  <th className="px-4 py-2 font-medium">Situação</th>
                </tr>
              </thead>
              <tbody>
                {orders.data.map((order) => (
                  <tr key={order.id} className="border-t border-border">
                    <td className="px-4 py-2 font-mono font-medium">
                      <Link to={`/admin/pedidos/${order.id}`} className="hover:underline">
                        {order.code}
                      </Link>
                    </td>
                    <td className="px-4 py-2">{order.eventName}</td>
                    <td className="px-4 py-2">
                      {order.buyerName}
                      <span className="block text-xs text-muted-foreground">{order.buyerEmail}</span>
                    </td>
                    <td className="px-4 py-2 text-right tabular-nums">{order.tickets}</td>
                    <td className="px-4 py-2 text-right tabular-nums">{formatBrl(order.total)}</td>
                    <td className="px-4 py-2 tabular-nums">{formatInstant(order.createdAt)}</td>
                    <td className="px-4 py-2">{orderStatusLabels[order.status]}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          ))}
        {orders.isSuccess && orders.data.length === 100 && (
          <p className="border-t border-border p-4 text-xs text-muted-foreground">
            Mostrando os 100 pedidos mais recentes: filtre para encontrar outros.
          </p>
        )}
      </section>
    </>
  );
}

function withoutBlanks(params: ListAdminOrdersParams): ListAdminOrdersParams {
  return Object.fromEntries(Object.entries(params).filter(([, value]) => value));
}
