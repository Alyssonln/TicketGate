import type { TicketTypeAvailability } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { cn } from '../../lib/cn';
import { formatBrl } from './format';
import { LowStock } from './LowStock';
import { isLowStock } from './salesStatus';

export type PriceOrder = 'asc' | 'desc';

/**
 * The Ticket Types of an Event ordered by price, each with its unit price and the total for the chosen
 * quantity. Types without enough stock for that quantity are shown but disabled ("indisponível para N").
 * Once a quantity is chosen, each available type can be bought (`onBuy`).
 */
export function TicketTypeList({
  ticketTypes,
  quantity,
  order,
  onBuy,
  buying = false,
}: {
  ticketTypes: TicketTypeAvailability[];
  quantity: number | null;
  order: PriceOrder;
  onBuy?: (ticketType: TicketTypeAvailability) => void;
  /** While an Order is being placed: no second one. */
  buying?: boolean;
}) {
  const sorted = ticketTypes.toSorted((a, b) => (order === 'asc' ? a.price - b.price : b.price - a.price));

  return (
    <ul aria-label="Tipos de ingresso" className="space-y-3">
      {sorted.map((ticketType) => {
        const soldOut = ticketType.available === 0;
        const notEnough = !soldOut && quantity !== null && ticketType.available < quantity;
        const disabled = soldOut || notEnough;
        return (
          <li
            key={ticketType.id}
            aria-disabled={disabled || undefined}
            className={cn(
              'flex items-center gap-4 rounded-card border-2 border-border p-5',
              disabled ? 'opacity-50' : 'bg-card',
            )}
          >
            <div className="flex-1">
              <h3 className="font-display-caps text-xl">{ticketType.name}</h3>
              <div className="mt-1 flex flex-wrap items-center gap-2 text-xs">
                {soldOut ? (
                  <span>Esgotado</span>
                ) : isLowStock(ticketType.available) ? (
                  <LowStock available={ticketType.available} />
                ) : (
                  <span>Disponível</span>
                )}
                {notEnough && <span className="font-semibold">indisponível para {quantity}</span>}
              </div>
            </div>
            <div className="text-right">
              <div className="font-display-caps text-2xl">{formatBrl(ticketType.price)}</div>
              <div className="text-xs text-muted-foreground">
                {quantity === null ? 'por ingresso' : `${formatBrl(ticketType.price * quantity)} no total`}
              </div>
            </div>
            {onBuy && quantity !== null && !disabled && (
              <Button
                aria-label={`Comprar ${ticketType.name}`}
                disabled={buying}
                onClick={() => {
                  onBuy(ticketType);
                }}
              >
                Comprar
              </Button>
            )}
          </li>
        );
      })}
    </ul>
  );
}
