import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import { renderWithProviders } from '../../test/render';
import { aBuyer, serveSession } from '../../test/sessionFixtures';
import { aTicket, serveTickets, serveTicketsApi } from '../../test/ticketFixtures';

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
      aTicket({ id: 't1', status: 'CheckedIn', qrCode: null, checkedInAt: '2027-03-21T00:42:00Z' }),
      aTicket({ id: 't2', status: 'Cancelled', qrCode: null }),
      aTicket({ id: 't3', status: 'CancellationRequested', qrCode: null }),
    ]);

    openMyTickets();

    expect(await screen.findByText('Utilizado em 20/03/2027 às 21:42')).toBeInTheDocument();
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

describe('The holder of a ticket', () => {
  it('shows who will use the ticket, with the CPF masked', async () => {
    serveSession(aBuyer());
    serveTickets([aTicket({ holderName: 'Bruno Lima', holderCpf: '***.982.247-**' })]);

    openMyTickets();

    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));
    expect(ticket.getByText('Titular: Bruno Lima · CPF ***.982.247-**')).toBeInTheDocument();
  });

  it('is set by the buyer with a name and a CPF', async () => {
    const user = userEvent.setup();
    serveSession(aBuyer());
    const api = serveTicketsApi([aTicket()]);
    openMyTickets();
    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));
    expect(ticket.getByText('Titular não definido')).toBeInTheDocument();

    await user.click(ticket.getByRole('button', { name: 'Definir titular' }));
    await user.type(ticket.getByLabelText('Nome do titular'), 'Bruno Lima');
    await user.type(ticket.getByLabelText('CPF do titular'), '529.982.247-25');
    await user.click(ticket.getByRole('button', { name: 'Salvar titular' }));

    expect(await ticket.findByText('Titular: Bruno Lima · CPF ***.982.247-**')).toBeInTheDocument();
    expect(api.holders).toEqual([{ name: 'Bruno Lima', cpf: '529.982.247-25' }]);
  });

  it('keeps the CPF when only the name changes, and removes it when asked', async () => {
    const user = userEvent.setup();
    serveSession(aBuyer());
    const api = serveTicketsApi([aTicket({ holderName: 'Bruno Lima', holderCpf: '***.982.247-**' })]);
    openMyTickets();
    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));

    await user.click(ticket.getByRole('button', { name: 'Alterar titular' }));
    expect(ticket.getByText('CPF atual: ***.982.247-**. Deixe em branco para mantê-lo.')).toBeInTheDocument();
    await user.clear(ticket.getByLabelText('Nome do titular'));
    await user.type(ticket.getByLabelText('Nome do titular'), 'Bruno Lima Souza');
    await user.click(ticket.getByRole('button', { name: 'Salvar titular' }));
    expect(await ticket.findByText('Titular: Bruno Lima Souza · CPF ***.982.247-**')).toBeInTheDocument();

    await user.click(ticket.getByRole('button', { name: 'Alterar titular' }));
    await user.click(ticket.getByLabelText('Remover o CPF'));
    await user.click(ticket.getByRole('button', { name: 'Salvar titular' }));
    expect(await ticket.findByText('Titular: Bruno Lima Souza')).toBeInTheDocument();

    expect(api.holders).toEqual([
      { name: 'Bruno Lima Souza', cpf: null },
      { name: 'Bruno Lima Souza', cpf: '' },
    ]);
  });

  it('shows why the CPF was refused', async () => {
    const user = userEvent.setup();
    serveSession(aBuyer());
    serveTicketsApi([aTicket()], {
      status: 400,
      title: 'One or more validation errors occurred.',
      errors: { Cpf: ['CPF inválido. Confira os números.'] },
    });
    openMyTickets();
    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));

    await user.click(ticket.getByRole('button', { name: 'Definir titular' }));
    await user.type(ticket.getByLabelText('CPF do titular'), '529.982.247-24');
    await user.click(ticket.getByRole('button', { name: 'Salvar titular' }));

    expect(await ticket.findByText('CPF inválido. Confira os números.')).toBeInTheDocument();
    expect(ticket.getByLabelText('CPF do titular')).toHaveAttribute('aria-invalid', 'true');
  });

  it('can no longer be changed once the event has started', async () => {
    serveSession(aBuyer());
    serveTickets([aTicket({ eventStartsAt: '2020-01-01T00:00:00Z' })]);

    openMyTickets();

    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));
    expect(ticket.getByText('Titular não definido')).toBeInTheDocument();
    expect(ticket.queryByRole('button', { name: 'Definir titular' })).not.toBeInTheDocument();
  });
});

describe('A new QR', () => {
  it('replaces the current one after the buyer confirms', async () => {
    const user = userEvent.setup();
    serveSession(aBuyer());
    const api = serveTicketsApi([aTicket()]);
    openMyTickets();
    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));

    await user.click(ticket.getByRole('button', { name: 'Gerar novo QR' }));
    const dialog = within(await screen.findByRole('dialog', { name: 'Gerar novo QR?' }));
    expect(dialog.getByText(/O QR atual deixa de funcionar na hora/)).toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'Gerar novo QR' }));

    expect(await ticket.findByRole('status')).toHaveTextContent('Novo QR gerado. O anterior não vale mais.');
    expect(api.regenerated).toBe(1);
  });

  it('is not offered for a ticket that is not valid', async () => {
    serveSession(aBuyer());
    serveTickets([aTicket({ status: 'Cancelled', qrCode: null })]);

    openMyTickets();

    const ticket = within(await screen.findByRole('article', { name: /Festival Aurora/ }));
    expect(ticket.queryByRole('button', { name: 'Gerar novo QR' })).not.toBeInTheDocument();
  });
});
