import { vi } from 'vitest';
import { subscribeToOrderChanges } from '../features/orders/orderChanges';

/**
 * The real-time channel is replaced in every test (see setup.ts): nothing connects to a hub. This plays the
 * platform telling the open pages that an Order changed.
 */
export function pushOrderChanged(orderId: string) {
  for (const [listener] of vi.mocked(subscribeToOrderChanges).mock.calls) {
    listener(orderId);
  }
}
