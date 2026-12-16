import type { EventCategory, ListEventsParams } from '../../api/generated/model';
import { categories, categoryFromSlug } from './categories';

/**
 * The home's filters live in the address (shareable, survive a reload):
 * /?q=jazz&categoria=shows&cidade=Manaus&data=fim-de-semana
 */
export const dateRanges = {
  hoje: 'Hoje',
  'fim-de-semana': 'Este fim de semana',
  '7-dias': 'Próximos 7 dias',
  '30-dias': 'Próximos 30 dias',
} as const;

export type DateRangeKey = keyof typeof dateRanges;

export interface CatalogFilters {
  search: string;
  category?: EventCategory;
  city: string;
  dateRange?: DateRangeKey;
}

export function readFilters(params: URLSearchParams): CatalogFilters {
  const data = params.get('data');
  return {
    search: params.get('q') ?? '',
    category: categoryFromSlug(params.get('categoria')),
    city: params.get('cidade') ?? '',
    dateRange: data && data in dateRanges ? (data as DateRangeKey) : undefined,
  };
}

export function writeFilters(filters: CatalogFilters): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.search) params.set('q', filters.search);
  if (filters.category) params.set('categoria', categories[filters.category].slug);
  if (filters.city) params.set('cidade', filters.city);
  if (filters.dateRange) params.set('data', filters.dateRange);
  return params;
}

/** The API query for the filters; date ranges count from the Buyer's today. */
export function toListParams(filters: CatalogFilters, today: Date): ListEventsParams {
  const range = filters.dateRange ? dateRangeFrom(filters.dateRange, today) : undefined;
  return {
    search: filters.search || undefined,
    category: filters.category,
    city: filters.city || undefined,
    from: range?.from,
    to: range?.to,
  };
}

function dateRangeFrom(key: DateRangeKey, today: Date): { from: string; to: string } {
  const plus = (days: number) => new Date(today.getFullYear(), today.getMonth(), today.getDate() + days);
  switch (key) {
    case 'hoje':
      return { from: isoDate(today), to: isoDate(today) };
    case 'fim-de-semana': {
      const weekday = today.getDay();
      if (weekday === 0) {
        return { from: isoDate(today), to: isoDate(today) };
      }
      const saturday = plus(6 - weekday);
      return { from: isoDate(saturday), to: isoDate(plus(7 - weekday)) };
    }
    case '7-dias':
      return { from: isoDate(today), to: isoDate(plus(6)) };
    case '30-dias':
      return { from: isoDate(today), to: isoDate(plus(29)) };
  }
}

/** yyyy-mm-dd of the local calendar date. */
function isoDate(date: Date): string {
  const pad = (value: number) => String(value).padStart(2, '0');
  return `${String(date.getFullYear())}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}
