import { screen, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import { renderWithProviders } from '../../test/render';
import { aBuyer, serveSession } from '../../test/sessionFixtures';
import { aTicket, serveTickets } from '../../test/ticketFixtures';

function openMyTickets() {
  renderWithProviders(<App />, { route: '/meus-ingressos' });
}

describe('"Meus ingressos"', () => {
  it('lists each ticket with its event, ticket type, order code, status and QR', async () => {
    serveSession(aBuyer());
    serveTickets([
      aTicket({ id: 't1', qrCode: 'token-do-primeiro-ingresso' }),
      aTicket({ id: 't2', qrCode: 'token-do-segundo-ingresso' }),
    ]);

    openMyTickets();

    const tickets = await screen.findAllByRole('article', { name: /Festival Aurora/ });
    expect(tickets).toHaveLength(2);
    const first = within(tickets[0]);
    expect(first.getByText('Pista')).toBeInTheDocument();
    expect(first.getByText('Pedido TG-7K3Q9X')).toBeInTheDocument();
    expect(first.getByText('Válido')).toBeInTheDocument();
    expect(first.getByText('sábado, 20 de março de 2027 · 21:00 (horário de Brasília)')).toBeInTheDocument();
    expect(first.getByRole('img', { name: 'QR code do ingresso' })).toBeInTheDocument();
  });

  it('shows the QR only while the ticket is valid', async () => {
    serveSession(aBuyer());
    serveTickets([
      aTicket({ id: 't1', status: 'CheckedIn', qrCode: null }),
      aTicket({ id: 't2', status: 'Cancelled', qrCode: null }),
      aTicket({ id: 't3', status: 'CancellationRequested', qrCode: null }),
    ]);

    openMyTickets();

    expect(await screen.findByText('Utilizado')).toBeInTheDocument();
    expect(screen.getByText('Cancelado')).toBeInTheDocument();
    expect(screen.getByText('Cancelamento pendente')).toBeInTheDocument();
    expect(screen.queryByRole('img', { name: 'QR code do ingresso' })).not.toBeInTheDocument();
  });

  it('says so when the buyer has no tickets yet', async () => {
    serveSession(aBuyer());
    serveTickets([]);

    openMyTickets();

    expect(await screen.findByText(/Você ainda não tem ingressos/)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver eventos' })).toHaveAttribute('href', '/');
  });
});
