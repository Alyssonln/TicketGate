import { Link } from 'react-router';
import type { EventSummary } from '../../api/generated/model';
import { Button } from '../../components/ui/button';
import { DateBlock } from './DateBlock';
import { formatBrl, formatEventTime } from './format';
import { LowStock } from './LowStock';
import { isLowStock, salesNotice } from './salesStatus';

/** "Próximos eventos": one row per Event with its date block, time and place, and how to buy. */
export function UpcomingEventList({ events }: { events: EventSummary[] }) {
  if (events.length === 0) {
    return <p className="py-8 text-muted-foreground">Nenhum evento encontrado.</p>;
  }

  return (
    <ul aria-label="Próximos eventos" className="space-y-3">
      {events.map((event) => {
        const notice = salesNotice(event);
        return (
          <li
            key={event.id}
            className="flex flex-wrap items-center gap-5 rounded-card border-2 border-border bg-card p-4 sm:flex-nowrap"
          >
            <DateBlock eventId={event.id} startsAt={event.startsAt} timeZone={event.timeZone} />
            <div className="min-w-0 flex-1">
              <Link to={`/eventos/${event.id}`} className="font-bold hover:underline">
                {event.name}
              </Link>
              <p className="text-sm text-muted-foreground">
                {`${formatEventTime(event.startsAt, event.timeZone)} · ${event.venue}, ${event.city} - ${event.state}`}
              </p>
              {event.lowestPrice !== null && event.salesStatus === 'Open' && (
                <p className="mt-1 text-sm">a partir de {formatBrl(event.lowestPrice)}</p>
              )}
              {event.salesStatus === 'Open' && isLowStock(event.availableTickets) && (
                <div className="mt-1">
                  <LowStock available={event.availableTickets} />
                </div>
              )}
            </div>
            {notice ? (
              <span className="text-sm font-semibold text-muted-foreground sm:w-48 sm:text-right">
                {notice}
              </span>
            ) : (
              <Button asChild>
                <Link to={`/eventos/${event.id}`} aria-label={`Ingressos para ${event.name}`}>
                  Ingressos
                </Link>
              </Button>
            )}
          </li>
        );
      })}
    </ul>
  );
}
