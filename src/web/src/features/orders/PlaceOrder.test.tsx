import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { App } from '../../App';
import { getGetEventMockHandler } from '../../api/generated/events/events.msw';
import type { EventDetails } from '../../api/generated/model';
import { anEventDetails, aTicketType } from '../../test/catalogFixtures';
import { anOrder, serveOrders, servePlaceOrder } from '../../test/orderFixtures';
import { renderWithProviders } from '../../test/render';
import { server } from '../../test/server';
import { aBuyer, serveSession } from '../../test/sessionFixtures';

const pista = aTicketType({
  id: '00000000-0000-7000-8000-0000000000a1',
  name: 'Pista',
  price: 180,
  available: 100,
});

function openEvent(event: EventDetails = anEventDetails({ ticketTypes: [pista] })) {
  server.use(getGetEventMockHandler(event));
  renderWithProviders(<App />, { route: `/eventos/${event.id}` });
  return event;
}

async function buy(quantity: number, ticketTypeName: string) {
  const dialog = await screen.findByRole('dialog', { name: 'Quantos ingressos?' });
  await userEvent.click(within(dialog).getByRole('button', { name: String(quantity) }));
  await userEvent.click(screen.getByRole('button', { name: new RegExp(`^Comprar ${ticketTypeName}`) }));
}

describe('ordering from the event page', () => {
  it('places the order for the chosen ticket type and opens the checkout', async () => {
    serveSession(aBuyer());
    const orders = serveOrders();
    servePlaceOrder(orders, anOrder());
    const event = openEvent();

    await buy(2, 'Pista');

    expect(await screen.findByText(/Seus ingressos estão reservados por/)).toBeInTheDocument();
    expect(orders.placed).toEqual([
      {
        body: { eventId: event.id, items: [{ ticketTypeId: pista.id, quantity: 2 }] },
        idempotencyKey: expect.any(String) as string,
      },
    ]);
  });

  it('sends a buyer who is not signed in to sign in first', async () => {
    serveSession(null);
    const orders = serveOrders();
    openEvent();

    await buy(1, 'Pista');

    expect(await screen.findByRole('heading', { name: 'Entrar' })).toBeInTheDocument();
    expect(orders.placed).toEqual([]);
  });

  it('says how many are left when someone else took the tickets first', async () => {
    serveSession(aBuyer());
    const orders = serveOrders();
    servePlaceOrder(orders, {
      status: 409,
      title: 'Não há ingressos suficientes para essa quantidade.',
      code: 'StockUnavailable',
      remaining: [{ ticketTypeId: pista.id, name: 'Pista', available: 1 }],
    });
    openEvent();

    await buy(2, 'Pista');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'Pista acabou de ser reservado por outra pessoa: restam só 1. Escolha outra opção ou reduza a quantidade.',
    );
  });

  it('explains the purchase limit when the buyer asks for too many', async () => {
    serveSession(aBuyer());
    const orders = serveOrders();
    servePlaceOrder(orders, {
      status: 422,
      title: 'O limite é de 6 ingressos por pessoa; você ainda pode comprar 2.',
      code: 'PurchaseLimitExceeded',
      canStillBuy: 2,
    });
    openEvent();

    await buy(4, 'Pista');

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'O limite é de 6 ingressos por pessoa; você ainda pode comprar 2.',
    );
  });

  it('offers no order before a quantity is chosen', async () => {
    serveSession(aBuyer());
    openEvent();

    const dialog = await screen.findByRole('dialog', { name: 'Quantos ingressos?' });
    await userEvent.keyboard('{Escape}');

    expect(dialog).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /^Comprar/ })).not.toBeInTheDocument();
  });
});
