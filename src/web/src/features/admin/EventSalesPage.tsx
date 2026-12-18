import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { useGetAdminEventSales } from '../../api/generated/admin-events/admin-events';
import type { DailySales, EventSales } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { formatBrl } from '../catalog/format';
import { okBody } from '../catalog/responses';
import { adminButton } from './adminStyles';
import { formatDay } from './labels';

/** One Event's dashboard: totals, per Ticket Type, and the Tickets paid each day at the venue. */
export function EventSalesPage() {
  const { id = '' } = useParams();
  const sales = useGetAdminEventSales(id, { query: { select: okBody } });

  if (sales.isPending) {
    return <p role="status">Carregando vendas…</p>;
  }

  if (sales.isError) {
    return <p role="alert">Não foi possível carregar as vendas deste evento.</p>;
  }

  return <Dashboard sales={sales.data} />;
}

function Dashboard({ sales }: { sales: EventSales }) {
  return (
    <>
      <div className="flex items-center justify-between gap-4">
        <h1 className="text-2xl font-semibold tracking-tight">{`Vendas · ${sales.eventName}`}</h1>
        <Button asChild size="sm" variant="outline" className={adminButton}>
          <Link to={`/admin/pedidos?eventId=${sales.eventId}`}>Ver pedidos</Link>
        </Button>
      </div>

      <ul aria-label="Resumo" className="mt-6 grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <StatTile label="Vendidos" value={String(sales.sold)} />
        <StatTile label="Reservados agora" value={String(sales.reserved)} />
        <StatTile label="Disponíveis" value={String(sales.available)} />
        <StatTile label="Receita" value={formatBrl(sales.revenue)} />
      </ul>

      <section className="mt-8 rounded-card border border-border">
        <h2 className="border-b border-border px-4 py-3 text-sm font-semibold">Por tipo de ingresso</h2>
        <table className="w-full text-left text-sm">
          <thead className="text-muted-foreground">
            <tr>
              <th className="px-4 py-2 font-medium">Tipo</th>
              <th className="px-4 py-2 text-right font-medium">Preço</th>
              <th className="px-4 py-2 text-right font-medium">Capacidade</th>
              <th className="px-4 py-2 text-right font-medium">Vendidos</th>
              <th className="px-4 py-2 text-right font-medium">Reservados</th>
              <th className="px-4 py-2 text-right font-medium">Disponíveis</th>
              <th className="px-4 py-2 text-right font-medium">Receita</th>
            </tr>
          </thead>
          <tbody className="tabular-nums">
            {sales.ticketTypes.map((type) => (
              <tr key={type.id} className="border-t border-border">
                <td className="px-4 py-2 font-medium">{type.name}</td>
                <td className="px-4 py-2 text-right">{formatBrl(type.price)}</td>
                <td className="px-4 py-2 text-right">{type.capacity}</td>
                <td className="px-4 py-2 text-right">{type.sold}</td>
                <td className="px-4 py-2 text-right">{type.reserved}</td>
                <td className="px-4 py-2 text-right">{type.available}</td>
                <td className="px-4 py-2 text-right">{formatBrl(type.revenue)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </section>

      <DailySalesChart daily={sales.daily} />
    </>
  );
}

function StatTile({ label, value }: { label: string; value: string }) {
  return (
    <li className="rounded-card border border-border p-4">
      <p className="text-sm text-muted-foreground">{label}</p>
      <p className="mt-1 text-2xl font-semibold tabular-nums">{value}</p>
    </li>
  );
}

const ticketsText = (tickets: number) => (tickets === 1 ? '1 ingresso' : `${String(tickets)} ingressos`);

/** Bar height of the plot area, in pixels. */
const plotHeight = 160;

/**
 * Tickets paid per day: one series, so no legend (the title names it). Bars rise from the baseline with rounded
 * tops; hovering or focusing one tells its day, tickets and revenue. The same numbers are a table away.
 */
function DailySalesChart({ daily }: { daily: DailySales[] }) {
  const [asTable, setAsTable] = useState(false);
  const [active, setActive] = useState<string | null>(null);
  const max = Math.max(1, ...daily.map((day) => day.tickets));

  return (
    <section className="mt-8 rounded-card border border-border">
      <div className="flex items-center justify-between gap-4 border-b border-border px-4 py-3">
        <h2 id="daily-sales-title" className="text-sm font-semibold">
          Ingressos vendidos por dia
        </h2>
        {daily.length > 0 && (
          <Button
            size="sm"
            variant="ghost"
            className={adminButton}
            onClick={() => {
              setAsTable(!asTable);
            }}
          >
            {asTable ? 'Ver como gráfico' : 'Ver como tabela'}
          </Button>
        )}
      </div>
      {daily.length === 0 ? (
        <p className="p-4 text-sm text-muted-foreground">Nenhuma venda ainda.</p>
      ) : asTable ? (
        <table className="w-full text-left text-sm">
          <thead className="text-muted-foreground">
            <tr>
              <th className="px-4 py-2 font-medium">Dia</th>
              <th className="px-4 py-2 text-right font-medium">Ingressos</th>
              <th className="px-4 py-2 text-right font-medium">Receita</th>
            </tr>
          </thead>
          <tbody className="tabular-nums">
            {daily.map((day) => (
              <tr key={day.date} className="border-t border-border">
                <td className="px-4 py-2">{formatDay(day.date)}</td>
                <td className="px-4 py-2 text-right">{day.tickets}</td>
                <td className="px-4 py-2 text-right">{formatBrl(day.revenue)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <figure aria-labelledby="daily-sales-title" className="px-4 pt-6 pb-3">
          <div className="flex gap-3">
            <div
              aria-hidden
              className="flex flex-col justify-between text-right text-xs text-muted-foreground tabular-nums"
              style={{ height: plotHeight }}
            >
              <span>{max}</span>
              <span>0</span>
            </div>
            <ul
              className="relative flex flex-1 items-end gap-[2px] border-b border-border"
              style={{ height: plotHeight }}
            >
              {daily.map((day) => {
                const label = `${formatDay(day.date)}: ${ticketsText(day.tickets)}, ${formatBrl(day.revenue)}`;
                return (
                  <li
                    key={day.date}
                    aria-label={label}
                    tabIndex={0}
                    className="group relative flex h-full min-w-0 flex-1 items-end outline-none"
                    onMouseEnter={() => {
                      setActive(day.date);
                    }}
                    onMouseLeave={() => {
                      setActive(null);
                    }}
                    onFocus={() => {
                      setActive(day.date);
                    }}
                    onBlur={() => {
                      setActive(null);
                    }}
                  >
                    <span
                      className="mx-auto block w-full max-w-10 rounded-t-[4px] bg-[#2370cd] group-hover:bg-[#1b64be] group-focus-visible:ring-2 group-focus-visible:ring-ring"
                      style={{ height: `${String((day.tickets / max) * 100)}%` }}
                    />
                    {active === day.date && (
                      <span
                        role="tooltip"
                        className="pointer-events-none absolute bottom-full left-1/2 z-10 mb-2 -translate-x-1/2 rounded-button border border-border bg-popover px-2 py-1 text-xs whitespace-nowrap text-popover-foreground shadow-sm"
                      >
                        {label}
                      </span>
                    )}
                  </li>
                );
              })}
            </ul>
          </div>
          <div aria-hidden className="ml-8 flex gap-[2px] pt-1 text-xs text-muted-foreground">
            {daily.map((day, index) => (
              <span key={day.date} className="min-w-0 flex-1 text-center">
                {/* Every day labelled while they fit; otherwise the first, the last and every seventh. */}
                {daily.length <= 14 || index === 0 || index === daily.length - 1 || index % 7 === 0
                  ? formatDay(day.date)
                  : ''}
              </span>
            ))}
          </div>
        </figure>
      )}
    </section>
  );
}
