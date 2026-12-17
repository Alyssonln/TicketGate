import type { EventDetails, EventSummary, TicketTypeAvailability } from '../api/generated/model';

let sequence = 0;
const nextId = () => `00000000-0000-7000-8000-${String(++sequence).padStart(12, '0')}`;

/** An Event on sale in São Paulo; override what the test is about. */
export function anEventSummary(overrides: Partial<EventSummary> = {}): EventSummary {
  return {
    id: nextId(),
    name: 'Festival Aurora',
    category: 'Shows',
    venue: 'Arena Paulista',
    city: 'São Paulo',
    state: 'SP',
    timeZone: 'America/Sao_Paulo',
    // Sat, 20 Mar 2027, 21:00 in São Paulo (UTC-3).
    startsAt: '2027-03-21T00:00:00Z',
    endsAt: '2027-03-21T05:00:00Z',
    salesStartAt: null,
    salesStatus: 'Open',
    lowestPrice: 90,
    availableTickets: 300,
    coverImageId: null,
    ...overrides,
  };
}

export function aTicketType(overrides: Partial<TicketTypeAvailability> = {}): TicketTypeAvailability {
  return { id: nextId(), name: 'Pista', price: 180, available: 100, ...overrides };
}

export function anEventDetails(overrides: Partial<EventDetails> = {}): EventDetails {
  const summary = anEventSummary();
  return {
    id: summary.id,
    name: summary.name,
    category: summary.category,
    venue: summary.venue,
    city: summary.city,
    state: summary.state,
    timeZone: summary.timeZone,
    startsAt: summary.startsAt,
    endsAt: summary.endsAt,
    salesStartAt: summary.salesStartAt,
    salesStatus: summary.salesStatus,
    description: 'Uma noite inteira de pop e MPB.',
    purchaseLimit: 6,
    ticketTypes: [aTicketType()],
    coverImageId: null,
    ...overrides,
  };
}

/** The closest list item around an element (a row of a list), failing loudly when there is none. */
export function rowOf(element: HTMLElement): HTMLElement {
  const row = element.closest('li');
  if (!row) {
    throw new Error('The element is not inside a list item.');
  }
  return row;
}
