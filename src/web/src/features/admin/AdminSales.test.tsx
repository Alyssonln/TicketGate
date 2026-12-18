import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import type {
  AdminEventListItem,
  AdminOrderDetails,
  AdminOrderListItem,
  AdminTicketView,
  EventSales,
} from '../../api/generated/model';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { anAdmin, serveSession } from '../../test/sessionFixtures';

const eventId = '00000000-0000-7000-8000-0000000000e1';
const orderId = '00000000-0000-7000-8000-0000000000o1';

const anEvent: AdminEventListItem = {
  id: eventId,
  name: 'Festival Aurora',
  category: 'Shows',
  status: 'Published',
  city: 'São Paulo',
  state: 'SP',
  timeZone: 'America/Sao_Paulo',
  startsAt: '2027-03-21T00:00:00Z',
};

const sales: EventSales = {
  eventId,
  eventName: 'Festival Aurora',
  timeZone: 'America/Sao_Paulo',
  sold: 3,
  reserved: 3,
  available: 104,
  revenue: 760,
  ticketTypes: [
    {
      id: 't1',
      name: 'Pista',
      price: 180,
      capacity: 100,
      sold: 2,
      reserved: 3,
      available: 95,
      revenue: 360,
    },
    { id: 't2', name: 'VIP', price: 400, capacity: 10, sold: 1, reserved: 0, available: 9, revenue: 400 },
  ],
  daily: [
    { date: '2026-12-16', tickets: 2, revenue: 360 },
    { date: '2026-12-17', tickets: 0, revenue: 0 },
    { date: '2026-12-18', tickets: 1, revenue: 400 },
  ],
};

function anOrderRow(overrides: Partial<AdminOrderListItem> = {}): AdminOrderListItem {
  return {
    id: orderId,
    code: 'TG-7K3Q9X',
    status: 'Paid',
    eventId,
    eventName: 'Festival Aurora',
    buyerName: 'Ana Souza',
    buyerEmail: 'ana@example.com',
    tickets: 2,
    total: 360,
    createdAt: '2026-12-16T12:00:00Z',
    ...overrides,
  };
}

const anOrder: AdminOrderDetails = {
  id: orderId,
  code: 'TG-7K3Q9X',
  status: 'Paid',
  eventId,
  eventName: 'Festival Aurora',
  buyerName: 'Ana Souza',
  buyerEmail: 'ana@example.com',
  items: [{ ticketTypeName: 'Pista', unitPrice: 180, quantity: 2 }],
  total: 360,
  createdAt: '2026-12-16T12:00:00Z',
  expiresAt: '2026-12-16T12:17:00Z',
  timeline: [
    { at: '2026-12-16T12:00:00Z', kind: 'OrderPlaced', detail: '2 × Pista', actorName: null },
    { at: '2026-12-16T12:00:00Z', kind: 'ChargeIssued', detail: null, actorName: null },
    { at: '2026-12-16T12:03:00Z', kind: 'PixReceived', detail: 'Pix E9999 · R$ 360,00', actorName: null },
    { at: '2026-12-16T12:03:00Z', kind: 'Paid', detail: null, actorName: null },
    { at: '2026-12-16T12:03:00Z', kind: 'TicketsIssued', detail: '2 ingressos', actorName: null },
    {
      at: '2026-12-16T12:03:30Z',
      kind: 'DuplicatePixIgnored',
      detail: 'Pix E9999, já recebido',
      actorName: null,
    },
    {
      at: '2026-12-16T13:00:00Z',
      kind: 'AdminAction',
      detail: 'TicketCancelled',
      actorName: 'Administradora Bia',
    },
  ],
};

/** Intl puts a no-break space in "R$ 360,00"; compare text as a reader sees it. */
function normalize(text: string | null | undefined) {
  return text?.replace(/\s/g, ' ');
}

function serveAdminSales() {
  const requests: URL[] = [];
  server.use(
    http.get('*/api/admin/events', () => HttpResponse.json([anEvent])),
    http.get(`*/api/admin/events/${eventId}/sales`, () => HttpResponse.json(sales)),
    http.get('*/api/admin/orders', ({ request }) => {
      const url = new URL(request.url);
      requests.push(url);
      return HttpResponse.json(
        url.searchParams.get('status') === 'Expired'
          ? [anOrderRow({ id: 'o2', code: 'TG-EXP123', status: 'Expired' })]
          : [anOrderRow()],
      );
    }),
    http.get(`*/api/admin/orders/${orderId}`, () => HttpResponse.json(anOrder)),
    http.get('*/api/admin/tickets', ({ request }) => {
      requests.push(new URL(request.url));
      const ticket: AdminTicketView = {
        id: 'k1',
        orderId,
        orderCode: 'TG-7K3Q9X',
        eventName: 'Festival Aurora',
        ticketTypeName: 'Pista',
        status: 'Valid',
        buyerName: 'Ana Souza',
        buyerEmail: 'ana@example.com',
        holderName: 'Bruno Lima',
        holderCpf: '***.982.247-**',
        checkedInAt: null,
      };
      return HttpResponse.json([ticket]);
    }),
  );
  return requests;
}

describe('the sales dashboard', () => {
  it('shows sold, reserved, available and revenue, per ticket type and in total', async () => {
    serveSession(anAdmin());
    serveAdminSales();

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}/vendas` });

    expect(await screen.findByRole('heading', { name: 'Vendas · Festival Aurora' })).toBeInTheDocument();
    const totals = screen.getByRole('list', { name: 'Resumo' });
    expect(within(totals).getByText('Vendidos').nextSibling).toHaveTextContent('3');
    expect(within(totals).getByText('Reservados agora').nextSibling).toHaveTextContent('3');
    expect(within(totals).getByText('Disponíveis').nextSibling).toHaveTextContent('104');
    expect(within(totals).getByText('Receita').nextSibling).toHaveTextContent('R$ 760,00');
    const vip = screen.getByRole('row', { name: /VIP/ });
    expect(
      within(vip)
        .getAllByRole('cell')
        .map((cell) => normalize(cell.textContent)),
    ).toEqual(['VIP', 'R$ 400,00', '10', '1', '0', '9', 'R$ 400,00']);
  });

  it('charts the tickets sold each day, days without sales included, with a table of the same numbers', async () => {
    serveSession(anAdmin());
    serveAdminSales();

    renderWithProviders(<App />, { route: `/admin/eventos/${eventId}/vendas` });

    const chart = await screen.findByRole('figure', { name: 'Ingressos vendidos por dia' });
    expect(
      within(chart)
        .getAllByRole('listitem')
        .map((bar) => normalize(bar.getAttribute('aria-label'))),
    ).toEqual([
      '16/12: 2 ingressos, R$ 360,00',
      '17/12: 0 ingressos, R$ 0,00',
      '18/12: 1 ingresso, R$ 400,00',
    ]);
    await userEvent.click(screen.getByRole('button', { name: 'Ver como tabela' }));
    const day = screen.getByRole('row', { name: /17\/12/ });
    expect(
      within(day)
        .getAllByRole('cell')
        .map((cell) => normalize(cell.textContent)),
    ).toEqual(['17/12', '0', 'R$ 0,00']);
  });

  it('is reached from the list of events', async () => {
    serveSession(anAdmin());
    serveAdminSales();

    renderWithProviders(<App />, { route: '/admin' });

    await userEvent.click(await screen.findByRole('link', { name: 'Vendas de Festival Aurora' }));

    expect(await screen.findByRole('heading', { name: 'Vendas · Festival Aurora' })).toBeInTheDocument();
  });
});

describe('the orders list', () => {
  it('lists orders and narrows them by status', async () => {
    serveSession(anAdmin());
    const requests = serveAdminSales();

    renderWithProviders(<App />, { route: '/admin/pedidos' });

    expect(await screen.findByRole('link', { name: 'TG-7K3Q9X' })).toHaveAttribute(
      'href',
      `/admin/pedidos/${orderId}`,
    );
    await userEvent.selectOptions(screen.getByLabelText('Situação'), 'Expired');

    expect(await screen.findByRole('link', { name: 'TG-EXP123' })).toBeInTheDocument();
    expect(screen.getByRole('row', { name: /TG-EXP123/ })).toHaveTextContent('Expirado');
    expect(requests.at(-1)?.searchParams.get('status')).toBe('Expired');
  });

  it('narrows them by event and by code', async () => {
    serveSession(anAdmin());
    const requests = serveAdminSales();

    renderWithProviders(<App />, { route: '/admin/pedidos' });

    await screen.findByRole('link', { name: 'TG-7K3Q9X' });
    await userEvent.selectOptions(await screen.findByLabelText('Evento'), eventId);
    await userEvent.type(screen.getByLabelText('Código'), '7k3q');
    await userEvent.click(screen.getByRole('button', { name: 'Filtrar' }));

    await screen.findByRole('link', { name: 'TG-7K3Q9X' });
    const last = requests.at(-1);
    expect(last?.searchParams.get('eventId')).toBe(eventId);
    expect(last?.searchParams.get('code')).toBe('7k3q');
  });
});

describe('the order timeline', () => {
  it('tells what happened, repeated webhooks and administrators included', async () => {
    serveSession(anAdmin());
    serveAdminSales();

    renderWithProviders(<App />, { route: `/admin/pedidos/${orderId}` });

    expect(await screen.findByRole('heading', { name: 'Pedido TG-7K3Q9X' })).toBeInTheDocument();
    expect(screen.getByText('ana@example.com', { exact: false })).toBeInTheDocument();
    const timeline = screen.getByRole('list', { name: 'Linha do tempo' });
    expect(
      within(timeline)
        .getAllByRole('listitem')
        .map((entry) => entry.querySelector('strong')?.textContent),
    ).toEqual([
      'Pedido criado',
      'Cobrança Pix emitida',
      'Pix recebido (webhook)',
      'Pago',
      'Ingressos emitidos',
      'Webhook repetido ignorado',
      'Ação de administrador',
    ]);
    expect(within(timeline).getByText('Pix E9999, já recebido')).toBeInTheDocument();
    expect(within(timeline).getByText('TicketCancelled · Administradora Bia')).toBeInTheDocument();
  });
});

describe('the ticket search', () => {
  it('finds tickets by order code or buyer e-mail, the cpf masked', async () => {
    serveSession(anAdmin());
    const requests = serveAdminSales();

    renderWithProviders(<App />, { route: '/admin/ingressos' });

    await userEvent.type(
      await screen.findByLabelText('Código do pedido ou e-mail do comprador'),
      'TG-7K3Q9X',
    );
    await userEvent.click(screen.getByRole('button', { name: 'Buscar' }));

    const row = await screen.findByRole('row', { name: /Bruno Lima/ });
    expect(row).toHaveTextContent('***.982.247-**');
    expect(row).toHaveTextContent('Válido');
    expect(requests.at(-1)?.searchParams.get('search')).toBe('TG-7K3Q9X');
  });
});
