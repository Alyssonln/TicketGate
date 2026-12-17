import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { getGetEventMockHandler } from '../../api/generated/events/events.msw';
import type { EventDetails } from '../../api/generated/model';
import { anEventDetails, aTicketType, rowOf } from '../../test/catalogFixtures';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { EventPage } from './EventPage';

function openEventPage(event: EventDetails) {
  server.use(getGetEventMockHandler(event));
  return renderWithProviders(<EventPage />, { route: `/eventos/${event.id}`, path: '/eventos/:id' });
}

async function chooseQuantity(quantity: number) {
  const dialog = await screen.findByRole('dialog', { name: 'Quantos ingressos?' });
  await userEvent.click(within(dialog).getByRole('button', { name: String(quantity) }));
}

function ticketTypeRows() {
  return within(screen.getByRole('list', { name: 'Tipos de ingresso' })).getAllByRole('listitem');
}

function ticketType(name: string) {
  return rowOf(within(screen.getByRole('list', { name: 'Tipos de ingresso' })).getByText(name));
}

describe('EventPage', () => {
  it('shows the cover the administrator uploaded', async () => {
    openEventPage(
      anEventDetails({
        name: 'Noite de Jazz',
        salesStatus: 'Closed',
        coverImageId: '00000000-0000-7000-8000-0000000000c1',
      }),
    );

    expect(await screen.findByRole('img', { name: 'Capa de Noite de Jazz' })).toHaveAttribute(
      'src',
      '/api/images/00000000-0000-7000-8000-0000000000c1',
    );
  });

  it('shows the event with its date and time at the venue, the place and the purchase limit', async () => {
    openEventPage(
      anEventDetails({
        name: 'Noite de Jazz',
        category: 'Shows',
        venue: 'Teatro do Rio Negro',
        city: 'Manaus',
        state: 'AM',
        timeZone: 'America/Manaus',
        // Fri, 9 Apr 2027, 20:00 in Manaus (UTC-4).
        startsAt: '2027-04-10T00:00:00Z',
        description: 'Quarteto Igarapé convida Lia Sax.',
        purchaseLimit: 4,
        salesStatus: 'Closed',
      }),
    );

    expect(await screen.findByRole('heading', { level: 1, name: 'Noite de Jazz' })).toBeInTheDocument();
    expect(
      screen.getByText('sexta-feira, 9 de abril de 2027 · 20:00 (horário de Manaus)'),
    ).toBeInTheDocument();
    expect(screen.getByText('Teatro do Rio Negro · Manaus - AM')).toBeInTheDocument();
    expect(screen.getByText('Quarteto Igarapé convida Lia Sax.')).toBeInTheDocument();
    expect(screen.getByText('Limite de 4 ingressos por pessoa')).toBeInTheDocument();
  });

  it('asks how many tickets first, offering 1 up to the purchase limit', async () => {
    openEventPage(anEventDetails({ purchaseLimit: 4 }));

    const dialog = await screen.findByRole('dialog', { name: 'Quantos ingressos?' });

    expect(
      within(dialog)
        .getAllByRole('button', { name: /^\d$/ })
        .map((button) => button.textContent),
    ).toEqual(['1', '2', '3', '4']);
  });

  it('lists ticket types cheapest first with the total for the chosen quantity', async () => {
    openEventPage(
      anEventDetails({
        ticketTypes: [
          aTicketType({ name: 'Meia', price: 90, available: 50 }),
          aTicketType({ name: 'Pista', price: 180, available: 100 }),
          aTicketType({ name: 'VIP', price: 420, available: 30 }),
        ],
      }),
    );

    await chooseQuantity(2);

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(ticketTypeRows().map((row) => within(row).getByRole('heading').textContent)).toEqual([
      'Meia',
      'Pista',
      'VIP',
    ]);
    expect(within(ticketType('Pista')).getByText('R$ 180,00')).toBeInTheDocument();
    expect(within(ticketType('Pista')).getByText('R$ 360,00 no total')).toBeInTheDocument();
  });

  it('can list the most expensive first', async () => {
    openEventPage(
      anEventDetails({
        ticketTypes: [
          aTicketType({ name: 'Meia', price: 90 }),
          aTicketType({ name: 'Pista', price: 180 }),
          aTicketType({ name: 'VIP', price: 420 }),
        ],
      }),
    );
    await chooseQuantity(1);

    await userEvent.selectOptions(screen.getByRole('combobox', { name: 'Ordenar por' }), 'Maior preço');

    expect(ticketTypeRows().map((row) => within(row).getByRole('heading').textContent)).toEqual([
      'VIP',
      'Pista',
      'Meia',
    ]);
  });

  it('disables ticket types without enough stock for the chosen quantity', async () => {
    openEventPage(
      anEventDetails({
        ticketTypes: [
          aTicketType({ name: 'Meia', price: 90, available: 0 }),
          aTicketType({ name: 'VIP', price: 420, available: 2 }),
          aTicketType({ name: 'Pista', price: 180, available: 100 }),
        ],
      }),
    );

    await chooseQuantity(3);

    expect(ticketType('Meia')).toHaveAttribute('aria-disabled', 'true');
    expect(within(ticketType('Meia')).getByText('Esgotado')).toBeInTheDocument();
    expect(ticketType('VIP')).toHaveAttribute('aria-disabled', 'true');
    expect(within(ticketType('VIP')).getByText('🔥 Restam só 2')).toBeInTheDocument();
    expect(within(ticketType('VIP')).getByText('indisponível para 3')).toBeInTheDocument();
    expect(ticketType('Pista')).not.toHaveAttribute('aria-disabled');
  });

  it('lets the buyer change the quantity', async () => {
    openEventPage(anEventDetails({ ticketTypes: [aTicketType({ name: 'Pista', price: 180 })] }));
    await chooseQuantity(2);

    await userEvent.click(screen.getByRole('button', { name: '2 ingressos' }));
    await chooseQuantity(1);

    expect(within(ticketType('Pista')).getByText('R$ 180,00 no total')).toBeInTheDocument();
  });

  it.each([
    [{ salesStatus: 'NotYetOpen', salesStartAt: '2027-02-10T15:00:00Z' }, 'Vendas abrem em 10/02 às 12:00'],
    [{ salesStatus: 'Closed' }, 'Vendas encerradas'],
    [{ salesStatus: 'SoldOut' }, 'Esgotado'],
  ] as const)('does not offer tickets when sales are not open (%o)', async (sales, notice) => {
    openEventPage(anEventDetails(sales));

    expect(await screen.findByText(notice)).toBeInTheDocument();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Tipos de ingresso' })).not.toBeInTheDocument();
  });

  it('says when the event does not exist', async () => {
    server.use(http.get('*/api/events/:id', () => HttpResponse.json({ status: 404 }, { status: 404 })));

    renderWithProviders(<EventPage />, { route: '/eventos/nao-existe', path: '/eventos/:id' });

    expect(await screen.findByRole('heading', { name: 'Evento não encontrado' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver todos os eventos' })).toHaveAttribute('href', '/');
  });
});
