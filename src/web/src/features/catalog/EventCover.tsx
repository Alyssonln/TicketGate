import type { EventCategory } from '../../api/generated/model';
import { cn } from '../../lib/cn';
import { cardColor, categories } from './categories';

/**
 * The Event's cover image, over its flat-colour block (seen while the image loads, or if it has none).
 * Without `alt` the cover is decorative: the Event's name is next to it.
 */
export function EventCover({
  eventId,
  category,
  coverImageId,
  alt = '',
  className,
}: {
  eventId: string;
  category: EventCategory;
  coverImageId: string | null;
  alt?: string;
  className?: string;
}) {
  const color = cardColor(eventId);
  return (
    <div
      className={cn('relative flex items-center justify-center overflow-hidden', color.background, className)}
    >
      <span aria-hidden="true" className="absolute top-4 left-5 text-2xl text-accent">
        ✦
      </span>
      <span aria-hidden="true" className="absolute right-6 bottom-5 text-3xl text-accent">
        ✦
      </span>
      <span aria-hidden="true" className="text-7xl drop-shadow-sm">
        {categories[category].glyph}
      </span>
      {coverImageId && (
        <img
          src={`/api/images/${coverImageId}`}
          alt={alt}
          loading="lazy"
          className="absolute inset-0 size-full object-cover"
        />
      )}
    </div>
  );
}
