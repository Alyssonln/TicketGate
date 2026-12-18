import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import type { AdminTicketView, PendingCancellation } from '../../api/generated/model';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { anAdmin, serveSession } from '../../test/sessionFixtures';

const pending: PendingCancellation = {
  id: 'r1',
  ticketId: 'k1',
  orderId: 'o1',
  orderCode: 'TG-7K3Q9X',
  eventId: 'e1',
  eventName: 'Festival Aurora',
  eventStartsAt: '2027-03-21T00:00:00Z',
  timeZone: 'America/Sao_Paulo',
  ticketTypeName: 'Pista',
  unitPrice: 180,
  buyerName: 'Ana Souza',
  buyerEmail: 'ana@example.com',
  holderName: 'Bruno Lima',
  reason: 'Não vou poder ir',
  requestedAt: '2027-01-10T12:00:00Z',
};

/** A fake queue: deciding a request takes it out, the way the API does. */
function serveQueue() {
  const state = { queue: [pending], sent: [] as { url: string; body: unknown }[] };
  server.use(
    http.get('*/api/admin/cancellation-requests', () => HttpResponse.json(state.queue)),
    http.post('*/api/admin/cancellation-requests/:id/approve', ({ params }) => {
      state.sent.push({ url: `approve ${String(params.id)}`, body: null });
      state.queue = [];
      return new HttpResponse(null, { status: 204 });
    }),
    http.post('*/api/admin/cancellation-requests/:id/refuse', async ({ params, request }) => {
      state.sent.push({ url: `refuse ${String(params.id)}`, body: await request.json() });
      state.queue = [];
      return new HttpResponse(null, { status: 204 });
    }),
  );
  return state;
}

describe('the cancellation queue', () => {
  it('shows each pending request with its ticket, buyer and reason, and approves one', async () => {
    const user = userEvent.setup();
    serveSession(anAdmin());
    const api = serveQueue();

    renderWithProviders(<App />, { route: '/admin/cancelamentos' });

    const row = await screen.findByRole('row', { name: /TG-7K3Q9X/ });
    expect(row).toHaveTextContent('Festival Aurora');
    expect(row).toHaveTextContent('Pista');
    expect(row).toHaveTextContent('Ana Souza');
    expect(row).toHaveTextContent('Não vou poder ir');
    await user.click(within(row).getByRole('button', { name: 'Aprovar' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Aprovar o cancelamento?' }));
    expect(dialog.getByText(/R\$\s180,00 voltam para Ana Souza via Pix/)).toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'Aprovar e devolver' }));

    expect(await screen.findByText('Nenhuma solicitação pendente.')).toBeInTheDocument();
    expect(api.sent).toEqual([{ url: 'approve r1', body: null }]);
  });

  it('refuses with a reason the buyer reads, which is required', async () => {
    const user = userEvent.setup();
    serveSession(anAdmin());
    const api = serveQueue();

    renderWithProviders(<App />, { route: '/admin/cancelamentos' });

    await user.click(await screen.findByRole('button', { name: 'Recusar' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Recusar o cancelamento?' }));
    await user.click(dialog.getByRole('button', { name: 'Recusar' }));
    expect(dialog.getByRole('alert')).toHaveTextContent('Informe o motivo.');
    await user.type(dialog.getByLabelText('Motivo (o comprador vê)'), 'Fora do prazo');
    await user.click(dialog.getByRole('button', { name: 'Recusar' }));

    expect(await screen.findByText('Nenhuma solicitação pendente.')).toBeInTheDocument();
    expect(api.sent).toEqual([{ url: 'refuse r1', body: { reason: 'Fora do prazo' } }]);
  });

  it('is in the panel navigation', async () => {
    serveSession(anAdmin());
    serveQueue();
    server.use(http.get('*/api/admin/events', () => HttpResponse.json([])));

    renderWithProviders(<App />, { route: '/admin' });

    expect(
      within(await screen.findByRole('navigation', { name: 'Painel' })).getByRole('link', {
        name: 'Cancelamentos',
      }),
    ).toHaveAttribute('href', '/admin/cancelamentos');
  });
});

describe('cancelling a ticket directly', () => {
  it('asks for the reason and cancels a valid ticket found by the search', async () => {
    const user = userEvent.setup();
    serveSession(anAdmin());
    const ticket: AdminTicketView = {
      id: 'k1',
      orderId: 'o1',
      orderCode: 'TG-7K3Q9X',
      eventName: 'Festival Aurora',
      ticketTypeName: 'Pista',
      status: 'Valid',
      buyerName: 'Ana Souza',
      buyerEmail: 'ana@example.com',
      holderName: null,
      holderCpf: null,
      checkedInAt: null,
    };
    const sent: unknown[] = [];
    server.use(
      http.get('*/api/admin/tickets', () => HttpResponse.json([ticket])),
      http.post('*/api/admin/tickets/k1/cancel', async ({ request }) => {
        sent.push(await request.json());
        ticket.status = 'Cancelled';
        return new HttpResponse(null, { status: 204 });
      }),
    );

    renderWithProviders(<App />, { route: '/admin/ingressos?busca=TG-7K3Q9X' });

    const row = await screen.findByRole('row', { name: /Ana Souza/ });
    await user.click(within(row).getByRole('button', { name: 'Cancelar ingresso' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Cancelar este ingresso?' }));
    await user.click(dialog.getByRole('button', { name: 'Cancelar e devolver' }));
    expect(dialog.getByRole('alert')).toHaveTextContent('Informe o motivo.');
    await user.type(dialog.getByLabelText('Motivo'), 'Fraude no pagamento');
    await user.click(dialog.getByRole('button', { name: 'Cancelar e devolver' }));

    expect(await screen.findByRole('cell', { name: 'Cancelado' })).toBeInTheDocument();
    expect(sent).toEqual([{ reason: 'Fraude no pagamento' }]);
  });
});
