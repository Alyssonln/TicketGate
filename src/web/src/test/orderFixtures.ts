import { http, HttpResponse } from 'msw';
import type { OrderDetails } from '../api/generated/model';
import { server } from './server';

export const anOrderId = '0193f7a1-b2c3-7d4e-8f9a-0b1c2d3e4f50';

export const aPixCopiaECola =
  '00020101021226700014br.gov.bcb.pix2548pix.ticketgate.invalid/qr/abc5204000053039865802BR6304ABCD';

/** An Order awaiting payment whose Pix Charge has a quarter of an hour left. */
export function anOrder(overrides: Partial<OrderDetails> = {}): OrderDetails {
  const now = Date.now();
  return {
    id: anOrderId,
    code: 'TG-7K3Q9X',
    status: 'AwaitingPayment',
    eventId: '00000000-0000-7000-8000-0000000000e1',
    eventName: 'Festival Aurora',
    venue: 'Arena Paulista',
    city: 'São Paulo',
    state: 'SP',
    timeZone: 'America/Sao_Paulo',
    // Sat, 20 Mar 2027, 21:00 in São Paulo (UTC-3).
    eventStartsAt: '2027-03-21T00:00:00Z',
    items: [
      {
        ticketTypeId: '00000000-0000-7000-8000-0000000000a1',
        ticketTypeName: 'Pista',
        unitPrice: 180,
        quantity: 2,
        subtotal: 360,
      },
    ],
    total: 360,
    // A second and a half short of 15 minutes, so the countdown reads 14:5x whatever the test's pace.
    expiresAt: new Date(now + 17 * 60_000 - 1500).toISOString(),
    charge: {
      pixCopiaECola:
        '00020101021226700014br.gov.bcb.pix2548pix.ticketgate.invalid/qr/abc5204000053039865802BR6304ABCD',
      expiresAt: new Date(now + 15 * 60_000 - 1500).toISOString(),
    },
    refund: null,
    ...overrides,
  };
}

/** A fake Orders API for one Buyer, recording what the SPA sends. */
export function serveOrders(initial: OrderDetails | null = null) {
  const state = {
    order: initial,
    placed: [] as { body: unknown; idempotencyKey: string | null }[],
    cancelled: 0,
  };
  server.use(
    http.get('*/api/orders/:id', ({ params }) =>
      state.order?.id === params.id
        ? HttpResponse.json(state.order)
        : HttpResponse.json({ status: 404, title: 'Pedido não encontrado.' }, { status: 404 }),
    ),
    http.post('*/api/orders/:id/cancel', () => {
      if (!state.order) {
        return HttpResponse.json({ status: 404, title: 'Pedido não encontrado.' }, { status: 404 });
      }
      state.cancelled += 1;
      state.order = { ...state.order, status: 'Cancelled' };
      return HttpResponse.json(state.order);
    }),
  );
  return state;
}

/** POST /api/orders answers with this Order (201), or with the given problem. */
export function servePlaceOrder(
  state: ReturnType<typeof serveOrders>,
  outcome: OrderDetails | { status: number; title: string; code: string; [key: string]: unknown },
) {
  server.use(
    http.post('*/api/orders', async ({ request }) => {
      state.placed.push({
        body: await request.json(),
        idempotencyKey: request.headers.get('Idempotency-Key'),
      });
      if (typeof outcome.status === 'number') {
        return HttpResponse.json(outcome, { status: outcome.status });
      }
      state.order = outcome;
      return HttpResponse.json(outcome, { status: 201 });
    }),
  );
}
