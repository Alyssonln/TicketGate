import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import { anOrder, anOrderId, aPixCopiaECola, serveOrders } from '../../test/orderFixtures';
import { renderWithProviders } from '../../test/render';
import { aBuyer, serveSession } from '../../test/sessionFixtures';

function openCheckout() {
  renderWithProviders(<App />, { route: `/pedidos/${anOrderId}` });
}

describe('the checkout', () => {
  it('shows the pix to pay with a countdown until the charge expires', async () => {
    serveSession(aBuyer());
    serveOrders(anOrder());

    openCheckout();

    expect(await screen.findByRole('status', { name: 'Reserva' })).toHaveTextContent(
      /Seus ingressos estão reservados por 14:5\d/,
    );
    expect(screen.getByRole('img', { name: 'QR code do Pix' })).toBeInTheDocument();
    expect(screen.getByRole('textbox', { name: 'Pix copia e cola' })).toHaveValue(aPixCopiaECola);
    expect(screen.getByRole('list', { name: 'Como pagar' })).toBeInTheDocument();
  });

  it('copies the pix copia e cola', async () => {
    const user = userEvent.setup();
    serveSession(aBuyer());
    serveOrders(anOrder());
    openCheckout();

    await user.click(await screen.findByRole('button', { name: 'Copiar' }));

    expect(await navigator.clipboard.readText()).toBe(aPixCopiaECola);
    expect(await screen.findByRole('button', { name: 'Copiado!' })).toBeInTheDocument();
  });

  it('sums up the order beside the charge', async () => {
    serveSession(aBuyer());
    serveOrders(anOrder());

    openCheckout();

    const summary = await screen.findByRole('complementary', { name: 'Resumo do pedido' });
    expect(within(summary).getByText('TG-7K3Q9X')).toBeInTheDocument();
    expect(within(summary).getByText('Festival Aurora')).toBeInTheDocument();
    expect(within(summary).getByText('2 × Pista')).toBeInTheDocument();
    expect(within(summary).getAllByText('R$ 360,00')).not.toHaveLength(0);
  });

  it('lets the buyer give up and release the tickets', async () => {
    serveSession(aBuyer());
    const orders = serveOrders(anOrder());
    openCheckout();

    await userEvent.click(await screen.findByRole('button', { name: 'Desistir do pedido' }));

    expect(await screen.findByRole('heading', { name: 'Pedido cancelado' })).toBeInTheDocument();
    expect(orders.cancelled).toBe(1);
    expect(screen.queryByRole('img', { name: 'QR code do Pix' })).not.toBeInTheDocument();
  });

  it('says the reservation is over once the order expired, with a way back to the event', async () => {
    serveSession(aBuyer());
    serveOrders(anOrder({ status: 'Expired' }));

    openCheckout();

    expect(await screen.findByRole('heading', { name: 'O tempo da reserva acabou' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver os ingressos de novo' })).toHaveAttribute(
      'href',
      `/eventos/${anOrder().eventId}`,
    );
    expect(screen.queryByRole('img', { name: 'QR code do Pix' })).not.toBeInTheDocument();
  });

  it('is not found for an order that is not the buyer’s', async () => {
    serveSession(aBuyer());
    serveOrders(null);

    openCheckout();

    expect(await screen.findByRole('heading', { name: 'Pedido não encontrado' })).toBeInTheDocument();
  });
});
