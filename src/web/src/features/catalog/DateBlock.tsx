import { cn } from '../../lib/cn';
import { cardColor } from './categories';
import { dateBlock } from './format';

/** Weekday, day and month of an Event's start at the venue, on the Event's flat colour. */
export function DateBlock({
  eventId,
  startsAt,
  timeZone,
}: {
  eventId: string;
  startsAt: string;
  timeZone: string;
}) {
  const { weekday, day, month } = dateBlock(startsAt, timeZone);
  const color = cardColor(eventId);
  return (
    <div
      className={cn(
        'w-20 shrink-0 rounded-card border-2 border-border py-2 text-center',
        color.background,
        color.text,
      )}
    >
      <div className="text-[10px] font-bold">{weekday}</div>
      <div className="font-display-caps text-3xl">{day}</div>
      <div className="text-[10px] font-bold">{month}</div>
    </div>
  );
}
