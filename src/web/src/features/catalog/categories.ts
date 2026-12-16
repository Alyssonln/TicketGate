import type { EventCategory } from '../../api/generated/model';

export interface CategoryInfo {
  label: string;
  /** Used in the URL: /?categoria=esportes */
  slug: string;
  /** Stands in for the cover image until Events have one. */
  glyph: string;
}

export const categories: Record<EventCategory, CategoryInfo> = {
  Shows: { label: 'Shows', slug: 'shows', glyph: '🎤' },
  Sports: { label: 'Esportes', slug: 'esportes', glyph: '⚽' },
  TheaterAndComedy: { label: 'Teatro & Comédia', slug: 'teatro-e-comedia', glyph: '🎭' },
};

export const categoryList = Object.entries(categories) as [EventCategory, CategoryInfo][];

export function categoryFromSlug(slug: string | null): EventCategory | undefined {
  return categoryList.find(([, info]) => info.slug === slug)?.[0];
}

/** The flat card colours of the identity, with a readable ink for each. */
const cardColors = [
  { background: 'bg-event-violet', text: 'text-white' },
  { background: 'bg-event-lime', text: 'text-foreground' },
  { background: 'bg-event-pink', text: 'text-foreground' },
  { background: 'bg-event-sky', text: 'text-foreground' },
  { background: 'bg-event-orange', text: 'text-foreground' },
  { background: 'bg-event-graphite', text: 'text-white' },
] as const;

/** A stable colour per Event, so it looks the same in every list and on its page. */
export function cardColor(eventId: string) {
  let hash = 0;
  for (const char of eventId) {
    hash = (hash * 31 + char.charCodeAt(0)) >>> 0;
  }
  return cardColors[hash % cardColors.length];
}
