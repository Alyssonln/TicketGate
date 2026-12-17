import { Link } from 'react-router';
import type { EventSummary } from '../../api/generated/model';
import { EventCover } from './EventCover';
import { dateBlock, formatBrl } from './format';
import { LowStock } from './LowStock';
import { isLowStock } from './salesStatus';

/** "Em alta": a horizontally scrolling row of the Events selling fastest. */
export function TrendingCarousel({ events }: { events: EventSummary[] }) {
  return (
    <ul aria-label="Em alta" className="-mx-5 flex snap-x scroll-px-5 gap-6 overflow-x-auto px-5 pb-3">
      {events.map((event) => {
        const { day, month } = dateBlock(event.startsAt, event.timeZone);
        return (
          <li key={event.id} className="w-72 shrink-0 snap-start">
            <Link to={`/eventos/${event.id}`} className="group block">
              <EventCover
                eventId={event.id}
                category={event.category}
                coverImageId={event.coverImageId}
                className="h-48 rounded-card border-2 border-border transition group-hover:-translate-y-1"
              />
              <div className="mt-3 text-lg font-bold group-hover:underline">{event.name}</div>
            </Link>
            <div className="text-sm text-muted-foreground">
              {day} {month} · {event.city}
            </div>
            {event.lowestPrice !== null && (
              <div className="mt-1 text-sm">a partir de {formatBrl(event.lowestPrice)}</div>
            )}
            {isLowStock(event.availableTickets) && (
              <div className="mt-1">
                <LowStock available={event.availableTickets} />
              </div>
            )}
          </li>
        );
      })}
    </ul>
  );
}
