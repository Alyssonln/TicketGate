import { getListMyTicketsMockHandler } from '../api/generated/tickets/tickets.msw';
import type { TicketView } from '../api/generated/model';
import { server } from './server';

/** A valid Ticket for the Festival Aurora, with its QR. */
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
    ...overrides,
  };
}

/** GET /api/tickets answers with these. */
export function serveTickets(tickets: TicketView[]) {
  server.use(getListMyTicketsMockHandler(tickets));
}
