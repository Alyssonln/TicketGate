import type { EventSummary } from '../../api/generated/model';
import { formatDayAndTime } from './format';

/** At or under this many units left, Buyers are told to hurry ("Restam só N"). */
export const LowStockThreshold = 5;

export function isLowStock(available: number): boolean {
  return available > 0 && available <= LowStockThreshold;
}

/**
 * What to say instead of a buy link when sales are not open: not yet, over, or sold out.
 * Null while sales are open. Sales opening times are the venue's, like every Event time.
 */
export function salesNotice(
  event: Pick<EventSummary, 'salesStatus' | 'salesStartAt' | 'timeZone'>,
): string | null {
  switch (event.salesStatus) {
    case 'NotYetOpen':
      return event.salesStartAt
        ? `Vendas abrem em ${formatDayAndTime(event.salesStartAt, event.timeZone)}`
        : 'Vendas em breve';
    case 'Closed':
      return 'Vendas encerradas';
    case 'SoldOut':
      return 'Esgotado';
    case 'Open':
      return null;
  }
}
