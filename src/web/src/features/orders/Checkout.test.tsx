import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { App } from '../../App';
import { pushOrderChanged } from '../../test/orderChanges';
import { orderPollInterval } from './polling';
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

  it('says the reservation is over only once the charge has expired, not in its last second', async () => {
    vi.useFakeTimers({ toFake: ['Date'] });
    try {
      serveSession(aBuyer());
      const order = anOrder();
      const expiresAt = Date.now() + 400;
      serveOrders({
        ...order,
        charge: { pixCopiaECola: aPixCopiaECola, expiresAt: new Date(expiresAt).toISOString() },
      });
      openCheckout();

      expect(await screen.findByRole('status', { name: 'Reserva' })).toHaveTextContent(
        'Seus ingressos estão reservados por 00:01',
      );

      vi.setSystemTime(expiresAt);

      expect(
        await screen.findByRole('heading', { name: 'O tempo da reserva acabou' }, { timeout: 3000 }),
      ).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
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

  it('tells the buyer that a pix paid after the expiry is being given back', async () => {
    serveSession(aBuyer());
    serveOrders(
      anOrder({
        status: 'Expired',
        refund: { amount: 360, status: 'Requested', requestedAt: '2026-12-18T12:20:00Z', completedAt: null },
      }),
    );

    openCheckout();

    const notice = await screen.findByRole('status', { name: 'Devolução' });
    expect(notice).toHaveTextContent('Pagamento recebido após a expiração — devolução em andamento');
    expect(notice).toHaveTextContent('Os R$ 360,00 voltam para a conta que pagou o Pix em instantes.');
  });

  it('says the money was given back once the refund is done', async () => {
    serveSession(aBuyer());
    const orders = serveOrders(
      anOrder({
        status: 'Expired',
        refund: { amount: 360, status: 'Requested', requestedAt: '2026-12-18T12:20:00Z', completedAt: null },
      }),
    );
    openCheckout();
    await screen.findByRole('status', { name: 'Devolução' });

    orders.order = anOrder({
      status: 'Expired',
      refund: {
        amount: 360,
        status: 'Completed',
        requestedAt: '2026-12-18T12:20:00Z',
        completedAt: '2026-12-18T12:20:05Z',
      },
    });
    act(() => {
      pushOrderChanged(anOrderId);
    });

    const notice = await screen.findByRole('status', { name: 'Devolução' });
    await waitFor(() => {
      expect(notice).toHaveTextContent('Pagamento recebido após a expiração — valor devolvido');
    });
    expect(notice).toHaveTextContent('Os R$ 360,00 voltaram para a conta que pagou o Pix.');
  });

  it('says so when a pix arrived after the buyer gave up the order', async () => {
    serveSession(aBuyer());
    serveOrders(
      anOrder({
        status: 'Cancelled',
        refund: {
          amount: 360,
          status: 'Completed',
          requestedAt: '2026-12-18T12:20:00Z',
          completedAt: '2026-12-18T12:20:05Z',
        },
      }),
    );

    openCheckout();

    expect(await screen.findByRole('status', { name: 'Devolução' })).toHaveTextContent(
      'Pagamento recebido após o cancelamento — valor devolvido',
    );
  });

  it('shows no refund notice when nothing was paid late', async () => {
    serveSession(aBuyer());
    serveOrders(anOrder({ status: 'Expired' }));

    openCheckout();

    await screen.findByRole('heading', { name: 'O tempo da reserva acabou' });
    expect(screen.queryByRole('status', { name: 'Devolução' })).not.toBeInTheDocument();
  });

  it('turns to "Pagamento confirmado" as soon as the platform says the order was paid', async () => {
    serveSession(aBuyer());
    const orders = serveOrders(anOrder());
    openCheckout();
    await screen.findByRole('img', { name: 'QR code do Pix' });

    orders.order = anOrder({ status: 'Paid' });
    act(() => {
      pushOrderChanged(anOrderId);
    });

    expect(await screen.findByRole('heading', { name: 'Pagamento confirmado' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ver meus ingressos' })).toHaveAttribute(
      'href',
      '/meus-ingressos',
    );
    expect(screen.queryByRole('status', { name: 'Reserva' })).not.toBeInTheDocument();
  });

  it('still finds out the order was paid when the real-time connection is down', async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    try {
      serveSession(aBuyer());
      const orders = serveOrders(anOrder());
      openCheckout();
      await screen.findByRole('img', { name: 'QR code do Pix' });

      orders.order = anOrder({ status: 'Paid' });
      await act(() => vi.advanceTimersByTimeAsync(orderPollInterval));

      expect(await screen.findByRole('heading', { name: 'Pagamento confirmado' })).toBeInTheDocument();
    } finally {
      vi.useRealTimers();
    }
  });

  it('is not found for an order that is not the buyer’s', async () => {
    serveSession(aBuyer());
    serveOrders(null);

    openCheckout();

    expect(await screen.findByRole('heading', { name: 'Pedido não encontrado' })).toBeInTheDocument();
  });
});
