import type { EventCategory } from '../../api/generated/model';
import { cn } from '../../lib/cn';
import { cardColor, categories } from './categories';

/** The Event's flat-colour block. Real cover images arrive with the Admin's upload. */
export function EventCover({
  eventId,
  category,
  className,
}: {
  eventId: string;
  category: EventCategory;
  className?: string;
}) {
  const color = cardColor(eventId);
  return (
    <div
      aria-hidden="true"
      className={cn('relative flex items-center justify-center overflow-hidden', color.background, className)}
    >
      <span className="absolute top-4 left-5 text-2xl text-accent">✦</span>
      <span className="absolute right-6 bottom-5 text-3xl text-accent">✦</span>
      <span className="text-7xl drop-shadow-sm">{categories[category].glyph}</span>
    </div>
  );
}
