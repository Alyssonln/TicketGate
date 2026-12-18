import { http, HttpResponse } from 'msw';
import { getListMyTicketsMockHandler } from '../api/generated/tickets/tickets.msw';
import type { TicketView } from '../api/generated/model';
import { server } from './server';

/** A valid Ticket for the Festival Aurora, with its QR and no Holder yet. */
export function aTicket(overrides: Partial<TicketView> = {}): TicketView {
  return {
    id: '00000000-0000-7000-8000-0000000000t1',
    orderCode: 'TG-7K3Q9X',
    eventId: '00000000-0000-7000-8000-0000000000e1',
    eventName: 'Festival Aurora',
    venue: 'Arena Paulista',
    city: 'São Paulo',
    state: 'SP',
    timeZone: 'America/Sao_Paulo',
    // Sat, 20 Mar 2027, 21:00 in São Paulo (UTC-3).
    eventStartsAt: '2027-03-21T00:00:00Z',
    ticketTypeName: 'Pista',
    status: 'Valid',
    qrCode: 'q3Vt7mXo1hLk2Zr9bNcA0w',
    holderName: null,
    holderCpf: null,
    checkedInAt: null,
    cancellation: null,
    refund: null,
    ...overrides,
  };
}

/** GET /api/tickets answers with these. */
export function serveTickets(tickets: TicketView[]) {
  server.use(getListMyTicketsMockHandler(tickets));
}

type Problem = { status: number; title: string; code?: string; errors?: Record<string, string[]> };

/**
 * A fake Tickets API for one Buyer, recording what the SPA sends. Setting a Holder answers with
 * `holderOutcome` when given (a refusal), and otherwise keeps it the way the API does: a null CPF keeps
 * the current one, an empty one removes it, and it is shown masked.
 */
export function serveTicketsApi(initial: TicketView[], holderOutcome?: Problem) {
  const state = {
    tickets: initial,
    holders: [] as unknown[],
    regenerated: 0,
    cancellations: [] as unknown[],
  };
  const replace = (id: string, change: Partial<TicketView>) => {
    state.tickets = state.tickets.map((t) => (t.id === id ? { ...t, ...change } : t));
    return state.tickets.find((t) => t.id === id);
  };
  server.use(
    http.get('*/api/tickets', () => HttpResponse.json(state.tickets)),
    http.put('*/api/tickets/:id/holder', async ({ params, request }) => {
      const body = (await request.json()) as { name?: string | null; cpf?: string | null };
      state.holders.push(body);
      if (holderOutcome) {
        return HttpResponse.json(holderOutcome, { status: holderOutcome.status });
      }
      const cpf = body.cpf?.replace(/\D/g, '');
      return HttpResponse.json(
        replace(String(params.id), {
          holderName: body.name?.trim() || null,
          ...(cpf === undefined
            ? {}
            : { holderCpf: cpf ? `***.${cpf.slice(3, 6)}.${cpf.slice(6, 9)}-**` : null }),
        }),
      );
    }),
    http.post('*/api/tickets/:id/cancellation', async ({ params, request }) => {
      const body = (await request.json()) as { reason?: string | null };
      state.cancellations.push(body);
      return HttpResponse.json(
        replace(String(params.id), {
          status: 'CancellationRequested',
          qrCode: null,
          cancellation: {
            status: 'Pending',
            reason: body.reason?.trim() || null,
            refusalReason: null,
            requestedAt: '2027-01-10T12:00:00Z',
            decidedAt: null,
          },
        }),
      );
    }),
    http.post('*/api/tickets/:id/qr', ({ params }) => {
      state.regenerated += 1;
      return HttpResponse.json(
        replace(String(params.id), { qrCode: `novo-token-${String(state.regenerated)}` }),
      );
    }),
  );
  return state;
}
